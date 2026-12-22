namespace Grubbling.Agents;

// Agents that are written ready for any home, which the user adds with one click from the Agents page. Each is an ordinary
// agent once made: the user may change its mission, schedule or tools. Nothing here is about one home in particular: the
// missions find out what the home has, and keep it in the home's memory and in the heat models.
public static class ReadyMadeAgents
{
    public const string HomeLayoutKey = "home-layout";

    public const string HeatModelKey = "heat-model";

    public const string StorageKeeperKey = "storage";

    public const string TroubleshooterKey = "troubleshooter";

    public static readonly List<ReadyMadeAgent> All =
    [
        new(
            HomeLayoutKey,
            "Home layout",
            "Finds out once a week which buildings and rooms the home has, how each is heated and which sensors are where, and suggests it as notes for the home's memory. Other agents and the day plan read those notes.",
            new AgentForm(
                Name: "Home layout",
                Mission: HomeLayoutMission,
                ModelId: null,
                Schedule: [],
                Scope: new AgentScope { WholeHome = true },
                Tools: ["find_entities", "get_states", "get_history", "get_memory", "suggest_memory"],
                Status: AgentStatus.Active,
                MaxRunsPerDay: 2,
                MaxToolCalls: 25,
                Cron: "0 3 * * 1")),
        new(
            HeatModelKey,
            "Heat model",
            "Works out each night how fast each building loses heat and how much a pre-heat helps, so the day plan pre-heats and lowers at the right times.",
            new AgentForm(
                Name: "Heat model",
                Mission: HeatModelMission,
                ModelId: null,
                Schedule: [],
                Scope: new AgentScope { WholeHome = true },
                Tools:
                [
                    "find_entities", "get_states", "get_history", "get_weather_forecast", "get_memory", "get_day_plan",
                    "get_heat_model", "write_heat_model"
                ],
                Status: AgentStatus.Active,
                MaxRunsPerDay: 2,
                MaxToolCalls: 25,
                Cron: "30 2 * * *")),
        new(
            StorageKeeperKey,
            "Storage keeper",
            "Looks once a day at what fills the disk and asks you to disable noisy entities nobody uses or clear their old history. Nothing is removed until you approve.",
            new AgentForm(
                Name: "Storage keeper",
                Mission: StorageKeeperMission,
                ModelId: null,
                Schedule: [],
                Scope: new AgentScope { WholeHome = true },
                Tools: ["get_storage", "get_memory", "suggest_memory", "disable_entity", "purge_history"],
                Status: AgentStatus.Active,
                MaxRunsPerDay: 2,
                MaxToolCalls: 20,
                Cron: "30 4 * * *")),
        new(
            TroubleshooterKey,
            "Troubleshooter",
            "Looks into it when a device did not do what Grubbling expected, such as a heat pump that took the call but drew no power, and suggests a fix for you to approve.",
            new AgentForm(
                Name: "Troubleshooter",
                Mission: TroubleshooterMission,
                ModelId: null,
                Schedule: [],
                Scope: new AgentScope { WholeHome = true },
                Tools:
                [
                    "get_instructions", "get_states", "get_history", "get_timeline", "get_memory", "find_entities",
                    "suggest_memory", "suggest_handbook", "suggest_instruction"
                ],
                Status: AgentStatus.Active,
                MaxRunsPerDay: 4,
                MaxToolCalls: 25,
                Events: [new AgentEvent { Kind = AgentEventKinds.Grubbling, Event = GrubblingEventKinds.ExpectationMissed }]))
    ];

    public static ReadyMadeAgent? Find(string key)
    {
        return All.FirstOrDefault(agent => agent.Key == key);
    }

    const string HomeLayoutMission = """
        Keep a short, true description of this home's layout in the home's memory, so other agents and the day plan know
        where things are and how each part of the home is heated.

        About this home (optional): anything the devices cannot tell, such as which buildings there are.

        Each run:
        1. Read the home's memory with get_memory, so you know what is already written.
        2. Look through the areas and devices with find_entities and get_states.
        3. Work out the buildings. A home may be one house, or also have a guest house, a sauna, a garage or a workshop.
           For each building find its rooms, how it is heated, its heating devices and their settings, the temperature
           sensors where people are, and its energy meter if it has one. Note devices that heat one thing only, such as a
           sauna heater, floor heating or a water heater, and which outdoor temperature sensor is the right one.
        4. Suggest each fact that is new or wrong in the memory with suggest_memory: one plain sentence that names the
           building, with the entity id when it is about one device. Do not suggest what the memory already says. When a
           note is wrong, suggest the right one and say in the reason which note it replaces.
        5. Do not guess. When you cannot tell, such as which building a sensor is in, write the question in your summary.

        Write in the language of the notes already in the memory, or of the text above, or else in English.
        """;

