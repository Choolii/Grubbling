using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Grubbling.Planner;
using Grubbling.Rules;

namespace Grubbling.DayPlans;

// The keys that say when a plan is out of date. They are saved with the plan, so they must read the same after a restart.
public static class DayPlanKeys
{
    // PriceFingerprint is not used here: its hash is seeded per process, so a saved plan could never match it after a
    // restart. This one hashes the prices themselves, so the same prices always give the same key.
    public static string Prices(PriceList prices)
    {
        var text = string.Join("|", prices.Slots.Select(slot => $"{slot.StartUtc.ToUnixTimeSeconds()}={slot.Price.ToString(CultureInfo.InvariantCulture)}"));
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
    }

    // The id and version of every active adjustment. A version changes on each save, so an edit makes a new key.
    public static string Adjustments(List<Instruction> active)
    {
        return string.Join("|", active
            .OrderBy(instruction => instruction.Id, StringComparer.Ordinal)
            .Select(KeyOf));
    }

    // The active adjustments that are the same now as when the key was made.
    public static HashSet<string> UnchangedIds(string adjustmentsKey, List<Instruction> active)
    {
        var before = adjustmentsKey.Split('|');
        return active
            .Where(instruction => before.Contains(KeyOf(instruction)))
            .Select(instruction => instruction.Id)
            .ToHashSet();
    }

    static string KeyOf(Instruction instruction)
    {
        return $"{instruction.Id}:{instruction.Version}";
    }
}
