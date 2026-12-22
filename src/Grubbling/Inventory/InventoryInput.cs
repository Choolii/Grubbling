using Grubbling.HomeModel;

namespace Grubbling.Inventory;

// What the AI reads in one call of a run: the groups of the call, the user's notes about the home, and the outages code
// found (as the lines the user is shown).
public sealed record RunInput(List<FactGroup> Groups, List<MemoryNote> Notes, List<string> Outages);

// What the AI reads for an answer: the home, the last result, the questions, and the user's answer.
public sealed record AnswerInput(
    List<FactGroup> Groups,
    List<MemoryNote> Notes,
    List<string> Outages,
    List<InventoryGroup> LastGroups,
    List<EntityText> LastConcerns,
    List<EntityText> LastQuestions,
    string Answer);
