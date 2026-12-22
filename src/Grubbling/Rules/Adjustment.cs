namespace Grubbling.Rules;

// "Let Grubbling change this device's setting when prices make it worth it, inside these limits." The day plan (a later
// step) decides when and by how much. Nothing reads this yet, so an adjustment changes nothing when it is switched on.
public sealed class Adjustment
{
    // The device. It must be a climate or water_heater entity.
    public string? EntityId { get; set; }

    // The lowest and the highest target the day plan may set.
    public decimal MinValue { get; set; }

    public decimal MaxValue { get; set; }

    // The setting to go back to. Null means the setting the device has just before Grubbling changes it. That is read
    // when a change starts, because the user did not name one.
    public decimal? NormalValue { get; set; }

    // Temperature sensors that guard comfort. Empty means no guard.
    public List<string> GuardSensorIds { get; set; } = [];

    // Never lower the device while any guard sensor is below this. Null when there is no guard.
    public decimal? GuardBelow { get; set; }

    // Never raise the device while any guard sensor is above this, such as a pre-heat that must not make the house too
    // warm. A raise that is running is ended. Null when there is no such limit.
    public decimal? GuardAbove { get; set; }

    // Local times, "HH:mm", by which the device must already be at ReadyAtLeast or more. At most six. Empty means none.
    public List<string> ReadyBy { get; set; } = [];

    // The setting that must be in place in the two hours before each ready-by time, such as 45. Required with ReadyBy.
    public decimal? ReadyAtLeast { get; set; }

    // The user's purpose in one short sentence, in the user's language. The day plan reads it.
    public string Intent { get; set; } = string.Empty;

    // Set when the device is switched on for runs and off in between, instead of only having its setting changed.
    // The guard then works the other way: under GuardBelow the device is needed, so code starts a short run itself
    // when no planned run covers now. Null for an ordinary adjustment.
    public AdjustmentRuns? Runs { get; set; }

    // Set when the setting may only go up slowly. Null when the day plan may raise it at once.
    public AdjustmentRaise? Raise { get; set; }

    // True for a switch that the day plan turns on in the stretches it calls expensive, and off after them. Such as a
    // "high price" mode that makes the home use less. It has no setting, so the limits, the guard, the ready-by times
    // and the runs are left out (see AdjustmentSwitchChecks).
    public bool OnWhenExpensive { get; set; }

    // Set for a switch that may wait for cheap hours, as long as it gets an amount in each period, such as an EV charger
    // that needs about 40 kWh a week. Like OnWhenExpensive it has no setting, so the limits, the guard, the ready-by
    // times, the runs and the raise are left out. Null for any other adjustment.
    public AdjustmentQuota? Quota { get; set; }

    // What a run or a raise should do that a sensor can show, such as more than 500 W on the plug within 5 minutes. Code
    // checks it each time (see EffectCheck). Null when the drafter found no sensor that shows it.
    public AdjustmentEffect? Effect { get; set; }
}
