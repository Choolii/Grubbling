namespace Grubbling.Tests.Fakes;

// Replies the model would write, as the drafting prompt asks for them. Each one is valid unless its name says otherwise.
public static class DraftReplies
{
    public const string FloorHeatRule = """{"kind":"rule","summary":"Turn the floor heat on at 06:30.","rule":{"trigger":{"type":"time","at":"06:30"},"conditions":[],"actions":[{"service":"switch.turn_on","entityId":"switch.floor_heat"}]}}""";

    public const string ProtectedLockRule = """{"kind":"rule","summary":"Unlock the garage at 06:30.","rule":{"trigger":{"type":"time","at":"06:30"},"conditions":[],"actions":[{"service":"lock.unlock","entityId":"lock.garage"}]}}""";

    public const string WaterHeaterGoal = """{"kind":"goal","summary":"Heat the water before 06:30.","goal":{"entityId":"switch.water_heater","runHours":2.0,"readyBy":["06:30"]}}""";

    // A goal whose program must run in one go. The device is in the test home, so the draft is valid.
    public const string OneRunWaterHeaterGoal = """{"kind":"goal","summary":"Run the water heater for 2 hours in one go before 07:00.","goal":{"entityId":"switch.water_heater","runHours":2.0,"readyBy":["07:00"],"oneRun":true}}""";

    // A goal on a device that is not in the test home. The draft gets the "not a device" problem.
    public const string GoalForMissingDevice = """{"kind":"goal","summary":"Heat the tank before 06:30.","goal":{"entityId":"switch.tank","runHours":2.0,"readyBy":["06:30"]}}""";

    public const string OneQuestion = """{"kind":"questions","questions":["Which heater do you mean?"]}""";

    public const string TwoQuestions = """{"kind":"questions","questions":["Which heater do you mean?","At what time should it be ready?"]}""";

    public const string RuleWithoutRuleObject = """{"kind":"rule"}""";

    // An adjustment with the assumptions the home let the AI take. The drafter does not check the home, so the device
    // does not have to be in the test home.
    public const string HeatPumpAdjustment = """{"kind":"adjustment","summary":"Lower the heat pump when electricity is most expensive.","adjustment":{"entityId":"climate.luftvarmepump","minValue":17,"maxValue":21,"normalValue":null,"guardSensorIds":["sensor.vardagsrum"],"guardBelow":20,"intent":"Save money when electricity is most expensive."},"assumptions":["Back to the setting the heat pump has when a change starts (21 °C now)."]}""";

    // A water tank: the setting is raised and lowered, and it must be at 45 °C before the two times. The tank is in the
    // test home (see InstructionDrafterTests), so the draft passes the checks. Its guard is left empty, as the user named none.
    public const string WaterHeaterAdjustment = """{"kind":"adjustment","summary":"Heat the water when electricity is cheap, and have it at 45 °C or more before 06:30 and 18:00.","adjustment":{"entityId":"water_heater.varmvattenberedare","minValue":35,"maxValue":60,"normalValue":null,"guardSensorIds":[],"guardBelow":null,"readyBy":["06:30","18:00"],"readyAtLeast":45,"intent":"Heat the hot water when it is cheap, and have it ready for the morning and the evening."},"assumptions":["Back to the setting the water heater has when a change starts (48 °C now).","Ready at 45 °C before 06:30 and 18:00, 3 degrees under its setting, because the user named no temperature."]}""";

    public const string AdjustmentWithoutObject ="""{"kind":"adjustment","summary":"Lower the heat pump when prices are high."}""";
}
