using System.Net;
using System.Net.Http.Headers;
using Isdlc.Application.Integrations;
using Isdlc.Infrastructure.Integrations;

namespace Isdlc.Application.Tests.Integrations;

/// <summary>
/// The pure rules of the Azure DevOps connection: which addresses are accepted (requests may only go to Azure DevOps),
/// the token hint and how Azure's answers are read. Expectations: docs/azure-devops.md → 8, 11.
/// </summary>
public class AzureDevOpsRulesTests
{
    [Theory]
    [InlineData("https://dev.azure.com/ithinka", "https://dev.azure.com/ithinka")]
    [InlineData("https://dev.azure.com/ithinka/", "https://dev.azure.com/ithinka")]
    [InlineData("  https://DEV.azure.com/Ithinka-Dev  ", "https://dev.azure.com/Ithinka-Dev")]
    [InlineData("https://ithinka.visualstudio.com", "https://ithinka.visualstudio.com")]
    [InlineData("https://Ithinka.VisualStudio.com/", "https://ithinka.visualstudio.com")]
    public void NormalizeOrganizationUrl_AzureDevOpsAddress_ReturnsSavedForm(string url, string expected)
    {
        Assert.Equal(expected, AzureDevOpsRules.NormalizeOrganizationUrl(url));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("dev.azure.com/ithinka")]
    [InlineData("http://dev.azure.com/ithinka")]
    [InlineData("https://dev.azure.com/")]
    [InlineData("https://dev.azure.com/ithinka/proje")]
    [InlineData("https://dev.azure.com/ithinka?x=1")]
    [InlineData("https://dev.azure.com/ithinka#a")]
    [InlineData("https://dev.azure.com.example.com/ithinka")]
    [InlineData("https://dev.azure.com@example.com/ithinka")]
    [InlineData("https://dev.azure.com:8080/ithinka")]
    [InlineData("https://example.com/dev.azure.com/ithinka")]
    [InlineData("https://ithinka.visualstudio.com.example.com")]
    [InlineData("https://a.b.visualstudio.com")]
    [InlineData("https://localhost/ithinka")]
    [InlineData("https://10.0.0.5/ithinka")]
    [InlineData("https://dev.azure.com/ithinka kurum")]
    [InlineData("https://dev.azure.com/../ithinka")]
    public void NormalizeOrganizationUrl_AnyOtherAddress_ReturnsNull(string? url)
    {
        Assert.Null(AzureDevOpsRules.NormalizeOrganizationUrl(url));
    }

    [Fact]
    public void NormalizeOrganizationUrl_OrganizationLongerThan50_ReturnsNull()
    {
        Assert.Null(AzureDevOpsRules.NormalizeOrganizationUrl("https://dev.azure.com/" + new string('a', 51)));
        Assert.NotNull(AzureDevOpsRules.NormalizeOrganizationUrl("https://dev.azure.com/" + new string('a', 50)));
    }

    [Theory]
    [InlineData("abcdefghij1234", "1234")]
    [InlineData("abcd", "abcd")]
    [InlineData("ab", "ab")]
    public void TokenHint_ReturnsLastFourCharacters(string token, string expected)
    {
        Assert.Equal(expected, AzureDevOpsRules.TokenHint(token));
    }

    [Fact]
    public void CheckError_EachResult_PointsAtTheRightField()
    {
        Assert.Null(AzureDevOpsRules.CheckError(AzureDevOpsCheckResult.Ok));
        Assert.Equal(("token", AzureDevOpsRules.TokenRefused), AzureDevOpsRules.CheckError(AzureDevOpsCheckResult.Unauthorized));
        Assert.Equal(
            ("organizationUrl", AzureDevOpsRules.OrganizationNotFound),
            AzureDevOpsRules.CheckError(AzureDevOpsCheckResult.NotFound));
        Assert.Equal((string.Empty, AzureDevOpsRules.Unavailable), AzureDevOpsRules.CheckError(AzureDevOpsCheckResult.Unavailable));
    }

    [Theory]
    [InlineData(HttpStatusCode.OK, "application/json", AzureDevOpsCheckResult.Ok)]
    // A refused token may come back as a sign-in page instead of an error.
    [InlineData(HttpStatusCode.OK, "text/html", AzureDevOpsCheckResult.Unauthorized)]
    [InlineData(HttpStatusCode.NonAuthoritativeInformation, "text/html", AzureDevOpsCheckResult.Unauthorized)]
    [InlineData(HttpStatusCode.Found, null, AzureDevOpsCheckResult.Unauthorized)]
    [InlineData(HttpStatusCode.Unauthorized, null, AzureDevOpsCheckResult.Unauthorized)]
    [InlineData(HttpStatusCode.Forbidden, null, AzureDevOpsCheckResult.Unauthorized)]
    [InlineData(HttpStatusCode.NotFound, null, AzureDevOpsCheckResult.NotFound)]
    [InlineData(HttpStatusCode.InternalServerError, null, AzureDevOpsCheckResult.Unavailable)]
    [InlineData(HttpStatusCode.ServiceUnavailable, null, AzureDevOpsCheckResult.Unavailable)]
    [InlineData(HttpStatusCode.TooManyRequests, null, AzureDevOpsCheckResult.Unavailable)]
    public void ToCheckResult_AzureAnswer_IsReadAsExpected(
        HttpStatusCode status, string? contentType, AzureDevOpsCheckResult expected)
    {
        using var response = new HttpResponseMessage(status) { Content = new StringContent(string.Empty) };
        response.Content.Headers.ContentType = contentType is null ? null : new MediaTypeHeaderValue(contentType);

        Assert.Equal(expected, HttpAzureDevOpsClient.ToCheckResult(response));
    }
}
