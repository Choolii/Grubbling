using System.ComponentModel;
using ModelContextProtocol.Server;
using Grubbling.Web;

namespace Grubbling.Mcp;

// The agents' notes and chat as MCP tools. Each tool calls the page's own API (see McpApi), so it gets the same checks and
// answers as the Agents page. A tool that changes something runs through McpChanges, so only a client with the right may.
[McpServerToolType]
public sealed class McpAgentChatTools
{
    [McpServerTool(Name = "get_agent_notes", ReadOnly = true)]
    [Description("Returns the notes of an agent, its own memory, oldest first, with the limits on notes.")]
    public static Task<string> GetAgentNotesAsync(
        McpApi api,
        [Description("The agent id, from list_agents.")] string id,
        CancellationToken cancellationToken)
    {
        return api.GetAsync($"{McpAgentTools.AgentPath(id)}/notes", cancellationToken);
    }

    [McpServerTool(Name = "get_agent_messages", ReadOnly = true)]
    [Description("Returns the chat with an agent, oldest first. Reading it marks the agent's messages as read on the Agents page. A message from \"mark\" is where the user started a new conversation.")]
    public static Task<string> GetAgentMessagesAsync(
        McpApi api,
        [Description("The agent id, from list_agents.")] string id,
        CancellationToken cancellationToken)
    {
        return api.GetAsync($"{McpAgentTools.AgentPath(id)}/messages", cancellationToken);
    }

    [McpServerTool(Name = "send_agent_message", ReadOnly = false)]
    [Description("Sends a message from the user to an agent. The agent answers in the chat, in a run of its own that cannot act on devices. Needs the client's right to change Grubbling.")]
    public static Task<string> SendAgentMessageAsync(
        McpApi api,
        McpChanges changes,
        [Description("The agent id, from list_agents.")] string id,
        [Description("What to say to the agent, at most 2000 characters.")] string text,
        CancellationToken cancellationToken)
    {
        return changes.RunAsync(
            $"Sent a message to agent {id}",
            () => api.PostAsync($"{McpAgentTools.AgentPath(id)}/messages", new TextRequest(text), cancellationToken),
            cancellationToken);
    }

    [McpServerTool(Name = "add_agent_note", ReadOnly = false)]
    [Description("Adds a note to an agent's memory, marked as the user's. At most 20 notes of 1000 characters. Needs the client's right to change Grubbling.")]
    public static Task<string> AddAgentNoteAsync(
        McpApi api,
        McpChanges changes,
        [Description("The agent id, from list_agents.")] string id,
        [Description("The note, at most 1000 characters.")] string text,
        CancellationToken cancellationToken)
    {
        return changes.RunAsync(
            $"Added a note to agent {id}",
            () => api.PostAsync($"{McpAgentTools.AgentPath(id)}/notes", new TextRequest(text), cancellationToken),
            cancellationToken);
    }

    [McpServerTool(Name = "delete_agent_note", ReadOnly = false, Destructive = true)]
    [Description("Forgets one note of an agent's memory. It cannot be undone. Needs the client's right to change Grubbling.")]
    public static Task<string> DeleteAgentNoteAsync(
        McpApi api,
        McpChanges changes,
        [Description("The agent id, from list_agents.")] string id,
        [Description("The note id, from get_agent_notes.")] string note_id,
        CancellationToken cancellationToken)
    {
        return changes.RunAsync(
            $"Deleted note {note_id} of agent {id}",
            () => api.DeleteAsync($"{McpAgentTools.AgentPath(id)}/notes/{Uri.EscapeDataString(note_id)}", cancellationToken),
            cancellationToken);
    }
}
