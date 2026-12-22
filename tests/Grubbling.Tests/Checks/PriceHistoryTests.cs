using Grubbling.Checks;
using Grubbling.Planner;
using Grubbling.Tests.Fakes;
using Xunit;

namespace Grubbling.Tests.Checks;

public sealed class PriceHistoryTests
{
    static readonly DateTimeOffset NowUtc = new(2026, 11, 6, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Merge_KeepsOneSlotPerStart_AndTheNewerPriceWins()
    {
        var stored = new List<PriceSlot> { Slot(NowUtc, 1.00m) };
        var incoming = new List<PriceSlot> { Slot(NowUtc, 2.00m) };

        var merged = PriceHistory.Merge(stored, incoming, NowUtc);

        var slot = Assert.Single(merged);
        Assert.Equal(2.00m, slot.Price);
    }

    [Fact]
    public void Merge_AddsNewSlots_InStartOrder()
    {
        var stored = new List<PriceSlot> { Slot(NowUtc.AddHours(2), 0.30m) };
        var incoming = new List<PriceSlot> { Slot(NowUtc.AddHours(1), 0.20m), Slot(NowUtc, 0.10m) };

        var merged = PriceHistory.Merge(stored, incoming, NowUtc);

        Assert.Equal([NowUtc, NowUtc.AddHours(1), NowUtc.AddHours(2)], merged.Select(slot => slot.StartUtc));
    }

    // Three days before 6 November 12:00 is 3 November 12:00, and the cut is the UTC midnight before it: 3 November 00:00.
    [Fact]
    public void Merge_DropsSlotsBeforeTheMidnightCut()
    {
        var cut = new DateTimeOffset(2026, 11, 3, 0, 0, 0, TimeSpan.Zero);
        var old = Slot(cut.AddHours(-1), 0.10m);
        var kept = Slot(cut, 0.20m);

        var merged = PriceHistory.Merge([old, kept], [], NowUtc);

        Assert.Equal([kept], merged);
    }

    [Fact]
    public async Task MergeAsync_IsReadBackFromTheFile()
    {
        using var folder = new TempDirectory();
        var history = new PriceHistory(TestSettings.For(folder.Folder), new FixedTimeProvider(NowUtc));

        await history.MergeAsync([Slot(NowUtc, 0.50m)], "SEK/kWh");
        await history.MergeAsync([Slot(NowUtc.AddHours(1), 0.60m)], "SEK/kWh");
        var slots = await history.ListAsync("SEK/kWh");

        Assert.Equal([0.50m, 0.60m], slots.Select(slot => slot.Price));
    }

    // The planner merges on every pass, so the same prices fifteen minutes later must not rewrite the file.
    [Fact]
    public async Task MergeAsync_WritesOnce_WhenTheSamePricesComeAgainLater()
    {
        using var folder = new TempDirectory();
        var time = new ManualTimeProvider(NowUtc);
        var history = new PriceHistory(TestSettings.For(folder.Folder), time);
        var prices = new List<PriceSlot> { Slot(NowUtc, 0.50m), Slot(NowUtc.AddHours(1), 0.60m) };

        var first = await history.MergeAsync(prices, "SEK/kWh");
        time.Now = NowUtc.AddMinutes(15);
        var second = await history.MergeAsync(prices, "SEK/kWh");

        Assert.True(first);
        Assert.False(second);
    }

    // The user switched from a SEK sensor to a € sensor. An average over both would be in no currency, so the SEK prices go.
    [Fact]
    public async Task MergeAsync_DropsTheOldPrices_WhenTheUnitChanges()
    {
        using var folder = new TempDirectory();
        var history = new PriceHistory(TestSettings.For(folder.Folder), new FixedTimeProvider(NowUtc));

        await history.MergeAsync([Slot(NowUtc, 1.20m)], "SEK/kWh");
        await history.MergeAsync([Slot(NowUtc.AddHours(1), 0.15m)], "€/kWh");

        Assert.Equal([0.15m], (await history.ListAsync("€/kWh")).Select(slot => slot.Price));
        Assert.Empty(await history.ListAsync("SEK/kWh"));
    }

    static PriceSlot Slot(DateTimeOffset start, decimal price)
    {
        return new PriceSlot(start, start.AddHours(1), price);
    }
}
