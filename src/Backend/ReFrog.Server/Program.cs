using ReFrog.Server.Configuration;
using ReFrog.Server.Features.Administration;
using ReFrog.Server.Features.Administration.Persistence;
using Microsoft.EntityFrameworkCore;
using ReFrog.Server.Features.Authentication;
using ReFrog.Server.Features.Authentication.Persistence;
using ReFrog.Server.Features.IdentityVerification;
using ReFrog.Server.Features.Info;
using ReFrog.Server.Features.Info.Persistence;
using ReFrog.Server.Features.Volunteer;
using ReFrog.Server.Features.Volunteer.Persistence;
using ReFrog.Contracts.Api;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddReFrogCore(builder.Configuration);

var pickupDirectory = builder.Configuration["Email:DevelopmentPickupDirectory"];
if (builder.Environment.IsDevelopment() && !string.IsNullOrWhiteSpace(pickupDirectory) &&
    string.IsNullOrWhiteSpace(builder.Configuration["Email:Provider"]))
{
    builder.Services.AddScoped<IEmailSender>(provider =>
        new DevelopmentPickupEmailSender(Path.GetFullPath(pickupDirectory, builder.Environment.ContentRootPath),
            provider.GetRequiredService<TimeProvider>()));
}

var app = builder.Build();

if (args.Contains("--apply-migrations", StringComparer.Ordinal))
{
    await using var scope = app.Services.CreateAsyncScope();
    await scope.ServiceProvider.GetRequiredService<AuthDbContext>().Database.MigrateAsync();
    await scope.ServiceProvider.GetRequiredService<InfoDbContext>().Database.MigrateAsync();
    await scope.ServiceProvider.GetRequiredService<AdmDbContext>().Database.MigrateAsync();
    await scope.ServiceProvider.GetRequiredService<VolDbContext>().Database.MigrateAsync();
    return;
}

var logUnexpected = LoggerMessage.Define(LogLevel.Error, new EventId(7902, "UnexpectedRequestFailure"),
    "Unexpected request failure");
// Operator notification for 2d (§8.2.7, MNT-error-notification): the failure's type only, never its message.
var logAccessUnavailable = LoggerMessage.Define<string>(LogLevel.Error, new EventId(7914, "AccessStateUnavailable"),
    "Current access state could not be read ({FailureType})");
app.Use(async (context, next) =>
{
    if (context.Request.Path.StartsWithSegments("/api/v1/auth") ||
        context.Request.Path.StartsWithSegments("/api/v1/me") ||
        context.Request.Path.Equals("/reset-password"))
    {
        context.Response.Headers.CacheControl = "no-store";
        context.Response.Headers.Pragma = "no-cache";
    }

    try
    {
        await next();
    }
    catch (AuthenticationStateUnavailableException)
    {
        context.Response.Clear();
        context.Response.Headers.CacheControl = "no-store";
        context.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
        await context.Response.WriteAsJsonAsync(ApiResponse.Failure<object>(
            new ApiError(ApiErrorCategory.Unavailable, "AUTHENTICATION_UNAVAILABLE",
                "Authentication is temporarily unavailable. Try again.")));
    }
    catch (AccessStateUnavailableException failure) when (!context.Response.HasStarted)
    {
        logAccessUnavailable(app.Logger, failure.InnerException?.GetType().Name ?? "none", null);
        context.Response.Clear();
        context.Response.Headers.CacheControl = "no-store";
        context.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
        await context.Response.WriteAsJsonAsync(ApiResponse.Failure<object>(
            new ApiError(ApiErrorCategory.Unavailable, "ACCESS_UNAVAILABLE",
                "Unable to verify access. Try again.")));
    }
    catch (Exception)
    {
        logUnexpected(app.Logger, null);
        if (context.Response.HasStarted)
        {
            throw;
        }

        context.Response.Clear();
        context.Response.StatusCode = StatusCodes.Status500InternalServerError;
        await context.Response.WriteAsJsonAsync(ApiResponse.Failure<object>(
            new ApiError(ApiErrorCategory.Unexpected, "UNEXPECTED_ERROR", "The request could not be completed.")));
    }
});
if (!app.Environment.IsDevelopment())
{
    app.UseHttpsRedirection();
}
app.UseBlazorFrameworkFiles();
app.UseStaticFiles();
app.UseAuthentication();
app.UseAuthorization();
app.MapRegistrationEndpoints();
app.MapSessionEndpoints();
app.MapRecoveryEndpoints();
app.MapInfoEndpoints();
app.MapAdminShiftEndpoints();
app.MapAdminDashboardEndpoints();
app.MapAdminVolunteerRequestEndpoints();
app.MapAdminVolunteerEmailApprovalEndpoints();
app.MapAdminVolunteerRemovalEndpoints();
app.MapVolunteerEndpoints();
app.MapVolunteerAccessRequestEndpoints();
app.MapAffiliationEndpoints();
app.Map("/api/{**path}", () => Results.Json(ApiResponse.Failure<object>(
    new ApiError(ApiErrorCategory.Validation, "NOT_FOUND", "The requested resource was not found.")),
    statusCode: StatusCodes.Status404NotFound));
app.MapFallbackToFile("index.html");

app.Run();

public partial class Program;
