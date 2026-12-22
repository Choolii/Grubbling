using System.Net;
using System.Net.Sockets;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using Grubbling.Agents;
using Grubbling.DayPlans;
using Grubbling.Executor;
using Grubbling.HomeModel;
using Grubbling.Mcp;
using Grubbling.Reviews;
using Grubbling.Rules;
using Grubbling.Settings;
using Grubbling.Tests.Fakes;
using Grubbling.Timeline;
using Xunit;

namespace Grubbling.Tests.Mcp;

public sealed class McpTests
{
    [Fact]
    public async Task StreamableHttp_ListsAndCallsReadOnlyTools_WithStructuredResults()
    {
        await using var rig = new PlannerRig();
        rig.ForgetReviews();
        await using var server = await McpTestServer.StartAsync(rig, enabled: true);

        using var noToken = server.Client(server.McpPort);
        Assert.Equal(HttpStatusCode.Unauthorized, (await noToken.GetAsync("/mcp")).StatusCode);
        noToken.DefaultRequestHeaders.Authorization = new("Bearer", "wrong-token");
        Assert.Equal(HttpStatusCode.Unauthorized, (await noToken.GetAsync("/mcp")).StatusCode);

        using var ingress = server.Client(server.IngressPort);
        Assert.Equal(HttpStatusCode.NotFound, (await ingress.GetAsync("/mcp")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await ingress.GetAsync("/api/health")).StatusCode);

        using var mcpListener = server.Client(server.McpPort);
        Assert.Equal(HttpStatusCode.NotFound, (await mcpListener.GetAsync("/api/health")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await mcpListener.GetAsync("/")).StatusCode);

        await using var client = await server.ConnectAsync();
        var tools = await client.ListToolsAsync();
        var names = tools.Select(tool => tool.Name).ToList();
        string[] readTools = ["get_agent_messages", "get_agent_notes", "get_day_plan", "get_days_ahead", "get_economy", "get_latest_review", "get_memory", "get_price_curve", "get_timeline", "list_agents", "list_instructions"];
        Assert.All(readTools, name => Assert.Contains(name, names));

        // Every tool that changes something says it needs the right, and the things left out on purpose are not tools.
        Assert.All(
            tools.Where(tool => tool.ProtocolTool.Annotations?.ReadOnlyHint != true),
            tool => Assert.Contains("Needs the client's right to change Grubbling.", tool.Description));
        Assert.DoesNotContain(names, name => name.Contains("provider") || name.Contains("model") || name.Contains("mcp"));
        Assert.DoesNotContain(names, name => name.Contains("approve_agent") || name.Contains("reject"));

        // A parameter that may be null may also be left out. A client that leaves it out must not get an error.
        Assert.All(tools, tool => Assert.Empty(NullableButRequired(tool.ProtocolTool.InputSchema)));
        var instructionsSchema = Assert.Single(tools, tool => tool.Name == "list_instructions");
        var requiredInstructionFields = instructionsSchema.ProtocolTool.OutputSchema!.Value
            .GetProperty("required").EnumerateArray().Select(field => field.GetString());
        Assert.Contains("message", requiredInstructionFields);

        var plan = await Call(client, "get_day_plan");
        Assert.Equal("missing_data", plan.GetProperty("status").GetString());
        Assert.Equal(JsonValueKind.Null, plan.GetProperty("plan").ValueKind);

        var instructions = await Call(client, "list_instructions");
        Assert.Equal("missing_data", instructions.GetProperty("status").GetString());
        Assert.Empty(instructions.GetProperty("instructions").EnumerateArray());

        var timeline = await Call(client, "get_timeline");
        Assert.Equal("missing_data", timeline.GetProperty("status").GetString());
        Assert.Equal("2026-11-06", timeline.GetProperty("startDate").GetString());
        Assert.Empty(timeline.GetProperty("events").EnumerateArray());

        var review = await Call(client, "get_latest_review");
        Assert.Equal("missing_data", review.GetProperty("status").GetString());

        var curveResult = await client.CallToolAsync("get_price_curve", new Dictionary<string, object?>());
        var curveText = Assert.Single(curveResult.Content.OfType<TextContentBlock>()).Text;
        using var curve = JsonDocument.Parse(curveText);
        Assert.Equal("Europe/Stockholm", curve.RootElement.GetProperty("homeTimeZone").GetString());

        await rig.Get<InstructionStore>().SaveAsync(new Instruction
        {
            Id = "active123",
            Text = "Keep the water heater ready.",
            Status = InstructionStatus.Active
        });
        await rig.Get<InstructionStore>().SaveAsync(new Instruction
        {
            Id = "draft1234",
            Text = "Ask me about the light.",
            Status = InstructionStatus.NeedsInfo
        });

        await rig.Get<DayPlanStore>().SaveAsync(new DayPlan(
            new DateOnly(2026, 11, 5),
            PlannerRig.Utc(5, 9),
            "Morning plan",
            "Prices rise after lunch.",
            [new DayPlanStep("active123", PlannerRig.Heater, PlannerRig.Utc(5, 10), PlannerRig.Utc(5, 11), 18m, "Save at the cheap hour.")],
            [new DayPlanStrike("Noon run", "It would miss the deadline.")],
            [new DayPlanWatch(PlannerRig.Heater, 18m, null, "Stop when warm.")],
            true,
            "Test model",
            "prices",
            "active123"));
        await rig.Get<DayReviewStore>().SaveDayAsync(new DayReview
        {
            Day = new DateOnly(2026, 11, 5),
            Score = "One goal missed.",
            AiNote = "The heater did not finish.",
            Goals = [new GoalReview { InstructionId = "active123", EntityId = PlannerRig.Heater, Met = false, RanHours = 1, NeededHours = 2 }],
            Problems = [new ReviewProblem("The service call failed.", 2)]
        }, new DateOnly(2026, 11, 6));

        var filteredInstructions = await Call(client, "list_instructions", new() { ["status"] = "active" });
        Assert.Equal("ok", filteredInstructions.GetProperty("status").GetString());
        Assert.Equal(JsonValueKind.Null, filteredInstructions.GetProperty("message").ValueKind);
        var instruction = Assert.Single(filteredInstructions.GetProperty("instructions").EnumerateArray());
        Assert.Equal("active123", instruction.GetProperty("id").GetString());

        var stalePlan = await Call(client, "get_day_plan");
        var savedPlan = stalePlan.GetProperty("plan");
        Assert.True(savedPlan.GetProperty("isStale").GetBoolean());
        Assert.Equal("Europe/Stockholm", stalePlan.GetProperty("homeTimeZone").GetString());
        Assert.Equal(TimeSpan.FromHours(1), savedPlan.GetProperty("madeAt").GetDateTimeOffset().Offset);
        var step = Assert.Single(savedPlan.GetProperty("plannedSteps").EnumerateArray());
        Assert.Equal("active123", step.GetProperty("instructionId").GetString());
        Assert.Equal(PlannerRig.Heater, step.GetProperty("entityId").GetString());
        Assert.Equal("Save at the cheap hour.", step.GetProperty("reason").GetString());
        var watch = Assert.Single(savedPlan.GetProperty("watch").EnumerateArray());
        Assert.Equal(JsonValueKind.Null, watch.GetProperty("above").ValueKind);

        var latestReview = await Call(client, "get_latest_review");
        Assert.Equal("2026-11-05", latestReview.GetProperty("review").GetProperty("day").GetString());
        Assert.Equal("One goal missed.", latestReview.GetProperty("review").GetProperty("summary").GetString());
        Assert.Contains(
            latestReview.GetProperty("review").GetProperty("deviations").EnumerateArray(),
            item => item.GetProperty("instructionId").GetString() == "active123");
    }