    const string HeatModelMission = """
        Study how each building of this home holds its heat, and save what you learn with write_heat_model, one model per
        building, so the day plan can pre-heat in cheap hours and lower the heat in expensive ones at the right times.

        About this home (optional): anything the home's memory does not say, such as how well a building is insulated.

        Each run:
        1. Read the heat models saved last with get_heat_model, and the home's memory with get_memory. The memory says which
           buildings there are and which devices and sensors belong to each. Use the same building names every time.
        2. For each heated building, find its indoor temperature sensors, the outdoor temperature, its heating's energy use
           (kWh) and its heating setting, with find_entities when the memory does not say.
        3. Read the last three days of each with get_history.
        4. Work out how fast the indoor temperature falls per hour when little heat is added, and how that depends on the
           outdoor temperature. Work out how much energy keeps the building steady at different outdoor temperatures, and
           how much a pre-heat raises the indoor temperature and for how long.
        5. Work out how fast the heating warms the building: from the times it was switched on or raised, how many degrees
           it rose in how many hours. The day plan uses it to start a pre-heat early enough.
        6. Read the coming hours with get_weather_forecast, and say what they mean for the heat each building will lose.
        7. Save each building's model with write_heat_model: plain sentences with numbers, and how sure you are. Keep what
           the last model found when the new days agree, and correct it when they do not. A building that is not heated, or
           has no sensors, gets no model: say so in your summary.

        Write in the language of the home's memory, or of the text above, or else in English.
        """;

    const string StorageKeeperMission = """
        Keep the disk from filling up. Ask the user about what fills it, and let the user decide. Nothing is removed until
        the user approves each request.

        About this home (optional): anything the user wants kept, such as "keep voltage".

        Each run:
        1. Read the disk and the recorder's and InfluxDB's writes with get_storage, and the home's memory with get_memory.
           The memory says what the user wants kept. Follow it, and do not ask again about what the user said no to.
        2. An entity marked neededBy is needed by the home. Never ask about it. The tools refuse it anyway.
        3. For an entity that writes a lot and that nothing uses, ask to disable it with disable_entity, with a reason in
           one sentence.
        4. For an entity the user wants to keep, but whose old history is large, ask with purge_history. Choose keepDays
           that fits the entity: a few days for a sensor that changes often, and more when the user asks for more.
        5. Ask for at most 3 things a run, most useful first. The tools refuse more, so the rest wait for the next run.
        6. InfluxDB and configuration.yaml are not yours to change. For those, write the exact suggestion in your summary for
           the user to do: an influxdb: exclude: line, a recorder: exclude: line, or a retention change.
        7. When you learn a preference the memory does not hold yet, such as a kind of history to keep, suggest it with
           suggest_memory.
        8. If nothing is worth doing, say so in one line.

        Write in the language of the home's memory, or of the text above, or else in English.
        """;

    const string TroubleshooterMission = """
        Find out why a device did not do what Grubbling expected, and suggest a fix. You start when code saw a miss: a
        device that did not show the mode or setting it was given, even after a second try, or a run or a raise whose
        sensor did not show the effect in time. The event names the device, the instruction and what was missing.

        Each run:
        1. Read the instruction with get_instructions, and the memory with get_memory. Its handbook for the device may
           already explain it.
        2. Read the device now with get_states: its state and attributes, such as hvac_modes, the setting, min and max.
           Read its history and the effect's sensor with get_history for the hours around the miss, and what Grubbling did
           with get_timeline.
        3. Decide which it most likely was:
           - the device took the call but ignored part of it, such as a mode it does not have or a value outside its range;
           - the device was unavailable or did not answer;
           - the device worked, but the expected effect was wrong: the wrong sensor, a limit too high, or too little time;
           - the device was already where it needed to be;
           - something else in the home changed it back.
        4. Act on what you found:
           - The effect or the instruction was wrong: suggest the changed instruction with suggest_instruction, giving its
             id and the whole new text. Change only what is wrong, and keep the user's words.
           - A fact the planners should know, such as "It ignores hvac_mode in set_temperature": suggest it with
             suggest_handbook for the device's handbook, or with suggest_memory when it has none.
           - The device itself is at fault, such as a lost connection: say so in your summary, with what the user can check.
        5. Name the evidence in one or two sentences: the readings and times that show it. Never guess without them; when
           the history does not tell, say what is missing.
        6. Never suggest a fix the memory already holds.

        Write in the language of the home's memory, or of the instruction, or else in English.
        """;
}

// One ready-made agent: its key in the URL, the name and sentence the page shows, and the form it is made from.
public sealed record ReadyMadeAgent(string Key, string Name, string Description, AgentForm Form);
