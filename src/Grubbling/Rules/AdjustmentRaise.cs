namespace Grubbling.Rules;

// How fast an adjustment may raise its setting: at most Step at a time, and then not again until EveryMinutes have
// passed. Such as a heat pump whose offset goes up one degree every 20 minutes, because a bigger jump starts its
// immersion heater. Lowering is never slowed. The day plan writes the raise as back-to-back steps, and code holds each
// step to this pace (see DayPlanRaiseChecks).
public sealed class AdjustmentRaise
{
    public const int MinMinutes = 5;

    public const int MaxMinutes = 240;

    public decimal Step { get; set; }

    public int EveryMinutes { get; set; }
}
