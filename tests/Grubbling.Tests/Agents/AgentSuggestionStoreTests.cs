using Grubbling.Agents;
using Grubbling.Tests.Fakes;
using Xunit;

namespace Grubbling.Tests.Agents;

public sealed class AgentSuggestionStoreTests
{
    // A used or dismissed suggestion is kept for 60 days. The cleanup runs on every save, so the old ones go on the next one.
    [Fact]
    public async Task AnAnsweredSuggestion_OlderThan60Days_IsDroppedOnTheNextSave()
    {
        await using var rig = new AgentRig();
        var store = rig.Get<AgentSuggestionStore>();
        var old = Suggestion(rig.Time.Now.AddDays(-61));
        await store.AddAsync(old);

        await store.SetStatusAsync(old.Id, AgentSuggestionStatus.Dismissed);

        Assert.Empty(await store.ListAsync());
    }

    [Fact]
    public async Task AnAnsweredSuggestion_Of59Days_IsKept()
    {
        await using var rig = new AgentRig();
        var store = rig.Get<AgentSuggestionStore>();
        var recent = Suggestion(rig.Time.Now.AddDays(-59));
        await store.AddAsync(recent);

        await store.SetStatusAsync(recent.Id, AgentSuggestionStatus.Used);

        var kept = Assert.Single(await store.ListAsync());
        Assert.Equal(AgentSuggestionStatus.Used, kept.Status);
    }

    // An open suggestion is waiting for the user, so it stays however old it is.
    [Fact]
    public async Task AnOpenSuggestion_StaysHoweverOldItIs()
    {
        await using var rig = new AgentRig();
        var store = rig.Get<AgentSuggestionStore>();
        await store.AddAsync(Suggestion(rig.Time.Now.AddDays(-200)));
        var newer = Suggestion(rig.Time.Now);
        newer.Text = "The bathroom takes 3 hours to warm up.";

        await store.AddAsync(newer);

        Assert.Equal(2, (await store.ListAsync()).Count);
    }

    // The time the user answered is kept, so the chat can show what was decided in the last 7 days.
    [Fact]
    public async Task AnAnswer_KeepsTheTimeTheUserDecided()
    {
        await using var rig = new AgentRig();
        var store = rig.Get<AgentSuggestionStore>();
        var suggestion = Suggestion(rig.Time.Now.AddHours(-1));
        await store.AddAsync(suggestion);
        rig.Time.Now = rig.Time.Now.AddMinutes(5);

        await store.TryAnswerAsync(suggestion.Id, AgentSuggestionStatus.Dismissed);

        var answered = (await store.GetAsync(suggestion.Id))!;
        Assert.Equal(rig.Time.Now, answered.DecidedUtc);
    }

    // Opened again, a suggestion is no longer decided, so it has no decided time.
    [Fact]
    public async Task AReopenedSuggestion_HasNoDecidedTime()
    {
        await using var rig = new AgentRig();
        var store = rig.Get<AgentSuggestionStore>();
        var suggestion = Suggestion(rig.Time.Now);
        await store.AddAsync(suggestion);
        await store.SetStatusAsync(suggestion.Id, AgentSuggestionStatus.Used);

        await store.SetStatusAsync(suggestion.Id, AgentSuggestionStatus.Open);

        Assert.Null((await store.GetAsync(suggestion.Id))!.DecidedUtc);
    }

    static AgentSuggestion Suggestion(DateTimeOffset created)
    {
        return new AgentSuggestion
        {
            AgentId = "sauna01",
            AgentName = "Sauna watch",
            RunId = "run0001",
            Kind = AgentSuggestionKinds.Memory,
            Text = "The floor takes 2 hours to warm up.",
            Reason = "The sauna was cold until 09:00.",
            CreatedUtc = created
        };
    }
}
