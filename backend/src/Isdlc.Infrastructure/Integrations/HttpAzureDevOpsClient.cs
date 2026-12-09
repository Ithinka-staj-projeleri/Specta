using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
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

    private const string PriorityField = "Microsoft.VSTS.Common.Priority";
    private const int MaxMessageLength = 300;

    private static readonly TimeSpan CallTimeout = TimeSpan.FromSeconds(10);
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    /// <summary>A handler for the shared HttpClient: no redirects (a refused token is redirected to the sign-in page).</summary>
    public static HttpMessageHandler CreateHandler() => new SocketsHttpHandler
    {
        AllowAutoRedirect = false,
        PooledConnectionLifetime = TimeSpan.FromMinutes(5),
    };

    public async Task<AzureDevOpsCheckResult> CheckConnectionAsync(
        string organizationUrl, string token, CancellationToken cancellationToken)
    {
        var baseUrl = BaseUrl(organizationUrl);
        using var request = Request(HttpMethod.Get, $"{baseUrl}/_apis/projects?$top=1&api-version={ApiVersion}", token);

        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(CallTimeout);
            using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token);
            var result = ToCheckResult(response);
            if (result != AzureDevOpsCheckResult.Ok)
            {
                logger.LogInformation("Azure DevOps check for {Url} answered {Status}", baseUrl, (int)response.StatusCode);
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

    public Task<AzureDevOpsResult<IReadOnlyList<AzureDevOpsProject>>> ListProjectsAsync(
        string organizationUrl, string token, CancellationToken cancellationToken)
    {
        var baseUrl = BaseUrl(organizationUrl);
        return SendAsync(
            Request(HttpMethod.Get, $"{baseUrl}/_apis/projects?$top=500&api-version={ApiVersion}", token),
            body => (IReadOnlyList<AzureDevOpsProject>)Values(body)
                .Select(p => new AzureDevOpsProject(Guid.Parse((string)p!["id"]!), (string?)p["name"] ?? string.Empty))
                .OrderBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase)
                .ToList(),
            cancellationToken);
    }

    public Task<AzureDevOpsResult<IReadOnlyList<AzureDevOpsWorkItemType>>> ListWorkItemTypesAsync(
        string organizationUrl, string token, Guid projectId, CancellationToken cancellationToken)
    {
        var baseUrl = BaseUrl(organizationUrl);
        return SendAsync(
            Request(HttpMethod.Get, $"{baseUrl}/{projectId}/_apis/wit/workitemtypes?api-version={ApiVersion}", token),
            body => (IReadOnlyList<AzureDevOpsWorkItemType>)Values(body)
                .Where(t => t?["isDisabled"]?.GetValue<bool>() != true)
                .Select(t => new AzureDevOpsWorkItemType(
                    (string?)t!["name"] ?? string.Empty,
                    (t["states"] as JsonArray ?? [])
                        .Select(s => new AzureDevOpsState((string?)s!["name"] ?? string.Empty, (string?)s["category"] ?? string.Empty))
                        .ToList(),
                    (t["fields"] as JsonArray ?? []).Any(f => (string?)f?["referenceName"] == PriorityField)))
                .OrderBy(t => t.Name, StringComparer.CurrentCultureIgnoreCase)
                .ToList(),
            cancellationToken);
    }

    public Task<AzureDevOpsResult<AzureDevOpsWorkItem>> CreateWorkItemAsync(
        string organizationUrl, string token, Guid projectId, string workItemType, AzureDevOpsWorkItemFields fields,
        CancellationToken cancellationToken)
    {
        var baseUrl = BaseUrl(organizationUrl);
        var request = Request(
            HttpMethod.Post,
            $"{baseUrl}/{projectId}/_apis/wit/workitems/${Uri.EscapeDataString(workItemType)}?api-version={ApiVersion}",
            token);
        request.Content = Patch(fields, isNew: true);
        return SendAsync(request, ReadWorkItem, cancellationToken);
    }

    public Task<AzureDevOpsResult<AzureDevOpsWorkItem>> UpdateWorkItemAsync(
        string organizationUrl, string token, int workItemId, AzureDevOpsWorkItemFields fields,
        CancellationToken cancellationToken)
    {
        var baseUrl = BaseUrl(organizationUrl);
        var request = Request(HttpMethod.Patch, $"{baseUrl}/_apis/wit/workitems/{workItemId}?api-version={ApiVersion}", token);
        request.Content = Patch(fields, isNew: false);
        return SendAsync(request, ReadWorkItem, cancellationToken);
    }

    /// <summary>At most this many numbers in one read of work items (Azure's limit).</summary>
    public const int MaxItemsPerRead = 200;

    private static readonly string[] PulledFields =
    [
        "System.Id", "System.Rev", "System.WorkItemType", "System.Title", "System.State", PriorityField,
        "System.AssignedTo", "System.ChangedDate",
    ];

    public Task<AzureDevOpsResult<IReadOnlyList<int>>> QueryChangedWorkItemsAsync(
        string organizationUrl, string token, Guid projectId, DateTime changedSince, CancellationToken cancellationToken)
    {
        var baseUrl = BaseUrl(organizationUrl);
        var request = Request(
            HttpMethod.Post,
            $"{baseUrl}/{projectId}/_apis/wit/wiql?timePrecision=true&api-version={ApiVersion}",
            token);
        request.Content = JsonContent.Create(new JsonObject { ["query"] = ChangedSinceQuery(changedSince) });
        return SendAsync(
            request,
            body => (IReadOnlyList<int>)(body["workItems"] as JsonArray ?? [])
                .Select(w => w!["id"]!.GetValue<int>())
                .ToList(),
            cancellationToken);
    }

    /// <summary>The WIQL query of the project's items changed since the given moment (UTC, to the second).</summary>
    public static string ChangedSinceQuery(DateTime changedSince) =>
        "SELECT [System.Id] FROM WorkItems WHERE [System.TeamProject] = @project " +
        $"AND [System.ChangedDate] >= '{DateTime.SpecifyKind(changedSince, DateTimeKind.Utc):yyyy-MM-ddTHH:mm:ssZ}' " +
        "ORDER BY [System.Id]";

    public Task<AzureDevOpsResult<IReadOnlyList<AzureDevOpsWorkItemSnapshot>>> GetWorkItemsAsync(
        string organizationUrl, string token, IReadOnlyCollection<int> workItemIds, CancellationToken cancellationToken)
    {
        if (workItemIds.Count is 0 or > MaxItemsPerRead)
        {
            throw new ArgumentOutOfRangeException(nameof(workItemIds), workItemIds.Count, "Between 1 and 200 numbers.");
        }

        var baseUrl = BaseUrl(organizationUrl);
        return SendAsync(
            Request(
                HttpMethod.Get,
                $"{baseUrl}/_apis/wit/workitems?ids={string.Join(',', workItemIds)}" +
                $"&fields={string.Join(',', PulledFields)}&errorPolicy=omit&api-version={ApiVersion}",
                token),
            body => (IReadOnlyList<AzureDevOpsWorkItemSnapshot>)Values(body)
                .Where(w => w is not null)
                .Select(w => ReadSnapshot(w!))
                .ToList(),
            cancellationToken);
    }

    /// <summary>One item of a work item read (fields as Azure names them; an empty field is left out by Azure).</summary>
    public static AzureDevOpsWorkItemSnapshot ReadSnapshot(JsonNode item)
    {
        var fields = item["fields"] ?? new JsonObject();
        var assignedTo = fields["System.AssignedTo"];
        return new AzureDevOpsWorkItemSnapshot(
            item["id"]!.GetValue<int>(),
            item["rev"]?.GetValue<int>() ?? fields["System.Rev"]?.GetValue<int>() ?? 0,
            (string?)fields["System.WorkItemType"] ?? string.Empty,
            (string?)fields["System.Title"] ?? string.Empty,
            (string?)fields["System.State"] ?? string.Empty,
            fields[PriorityField]?.GetValue<int>(),
            assignedTo is JsonObject person ? (string?)person["uniqueName"] : (string?)assignedTo,
            fields["System.ChangedDate"]?.GetValue<DateTime>().ToUniversalTime() ?? DateTime.MinValue);
    }

    /// <summary>The JSON Patch document Azure expects for a work item write.</summary>
    public static JsonArray PatchDocument(AzureDevOpsWorkItemFields fields, bool isNew)
    {
        var operations = new JsonArray();

        void Add(string field, JsonNode? value) =>
            operations.Add(new JsonObject { ["op"] = "add", ["path"] = $"/fields/{field}", ["value"] = value });

        Add("System.Title", fields.Title);
        Add("System.State", fields.State);
        if (fields.Priority is { } priority)
        {
            Add(PriorityField, priority);
        }

        if (isNew)
        {
            if (fields.AssignedTo is { } assignee)
            {
                Add("System.AssignedTo", assignee);
            }

            if (fields.DescriptionHtml is { } description)
            {
                Add("System.Description", description);
            }

            if (fields.AreaPath is { } area)
            {
                Add("System.AreaPath", area);
            }

            if (fields.Tags is { } tags)
            {
                Add("System.Tags", tags);
            }
        }
        else
        {
            // An empty value clears the assignee in Azure.
            Add("System.AssignedTo", fields.AssignedTo ?? string.Empty);
        }

        return operations;
    }

    private static StringContent Patch(AzureDevOpsWorkItemFields fields, bool isNew) =>
        new(PatchDocument(fields, isNew).ToJsonString(), Encoding.UTF8, "application/json-patch+json");

    private static AzureDevOpsWorkItem ReadWorkItem(JsonNode body) =>
        new(
            body["id"]!.GetValue<int>(),
            body["rev"]?.GetValue<int>() ?? 0,
            (string?)body["fields"]?["System.State"],
            (string?)body["_links"]?["html"]?["href"]);

    private static IEnumerable<JsonNode?> Values(JsonNode body) => body["value"] as JsonArray ?? [];

    private static string BaseUrl(string organizationUrl) =>
        AzureDevOpsRules.NormalizeOrganizationUrl(organizationUrl)
        ?? throw new ArgumentException("Not an Azure DevOps organization address.", nameof(organizationUrl));

    private static HttpRequestMessage Request(HttpMethod method, string url, string token)
    {
        var request = new HttpRequestMessage(method, url);
        request.Headers.Authorization = new AuthenticationHeaderValue(
            "Basic", Convert.ToBase64String(Encoding.ASCII.GetBytes(":" + token)));
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        return request;
    }

    private async Task<AzureDevOpsResult<T>> SendAsync<T>(
        HttpRequestMessage request, Func<JsonNode, T> read, CancellationToken cancellationToken)
    {
        using var _ = request;
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(CallTimeout);
            using var response = await http.SendAsync(request, HttpCompletionOption.ResponseContentRead, timeout.Token);

            var outcome = ToOutcome(response);
            if (outcome == AzureDevOpsOutcome.Ok)
            {
                var body = await response.Content.ReadFromJsonAsync<JsonNode>(Json, timeout.Token)
                    ?? throw new JsonException("Empty answer.");
                return AzureDevOpsResult<T>.Success(read(body));
            }

            var message = outcome == AzureDevOpsOutcome.Rejected ? await ReadMessageAsync(response, timeout.Token) : null;
            logger.LogInformation(
                "Azure DevOps {Method} {Path} answered {Status}",
                request.Method, request.RequestUri?.AbsolutePath, (int)response.StatusCode);
            return new AzureDevOpsResult<T>(outcome, Message: message);
        }
        catch (Exception error) when (error is HttpRequestException or TaskCanceledException or JsonException
                                          or InvalidOperationException or FormatException
                                          && !cancellationToken.IsCancellationRequested)
        {
            logger.LogInformation(
                "Azure DevOps {Method} {Path} failed: {Message}", request.Method, request.RequestUri?.AbsolutePath, error.Message);
            return new AzureDevOpsResult<T>(AzureDevOpsOutcome.Unavailable);
        }
    }

    /// <summary>Azure's own explanation of a 400, shortened.</summary>
    private static async Task<string?> ReadMessageAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        try
        {
            var body = await response.Content.ReadFromJsonAsync<JsonNode>(Json, cancellationToken);
            var message = (string?)body?["message"];

            return message is null ? null : message.Length <= MaxMessageLength ? message : message[..MaxMessageLength];
        }
        catch (Exception error) when (error is JsonException or InvalidOperationException)
        {
            return null;
        }
    }

    /// <summary>
    /// Azure answers a refused token with 401, 403, a redirect to sign-in, or 203 with an HTML sign-in page; only a JSON 200
    /// means the token works.
    /// </summary>
    public static AzureDevOpsCheckResult ToCheckResult(HttpResponseMessage response) => ToOutcome(response) switch
    {
        AzureDevOpsOutcome.Ok => AzureDevOpsCheckResult.Ok,
        AzureDevOpsOutcome.Unauthorized => AzureDevOpsCheckResult.Unauthorized,
        AzureDevOpsOutcome.NotFound => AzureDevOpsCheckResult.NotFound,
        _ => AzureDevOpsCheckResult.Unavailable,
    };

    public static AzureDevOpsOutcome ToOutcome(HttpResponseMessage response)
    {
        var status = response.StatusCode;
        if (status == HttpStatusCode.OK)
        {
            return response.Content.Headers.ContentType?.MediaType == "application/json"
                ? AzureDevOpsOutcome.Ok
                : AzureDevOpsOutcome.Unauthorized;
        }

        return status switch
        {
            HttpStatusCode.NotFound => AzureDevOpsOutcome.NotFound,
            HttpStatusCode.BadRequest => AzureDevOpsOutcome.Rejected,
            HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden or HttpStatusCode.NonAuthoritativeInformation
                => AzureDevOpsOutcome.Unauthorized,
            _ when (int)status is >= 300 and < 400 => AzureDevOpsOutcome.Unauthorized,
            _ => AzureDevOpsOutcome.Unavailable,
        };
    }
}
