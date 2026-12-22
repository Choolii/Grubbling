using Grubbling.DayPlans;
using Grubbling.Rules;

namespace Grubbling.Web;

// What the daily reviews taught about each adjustment. The page shows it, and a lesson that is wrong can be forgotten.
// Nothing here changes a device.
public static class AdjustmentLessonEndpoints
{
    public static WebApplication MapAdjustmentLessonEndpoints(this WebApplication app)
    {
        app.MapGet("/api/instructions/{id}/lessons", ListAsync);
        app.MapDelete("/api/instructions/{id}/lessons/{lessonId}", DeleteAsync);

        return app;
    }

    // The lessons, newest learned first. An adjustment with none gets an empty list.
    static async Task<IResult> ListAsync(string id, InstructionStore instructions, AdjustmentLessonStore lessons, CancellationToken ct)
    {
        if (await instructions.GetAsync(id, ct) is null)
        {
            return NoInstruction(id);
        }

        return Results.Ok(await lessons.ListAsync(id, ct));
    }

    static async Task<IResult> DeleteAsync(string id, string lessonId, InstructionStore instructions, AdjustmentLessonStore lessons, CancellationToken ct)
    {
        if (await instructions.GetAsync(id, ct) is null)
        {
            return NoInstruction(id);
        }

        if (!await lessons.RemoveAsync(id, lessonId, ct))
        {
            return Results.NotFound(new { error = $"No lesson with id '{lessonId}' for instruction '{id}'." });
        }

        return Results.NoContent();
    }

    static IResult NoInstruction(string id)
    {
        return Results.NotFound(new { error = $"No instruction with id '{id}'." });
    }
}