    [Fact]
    public async Task Timeline_FiltersByEntity_EnforcesLimits_AndRejectsInvalidRanges()
    {
        await using var rig = new PlannerRig();
        rig.Routes["/api/states/light.kitchen"] = new(
            HttpStatusCode.OK,
            """{"entity_id":"light.kitchen","state":"off","attributes":{"friendly_name":"Kitchen"}}""");
        await using var server = await McpTestServer.StartAsync(rig, enabled: true);
        await using var client = await server.ConnectAsync();

        var log = rig.Get<ActionLog>();
        await log.AddAsync(Entry(PlannerRig.Utc(6, 7), PlannerRig.Heater, "first"));
        await log.AddAsync(Entry(PlannerRig.Utc(6, 8), PlannerRig.Heater, "second"));
        await log.AddAsync(Entry(PlannerRig.Utc(6, 9), PlannerRig.Heater, "third"));
        await log.AddAsync(Entry(PlannerRig.Utc(6, 9, 30), "light.kitchen", "other device"));
        await log.AddAsync(new LogEntry
        {
            TimeUtc = PlannerRig.Utc(6, 9, 45),
            Kind = LogKinds.AgentNote,
            AgentName = "Home agent",
            Message = "Home-wide note."
        });

        var filtered = await Call(client, "get_timeline", new()
        {
            ["start_date"] = "2026-11-06",
            ["end_date"] = "2026-11-06",
            ["entity_id"] = PlannerRig.Heater,
            ["limit"] = 2
        });

        Assert.Equal(4, filtered.GetProperty("totalEvents").GetInt32());
        Assert.True(filtered.GetProperty("truncated").GetBoolean());
        var events = filtered.GetProperty("events").EnumerateArray().ToArray();
        Assert.Equal(2, events.Length);
        Assert.All(events, item => Assert.True(
            !item.TryGetProperty("entityId", out var entityId)
            || entityId.ValueKind == JsonValueKind.Null
            || entityId.GetString() == PlannerRig.Heater));
        Assert.All(events, item => Assert.Equal("recorded_event", item.GetProperty("source").GetString()));
        Assert.Equal("third", events[0].GetProperty("why").GetString());
        Assert.Equal(TimeSpan.FromHours(1), events[0].GetProperty("time").GetDateTimeOffset().Offset);

        var invalidDate = await Call(client, "get_timeline", new() { ["start_date"] = "yesterday" });
        Assert.Equal("invalid_input", invalidDate.GetProperty("status").GetString());

        var tooWide = await Call(client, "get_timeline", new()
        {
            ["start_date"] = "2026-10-01",
            ["end_date"] = "2026-11-06"
        });
        Assert.Equal("invalid_input", tooWide.GetProperty("status").GetString());
    }

