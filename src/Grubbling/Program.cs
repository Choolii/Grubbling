using Grubbling.Agents;
using Grubbling.Attention;
using Grubbling.Automations;
using Grubbling.Checks;
using Grubbling.DayPlans;
using Grubbling.Outlook;
using Grubbling.Economy;
using Grubbling.Disk;
using Grubbling.Executor;
using Grubbling.Expectations;
using Grubbling.Heat;
using Grubbling.HomeAssistant;
using Grubbling.HomeModel;
using Grubbling.Inventory;
using Grubbling.Llm;
using Grubbling.Mcp;
using Grubbling.Planner;
using Grubbling.Prices;
using Grubbling.Reviews;
using Grubbling.Rules;
using Grubbling.Settings;
using Grubbling.Solar;
using Grubbling.Switches;
using Grubbling.Timeline;
using Grubbling.Weather;
using Grubbling.Web;

var builder = WebApplication.CreateBuilder(args);

var settings = GrubblingSettings.Load(builder.Configuration);
AddonOptions.ApplyDryRunOption(settings);
SafetyOptions.Apply(settings);
InfluxSettings.ApplyAddonOptions(settings);
McpHost.ConfigureListener(builder.WebHost);
var logLevel = AddonOptions.ReadLogLevel(AddonOptions.DefaultPath);
builder.Logging.SetMinimumLevel(logLevel);

// .NET logs every HTTP request it sends or receives, which buries Grubbling's own lines.
// Only show those when the user asks for Debug or Trace.
if (logLevel >= LogLevel.Information)
{
    builder.Logging.AddFilter("System.Net.Http", LogLevel.Warning);
    builder.Logging.AddFilter("Microsoft.AspNetCore", LogLevel.Warning);
}

builder.Services.AddSingleton(settings);
builder.Services.AddSingleton<McpSettings>();
McpHost.AddServer(builder.Services);
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddHttpClient<HomeAssistantClient>();
builder.Services.AddSingleton<HomeStore>();
builder.Services.AddSingleton<InstructionStore>();
builder.Services.AddSingleton<ProviderStore>();
builder.Services.AddSingleton<AiUsageStore>();
builder.Services.AddSingleton<AiLimit>();
builder.Services.AddSingleton<EnergyDayStore>();
builder.Services.AddTransient<EnergyDayRunner>();

// Local models (Ollama) can take a long time to answer. Each AI provider sets its own timeout in LlmClient,
// so the HTTP client has none of its own.
builder.Services.AddHttpClient<LlmClient>(http => http.Timeout = Timeout.InfiniteTimeSpan);

// The integration's documentation is read from its public page, only when the user allowed it. The request carries
// the app's name and nothing about the home. The handler follows no redirects, so only the named page is read.
builder.Services.AddHttpClient<DocumentationClient>(http => http.DefaultRequestHeaders.UserAgent.ParseAdd("Grubbling"))
    .ConfigurePrimaryHttpMessageHandler(DocumentationClient.CreateHandler);

// The price forecast is read online, only when the user picked a price area. The request carries the app's name and the
// area, nothing else. The cache is the one place the last forecast lives, so it is a singleton.
builder.Services.AddHttpClient<PriceForecastClient>(http => http.DefaultRequestHeaders.UserAgent.ParseAdd("Grubbling"))
    .ConfigurePrimaryHttpMessageHandler(PriceForecastClient.CreateHandler);
builder.Services.AddSingleton<PriceForecastCache>();
builder.Services.AddTransient<PriceForecasts>();
builder.Services.AddTransient<PriceOutlook>();

// The outdoor forecast from Home Assistant's weather entity, read at most every half hour, and the heat model an agent wrote.
builder.Services.AddSingleton<WeatherForecastCache>();
builder.Services.AddTransient<WeatherForecasts>();
builder.Services.AddSingleton<HeatModelStore>();

