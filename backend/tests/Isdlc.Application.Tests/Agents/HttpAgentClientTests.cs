using System.Net;
using System.Text;
using Isdlc.Application.Agents;
using Isdlc.Application.Common.Exceptions;
using Isdlc.Infrastructure.Agents;
using Microsoft.Extensions.Logging.Abstractions;

namespace Isdlc.Application.Tests.Agents;

/// <summary>
/// How the backend talks to the AI service for a recording (Faz 5 · F5) and for its health; no database, no real service:
/// a fake HTTP handler answers in place of ai/isdlc_ai/server.py.
/// Expectations: docs/open-issues-meetings-api.md → "Ses kaydından notlar" and "Hata durumları".
/// Cross test (PLANNING.md): Dide → Erva's modules.
/// </summary>
public class HttpAgentClientTests
{
    private const string Key = "test-key";

    /// <summary>Answers every request with the given status and body, and keeps what it was sent.</summary>
    private sealed class FakeService(HttpStatusCode status, string body, Exception? failure = null) : HttpMessageHandler
    {
        public List<HttpRequestMessage> Requests { get; } = [];
        public byte[]? LastBody { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add(request);
            if (request.Content is not null)
            {
                LastBody = await request.Content.ReadAsByteArrayAsync(cancellationToken);
            }

            if (failure is not null)
            {
                throw failure;
            }

            return new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
        }
    }

    private static HttpAgentClient Client(FakeService service, string? url = "http://ai.test/") =>
        new(
            new HttpClient(service) { BaseAddress = url is null ? null : new Uri(url) },
            new AgentOptions { ServiceUrl = url, ServiceKey = Key },
            TimeProvider.System,
            NullLogger<HttpAgentClient>.Instance);

    private static Task<MeetingAgentTranscript> TranscribeAsync(HttpAgentClient client) =>
        client.TranscribeAsync(new MemoryStream("ses"u8.ToArray()), CancellationToken.None);

    // ---- Request triage ----

    [Fact]
    public async Task TriageRequest_SendsTheRequestAndTheOthersAndReadsTheTriage()
    {
        var service = new FakeService(HttpStatusCode.OK, """
            {"outcome":"duplicate","suggestedType":"Feature","duplicateOf":"19","message":"Aynı ekran.",
             "run":{"modelName":"gemini-test"},"usage":{"model":"gemini-test","inputTokens":120,"outputTokens":30}}
            """);

        var triage = await Client(service).TriageRequestAsync(
            new RequestTriageAgentRequest(
                new RequestTriageAgentItem("21", "Şoför ekranı", "Teslimat.", "Unsure", "High", new DateOnly(2027, 3, 31)),
                [new RequestTriageAgentOther("19", "Teslimat ekranı", "Fotoğraf.", "Active")],
                "gemini-x"),
            CancellationToken.None);

        Assert.Equal(("duplicate", "Feature", "19", "Aynı ekran.", "gemini-test"),
            (triage.Outcome, triage.SuggestedType, triage.DuplicateOf, triage.Message, triage.ModelName));
        Assert.Equal(new AgentUsage("gemini-test", 120, 30, null), triage.Usage);
        Assert.Equal("http://ai.test/v1/request/triage", Assert.Single(service.Requests).RequestUri!.ToString());
        var sent = Encoding.UTF8.GetString(service.LastBody!);
        Assert.Contains("\"request\":{\"code\":\"21\"", sent);
        Assert.Contains("\"dueDate\":\"2027-03-31\"", sent);
        Assert.Contains("\"others\":[{\"code\":\"19\"", sent);
        Assert.Contains("\"model\":\"gemini-x\"", sent);
    }

    // ---- Transcribe ----

    [Fact]
    public async Task Transcribe_SendsTheRawFileWithTheKeyAndReadsTheText()
    {
        var service = new FakeService(HttpStatusCode.OK, """
            {"text":"Merhaba.\nBaşlayalım.","durationSeconds":61,"language":"tr","truncated":true,"modelName":"small"}
            """);

        var transcript = await TranscribeAsync(Client(service));

        Assert.Equal(new MeetingAgentTranscript("Merhaba.\nBaşlayalım.", 61, "tr", true, "small"), transcript);
        var request = Assert.Single(service.Requests);
        Assert.Equal(HttpMethod.Post, request.Method);
        Assert.Equal("http://ai.test/v1/meeting/transcribe", request.RequestUri!.ToString());
        Assert.Equal(Key, Assert.Single(request.Headers.GetValues("X-Agent-Key")));
        Assert.Equal("application/octet-stream", request.Content!.Headers.ContentType!.MediaType);
        Assert.Equal("ses"u8.ToArray(), service.LastBody);
    }

