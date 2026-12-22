using Grubbling.Llm;

namespace Grubbling.Web;

// Drafting and learning call the AI, so their routes refuse before the handler runs when no model is set up for the job.
// One check, so the 503 rule lives in one place. Learning falls back to the drafting model, so it needs one too.
public static class LlmGate
{
    public static ValueTask<object?> RequireDraftAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        return RequireAsync(context, next, AiJob.Draft);
    }

    public static ValueTask<object?> RequireLearnAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        return RequireAsync(context, next, AiJob.Learn);
    }

    static async ValueTask<object?> RequireAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next, AiJob job)
    {
        var providers = context.HttpContext.RequestServices.GetRequiredService<ProviderStore>();
        if (await providers.GetForJobAsync(job, context.HttpContext.RequestAborted) is not null)
        {
            return await next(context);
        }

        return Results.Json(
            new { error = NoAiProviderException.NotSetUpMessage },
            statusCode: StatusCodes.Status503ServiceUnavailable);
    }
}