// InfluxDB is read only when the user set it up in the add-on options. Grubbling never writes to it.
builder.Services.AddHttpClient<InfluxClient>(http => http.Timeout = TimeSpan.FromSeconds(30));
builder.Services.AddTransient<StorageReader>();

// The storage page's summary and rows are read on each request, so they are transient. The daily reading is one file,
// so its store is a singleton, and the daily check calls the reader through the typed HttpClient, so it is transient.
builder.Services.AddSingleton<StorageHistory>();
builder.Services.AddSingleton<StorageDaily>();
builder.Services.AddTransient<StorageNeeds>();
builder.Services.AddTransient<StorageRows>();
builder.Services.AddTransient<StorageSummaryReader>();

// Transient: a singleton would capture one typed HttpClient forever.
builder.Services.AddTransient<HomeOverview>();
builder.Services.AddTransient<HomeClock>();
builder.Services.AddTransient<InstructionDrafter>();
builder.Services.AddTransient<InstructionService>();
builder.Services.AddTransient<InstructionMerger>();
builder.Services.AddTransient<ProtectionPauses>();

// The executor. Each piece holds state for one file, one cache or one connection, so it is a singleton.
// Everything that holds a typed HttpClient, directly or through another service, is transient.
builder.Services.AddSingleton<StateCache>();
builder.Services.AddSingleton<ActionLog>();
builder.Services.AddSingleton<OverrideTracker>();
builder.Services.AddSingleton<HomeAssistantEvents>();
builder.Services.AddSingleton<PlanQueue>();
builder.Services.AddSingleton<LoopGuard>();
builder.Services.AddSingleton<ZoneMemory>();
builder.Services.AddTransient<ServiceRetry>();
builder.Services.AddTransient<ServiceRunner>();
builder.Services.AddTransient<AgentCalls>();
builder.Services.AddTransient<DeviceLookup>();
builder.Services.AddTransient<PlannedActionRunner>();
builder.Services.AddTransient<ManualChangeHandler>();

// Who turned a watched device on or off. The switches are one file and the automation contexts are one memory, so both are
// singletons. The recorder reads the instructions and the causes, so it is transient, like the other executor steps.
builder.Services.AddSingleton<AutomationContexts>();
builder.Services.AddSingleton<DeviceSwitchStore>();
builder.Services.AddSingleton<WatchedDevices>();
builder.Services.AddTransient<SwitchCauses>();
builder.Services.AddTransient<DeviceSwitchRecorder>();

// Rules run as Home Assistant automations. The ledger lists the ones Grubbling wrote, and the gate keeps every change to
// them in order. The sync, the watcher and the missed-run check hold the HTTP client, so they are transient. The pending
// checks, the run store, the gate and the socket state keep state, so they are singletons.
builder.Services.AddSingleton<AutomationLedger>();
builder.Services.AddSingleton<AutomationGate>();
builder.Services.AddTransient<AutomationSync>();
builder.Services.AddSingleton<RuleRunStore>();
builder.Services.AddSingleton<PendingRuleChecks>();
builder.Services.AddSingleton<PendingStateChecks>();
builder.Services.AddTransient<StateFollowThrough>();
builder.Services.AddSingleton<PendingEffects>();
builder.Services.AddTransient<EffectCheck>();
builder.Services.AddSingleton<SocketHealth>();
builder.Services.AddTransient<RuleRunWatcher>();
builder.Services.AddTransient<RuleMissedChecker>();

// The background service is a singleton, and the hosted service is that same instance, so tests can reach it.
builder.Services.AddSingleton<ExecutorService>();
builder.Services.AddHostedService(provider => provider.GetRequiredService<ExecutorService>());

// The planner turns goals into planned actions. It follows the same rules as the executor: state lives in singletons,
// and anything that holds a typed HttpClient is transient.
builder.Services.AddSingleton<PlannerStatus>();
builder.Services.AddSingleton<SolarForecasts>();
builder.Services.AddSingleton<SunnyPrices>();
builder.Services.AddTransient<PriceSource>();
builder.Services.AddTransient<GoalPlanner>();
builder.Services.AddTransient<StoppedGoals>();
builder.Services.AddSingleton<PlannerService>();
builder.Services.AddHostedService(provider => provider.GetRequiredService<PlannerService>());