    [Fact]
    public async Task Transcribe_UnreadableFile_IsABusinessRuleWithTheServicesMessage()
    {
        var service = new FakeService(HttpStatusCode.BadRequest, """{"detail":"Kayıt okunamadı; ses ya da video dosyası seçin."}""");

        var error = await Assert.ThrowsAsync<BusinessRuleException>(() => TranscribeAsync(Client(service)));

        Assert.Equal("Kayıt okunamadı; ses ya da video dosyası seçin.", error.Message);
    }

    [Fact]
    public async Task Transcribe_TooLarge_IsABusinessRuleWithTheServicesMessage()
    {
        var service = new FakeService(HttpStatusCode.RequestEntityTooLarge, """{"detail":"Kayıt en fazla 500 MB olabilir."}""");

        var error = await Assert.ThrowsAsync<BusinessRuleException>(() => TranscribeAsync(Client(service)));

        Assert.Equal("Kayıt en fazla 500 MB olabilir.", error.Message);
    }

    [Fact]
    public async Task Transcribe_BadRequestWithoutAMessage_UsesTheDefaultMessage()
    {
        // FastAPI's own validation error has a list in "detail", not a message for the person.
        var service = new FakeService(HttpStatusCode.BadRequest, """{"detail":[{"msg":"field required"}]}""");

        var error = await Assert.ThrowsAsync<BusinessRuleException>(() => TranscribeAsync(Client(service)));

        Assert.Equal("Kayıt okunamadı; ses ya da video dosyası seçin.", error.Message);
    }

    [Fact]
    public async Task Transcribe_NotInstalled_Is503WithTheServicesMessage()
    {
        var service = new FakeService(HttpStatusCode.ServiceUnavailable, """{"detail":"Ses kaydını metne çevirme bu ortamda açık değil."}""");

        var error = await Assert.ThrowsAsync<ServiceUnavailableException>(() => TranscribeAsync(Client(service)));

        Assert.Equal("Ses kaydını metne çevirme bu ortamda açık değil.", error.Message);
    }

    [Fact]
    public async Task Transcribe_ServerError_Is503WithAGeneralMessage()
    {
        var service = new FakeService(HttpStatusCode.InternalServerError, "Internal Server Error");

        var error = await Assert.ThrowsAsync<ServiceUnavailableException>(() => TranscribeAsync(Client(service)));

        Assert.Equal("Yapay zekâ servisi isteği işleyemedi. Biraz sonra tekrar deneyin.", error.Message);
    }

    [Fact]
    public async Task Transcribe_ServiceNotReachable_Is503()
    {
        var service = new FakeService(HttpStatusCode.OK, "", new HttpRequestException("connection refused"));

        var error = await Assert.ThrowsAsync<ServiceUnavailableException>(() => TranscribeAsync(Client(service)));

        Assert.Equal("Yapay zekâ servisine şu an ulaşılamıyor. Biraz sonra tekrar deneyin.", error.Message);
    }

    // ---- Health ----

    [Theory]
    [InlineData("""{"status":"ok","modelConfigured":true,"transcriptionAvailable":true}""", true, true)]
    [InlineData("""{"status":"ok","modelConfigured":true,"transcriptionAvailable":false}""", true, false)]
    [InlineData("""{"status":"ok","modelConfigured":false,"transcriptionAvailable":true}""", false, true)]
    [InlineData("""{"status":"ok","modelConfigured":true}""", true, false)] // a service from before F5
    public async Task Health_ReadsTheModelAndTheAudioPackage(string health, bool available, bool transcription)
    {
        var client = Client(new FakeService(HttpStatusCode.OK, health));

        Assert.Equal(available, await client.IsAvailableAsync(CancellationToken.None));
        Assert.Equal(transcription, await client.IsTranscriptionAvailableAsync(CancellationToken.None));
    }

