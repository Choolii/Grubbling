using System.Text.Json;
using Grubbling.Attention;
using Grubbling.Executor;
using Grubbling.Tests.Fakes;
using Xunit;

namespace Grubbling.Tests.Attention;

// The notification about problems, through the app with a fake home.
public sealed class ProblemNotifierTests
{
    const string Call = "POST /api/services/notify/mobile_app_pixel";

    [Fact]
    public async Task ANewProblem_IsSentOnce()
    {
        await using var rig = await StartedRigAsync();
        await LogAsync(rig, LogKinds.Failed, "The heater did not answer");

        await LaterAsync(rig, 1);
        await LaterAsync(rig, 60);

        var body = JsonDocument.Parse(Assert.Single(Sent(rig))).RootElement;
        Assert.Equal("Grubbling needs attention", body.GetProperty("title").GetString());
        Assert.Equal("The heater did not answer", body.GetProperty("message").GetString());
        Assert.Single(await rig.Get<ActionLog>().ListAsync(100), entry => entry.Kind == LogKinds.AgentNotify);
    }

    [Fact]
    public async Task ProblemsBeforeTheFirstLook_AreNotSent()
    {
        await using var rig = Rig();
        await LogAsync(rig, LogKinds.Failed, "Old problem");

        await LaterAsync(rig, 1);
        await LaterAsync(rig, 60);

        Assert.Empty(Sent(rig));
    }

    [Fact]
    public async Task ProblemsSoonAfterEachOther_WaitAndGoInOneMessage()
    {
        await using var rig = await StartedRigAsync();
        await LogAsync(rig, LogKinds.Warning, "First");
        await LaterAsync(rig, 1);
        foreach (var text in new[] { "Second", "Third", "Fourth", "Fifth" })
        {
            await LogAsync(rig, LogKinds.Warning, text);
        }

        await LaterAsync(rig, 5);
        Assert.Single(Sent(rig));

        await LaterAsync(rig, 15);

        Assert.Equal(2, Sent(rig).Count);
        var message = JsonDocument.Parse(Sent(rig)[1]).RootElement.GetProperty("message").GetString();
        Assert.Equal("Fifth\nFourth\nThird\nAnd 1 more. Open Grubbling to see them.", message);
    }

    [Fact]
    public async Task ANotificationThatFails_IsTriedAgainAfterTheGap()
    {
        await using var rig = await StartedRigAsync();
        rig.FailCall("/api/services/notify/mobile_app_pixel");
        await LogAsync(rig, LogKinds.Failed, "The heater did not answer");

        await LaterAsync(rig, 1);
        await LaterAsync(rig, 1);
        Assert.Single(Sent(rig));

        await LaterAsync(rig, 15);

        Assert.Equal(2, Sent(rig).Count);
        Assert.Single(await rig.Get<ActionLog>().ListAsync(100));
    }

    [Fact]
    public async Task InADryRun_NothingIsSent()
    {
        await using var rig = await StartedRigAsync(dryRun: true);
        await LogAsync(rig, LogKinds.Failed, "The heater did not answer");

        await LaterAsync(rig, 1);

        Assert.Empty(Sent(rig));
    }

    static AgentRig Rig(bool dryRun = false)
    {
        return new AgentRig(changeSettings: settings =>
        {
            settings.DryRun = dryRun;
            settings.ProblemNotifyService = "notify.mobile_app_pixel";
        });
    }

    // The first look is over, so the next problem is new.
    static async Task<AgentRig> StartedRigAsync(bool dryRun = false)
    {
        var rig = Rig(dryRun);
        await rig.Get<ProblemNotifier>().RunAsync(default);
        rig.Time.Now = rig.Time.Now.AddMinutes(1);
        return rig;
    }

    static async Task LaterAsync(AgentRig rig, int minutes)
    {
        rig.Time.Now = rig.Time.Now.AddMinutes(minutes);
        await rig.Get<ProblemNotifier>().RunAsync(default);
    }

    static Task LogAsync(AgentRig rig, string kind, string message)
    {
        return rig.Get<ActionLog>().AddAsync(new LogEntry { TimeUtc = rig.Time.Now, Kind = kind, Message = message });
    }

    static List<string> Sent(AgentRig rig)
    {
        var handler = rig.App.HomeHandler;
        return handler.Bodies.Where((_, index) => handler.Calls[index] == Call).ToList();
    }
}