// The goal checks look at each deadline after it passed. The files each hold one JsonFile, so they are singletons.
// The runner holds the typed HttpClient through the history call, so it is transient.
builder.Services.AddSingleton<PriceHistory>();
builder.Services.AddSingleton<GoalCheckStore>();
builder.Services.AddSingleton<HistoryWarnings>();
builder.Services.AddTransient<GoalCheckRunner>();

// The daily review is made from the stores, once a day, and its note is written by the AI. The store is one file, so it is
// a singleton. The writer calls the AI through the typed HttpClient, so the runner and the writer are transient. The history
// only reads the store, so it is a singleton too.
builder.Services.AddSingleton<DayReviewStore>();
builder.Services.AddSingleton<ReviewHistory>();
builder.Services.AddTransient<DayReviewBuilder>();
builder.Services.AddTransient<ReviewNoteWriter>();
builder.Services.AddTransient<AdjustmentLessonWriter>();
builder.Services.AddTransient<AdjustmentTemperatures>();
builder.Services.AddTransient<DayReviewRunner>();

// The day plan is one file, so its store is a singleton. The planner and the AI call hold the typed HTTP client, so they are transient.
builder.Services.AddSingleton<DayPlanStore>();
builder.Services.AddSingleton<DaysAheadStore>();
builder.Services.AddTransient<DaysAheadMaker>();
builder.Services.AddTransient<DaysAheadRunner>();
builder.Services.AddTransient<DayPlanMaker>();
builder.Services.AddTransient<DayPlanWatchFiring>();
builder.Services.AddTransient<DayPlanRunner>();

// What Grubbling changed on each device is one file too, so its store is a singleton. The runner carries the steps out.
builder.Services.AddSingleton<AdjustmentStateStore>();
builder.Services.AddSingleton<AdjustmentCheckStore>();

// What the daily reviews taught about each adjustment is one file too. The review writes it, and the day plan reads it.
builder.Services.AddSingleton<AdjustmentLessonStore>();
builder.Services.AddTransient<AdjustmentCheckWriter>();
builder.Services.AddTransient<AdjustmentActions>();
builder.Services.AddTransient<AdjustmentRunner>();
builder.Services.AddSingleton<RunStore>();
builder.Services.AddTransient<RunSwitcher>();
builder.Services.AddSingleton<SwitchStore>();
builder.Services.AddTransient<ExpensiveSwitcher>();
builder.Services.AddSingleton<QuotaStore>();
builder.Services.AddTransient<QuotaSwitcher>();

// The timeline is built on read from the stores above, so it keeps no state. It reads device names through DeviceLookup.
builder.Services.AddTransient<TimelineReader>();

// The price recipe is read on every pass, so the feed and the proof are transient. The answer cache and the notices
// hold state across passes, so they are singletons. The learner and the self-healing call the AI through the typed
// HttpClient, so they are transient too.
builder.Services.AddSingleton<ServiceAnswerCache>();
builder.Services.AddSingleton<PriceNotices>();
builder.Services.AddTransient<PriceFeed>();
builder.Services.AddTransient<PriceProof>();
builder.Services.AddTransient<PriceDocumentation>();
builder.Services.AddTransient<PriceRecipeLearner>();
builder.Services.AddTransient<PriceSelfHealer>();

