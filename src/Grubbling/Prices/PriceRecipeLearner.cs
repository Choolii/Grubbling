using System.Reflection;
using System.Text.Json;
using Grubbling.HomeAssistant;
using Grubbling.HomeModel;
using Grubbling.Llm;

namespace Grubbling.Prices;

// Learns a price sensor. The AI reads what the sensor shows and writes a recipe of plain data. Code then proves the recipe
// by reading today's prices with it, before the user sees a preview. If the first recipe fails the proof, the AI gets one
// more try and is told why. If that fails too and the user allowed it, the integration's documentation is read and the AI
// tries once more with it. The AI's answer is never code, and it is never used unless it passed the proof.
public sealed class PriceRecipeLearner(
    LlmClient llm,
    HomeAssistantClient homeAssistant,
    DeviceLookup lookup,
    HomeClock clock,
    PriceProof proof,
    PriceDocumentation documents)
{
    const string ResourceName = "Grubbling.LearnPriceSensor.md";

    // Internal, so the log can tell that the documentation was what made the recipe pass (see LearnedDetails).
    internal const string DocumentationNote = "Learned with help from the integration's documentation.";

    static readonly JsonSerializerOptions ReplyOptions = new(JsonSerializerDefaults.Web);

    // Internal so a test can check the prompt for names it must not contain.
    internal static readonly Lazy<string> Prompt = new(LoadPrompt);

    public async Task<LearnResult> LearnAsync(ResolvedModel model, string sensorId, CancellationToken ct = default)
    {
        var zone = await clock.TryZoneAsync(ct);
        if (zone is null)
        {
            throw new RecipeLearnFailedException("Grubbling has not read the home's time zone yet. Try again in a minute.");
        }

        var sensor = await lookup.FindStateAsync(sensorId, ct);
        if (sensor is null)
        {
            throw new RecipeLearnFailedException($"Home Assistant has no sensor '{sensorId}'.");
        }

        var services = await SensorServices.LoadAsync(homeAssistant, sensorId, ct);
        var messages = new List<ChatMessage> { ChatMessage.User(LearnInput.Build(sensor, zone, services)) };

        var first = await AskAsync(model, messages, sensorId, zone, services, ct);
        if (first.Result is not null)
        {
            return WithSeenAttributes(first.Result, sensor);
        }

        // Exactly one retry. The reason goes back to the AI in plain words, the same way the drafter does it.
        messages.Add(ChatMessage.Assistant(first.Reply));
        messages.Add(ChatMessage.User(
            $"Your answer could not be used: {first.Problem}. Answer with only the JSON object in the format described."));

        var second = await AskAsync(model, messages, sensorId, zone, services, ct);
        if (second.Result is not null)
        {
            return WithSeenAttributes(second.Result, sensor);
        }

        // The last try uses the integration's documentation. It is read only when the user allowed an online lookup.
        var documentation = await documents.ReadForLearningAsync(services.Domain, sensorId, second.Problem, ct);
        if (documentation is null)
        {
            throw new RecipeLearnFailedException(second.Problem);
        }

        messages.Add(ChatMessage.Assistant(second.Reply));
        messages.Add(ChatMessage.User(
            $"Your answer could not be used: {second.Problem}. Answer with only the JSON object in the format described.\n\n" +
            $"Documentation of the integration:\n{documentation}"));

        var third = await AskAsync(model, messages, sensorId, zone, services, ct);
        if (third.Result is not null)
        {
            return WithDocumentationNote(WithSeenAttributes(third.Result, sensor));
        }

        throw new RecipeLearnFailedException(third.Problem);
    }

    // The names are written by code, whatever the AI answered, so a new name later really means the sensor changed.
    static LearnResult WithSeenAttributes(LearnResult learned, EntityState sensor)
    {
        learned.Recipe.SeenAttributes = sensor.Attributes.Keys.Order(StringComparer.Ordinal).ToList();
        return learned;
    }

    // The preview says so, because the user should know that the recipe leaned on the documentation.
    static LearnResult WithDocumentationNote(LearnResult learned)
    {
        return learned with { Preview = learned.Preview with { Note = DocumentationNote } };
    }

    async Task<Attempt> AskAsync(
        ResolvedModel model,
        List<ChatMessage> messages,
        string sensorId,
        TimeZoneInfo zone,
        SensorServices services,
        CancellationToken ct)
    {
        var reply = await llm.CompleteJsonAsync(model, Prompt.Value, messages, ct);

        var recipe = ReadRecipe(reply, out var parseProblem);
        if (recipe is null)
        {
            return new Attempt(reply, null, parseProblem);
        }

        var outcome = await proof.ProveAsync(recipe, sensorId, services, zone, ct);
        if (outcome.Preview is null)
        {
            return new Attempt(reply, null, outcome.Problem);
        }

        return new Attempt(reply, new LearnResult(recipe, outcome.Preview), string.Empty);
    }

    // Returns null when the text is not a recipe. The parser's own message goes back to the AI in the retry.
    static PriceRecipe? ReadRecipe(string reply, out string problem)
    {
        var text = ReplyCleaner.Clean(reply);
        if (text.Length == 0)
        {
            problem = "the reply is empty";
            return null;
        }

        try
        {
            var recipe = JsonSerializer.Deserialize<PriceRecipe>(text, ReplyOptions);
            problem = recipe is null ? "it is not a JSON object" : string.Empty;
            return recipe;
        }
        catch (JsonException ex)
        {
            problem = ex.Message.TrimEnd('.');
            return null;
        }
    }

    static string LoadPrompt()
    {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(ResourceName)
            ?? throw new InvalidOperationException($"The price prompt {ResourceName} is missing from the build.");

        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    sealed record Attempt(string Reply, LearnResult? Result, string Problem);
}

// A recipe that passed the proof, with the preview the user reads before saving it.
public sealed record LearnResult(PriceRecipe Recipe, PricePreview Preview);

// Learning a sensor did not give a recipe that passes. The reason is in the message, in plain words. The Settings card
// shows it, so this is answered as ok false, not as an HTTP error.
public sealed class RecipeLearnFailedException(string reason) : Exception(reason);
