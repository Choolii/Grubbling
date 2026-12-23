using System.Reflection;
using System.Text.Json;
using Microsoft.Extensions.AI;
using ModelContextProtocol;
using Grubbling.Agents;

namespace Grubbling.Mcp;

// One MCP tool as a tool of the chat. It runs the same method an MCP client would, with no MCP server in between, so the
// chat and the MCP clients always get the same answers.
public sealed class McpChatTool : IAgentTool
{
    readonly AIFunction function;

    readonly IServiceProvider services;

    // The right to make one change, which the user approved. Null for every tool that only reads.
    readonly McpChanges? approved;

    public McpChatTool(string name, string description, MethodInfo method, IServiceProvider services, McpChanges? approved = null)
    {
        Name = name;
        Description = description;
        this.services = services;
        this.approved = approved;

        function = AIFunctionFactory.Create(method, target: null, new AIFunctionFactoryOptions
        {
            Name = name,
            Description = description,
            SerializerOptions = McpJsonUtilities.DefaultOptions,
            ConfigureParameterBinding = BindingOf
        });
    }

    public string Name { get; }

    public string Description { get; }

    public string Level => AgentToolLevels.Read;

    public JsonElement Parameters => function.JsonSchema;

    public Task<string> RunAsync(JsonElement arguments, AgentToolContext context, CancellationToken ct)
    {
        return InvokeAsync(arguments, ct);
    }

    public async Task<string> InvokeAsync(JsonElement arguments, CancellationToken ct)
    {
        var values = new AIFunctionArguments { Services = services };
        if (arguments.ValueKind == JsonValueKind.Object)
        {
            foreach (var property in arguments.EnumerateObject())
            {
                values[property.Name] = property.Value;
            }
        }

        var result = await function.InvokeAsync(values, ct);
        return TextOf(result);
    }

    // The page's API answers with text that is JSON already. The other tools answer with a record, which is written as JSON.
    static string TextOf(object? result)
    {
        if (result is JsonElement { ValueKind: JsonValueKind.String } text)
        {
            return text.GetString() ?? string.Empty;
        }

        return result is JsonElement json ? json.GetRawText() : string.Empty;
    }

    // A parameter that is one of the app's services is filled in here, and the model never sees it. The rest are the
    // tool's arguments.
    AIFunctionFactoryOptions.ParameterBindingOptions BindingOf(ParameterInfo parameter)
    {
        var known = services.GetRequiredService<IServiceProviderIsService>();
        if (!known.IsService(parameter.ParameterType))
        {
            return default;
        }

        return new AIFunctionFactoryOptions.ParameterBindingOptions
        {
            ExcludeFromSchema = true,
            BindParameter = (_, _) => ServiceFor(parameter.ParameterType)
        };
    }

    object ServiceFor(Type type)
    {
        return type == typeof(McpChanges) && approved is not null ? approved : services.GetRequiredService(type);
    }
}