// The agents. Their settings and their run log are one file each, so the stores are singletons. The queue and the
// scheduler keep state between passes, so they are singletons too. The runner, the loop and the tools call the AI or
// Home Assistant through the typed HttpClient, so they are transient. The worker takes the queue one run at a time.
builder.Services.AddSingleton<AgentStore>();
builder.Services.AddSingleton<AttentionStore>();
builder.Services.AddSingleton<HandbookStore>();
builder.Services.AddTransient<AttentionBuilder>();
builder.Services.AddTransient<ProblemNotifier>();
builder.Services.AddSingleton<AgentRunStore>();
builder.Services.AddSingleton<AgentQueue>();
builder.Services.AddSingleton<AgentStarter>();
builder.Services.AddSingleton<AgentEvents>();
builder.Services.AddSingleton<AgentEventWaits>();
builder.Services.AddSingleton<AgentEventWatcher>();
builder.Services.AddSingleton<NewPricesWatch>();
builder.Services.AddSingleton<AgentScheduler>();
builder.Services.AddSingleton<AgentSuggestionStore>();
builder.Services.AddTransient<AgentLoop>();
builder.Services.AddTransient<AgentRunner>();
builder.Services.AddTransient<BuiltInAgentsView>();
builder.Services.AddTransient<AgentToolbox>();
builder.Services.AddTransient<IAgentTool, FindEntitiesTool>();
builder.Services.AddTransient<IAgentTool, GetStatesTool>();
builder.Services.AddTransient<IAgentTool, GetHistoryTool>();
builder.Services.AddTransient<IAgentTool, GetPricesTool>();
builder.Services.AddTransient<GetPriceCurveTool>();
builder.Services.AddTransient<IAgentTool>(provider => provider.GetRequiredService<GetPriceCurveTool>());
builder.Services.AddTransient<IAgentTool, GetTimelineTool>();
builder.Services.AddTransient<IAgentTool, GetInstructionsTool>();
builder.Services.AddTransient<IAgentTool, GetDayPlanTool>();
builder.Services.AddTransient<IAgentTool, GetReviewsTool>();
builder.Services.AddTransient<IAgentTool, GetMemoryTool>();
builder.Services.AddTransient<IAgentTool, GetStorageTool>();
builder.Services.AddTransient<IAgentTool, WriteNoteTool>();
builder.Services.AddTransient<IAgentTool, GetWeatherForecastTool>();
builder.Services.AddTransient<IAgentTool, WriteHeatModelTool>();
builder.Services.AddTransient<IAgentTool, GetHeatModelTool>();
builder.Services.AddTransient<IAgentTool, NotifyTool>();
builder.Services.AddTransient<IAgentTool, SuggestInstructionTool>();
builder.Services.AddTransient<IAgentTool, SuggestMemoryTool>();
builder.Services.AddTransient<IAgentTool, SuggestHandbookTool>();
builder.Services.AddTransient<IAgentTool, GetAgentsTool>();
builder.Services.AddTransient<IAgentTool, AskAgentTool>();
builder.Services.AddTransient<IAgentTool, SearchToolsTool>();
builder.Services.AddTransient<McpChatTools>();
builder.Services.AddTransient<ChatChangeDescriber>();
builder.Services.AddTransient<ChatChangeRunner>();
builder.Services.AddSingleton<AgentActionStore>();
builder.Services.AddTransient<AgentActionDescriber>();
builder.Services.AddTransient<AgentActionNotifier>();
builder.Services.AddTransient<AgentActionAsker>();
builder.Services.AddTransient<AgentActionApprover>();
builder.Services.AddTransient<EntityDisabler>();
builder.Services.AddTransient<EntityPurger>();
builder.Services.AddTransient<AskedAgainCheck>();
builder.Services.AddTransient<AgentActLimits>();
builder.Services.AddTransient<IAgentTool, CallServiceTool>();
builder.Services.AddTransient<IAgentTool, PauseInstructionTool>();
builder.Services.AddTransient<IAgentTool, ResumeInstructionTool>();
builder.Services.AddTransient<IAgentTool, DisableEntityTool>();
builder.Services.AddTransient<IAgentTool, PurgeHistoryTool>();
builder.Services.AddTransient<CronSuggester>();
builder.Services.AddHostedService<AgentWorker>();