    [Fact]
    public async Task MissingTimeZone_IsReported_AndDisabledListenerRejectsRequests()
    {
        await using var rig = new PlannerRig();
        rig.Routes["/api/config"].Replace((HttpStatusCode.ServiceUnavailable, "{}"));
        await using var server = await McpTestServer.StartAsync(rig, enabled: true);
        await using var client = await server.ConnectAsync();

        var timeline = await Call(client, "get_timeline");
        Assert.Equal("time_zone_unavailable", timeline.GetProperty("status").GetString());

        await using var disabledServer = await McpTestServer.StartAsync(rig, enabled: false);
        using var ingress = disabledServer.Client(disabledServer.IngressPort);
        Assert.Equal(HttpStatusCode.NotFound, (await ingress.GetAsync("/mcp")).StatusCode);

        using var disabledPort = disabledServer.Client(disabledServer.McpPort);
        Assert.Equal(HttpStatusCode.NotFound, (await disabledPort.GetAsync("/mcp")).StatusCode);
    }

    [Fact]
    public async Task EnablingMcpTakesEffectWithoutRestartingTheListener()
    {
        await using var rig = new PlannerRig();
        await using var server = await McpTestServer.StartAsync(rig, enabled: false);
        using var endpoint = server.Client(server.McpPort);

        Assert.Equal(HttpStatusCode.NotFound, (await endpoint.GetAsync("/mcp")).StatusCode);
        var token = (await server.Settings.AddClientAsync("Test assistant")).Token;
        await server.Settings.SetEnabledAsync(true);
        Assert.Equal(HttpStatusCode.Unauthorized, (await endpoint.GetAsync("/mcp")).StatusCode);

        await using var client = await server.ConnectAsync(token);
        Assert.NotEmpty(await client.ListToolsAsync());

        await server.Settings.SetEnabledAsync(false);
        Assert.Equal(HttpStatusCode.NotFound, (await endpoint.GetAsync("/mcp")).StatusCode);
    }

    static List<string> NullableButRequired(JsonElement schema)
    {
        if (!schema.TryGetProperty("required", out var required) || !schema.TryGetProperty("properties", out var properties))
        {
            return [];
        }

        return required.EnumerateArray()
            .Select(name => name.GetString()!)
            .Where(name => properties.TryGetProperty(name, out var property)
                && property.TryGetProperty("type", out var type)
                && type.ValueKind == JsonValueKind.Array
                && type.EnumerateArray().Any(item => item.GetString() == "null"))
            .ToList();
    }

