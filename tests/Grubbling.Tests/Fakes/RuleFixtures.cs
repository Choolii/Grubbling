using Grubbling.Rules;

namespace Grubbling.Tests.Fakes;

// Small rules, goals and instructions for the validator tests. Each test changes only the part it checks.
public static class RuleFixtures
{
    // A rule that runs one action every day at 06:30. The action is the part that varies between tests.
    public static Rule ActionRule(string? service, string? entityId)
    {
        return new Rule
        {
            Trigger = new RuleTrigger { Type = RuleTypes.Time, At = "06:30" },
            Actions = [new RuleAction { Service = service, EntityId = entityId }]
        };
    }

    public static Goal GoalFor(string? entityId)
    {
        return new Goal { EntityId = entityId, RunHours = 2m, ReadyBy = ["06:30"] };
    }

    public static Instruction RuleInstruction(Rule rule)
    {
        return new Instruction { Rule = rule };
    }

    public static Instruction GoalInstruction(Goal goal)
    {
        return new Instruction { Goal = goal };
    }

    // Runs the validator against TestHome, so each test reads as one line.
    public static (List<string> Problems, List<string> Warnings) Check(Instruction instruction)
    {
        return InstructionValidator.Check(instruction, TestHome.Create());
    }
}
