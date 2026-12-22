using System.Reflection;
using Grubbling.HomeModel;
using Grubbling.Llm;
using Grubbling.Prices;
using Grubbling.Settings;

namespace Grubbling.Web;

public static class StatusEndpoints
{
    public static WebApplication MapStatusEndpoints(this WebApplication app)
    {
        app.MapGet("/api/status", GetStatusAsync);

        return app;
    }

    // The panel reads this to say what is missing, such as the AI or the price sensor. Nothing here changes anything.
    // The ai part is the drafting model, and is null when no model is set up. learnAi is only given when learning uses a
    // different model, and is null otherwise. Keys are never part of the status.
    // The time zone is null until Home Assistant has answered once. The page then shows times in the browser's zone.
    // The price notice is the message about the price reading on Today, or null when there is none.
    // The version is the add-on's, as set in addon/config.yaml when the app was built (see scripts/prepare-addon.ps1).
    static async Task<IResult> GetStatusAsync(
        GrubblingSettings settings,
        HomeStore store,
        ProviderStore providers,
        HomeClock clock,
        PriceNotices notices,
        CancellationToken ct)
    {
        var home = await store.LoadAsync(ct);
        var zone = await clock.TryZoneAsync(ct);
        var draft = await providers.GetForJobAsync(AiJob.Draft, ct);
        var learn = await providers.GetForJobAsync(AiJob.Learn, ct);
        var notice = notices.Current;

        return Results.Ok(new
        {
            dryRun = settings.DryRun,
            ai = draft is null ? null : new { name = draft.ProviderName, model = draft.Model },
            learnAi = LearnAiFor(draft, learn),
            priceSensor = home.PriceSensorEntityId,
            priceRecipeDescription = home.PriceSensorEntityId is null ? null : (home.PriceRecipe ?? PriceRecipe.Default()).Description,
            priceNotice = notice is null ? null : new { id = notice.Id, text = notice.Text, tint = notice.Tint },
            timeZone = zone?.Id,
            version = AddonVersion()
        });
    }

    // The build sets the add-on version as the assembly's informational version. Its part after a plus sign is the source
    // revision, which the page does not need. Outside such a build this is the SDK's default, such as 1.0.0.
    public static string AddonVersion()
    {
        var informational = typeof(StatusEndpoints).Assembly
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "unknown";

        return VersionWithoutRevision(informational);
    }

    internal static string VersionWithoutRevision(string informational)
    {
        var plus = informational.IndexOf('+');
        return plus < 0 ? informational : informational[..plus];
    }

    static object? LearnAiFor(ResolvedModel? draft, ResolvedModel? learn)
    {
        if (learn is null || learn.Id == draft?.Id)
        {
            return null;
        }

        return new { name = learn.ProviderName, model = learn.Model };
    }
}
