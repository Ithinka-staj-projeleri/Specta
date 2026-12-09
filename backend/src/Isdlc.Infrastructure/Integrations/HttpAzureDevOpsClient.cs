using System.Net;
using System.Net.Http.Headers;
using System.Text;
using Isdlc.Application.Integrations;
using Microsoft.Extensions.Logging;

namespace Isdlc.Infrastructure.Integrations;

/// <summary>
/// IAzureDevOpsClient over HTTP. Requests go only to an address AzureDevOpsRules accepts, redirects are not followed and the
/// token is sent only in the Authorization header; it is never logged. Contract: docs/azure-devops.md → 8.
/// </summary>
public class HttpAzureDevOpsClient(HttpClient http, ILogger<HttpAzureDevOpsClient> logger) : IAzureDevOpsClient
{
    public const string ApiVersion = "7.1";

    private static readonly TimeSpan CallTimeout = TimeSpan.FromSeconds(10);

    /// <summary>A handler for the shared HttpClient: no redirects (a refused token is redirected to the sign-in page).</summary>
    public static HttpMessageHandler CreateHandler() => new SocketsHttpHandler
    {
        AllowAutoRedirect = false,
        PooledConnectionLifetime = TimeSpan.FromMinutes(5),
    };

    public async Task<AzureDevOpsCheckResult> CheckConnectionAsync(
        string organizationUrl, string token, CancellationToken cancellationToken)
    {
        var baseUrl = AzureDevOpsRules.NormalizeOrganizationUrl(organizationUrl)
            ?? throw new ArgumentException("Not an Azure DevOps organization address.", nameof(organizationUrl));

        using var request = new HttpRequestMessage(
            HttpMethod.Get, $"{baseUrl}/_apis/projects?$top=1&api-version={ApiVersion}");
        request.Headers.Authorization = new AuthenticationHeaderValue(
            "Basic", Convert.ToBase64String(Encoding.ASCII.GetBytes(":" + token)));
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));

        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(CallTimeout);
            using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token);
            var result = ToCheckResult(response);
            if (result != AzureDevOpsCheckResult.Ok)
            {
                logger.LogInformation(
                    "Azure DevOps check for {Url} answered {Status}", baseUrl, (int)response.StatusCode);
            }

            return result;
        }
        catch (Exception error) when (error is HttpRequestException or TaskCanceledException
                                          && !cancellationToken.IsCancellationRequested)
        {
            logger.LogInformation("Azure DevOps not reachable at {Url}: {Message}", baseUrl, error.Message);
            return AzureDevOpsCheckResult.Unavailable;
        }
    }

    /// <summary>
    /// Azure answers a refused token with 401, 403, a redirect to sign-in, or 203 with an HTML sign-in page; only a JSON 200
    /// means the token works.
    /// </summary>
    public static AzureDevOpsCheckResult ToCheckResult(HttpResponseMessage response)
    {
        var status = response.StatusCode;
        if (status == HttpStatusCode.OK)
        {
            return response.Content.Headers.ContentType?.MediaType == "application/json"
                ? AzureDevOpsCheckResult.Ok
                : AzureDevOpsCheckResult.Unauthorized;
        }

        if (status == HttpStatusCode.NotFound)
        {
            return AzureDevOpsCheckResult.NotFound;
        }

        if (status is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden or HttpStatusCode.NonAuthoritativeInformation
            || (int)status is >= 300 and < 400)
        {
            return AzureDevOpsCheckResult.Unauthorized;
        }

        return AzureDevOpsCheckResult.Unavailable;
    }
}
