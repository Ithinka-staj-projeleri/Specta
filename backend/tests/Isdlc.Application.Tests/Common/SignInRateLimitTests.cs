using System.Net;
using Isdlc.Api.Common;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

namespace Isdlc.Application.Tests.Common;

/// <summary>The limit on guessing passwords, on a small real server (docs/deployment.md → Giriş deneme sınırı).</summary>
public class SignInRateLimitTests
{
    [Fact]
    public async Task Policy_MoreThanTheLimitInAMinute_Answers429()
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Logging.ClearProviders();
        builder.Services.AddSignInRateLimit();
        await using var app = builder.Build();
        app.UseRateLimiter();
        app.MapPost("/login", () => Results.NoContent()).RequireRateLimiting(SignInRateLimit.Policy);
        app.MapGet("/other", () => Results.NoContent());
        await app.StartAsync();
        using var client = new HttpClient { BaseAddress = new Uri(app.Urls.Single()) };

        var answers = new List<HttpStatusCode>();
        for (var i = 0; i < SignInRateLimit.PerMinute; i++)
        {
            answers.Add((await client.PostAsync("/login", null)).StatusCode);
        }

        var refused = await client.PostAsync("/login", null);

        Assert.All(answers, a => Assert.Equal(HttpStatusCode.NoContent, a));
        Assert.Equal(HttpStatusCode.TooManyRequests, refused.StatusCode);
        Assert.NotNull(refused.Headers.RetryAfter);
        Assert.Contains("Bir dakika sonra", await refused.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.NoContent, (await client.GetAsync("/other")).StatusCode);
    }

    [Theory]
    [InlineData("10.0.0.1", "::ffff:10.0.0.1", true)]
    [InlineData("10.0.0.1", "10.0.0.2", false)]
    [InlineData("2001:db8:1:2::1", "2001:db8:1:2:ffff::9", true)]
    [InlineData("2001:db8:1:2::1", "2001:db8:1:3::1", false)]
    public void ClientKey_SameConnection_IsCountedTogether(string first, string second, bool same) =>
        Assert.Equal(same, SignInRateLimit.ClientKey(IPAddress.Parse(first)) == SignInRateLimit.ClientKey(IPAddress.Parse(second)));
}
