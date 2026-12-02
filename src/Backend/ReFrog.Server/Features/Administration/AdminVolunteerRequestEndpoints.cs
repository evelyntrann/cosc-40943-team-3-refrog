using System.Text.Json;
using Microsoft.AspNetCore.Antiforgery;
using ReFrog.Contracts.Administration;
using ReFrog.Contracts.Api;

namespace ReFrog.Server.Features.Administration;

internal static class AdminVolunteerRequestEndpoints
{
    private static readonly JsonSerializerOptions WebJson = new(JsonSerializerDefaults.Web);

    public static IEndpointRouteBuilder MapAdminVolunteerRequestEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/" + VolunteerRequestReviewApi.Path);

        group.MapGet("", async (
            HttpContext context,
            AdminAuthorization authorization,
            VolunteerRequestReviewService service,
            CancellationToken cancellationToken) =>
        {
            var access = await authorization.RequireAdministratorAsync(context.User);
            return access.Granted
                ? Reply(await service.ListAsync(cancellationToken))
                : Refused<VolunteerRequestReviewList>(access);
        });

        group.MapGet("/{requestId:guid}", async (
            Guid requestId,
            HttpContext context,
            AdminAuthorization authorization,
            VolunteerRequestReviewService service,
            CancellationToken cancellationToken) =>
        {
            var access = await authorization.RequireAdministratorAsync(context.User);
            return access.Granted
                ? Reply(await service.DetailAsync(requestId, cancellationToken))
                : Refused<VolunteerRequestReviewDetail>(access);
        });

        group.MapPost("/{requestId:guid}/decision", async (
            Guid requestId,
            HttpContext context,
            AdminAuthorization authorization,
            IAntiforgery antiforgery,
            VolunteerRequestReviewService service,
            CancellationToken cancellationToken) =>
        {
            var access = await authorization.RequireAdministratorAsync(context.User);
            if (!access.Granted)
            {
                return Refused<VolunteerRequestReviewDetail>(access);
            }

            try
            {
                await antiforgery.ValidateRequestAsync(context);
            }
            catch (AntiforgeryValidationException)
            {
                return Failure<VolunteerRequestReviewDetail>(400, "ANTIFORGERY_INVALID", "Refresh the page and try again.");
            }

            VolunteerRequestDecisionRequest? request;
            try
            {
                request = context.Request.HasJsonContentType()
                    ? await JsonSerializer.DeserializeAsync<VolunteerRequestDecisionRequest>(
                        context.Request.Body, WebJson, cancellationToken)
                    : null;
            }
            catch (JsonException)
            {
                request = null;
            }

            if (request?.Decision is null)
            {
                return Failure<VolunteerRequestReviewDetail>(422, "VALIDATION_FAILED", "Choose approve or decline.",
                    new Dictionary<string, string> { ["decision"] = "Choose approve or decline." });
            }

            return Reply(await service.DecideAsync(
                requestId, request.Decision.Trim().ToUpperInvariant(), access.ActorId, cancellationToken));
        });

        return endpoints;
    }

    private static IResult Reply<T>(AdminReply<T> reply) =>
        Results.Json(reply.Response, statusCode: reply.StatusCode);

    private static IResult Refused<T>(AdminAccess access) =>
        Results.Json(ApiResponse.Failure<T>(access.Refusal!), statusCode: access.StatusCode);

    private static IResult Failure<T>(
        int status, string code, string message, IReadOnlyDictionary<string, string>? fields = null) =>
        Results.Json(ApiResponse.Failure<T>(new ApiError(ApiErrorCategory.Validation, code, message, fields)), statusCode: status);
}
