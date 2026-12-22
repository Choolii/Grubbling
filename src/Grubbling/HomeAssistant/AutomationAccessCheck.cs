using System.Net;
using System.Text.Json.Nodes;

namespace Grubbling.HomeAssistant;

// Checks that the add-on's token may manage automations. It writes a harmless automation, reads it back and removes it.
// Every rule is written as an automation when it is activated, so this has to work for activation to work at all.
public sealed class AutomationAccessCheck(HomeAssistantClient homeAssistant)
{
    public const string AutomationId = "grubbling_access_check";

    // Nothing sends this event, so the check automation never runs.
    const string EventType = "grubbling_access_check";

    // Removal has its own timeout instead of the caller's token. See RunAsync.
    static readonly TimeSpan RemoveTimeout = TimeSpan.FromSeconds(10);

    const string NoAdminRights = "The add-on's token has no admin rights in Home Assistant, so Grubbling cannot manage automations.";
    const string TokenRefused = "Home Assistant did not accept the add-on's token.";

    public async Task<AutomationAccessResult> RunAsync(CancellationToken ct = default)
    {
        AutomationAccessResult? failure;
        AutomationAccessResult? removeFailure;

        try
        {
            failure = await WriteAndReadAsync(ct);
        }
        finally
        {
            // An aborted request must not leave the check automation behind, so removal runs even when it was cancelled.
            removeFailure = await RemoveAsync();
        }

        return Combine(failure, removeFailure);
    }

    // Returns the first failure, or null when the automation was written and found again.
    async Task<AutomationAccessResult?> WriteAndReadAsync(CancellationToken ct)
    {
        try
        {
            await homeAssistant.SaveAutomationConfigAsync(AutomationId, AccessCheckConfig(), ct);
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            return AutomationAccessResult.Failed("write", DescribeError(ex));
        }

        try
        {
            var config = await homeAssistant.GetAutomationConfigAsync(AutomationId, ct);
            if (config is null)
            {
                return AutomationAccessResult.Failed("read", "Home Assistant did not keep the automation after it was written.");
            }
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            return AutomationAccessResult.Failed("read", DescribeError(ex));
        }

        return null;
    }

    // Removes the check automation, then looks for it to confirm it is gone. Returns the failure, or null when it is gone.
    async Task<AutomationAccessResult?> RemoveAsync()
    {
        using var timeout = new CancellationTokenSource(RemoveTimeout);
        var ct = timeout.Token;

        try
        {
            await homeAssistant.DeleteAutomationConfigAsync(AutomationId, ct);
        }
        catch (Exception ex)
        {
            return AutomationAccessResult.Failed("delete", DescribeError(ex));
        }

        try
        {
            var config = await homeAssistant.GetAutomationConfigAsync(AutomationId, ct);
            if (config is not null)
            {
                return AutomationAccessResult.Failed("delete", "The check automation is still there after it was removed.");
            }
        }
        catch (Exception ex)
        {
            return AutomationAccessResult.Failed("delete", DescribeError(ex));
        }

        return null;
    }

    // The first failure is the one to fix. A removal that failed too is added to its message, because it may have
    // left the check automation behind.
    static AutomationAccessResult Combine(AutomationAccessResult? failure, AutomationAccessResult? removeFailure)
    {
        if (failure is null)
        {
            return removeFailure ?? AutomationAccessResult.Passed;
        }

        if (removeFailure is null)
        {
            return failure;
        }

        return failure with { Error = $"{failure.Error} Removing it also failed: {removeFailure.Error}" };
    }

    // The smallest automation Home Assistant accepts: one trigger that never fires, and no conditions or actions.
    // The plural triggers, conditions and actions keys and "trigger": "event" need Home Assistant 2024.10 or newer.
    static JsonObject AccessCheckConfig()
    {
        return new JsonObject
        {
            ["alias"] = "Grubbling access check",
            ["description"] = "Written by Grubbling to check it may manage automations. Removed straight away.",
            ["triggers"] = new JsonArray
            {
                new JsonObject
                {
                    ["trigger"] = "event",
                    ["event_type"] = EventType
                }
            },
            ["conditions"] = new JsonArray(),
            ["actions"] = new JsonArray(),
            ["mode"] = "single"
        };
    }

    // A refused token is the answer this check exists to find, so those two get plain messages. Other errors keep
    // Home Assistant's own text. The token is never part of an error.
    static string DescribeError(Exception ex)
    {
        if (ex is HttpRequestException { StatusCode: HttpStatusCode.Forbidden })
        {
            return NoAdminRights;
        }

        if (ex is HttpRequestException { StatusCode: HttpStatusCode.Unauthorized })
        {
            return TokenRefused;
        }

        return ex.Message;
    }
}
