using ReFrog.Contracts.Api;
using ReFrog.Contracts.Info;

namespace ReFrog.Server.Features.Info;

public static class InfoEndpoints
{
    /// <summary>Public event and location information; no sign-in (architecture §8.1, trust boundary; INF.md "Public, zero-auth access").</summary>
    public static IEndpointRouteBuilder MapInfoEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var info = endpoints.MapGroup("/api/v1/info").AllowAnonymous();
        info.MapGet("/guides", async (HttpRequest request, RoleGuideService service, CancellationToken cancellationToken) =>
        {
            var values = request.Query["role"];
            var role = values.Count == 0 ? "DONOR" : values[0];
            if (values.Count > 1 || role is not ("DONOR" or "SHOPPER" or "VOLUNTEER"))
            {
                const string message = "Choose DONOR, SHOPPER, or VOLUNTEER.";
                return Results.Json(ApiResponse.Failure<RoleGuideResponse>(
                    new ApiError(ApiErrorCategory.Validation, "VALIDATION_ERROR", message,
                        new Dictionary<string, string> { ["role"] = message })),
                    statusCode: StatusCodes.Status400BadRequest);
            }

            return Results.Json(ApiResponse.Success(await service.GetAsync(role, cancellationToken)));
        });
        info.MapGet("/event", async (InfoService service, CancellationToken cancellationToken) =>
            Results.Json(ApiResponse.Success(await service.GetEventInfoAsync(cancellationToken))));

        // UC-INF-view-locations steps 2-3; an empty list is extension 2a.
        info.MapGet("/locations", async (InfoService service, CancellationToken cancellationToken) =>
            Results.Json(ApiResponse.Success(await service.GetLocationsAsync(cancellationToken))));

        // Step 4. A non-GUID id never matches and falls through to the shared /api 404 (Program.cs).
        info.MapGet("/locations/{locationId:guid}", async (Guid locationId, InfoService service, CancellationToken cancellationToken) =>
            await service.GetLocationAsync(locationId, cancellationToken) is { } location
                ? Results.Json(ApiResponse.Success(location))
                : Results.Json(ApiResponse.Failure<LocationDetail>(
                    new ApiError(ApiErrorCategory.Validation, "NOT_FOUND", "The requested location was not found.")),
                    statusCode: StatusCodes.Status404NotFound));
        return endpoints;
    }
}