    static LogEntry Entry(DateTimeOffset time, string entityId, string message)
    {
        return new LogEntry
        {
            TimeUtc = time,
            Kind = LogKinds.Ran,
            InstructionId = "active123",
            EntityId = entityId,
            Service = "switch.turn_on",
            Message = message
        };
    }

    static async Task<JsonElement> Call(
        McpClient client,
        string name,
        Dictionary<string, object?>? arguments = null)
    {
        var result = await client.CallToolAsync(name, arguments ?? new());
        Assert.True(
            result.StructuredContent.HasValue,
            $"{name} failed: {string.Join(" | ", result.Content.OfType<TextContentBlock>().Select(item => item.Text))}");
        return result.StructuredContent!.Value;
    }
}

sealed class McpTestServer : IAsyncDisposable
{
    readonly WebApplication app;
    readonly string? token;

    McpTestServer(WebApplication app, int ingressPort, int mcpPort, string? token, McpSettings settings)
    {
        this.app = app;
        IngressPort = ingressPort;
        McpPort = mcpPort;
        this.token = token;
        Settings = settings;
    }

    public int IngressPort { get; }

    public int McpPort { get; }

    public McpSettings Settings { get; }

    public static async Task<McpTestServer> StartAsync(PlannerRig rig, bool enabled, bool canChange = false)
    {
        var ingressPort = FreePort();
        var mcpPort = FreePort();
        var settings = new McpSettings(TestSettings.For(rig.App.DataDirectory), port: mcpPort);
        await settings.LoadAsync();
        string? token = null;
        if (enabled)
        {
            var made = await settings.AddClientAsync("Test assistant");
            token = made.Token;
            await settings.SetCanChangeAsync(made.Client.Id, canChange);
        }

        await settings.SetEnabledAsync(enabled);

        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseSetting("http_ports", ingressPort.ToString());
        McpHost.ConfigureListener(builder.WebHost, mcpPort);

        builder.Services.AddSingleton(settings);
        builder.Services.AddSingleton(rig.Get<DayPlanStore>());
        builder.Services.AddSingleton(rig.Get<InstructionStore>());
        builder.Services.AddSingleton(rig.Get<TimelineReader>());
        builder.Services.AddSingleton(rig.Get<DayReviewStore>());
        builder.Services.AddSingleton(rig.Get<HomeClock>());
        builder.Services.AddSingleton(rig.Get<GetPriceCurveTool>());
        builder.Services.AddSingleton(rig.Get<AgentStore>());
        builder.Services.AddSingleton(rig.Get<AgentRunStore>());
        builder.Services.AddSingleton(rig.Get<AgentSuggestionStore>());
        builder.Services.AddSingleton(rig.Get<HomeStore>());
        builder.Services.AddSingleton<TimeProvider>(rig.Time);
        builder.Services.AddSingleton(rig.Get<ActionLog>());
        McpHost.AddServer(builder.Services);

        // The tools that mirror the page call the page's API. Here that is the rig's app, in memory.
        builder.Services.AddHttpClient<McpApi>(http => http.BaseAddress = new Uri("http://localhost/"))
            .ConfigurePrimaryHttpMessageHandler(() => rig.App.Server.CreateHandler());

        var app = builder.Build();
        McpHost.UseListenerGuard(app, settings);
        app.MapGet("/api/health", () => Results.Ok());
        McpHost.MapEndpoint(app);
        await app.StartAsync();

        return new McpTestServer(app, ingressPort, mcpPort, token, settings);
    }

    public HttpClient Client(int port)
    {
        return new HttpClient { BaseAddress = new Uri($"http://127.0.0.1:{port}") };
    }

    public Task<McpClient> ConnectAsync(string? accessToken = null)
    {
        accessToken ??= token;
        if (accessToken is null)
        {
            throw new InvalidOperationException("MCP is disabled in this test server.");
        }

        return McpClient.CreateAsync(new HttpClientTransport(new HttpClientTransportOptions
        {
            Endpoint = new Uri($"http://127.0.0.1:{McpPort}/mcp"),
            TransportMode = HttpTransportMode.StreamableHttp,
            AdditionalHeaders = new Dictionary<string, string> { ["Authorization"] = $"Bearer {accessToken}" }
        }));
    }

    public async ValueTask DisposeAsync()
    {
        await app.DisposeAsync();
    }

    static int FreePort()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        return ((IPEndPoint)listener.LocalEndpoint).Port;
    }
}
