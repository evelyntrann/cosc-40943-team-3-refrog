using System.Text.Json;
using Microsoft.AspNetCore.Antiforgery;
using ReFrog.Contracts.Administration;
using ReFrog.Contracts.Api;
using ReFrog.Server.Features.Authentication;

namespace ReFrog.Server.Features.Administration;

internal static class AdminVolunteerEmailApprovalEndpoints
{
    private static readonly JsonSerializerOptions WebJson = new(JsonSerializerDefaults.Web);

    public static IEndpointRouteBuilder MapAdminVolunteerEmailApprovalEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/" + VolunteerEmailApprovalApi.Path);

        group.MapGet("/context", async (
            HttpContext context,
            AdminAuthorization authorization,
            VolunteerEmailApprovalService service,
            CancellationToken cancellationToken) =>
        {
            NoStore(context);
            var access = await authorization.RequireAdministratorAsync(context.User);
            return access.Granted
                ? Reply(await service.ContextAsync(cancellationToken))
                : Refused<VolunteerEmailApprovalContext>(access);
        });

        // The body keeps the email out of URLs and routine request logs. This is a read-only preparation;
        // antiforgery prevents another site from preparing an administrator-bound approval context.
        group.MapPost("/context", async (
            HttpContext context,
            AdminAuthorization authorization,
            IAntiforgery antiforgery,
            VolunteerEmailApprovalService service,
            CancellationToken cancellationToken) =>
        {
            NoStore(context);
            var access = await authorization.RequireAdministratorAsync(context.User);
            if (!access.Granted)
            {
                return Refused<VolunteerEmailApprovalConfirmation>(access);
            }

            if (!await ValidAntiforgeryAsync(context, antiforgery))
            {
                return Antiforgery<VolunteerEmailApprovalConfirmation>();
            }

            var request = await ReadAsync<PrepareVolunteerEmailApprovalRequest>(context.Request, cancellationToken);
            return request is null
                ? InvalidRequest<VolunteerEmailApprovalConfirmation>()
                : Reply(await service.PrepareAsync(request, access.ActorId, cancellationToken));
        });

        group.MapPost("", async (
            HttpContext context,
            AdminAuthorization authorization,
            IAntiforgery antiforgery,
            VolunteerEmailApprovalService service,
            CancellationToken cancellationToken) =>
        {
            NoStore(context);
            var access = await authorization.RequireAdministratorAsync(context.User);
            if (!access.Granted)
            {
                return Refused<VolunteerEmailApprovalResult>(access);
            }

            if (!await ValidAntiforgeryAsync(context, antiforgery))
            {
                return Antiforgery<VolunteerEmailApprovalResult>();
            }

            var request = await ReadAsync<GrantVolunteerEmailApprovalRequest>(context.Request, cancellationToken);
            return request is null
                ? InvalidRequest<VolunteerEmailApprovalResult>()
                : Reply(await service.GrantAsync(request, access.ActorId, cancellationToken));
        });

        group.MapGet("/attempts/{attemptId:guid}", async (
            Guid attemptId,
            Guid? eventId,
            HttpContext context,
            AdminAuthorization authorization,
            VolunteerEmailApprovalService service,
            CancellationToken cancellationToken) =>
        {
            NoStore(context);
            var access = await authorization.RequireAdministratorAsync(context.User);
            return access.Granted
                ? Reply(await service.RecoverAsync(
                    attemptId, eventId ?? Guid.Empty, access.ActorId, cancellationToken))
                : Refused<VolunteerEmailApprovalResult>(access);
        });

        return endpoints;
    }

    private static async Task<bool> ValidAntiforgeryAsync(HttpContext context, IAntiforgery antiforgery)
    {
        try
        {
            await antiforgery.ValidateRequestAsync(context);
            return true;
        }
        catch (AntiforgeryValidationException)
        {
            return false;
        }
    }

    private static void NoStore(HttpContext context)
    {
        context.Response.Headers.CacheControl = "no-store";
        context.Response.Headers.Pragma = "no-cache";
    }

    private static async Task<T?> ReadAsync<T>(HttpRequest request, CancellationToken cancellationToken)
    {
        if (!request.HasJsonContentType())
        {
            return default;
        }

        try
        {
            return await JsonSerializer.DeserializeAsync<T>(request.Body, WebJson, cancellationToken);
        }
        catch (JsonException)
        {
            return default;
        }
    }

    private static IResult Reply<T>(AdminReply<T> reply) =>
        Results.Json(reply.Response, statusCode: reply.StatusCode);

    private static IResult Refused<T>(AdminAccess access) =>
        Results.Json(ApiResponse.Failure<T>(access.Refusal!), statusCode: access.StatusCode);

    private static IResult Antiforgery<T>() => Failure<T>(400, "ANTIFORGERY_INVALID",
        "Refresh the page and try again.");

    private static IResult InvalidRequest<T>() => Failure<T>(422, "VALIDATION_FAILED", "Enter a valid request.");

    private static IResult Failure<T>(int status, string code, string message) =>
        Results.Json(ApiResponse.Failure<T>(new ApiError(ApiErrorCategory.Validation, code, message)),
            statusCode: status);
}
