using System.ComponentModel;
using ModelContextProtocol.Server;

namespace Grubbling.Mcp;

// The Handbooks page as MCP tools: list, make, change and delete handbooks, and add or remove their lines. Each tool calls
// the page's own API (see McpApi), so it checks exactly what the page does. A change runs through McpChanges: only a client
// with the right may, and it is written on the timeline.
[McpServerToolType]
public sealed class McpHandbookTools
{
    const string PartsHelp =
        "The parts, each as entity_id=role, such as climate.sauna_ac=controls. Roles: controls, measures (the temperature), " +
        "shows_effect (shows whether it works) and other (belongs to it). At most 12.";

    [McpServerTool(Name = "list_handbooks", ReadOnly = true)]
    [Description("Returns the handbooks: things that work together as one, each part with its role, and the lines to keep in mind about them.")]
    public static Task<string> ListHandbooksAsync(McpApi api, CancellationToken cancellationToken = default)
    {
        return api.GetAsync("api/handbooks", cancellationToken);
    }

    [McpServerTool(Name = "create_handbook", ReadOnly = false)]
    [Description("Makes a handbook, the same as New handbook under Settings. Add its lines with add_handbook_line. Needs the client's right to change Grubbling.")]
    public static Task<string> CreateHandbookAsync(
        McpApi api,
        McpChanges changes,
        [Description("The name, at most 60 characters, such as Sauna heat.")] string name,
        [Description(PartsHelp)] string[] parts,
        CancellationToken cancellationToken = default)
    {
        return changes.RunAsync(
            $"Made the handbook {name}",
            () => api.PostAsync("api/handbooks", Body(name, parts), cancellationToken),
            cancellationToken);
    }

    [McpServerTool(Name = "update_handbook", ReadOnly = false)]
    [Description("Changes a handbook's name and parts. The parts given replace all of them; the lines are kept. Needs the client's right to change Grubbling.")]
    public static Task<string> UpdateHandbookAsync(
        McpApi api,
        McpChanges changes,
        [Description("The handbook id, from list_handbooks.")] string id,
        [Description("The name, at most 60 characters.")] string name,
        [Description(PartsHelp)] string[] parts,
        CancellationToken cancellationToken = default)
    {
        return changes.RunAsync(
            $"Changed the handbook {name}",
            () => api.PutAsync(HandbookPath(id), Body(name, parts), cancellationToken),
            cancellationToken);
    }

    [McpServerTool(Name = "delete_handbook", ReadOnly = false, Destructive = true)]
    [Description("Deletes a handbook and its lines. It cannot be undone. Needs the client's right to change Grubbling.")]
    public static Task<string> DeleteHandbookAsync(
        McpApi api,
        McpChanges changes,
        [Description("The handbook id, from list_handbooks.")] string id,
        CancellationToken cancellationToken = default)
    {
        return changes.RunAsync(
            $"Deleted the handbook {id}",
            () => api.DeleteAsync(HandbookPath(id), cancellationToken),
            cancellationToken);
    }

    [McpServerTool(Name = "add_handbook_line", ReadOnly = false)]
    [Description("Adds a line to keep in mind to a handbook, at most 300 characters. A handbook has at most 15. Needs the client's right to change Grubbling.")]
    public static Task<string> AddHandbookLineAsync(
        McpApi api,
        McpChanges changes,
        [Description("The handbook id, from list_handbooks.")] string id,
        [Description("The line, in plain words, at most 300 characters.")] string text,
        CancellationToken cancellationToken = default)
    {
        return changes.RunAsync(
            "Added a handbook line",
            () => api.PostAsync($"{HandbookPath(id)}/notes", new { text }, cancellationToken),
            cancellationToken);
    }

    [McpServerTool(Name = "delete_handbook_line", ReadOnly = false, Destructive = true)]
    [Description("Removes one line from a handbook. It cannot be undone. Needs the client's right to change Grubbling.")]
    public static Task<string> DeleteHandbookLineAsync(
        McpApi api,
        McpChanges changes,
        [Description("The handbook id, from list_handbooks.")] string id,
        [Description("The line's id, from list_handbooks.")] string line_id,
        CancellationToken cancellationToken = default)
    {
        return changes.RunAsync(
            "Removed a handbook line",
            () => api.DeleteAsync($"{HandbookPath(id)}/notes/{Uri.EscapeDataString(line_id)}", cancellationToken),
            cancellationToken);
    }

    static string HandbookPath(string id)
    {
        return $"api/handbooks/{Uri.EscapeDataString(id)}";
    }

    // "climate.sauna_ac=controls" becomes a part. Without a role the part is "other", so the page's checks say the rest.
    static object Body(string name, string[] parts)
    {
        var list = parts.Select(part =>
        {
            var pieces = part.Split('=', 2, StringSplitOptions.TrimEntries);
            return new { entityId = pieces[0], role = pieces.Length > 1 ? pieces[1] : "other" };
        });

        return new { name, parts = list };
    }
}
