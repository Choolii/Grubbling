using Grubbling.Agents;
using Grubbling.HomeModel;

namespace Grubbling.Rules;

public static class AiDecisionChecks
{
    public static void Check(AiDecision decision, Dictionary<string, HomeDevice> devices, Findings findings)
    {
        if (decision.Trigger != "new_prices")
        {
            findings.AddProblem("An AI decision currently runs when new prices arrive.");
        }

        var device = EntityChecks.FindDevice(decision.EntityId, "The AI decision", devices, findings);
        if (device is not null)
        {
            EntityChecks.CheckNotProtected(device, "change it", findings);
        }

        if (decision.Services.Count == 0 || decision.Services.Any(service => service is not "switch.turn_on" and not "switch.turn_off" and not "light.turn_on" and not "light.turn_off" and not "fan.turn_on" and not "fan.turn_off" and not "input_boolean.turn_on" and not "input_boolean.turn_off"))
        {
            findings.AddProblem("An AI decision needs one or more allowed turn_on or turn_off services.");
        }

        var domain = AgentActionTable.DomainOf(decision.EntityId);
        if (decision.Services.Any(service => AgentActionTable.DomainOf(service) != domain))
        {
            findings.AddProblem($"An AI decision can only use services of its own device, such as {domain}.turn_on.");
        }

        if (string.IsNullOrWhiteSpace(decision.Purpose))
        {
            findings.AddProblem("An AI decision needs a purpose.");
        }
    }
}
