using Fibotrail.Server.Immich;
using Microsoft.AspNetCore.Http.HttpResults;

namespace Fibotrail.Server.Trails;

/// <summary>
/// The API routes for the GPX files of the watched import folder. Nothing is added to a trip
/// without one of these taps. See docs/specs/gps-trails.md#watched-folder.
/// </summary>
public static class TrailImportRoutes
{
    public static void MapTrailImportRoutes(this RouteGroupBuilder api)
    {
        ArgumentNullException.ThrowIfNull(api);

        api.MapGet("/trail-imports", async (TrailImportStore imports, CancellationToken cancellationToken) =>
            TypedResults.Ok(await imports.ListAsync(cancellationToken)))
            .WithName("GetTrailImports");

        api.MapPost("/trail-imports/{id:int}/add", async Task<Results<Ok<TrailInfo>, NotFound, BadRequest<ProblemDetail>>> (
            int id, TrailImportAdd request, TrailImportStore imports, CancellationToken cancellationToken) =>
        {
            var result = await imports.AddAsync(id, request.TripId, cancellationToken);
            return result.Outcome switch
            {
                TrailOutcome.Done => TypedResults.Ok(result.Value!),
                TrailOutcome.NotFound => TypedResults.NotFound(),
                _ => TypedResults.BadRequest(new ProblemDetail(result.Problem!)),
            };
        }).WithName("AddTrailImport");

        api.MapPost("/trail-imports/{id:int}/ignore", async Task<Results<NoContent, NotFound>> (int id, TrailImportStore imports, CancellationToken cancellationToken) =>
            await imports.IgnoreAsync(id, cancellationToken) ? TypedResults.NoContent() : TypedResults.NotFound())
            .WithName("IgnoreTrailImport");
    }
}
