using System.Globalization;
using Grubbling.Economy;
using Grubbling.Settings;

namespace Grubbling.Llm;

// Stops the AI calls for the rest of the day when the day has cost what the user allows. The day is a UTC day, as in the AI
// usage. Only models with a price count, because Grubbling never guesses one. The call that passes the limit is still
// finished, so a day can cost a little more than the limit.
public sealed class AiLimit(GrubblingSettings settings, AiUsageStore usage, ProviderStore providers, TimeProvider timeProvider)
{
    // Throws when no more calls may be made today.
    public async Task RequireRoomAsync(CancellationToken ct)
    {
        if (settings.AiDailyLimit is not { } limit)
        {
            return;
        }

        var today = DateOnly.FromDateTime(timeProvider.GetUtcNow().UtcDateTime);
        var rows = (await usage.LoadAsync(ct)).Where(row => row.Day == today).ToList();
        var models = (await providers.LoadAsync(ct)).Models;

        if (AiCosts.KnownCost(rows, models) >= limit)
        {
            throw new AiLimitException(limit);
        }
    }
}

// An HttpRequestException, because every caller already treats one as "the AI did not answer" and shows its message.
public sealed class AiLimitException(decimal limit) : HttpRequestException(
    $"The AI has reached its limit of {limit.ToString(CultureInfo.InvariantCulture)} for today. Change ai_daily_limit in the add-on's Configuration, or wait until midnight UTC.");
