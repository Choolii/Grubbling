namespace Grubbling.Rules;

// What a run or a raise should do that a sensor can show, within a time. Such as a heat pump switched on that should
// draw more than 500 W within 5 minutes (Above), or a raised offset that should lift the leaving water 2 °C within an
// hour (Rise, counted from the reading when the raise began). The drafter writes it once; code checks it every time
// (see EffectCheck). One of Above and Rise is set.
public sealed class AdjustmentEffect
{
    public const int MinMinutes = 1;

    public const int MaxMinutes = 240;

    public string SensorId { get; set; } = string.Empty;

    public decimal? Above { get; set; }

    public decimal? Rise { get; set; }

    public int WithinMinutes { get; set; }
}