    [Fact]
    public async Task Health_BothAnswersComeFromOneCall()
    {
        var service = new FakeService(HttpStatusCode.OK, """{"modelConfigured":true,"transcriptionAvailable":true}""");
        var client = Client(service);

        await client.IsAvailableAsync(CancellationToken.None);
        await client.IsTranscriptionAvailableAsync(CancellationToken.None);

        Assert.Equal("http://ai.test/health", Assert.Single(service.Requests).RequestUri!.ToString());
    }

    [Fact]
    public async Task Health_ServiceDown_IsOffAndDoesNotThrow()
    {
        var client = Client(new FakeService(HttpStatusCode.OK, "", new HttpRequestException("connection refused")));

        Assert.False(await client.IsAvailableAsync(CancellationToken.None));
        Assert.False(await client.IsTranscriptionAvailableAsync(CancellationToken.None));
    }

    [Fact]
    public async Task Health_NoServiceUrl_IsOffWithoutAnyCall()
    {
        var service = new FakeService(HttpStatusCode.OK, """{"modelConfigured":true,"transcriptionAvailable":true}""");
        var client = Client(service, url: null);

        Assert.False(await client.IsAvailableAsync(CancellationToken.None));
        Assert.False(await client.IsTranscriptionAvailableAsync(CancellationToken.None));
        Assert.Empty(service.Requests);
    }

    // ---- Template draft ----

    [Fact]
    public async Task DraftTemplate_SendsTheTextAndModelAndReadsTheTemplate()
    {
        var service = new FakeService(HttpStatusCode.OK, """
            {"name":"Depo projesi","description":null,
             "milestones":[{"key":"m1","name":"Keşif","description":null}],
             "workItems":[{"key":"w1","milestoneKey":"m1","title":"Depoyu gör","description":null,"priority":"High","requiresApproval":true}],
             "links":[],"warnings":["Kontrol edin."],
             "run":{"task":"template.from_text","promptVersion":"template/from_text.v1","modelName":"gemini-x","maskedCount":0},
             "usage":{"model":"gemini-x","inputTokens":10,"outputTokens":5}}
            """);

        var draft = await Client(service).DraftTemplateAsync(new TemplateAgentRequest("Önce depo görülür.", "gemini-x"), CancellationToken.None);

        Assert.Equal("v1/template/draft", service.Requests[0].RequestUri!.PathAndQuery.TrimStart('/'));
        var sent = System.Text.Json.JsonDocument.Parse(service.LastBody!).RootElement;
        Assert.Equal(("Önce depo görülür.", "gemini-x"), (sent.GetProperty("sourceText").GetString(), sent.GetProperty("model").GetString()));
        Assert.Equal(new TemplateAgentMilestone("m1", "Keşif", null), Assert.Single(draft.Milestones));
        Assert.Equal(new TemplateAgentWorkItem("w1", "m1", "Depoyu gör", null, "High", true), Assert.Single(draft.WorkItems));
        Assert.Equal(["Kontrol edin."], draft.Warnings);
        Assert.Equal(new AgentUsage("gemini-x", 10, 5, null), draft.Usage);
    }

    // ---- Bilgi bankası ----

    [Theory]
    [InlineData("""{"modelConfigured":true,"transcriptionAvailable":false,"knowledgeAvailable":true}""", true)]
    [InlineData("""{"modelConfigured":true,"transcriptionAvailable":false,"knowledgeAvailable":false}""", false)]
    [InlineData("""{"modelConfigured":true,"transcriptionAvailable":false}""", false)]
    public async Task IsKnowledgeAvailable_ReadsTheHealthAnswer(string health, bool expected)
    {
        var client = Client(new FakeService(HttpStatusCode.OK, health));

        Assert.Equal(expected, await client.IsKnowledgeAvailableAsync(CancellationToken.None));
    }