// The agent's own notes and the chat with each agent. Each is one JSON file, so the stores are singletons. The chat runs
// and the two always-on tools are added here too: remember and ask_user are every agent's tools.
builder.Services.AddSingleton<AgentNoteStore>();
builder.Services.AddSingleton<AgentMessageStore>();
builder.Services.AddSingleton<LiveRuns>();
builder.Services.AddTransient<AgentChatRuns>();
builder.Services.AddTransient<IAgentTool, RememberTool>();
builder.Services.AddTransient<IAgentTool, AskUserTool>();

// The access check talks to Home Assistant through the typed HttpClient, so it is transient too.
builder.Services.AddTransient<AutomationAccessCheck>();

// The device saver is the one way a profile is saved, so the Devices page and an approved inventory group share its checks.
builder.Services.AddTransient<DeviceSaver>();

// The inventory reads the home and asks the AI about it. The store is one file, and the gate holds the one job that may
// run at a time, so both are singletons. The collector, the AI calls and the runs hold the typed HTTP client, so they are transient.
builder.Services.AddSingleton<InventoryStore>();
builder.Services.AddSingleton<InventoryGate>();
builder.Services.AddTransient<InventoryCollector>();
builder.Services.AddTransient<InventoryUseReader>();
builder.Services.AddTransient<InventoryWriter>();
builder.Services.AddTransient<InventoryRunner>();
builder.Services.AddTransient<InventoryStarter>();
builder.Services.AddTransient<InventoryAnswerer>();
builder.Services.AddTransient<InventoryApprover>();

var app = builder.Build();

var mcpSettings = app.Services.GetRequiredService<McpSettings>();
await mcpSettings.LoadAsync();
McpHost.UseListenerGuard(app, mcpSettings);
PageGuard.Use(app, app.Services.GetRequiredService<GrubblingSettings>(), mcpSettings);

// A fresh install gets its first AI provider from the configuration, if the configuration names one.
await app.Services.GetRequiredService<ProviderStore>().SeedFromSettingsAsync();

// A run that was going when the app stopped will never finish, so it is marked failed now instead of running for ever.
await app.Services.GetRequiredService<InventoryStore>().FailStaleRunAsync();

// The web UI is plain files in wwwroot. A request for "/" opens index.html.
app.UseDefaultFiles();

// The page is plain files, and a new add-on version can change them. Without this header the browser caches them by
// guessing, and keeps the old script. no-cache still lets the browser reuse a file, because the ETag makes the check cheap.
app.UseStaticFiles(new StaticFileOptions
{
    OnPrepareResponse = context => context.Context.Response.Headers.CacheControl = "no-cache"
});

app.MapHealthEndpoints();
app.MapHomeEndpoints();
app.MapHomeNotesEndpoints();
app.MapInstructionEndpoints();
app.MapStorageEndpoints();
app.MapAdjustmentLessonEndpoints();
app.MapProviderEndpoints();
app.MapLogEndpoints();
app.MapPlanEndpoints();
app.MapGoalPlanEndpoints();
app.MapStatusEndpoints();
app.MapPriceEndpoints();
app.MapCheckEndpoints();
app.MapAutomationEndpoints();
app.MapRuleRunEndpoints();
app.MapReviewEndpoints();
app.MapTimelineEndpoints();
app.MapDayPlanEndpoints();
app.MapDaysAheadEndpoints();
app.MapInventoryEndpoints();
app.MapAgentEndpoints();
app.MapAgentChatEndpoints();
app.MapAgentLiveEndpoints();
app.MapAttentionEndpoints();
app.MapHandbookEndpoints();
app.MapAgentNoteEndpoints();
app.MapAgentReviewEndpoints();
app.MapAgentSuggestionEndpoints();
app.MapAgentActionEndpoints();
app.MapCronEndpoints();
app.MapMcpSettingsEndpoints();
app.MapEconomyEndpoints();
McpHost.MapEndpoint(app);

app.Run();

// Lets the test project start the app with WebApplicationFactory.
public partial class Program;

