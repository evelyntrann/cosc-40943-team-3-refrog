using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Http.Features;
using ReFrog.Contracts.Api;
using ReFrog.Contracts.Volunteer;
using ReFrog.Server.Features.Authentication;

namespace ReFrog.Server.Features.Volunteer;

internal static class VolunteerAccessRequestEndpoints
{
    public static IEndpointRouteBuilder MapVolunteerAccessRequestEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup("/" + VolunteerAccessRequestApi.Path);

        group.MapGet("", (ICurrentUser user, VolunteerAccessRequestService service, CancellationToken cancellationToken) =>
            ForAccountAsync<VolunteerRequestStatusResponse>(user, async accountId =>
                Results.Ok(ApiResponse.Success(await service.GetCurrentAsync(accountId, cancellationToken)))));

        group.MapGet("/attempts/{attemptId}", (string attemptId, ICurrentUser user,
            VolunteerAccessRequestService service, CancellationToken cancellationToken) =>
            ForAccountAsync<VolunteerRequestReceipt>(user, async accountId =>
            {
                if (!Guid.TryParseExact(attemptId, "D", out var id) || id == Guid.Empty)
                {
                    return Invalid<VolunteerRequestReceipt>("attemptId", "Enter a valid attempt ID.");
                }
                var receipt = await service.ReadAttemptAsync(accountId, id, cancellationToken);
                return receipt is null
                    ? Failure<VolunteerRequestReceipt>(StatusCodes.Status404NotFound, ApiErrorCategory.Validation,
                        "NOT_FOUND", "No saved result was found for this submission.")
                    : Results.Ok(ApiResponse.Success(receipt));
            }));

        group.MapPost("", (HttpContext context, ICurrentUser user, IAntiforgery antiforgery,
            VolunteerAccessRequestService service, CancellationToken cancellationToken) =>
            ForAccountAsync<VolunteerRequestSubmission>(user, async accountId =>
            {
                try
                {
                    await antiforgery.ValidateRequestAsync(context);
                }
                catch (AntiforgeryValidationException)
                {
                    return Failure<VolunteerRequestSubmission>(StatusCodes.Status400BadRequest,
                        ApiErrorCategory.Validation, "ANTIFORGERY_INVALID", "Refresh the page and try again.");
                }
                if (await HasBodyAsync(context, cancellationToken))
                {
                    return Invalid<VolunteerRequestSubmission>("body", "Send this request without a body.");
                }

                var key = context.Request.Headers[VolunteerAccessRequestApi.AttemptHeader];
                if (key.Count != 1 || !Guid.TryParseExact(key[0], "D", out var attemptId) || attemptId == Guid.Empty)
                {
                    return Invalid<VolunteerRequestSubmission>(VolunteerAccessRequestApi.AttemptHeader, "Enter a valid attempt ID.");
                }

                var (submission, created) = await service.RequestAsync(accountId, attemptId, cancellationToken);
                return Results.Json(ApiResponse.Success(submission),
                    statusCode: created ? StatusCodes.Status201Created : StatusCodes.Status200OK);
            }));

        return endpoints;
    }

    private static async Task<bool> HasBodyAsync(HttpContext context, CancellationToken cancellationToken)
    {
        if (context.Request.ContentLength is { } length)
        {
            return length > 0;
        }
        if (context.Features.Get<IHttpRequestBodyDetectionFeature>() is { CanHaveBody: false })
        {
            return false;
        }
        return await context.Request.Body.ReadAsync(new byte[1].AsMemory(), cancellationToken) != 0;
    }

    private static async Task<IResult> ForAccountAsync<T>(ICurrentUser user, Func<Guid, Task<IResult>> operation)
    {
        if (user.AccountId is not { } accountId)
        {
            return Failure<T>(StatusCodes.Status401Unauthorized, ApiErrorCategory.Authorization,
                "AUTHENTICATION_REQUIRED", "Sign in to continue.");
        }
        try
        {
            return await operation(accountId);
        }
        catch (VolunteerRequestFailure failure)
        {
            return Results.Json(ApiResponse.Failure<T>(failure.Error), statusCode: failure.StatusCode);
        }
    }

    private static IResult Invalid<T>(string field, string message) =>
        Results.Json(ApiResponse.Failure<T>(new ApiError(ApiErrorCategory.Validation, "VALIDATION_FAILED",
            message, new Dictionary<string, string> { [field] = message })), statusCode: StatusCodes.Status422UnprocessableEntity);

    private static IResult Failure<T>(int statusCode, ApiErrorCategory category, string code, string message) =>
        Results.Json(ApiResponse.Failure<T>(new ApiError(category, code, message)), statusCode: statusCode);
}
