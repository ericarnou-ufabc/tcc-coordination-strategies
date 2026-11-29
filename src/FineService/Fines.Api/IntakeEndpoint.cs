using System.Text.Json;
using BuildingBlocks.Serialization;
using Fines.Application.Pipeline;
using Fines.Infrastructure.Persistence;

namespace Fines.Api;

/// <summary>Body of the 202 answer of <c>POST /intake</c> (V0.md, contract 1).</summary>
public sealed record IntakeAccepted(Guid FineId);

public static class IntakeEndpoint
{
    /// <summary>
    /// <c>POST /intake</c> (ADR 0015 §1, the same in E1/E2/E3): a body that is not a JSON object → 400 and
    /// nothing stored; otherwise one insert with <c>received_at = clock_timestamp()</c>, the coordinator is
    /// started and the answer is 202 <c>{ "fineId" }</c>. No format validation here (Step 1 validates).
    /// </summary>
    public static IEndpointRouteBuilder MapIntake(this IEndpointRouteBuilder app)
    {
        app.MapPost("/intake", async (HttpRequest request, FineIntakeStore store, IPipelineCoordinator coordinator, CancellationToken ct) =>
        {
            JsonElement payload;
            try
            {
                using var document = await JsonDocument.ParseAsync(request.Body, default, ct);
                payload = document.RootElement.Clone();
            }
            catch (JsonException)
            {
                return Results.BadRequest();
            }

            if (payload.ValueKind != JsonValueKind.Object)
            {
                return Results.BadRequest();
            }

            var fineId = await store.InsertAsync(payload, ct);
            await coordinator.StartAsync(fineId, ct);
            return Results.Json(new IntakeAccepted(fineId), JsonDefaults.Options, statusCode: StatusCodes.Status202Accepted);
        });

        return app;
    }
}
