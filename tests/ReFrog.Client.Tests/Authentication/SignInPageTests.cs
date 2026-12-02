using System.Net;
using System.Net.Http.Json;
using Bunit;
using Microsoft.Extensions.DependencyInjection;
using ReFrog.Client.Features.Authentication;
using ReFrog.Contracts.Api;
using ReFrog.Contracts.Authentication;

namespace ReFrog.Client.Tests.Authentication;

[TestClass]
public sealed class SignInPageTests
{
    [TestMethod]
    public void ValidSignInDisplaysClaimFailureSeparatelyAndOffersTheSavedDestination()
    {
        using var context = new BunitContext();
        context.Services.AddSingleton(new HttpClient(new SignInServer())
        {
            BaseAddress = new Uri("https://localhost/"),
        });
        var cut = context.Render<SignInPage>();
        cut.Find("#sign-in-email").Change("person@example.test");
        cut.Find("#sign-in-password").Change("Password1!");

        cut.Find("form").Submit();

        cut.WaitForAssertion(() => Assert.Contains(
            "You are signed in, but volunteer access was not confirmed", cut.Markup));
        Assert.AreEqual("/account", cut.Find("a[href='/account']").GetAttribute("href"));
    }

    private sealed class SignInServer : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Assert.AreEqual(HttpMethod.Post, request.Method);
            Assert.AreEqual("/api/v1/auth/session", request.RequestUri!.AbsolutePath);
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = JsonContent.Create(ApiResponse.Success(new SignInResponse(
                    Guid.NewGuid(), "person@example.test", false, "/account",
                    VolunteerApprovalClaimOutcome.NotRecorded))),
            });
        }
    }
}
