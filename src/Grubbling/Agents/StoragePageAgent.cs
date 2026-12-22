namespace Grubbling.Agents;

// The Storage tab asks on the user's own choice, not for a saved agent, so its requests name this agent. It is never saved.
// The page builds it when it asks, and the approval builds it again, so the same rules are checked as for any agent. It may
// see the whole home, and it has only the one tool for the service it asks for.
public static class StoragePageAgent
{
    public const string Id = "storage-page";

    public const string Name = "Storage page";

    public static Agent For(string service)
    {
        var toolName = service == AgentActionServices.PurgeHistory ? PurgeHistoryTool.ToolName : DisableEntityTool.ToolName;

        return new Agent
        {
            Id = Id,
            Name = Name,
            Scope = new AgentScope { WholeHome = true },
            Tools = [toolName]
        };
    }
}
