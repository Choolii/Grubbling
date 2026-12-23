using System.Net;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Grubbling.DayPlans;
using Grubbling.Disk;
using Grubbling.HomeAssistant;
using Grubbling.Llm;
using Grubbling.Mcp;
using Grubbling.Prices;
using Grubbling.Settings;

namespace Grubbling.Tests.Fakes;

// Runs the real app. Home Assistant answers with the canned response (or the route for a path), and the LLM
// answers from LlmRoutes. Each factory gets its own data folder, which is deleted when the factory is disposed.
public sealed class GrubblingAppFactory(HttpStatusCode status, string json, Dictionary<string, FakeRoute>? routesByPath = null) : WebApplicationFactory<Program>
{
    readonly TempDirectory dataFolder = new();

    public string DataDirectory => dataFolder.Folder;

    // Routes for the fake LLM. The same route objects serve every request, so a queue of replies holds across requests.
    public Dictionary<string, FakeRoute> LlmRoutes { get; } = new();

    FakeHttpHandler? llmHandler;

    // The one handler behind every LLM call. A test reads what the last request sent, or makes it never answer.
    // Created on first use, because a field cannot be set from another field's initializer.
    public FakeHttpHandler LlmHandler => llmHandler ??= new FakeHttpHandler(HttpStatusCode.OK, "{}", LlmRoutes) { Answer = LlmAnswer };

    FakeHttpHandler? homeHandler;

    // The one handler behind every Home Assistant call. A test reads what was sent, such as the service calls, in Calls.
    // Created on first use, because it needs the routes and the answers that the factory was given.
    public FakeHttpHandler HomeHandler => homeHandler ??= new FakeHttpHandler(status, json, routesByPath) { Answer = HomeAnswer };

    // Routes for the fake documentation pages on home-assistant.io, by path. A page without a route is not found.
    public Dictionary<string, FakeRoute> DocumentationRoutes { get; } = new();

    FakeHttpHandler? documentationHandler;

    // The one handler behind every documentation lookup. A test reads which pages were asked for.
    public FakeHttpHandler DocumentationHandler => documentationHandler ??= new FakeHttpHandler(HttpStatusCode.NotFound, "{}", DocumentationRoutes);

    // Routes for the fake price forecast service, by path. A path without a route is not found.
    public Dictionary<string, FakeRoute> ForecastRoutes { get; } = new();

    FakeHttpHandler? forecastHandler;

    // The one handler behind every forecast read. A test reads which addresses were asked for.
    public FakeHttpHandler ForecastHandler => forecastHandler ??= new FakeHttpHandler(HttpStatusCode.NotFound, "{}", ForecastRoutes);

    // Routes for the fake InfluxDB, by path. Every query goes to /query, so a route with several replies answers them in order.
    public Dictionary<string, FakeRoute> InfluxRoutes { get; } = new();

    FakeHttpHandler? influxHandler;

    // The one handler behind every InfluxDB read. A test reads which queries were sent.
    public FakeHttpHandler InfluxHandler => influxHandler ??= new FakeHttpHandler(HttpStatusCode.ServiceUnavailable, "{}", InfluxRoutes);

    // Lets a test change the settings before the app starts, such as clearing the LLM model.
    public Action<GrubblingSettings>? ChangeSettings { get; init; }

    // A clock the test moves, for tests about times of day. The app uses the real clock when this is null.
    public TimeProvider? Time { get; init; }

    // Answers the fake Home Assistant from code instead of the routes, such as a simulated home. Null uses the routes.
    public Func<FakeHttpHandler, (HttpStatusCode Status, string Body)>? HomeAnswer { get; init; }

    // Answers the fake LLM from code instead of LlmRoutes, such as an AI that plans from the prices it is sent. Null uses the routes.
    public Func<FakeHttpHandler, (HttpStatusCode Status, string Body)>? LlmAnswer { get; init; }

    // Every warning the app writes, so a test can count them.
    public WarningRecorder Warnings { get; } = new();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        // Configuration added here is too late for Program's settings load, so replace the settings in DI instead.
        builder.ConfigureServices(services =>
        {
            services.RemoveAll<GrubblingSettings>();
            services.AddSingleton<ILoggerProvider>(Warnings);

            var settings = TestSettings.For(DataDirectory);

            // The background loops would talk to the fake Home Assistant on their own timers. Tests call the executor directly.
            settings.ExecutorEnabled = false;
            ChangeSettings?.Invoke(settings);
            services.AddSingleton(settings);

            services.RemoveAll<McpSettings>();
            services.AddSingleton(new McpSettings(settings));

            if (Time is not null)
            {
                services.RemoveAll<TimeProvider>();
                services.AddSingleton(Time);
            }

            services.AddHttpClient<HomeAssistantClient>()
                .ConfigurePrimaryHttpMessageHandler(() => HomeHandler);

            services.AddHttpClient<DocumentationClient>()
                .ConfigurePrimaryHttpMessageHandler(() => DocumentationHandler);

            services.AddHttpClient<PriceForecastClient>()
                .ConfigurePrimaryHttpMessageHandler(() => ForecastHandler);

            services.AddHttpClient<InfluxClient>()
                .ConfigurePrimaryHttpMessageHandler(() => InfluxHandler);

            // The MCP tools call the page's API of this same app.
            services.AddHttpClient<McpApi>(http => http.BaseAddress = new Uri("http://localhost/"))
                .ConfigurePrimaryHttpMessageHandler(() => Server.CreateHandler());

            services.AddHttpClient<LlmClient>()
                .ConfigurePrimaryHttpMessageHandler(() => LlmHandler);
        });
    }

    // Gives the drafting model's provider a timeout. Tests use it to make a slow answer count as a timeout quickly.
    public async Task UseDefaultProviderTimeoutAsync(int seconds)
    {
        var store = Services.GetRequiredService<ProviderStore>();
        var data = await store.LoadAsync();
        var model = data.Models.First(item => item.Id == data.Jobs.DraftModelId);
        var provider = data.Providers.First(item => item.Id == model.ProviderId);

        // A null key keeps the saved one.
        await store.UpdateAsync(provider.Id, new ProviderForm(provider.Name, provider.BaseUrl, null, seconds));
    }

    public override async ValueTask DisposeAsync()
    {
        await base.DisposeAsync();
        dataFolder.Dispose();
    }
}
