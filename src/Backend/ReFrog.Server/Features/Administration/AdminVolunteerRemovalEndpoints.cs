using System.Text.Json;
using Microsoft.AspNetCore.Antiforgery;
using ReFrog.Contracts.Administration;
using ReFrog.Contracts.Api;

namespace ReFrog.Server.Features.Administration;

internal static class AdminVolunteerRemovalEndpoints
{
    public static IEndpointRouteBuilder MapAdminVolunteerRemovalEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/" + VolunteerAccessRemovalApi.Path);
        group.MapGet("/targets", (HttpContext context, AdminAuthorization auth, VolunteerRemovalService service,
            CancellationToken ct) => AuthorizedAsync(context, auth, actor => service.ListAsync(actor, ct)));
        group.MapGet("/context", (string? targetKind, string? targetId, HttpContext context, AdminAuthorization auth,
            VolunteerRemovalService service, CancellationToken ct) =>
            AuthorizedAsync(context, auth, actor => service.ContextAsync(targetKind, targetId, actor, ct)));
        group.MapGet("/attempts/{attemptId}", (string attemptId, HttpContext context, AdminAuthorization auth,
            VolunteerRemovalService service, CancellationToken ct) =>
            AuthorizedAsync(context, auth, actor => service.RecoverAsync(actor, attemptId, ct)));
        group.MapPost("", (HttpContext context, AdminAuthorization auth, IAntiforgery antiforgery,
            VolunteerRemovalService service, CancellationToken ct) => AuthorizedAsync(context, auth, async actor =>
        {
            try
            {
                await antiforgery.ValidateRequestAsync(context);
            }
            catch (AntiforgeryValidationException)
            {
                return Invalid(400, "ANTIFORGERY_INVALID", "Refresh the page and try again.");
            }

            VolunteerRemovalRequest? request;
            try
            {
                request = context.Request.HasJsonContentType()
                    ? await context.Request.ReadFromJsonAsync<VolunteerRemovalRequest>(ct)
                    : null;
            }
            catch (JsonException failure)
            {
                return Invalid(422, "VALIDATION_FAILED", "Enter a valid removal request.",
                    failure.Path is { Length: > 2 } path ? path[2..] : null);
            }
            return request is null
                ? Invalid(422, "VALIDATION_FAILED", "Enter a valid removal request.")
                : await service.RemoveAsync(request, actor, ct);
        }));
        return endpoints;
    }

    private static async Task<IResult> AuthorizedAsync<T>(
        HttpContext context, AdminAuthorization auth, Func<Guid, Task<AdminReply<T>>> operation)
    {
        context.Response.Headers.CacheControl = "no-store";
        var access = await auth.RequireAdministratorAsync(context.User);
        if (!access.Granted)
        {
            return Results.Json(ApiResponse.Failure<T>(access.Refusal!), statusCode: access.StatusCode);
        }

        var result = await operation(access.ActorId);
        return Results.Json(result.Response, statusCode: result.StatusCode);
    }

    private static AdminReply<VolunteerRemovalResult> Invalid(int status, string code, string message, string? field = null) =>
        new(status, ApiResponse.Failure<VolunteerRemovalResult>(new ApiError(ApiErrorCategory.Validation, code, message,
            field is null ? null : new Dictionary<string, string> { [field] = message })));
}