    [Fact]
    public async Task IndexKnowledgeDocument_SendsTheCompanyAndTextAndReadsTheCount()
    {
        var service = new FakeService(HttpStatusCode.OK, """{"chunkCount":4,"embeddingModel":"google/embeddinggemma-300m"}""");

        var result = await Client(service).IndexKnowledgeDocumentAsync(
            new KnowledgeAgentDocument(7, 12, "İzin", "Yıllık izin…"), CancellationToken.None);

        Assert.Equal("v1/knowledge/documents", service.Requests[0].RequestUri!.PathAndQuery.TrimStart('/'));
        var sent = System.Text.Json.JsonDocument.Parse(service.LastBody!).RootElement;
        Assert.Equal((7, 12, "İzin", "Yıllık izin…"), (
            sent.GetProperty("tenantId").GetInt32(), sent.GetProperty("documentId").GetInt32(),
            sent.GetProperty("title").GetString(), sent.GetProperty("text").GetString()));
        Assert.Equal(new KnowledgeAgentIndexResult(4, "google/embeddinggemma-300m"), result);
    }

    [Fact]
    public async Task RemoveKnowledgeDocument_DeletesTheCompanysDocument()
    {
        var service = new FakeService(HttpStatusCode.NoContent, "");

        await Client(service).RemoveKnowledgeDocumentAsync(7, 12, CancellationToken.None);

        Assert.Equal(HttpMethod.Delete, service.Requests[0].Method);
        Assert.Equal("v1/knowledge/tenants/7/documents/12", service.Requests[0].RequestUri!.PathAndQuery.TrimStart('/'));
    }

    [Fact]
    public async Task RemoveKnowledgeDocument_IndexDown_Is503WithTheServicesMessage()
    {
        var service = new FakeService(HttpStatusCode.ServiceUnavailable, """{"detail":"Dizine ulaşılamıyor."}""");

        var error = await Assert.ThrowsAsync<ServiceUnavailableException>(
            () => Client(service).RemoveKnowledgeDocumentAsync(7, 12, CancellationToken.None));

        Assert.Equal("Dizine ulaşılamıyor.", error.Message);
    }

    [Fact]
    public async Task AskKnowledge_SendsTheCompanyQuestionAndModelAndReadsTheSources()
    {
        var service = new FakeService(HttpStatusCode.OK, """
            {"found":true,"answer":"Portaldan.","warnings":["Dikkat."],
             "sources":[{"documentId":12,"chunkIndex":3,"text":"Yıllık izin portaldan istenir.","score":0.71}],
             "run":{"task":"knowledge.answer","promptVersion":"knowledge/answer.v1","modelName":"gemini-x","maskedCount":0},
             "usage":{"model":"gemini-x","inputTokens":300,"outputTokens":20}}
            """);

        var answer = await Client(service).AskKnowledgeAsync(new KnowledgeAgentQuestion(7, "İzin?", "gemini-x"), CancellationToken.None);

        Assert.Equal("v1/knowledge/ask", service.Requests[0].RequestUri!.PathAndQuery.TrimStart('/'));
        var sent = System.Text.Json.JsonDocument.Parse(service.LastBody!).RootElement;
        Assert.Equal((7, "İzin?", "gemini-x"), (
            sent.GetProperty("tenantId").GetInt32(), sent.GetProperty("question").GetString(), sent.GetProperty("model").GetString()));
        Assert.True(answer.Found);
        Assert.Equal("Portaldan.", answer.Answer);
        Assert.Equal(new KnowledgeAgentSource(12, 3, "Yıllık izin portaldan istenir.", 0.71), Assert.Single(answer.Sources));
        Assert.Equal(["Dikkat."], answer.Warnings);
        Assert.Equal("gemini-x", answer.ModelName);
        Assert.Equal(new AgentUsage("gemini-x", 300, 20, null), answer.Usage);
    }

    [Fact]
    public async Task AskKnowledge_NothingFound_HasNoRunOrUsage()
    {
        var service = new FakeService(HttpStatusCode.OK,
            """{"found":false,"answer":null,"sources":[],"warnings":[],"run":null,"usage":null}""");

        var answer = await Client(service).AskKnowledgeAsync(new KnowledgeAgentQuestion(7, "?"), CancellationToken.None);

        Assert.False(answer.Found);
        Assert.Empty(answer.Sources);
        Assert.Equal(string.Empty, answer.ModelName);
        Assert.Null(answer.Usage);
    }
}
