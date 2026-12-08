using System.Text;
using Isdlc.Application.Agents;
using Isdlc.Application.Common.Exceptions;
using Isdlc.Application.Common.Interfaces;
using Isdlc.Application.Common.Models;
using Isdlc.Application.KnowledgeBase;
using Isdlc.Application.KnowledgeBase.Dtos;
using Isdlc.Application.Tests.Agents;
using Isdlc.Application.Tests.Common;
using Isdlc.Domain.Agents;
using Isdlc.Domain.KnowledgeBase;
using Isdlc.Domain.Tenants;
using Isdlc.Infrastructure.Storage;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Isdlc.Application.Tests.KnowledgeBase;

/// <summary>
/// The company's Bilgi Bankası with the AI service replaced by FakeAgentClient (no index, no model) and files in a
/// temporary folder. Ithinka has both AI switches on; Deneme A.Ş. has them off. Every test adds its own documents.
/// Contract: docs/knowledge-base.md.
/// </summary>
[Collection("Database")]
public sealed class KnowledgeBaseServiceTests(DatabaseFixture database) : IDisposable
{
    private const string LeaveText = "Yıllık izin talepleri en az iki hafta önce portaldan yapılır.";

    private readonly string _root = Path.Combine(Path.GetTempPath(), "isdlc-knowledge", Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    /// <summary>Runs the action as the user (Ithinka unless a company is given) with its own scope.</summary>
    private async Task<T> AsAsync<T>(
        FakeAgentClient agent,
        Func<IKnowledgeBaseService, Task<T>> action,
        string? email = TestProjects.Manager,
        bool isTenantAdmin = true,
        int tenantId = Tenant.IthinkaId)
    {
        var userId = email is null ? (int?)null : await TestProjects.UserIdAsync(database, email, tenantId);
        await using var scope = tenantId == Tenant.IthinkaId ? database.CreateScope() : database.CreateScope(tenantId);
        var service = new KnowledgeBaseService(
            scope.ServiceProvider.GetRequiredService<IApplicationDbContext>(),
            new LocalFileStorage(_root),
            new TestUser(userId, tenantId, isTenantAdmin),
            agent,
            TimeProvider.System);
        return await action(service);
    }

    private Task AsAsync(
        FakeAgentClient agent, Func<IKnowledgeBaseService, Task> action, string? email = TestProjects.Manager,
        bool isTenantAdmin = true, int tenantId = Tenant.IthinkaId) =>
        AsAsync(agent, async s =>
        {
            await action(s);
            return true;
        }, email, isTenantAdmin, tenantId);

    private static KnowledgeDocumentUpload File(string fileName, string text = LeaveText, string? title = null)
    {
        var bytes = Encoding.UTF8.GetBytes(text);
        return new KnowledgeDocumentUpload(fileName, bytes.Length, new MemoryStream(bytes), title);
    }

    private Task<KnowledgeDocumentDto> UploadAsync(FakeAgentClient agent, KnowledgeDocumentUpload upload) =>
        AsAsync(agent, s => s.UploadAsync(upload, CancellationToken.None));

    private async Task<KnowledgeDocument> LoadAsync(int id)
    {
        await using var scope = database.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<IApplicationDbContext>().KnowledgeDocuments
            .AsNoTracking().SingleAsync(x => x.Id == id);
    }

    private async Task<IReadOnlyList<KnowledgeDocumentDto>> ListAsync(int tenantId = Tenant.IthinkaId, string email = TestProjects.Developer) =>
        (await AsAsync(new FakeAgentClient(), s => s.ListAsync(new PageRequest { PageSize = 100 }, CancellationToken.None),
            email, isTenantAdmin: false, tenantId)).Items;

    // ---- Upload ----

    [Fact]
    public async Task Upload_CompanyAdministrator_SavesTheFileAndIndexesItsTextUnderTheCompany()
    {
        var agent = new FakeAgentClient();

        var document = await UploadAsync(agent, File("İzin Yönetmeliği.md"));

        Assert.Equal("İzin Yönetmeliği", document.Title);
        Assert.Equal("İzin Yönetmeliği.md", document.FileName);
        Assert.Equal(KnowledgeDocumentStatus.Indexed, document.Status);
        Assert.Equal(3, document.ChunkCount);
        Assert.Equal(LeaveText.Length, document.CharacterCount);
        Assert.False(document.Truncated);
        Assert.NotNull(document.IndexedAt);
        Assert.Equal(new KnowledgeAgentDocument(Tenant.IthinkaId, document.Id, "İzin Yönetmeliği", LeaveText),
            Assert.Single(agent.IndexedDocuments));
        Assert.Equal("test-embedding", (await LoadAsync(document.Id)).EmbeddingModel);
        Assert.Contains(await ListAsync(), d => d.Id == document.Id);

        var file = await AsAsync(agent, s => s.OpenAsync(document.Id, CancellationToken.None), TestProjects.Developer, false);
        using var reader = new StreamReader(file.Content);
        Assert.Equal(LeaveText, await reader.ReadToEndAsync());
        Assert.Equal("text/markdown", file.ContentType);
    }

    [Fact]
    public async Task Upload_TypedTitle_IsUsed()
    {
        var document = await UploadAsync(new FakeAgentClient(), File("x.txt", title: "  İK El Kitabı "));

        Assert.Equal("İK El Kitabı", document.Title);
    }

    [Fact]
    public async Task Upload_IsRecordedInTheCompanysAiUsageWithoutTokens()
    {
        var document = await UploadAsync(new FakeAgentClient(), File("kullanim.txt"));

        await using var scope = database.CreateScope();
        var usage = await scope.ServiceProvider.GetRequiredService<IApplicationDbContext>().AiUsages.AsNoTracking()
            .Where(u => u.Assistant == AiAssistant.KnowledgeIndex && u.CreatedAt >= document.CreatedAt)
            .OrderByDescending(u => u.Id).FirstAsync();
        Assert.True(usage.Succeeded);
        Assert.Equal("test-embedding", usage.Model);
        Assert.Null(usage.InputTokens);
    }

    [Theory]
    [InlineData(TestProjects.Analyst)]
    [InlineData(null)]
    public async Task Upload_NotACompanyAdministrator_IsForbiddenAndNothingIsIndexed(string? email)
    {
        var agent = new FakeAgentClient();

        await Assert.ThrowsAsync<ForbiddenException>(
            () => AsAsync(agent, s => s.UploadAsync(File("a.txt"), CancellationToken.None), email, isTenantAdmin: false));

        Assert.Empty(agent.IndexedDocuments);
    }

    [Theory]
    [InlineData("kapsam.pdf")]
    [InlineData("bos.txt")]
    public async Task Upload_FileRefused_IsAFieldErrorAndNothingIsSaved(string fileName)
    {
        var agent = new FakeAgentClient();
        var upload = fileName == "bos.txt" ? new KnowledgeDocumentUpload(fileName, 0, new MemoryStream(), null) : File(fileName);

        var error = await Assert.ThrowsAsync<FieldValidationException>(() => UploadAsync(agent, upload));

        Assert.Contains(KnowledgeBaseService.FileField, error.Errors.Keys);
        Assert.Empty(agent.IndexedDocuments);
        Assert.False(Directory.Exists(_root) && Directory.EnumerateFiles(_root, "*", SearchOption.AllDirectories).Any());
    }

    [Fact]
    public async Task Upload_NoTextInTheFile_Is400()
    {
        await Assert.ThrowsAsync<BusinessRuleException>(() => UploadAsync(new FakeAgentClient(), File("bos.md", "  \n ")));
    }

    [Fact]
    public async Task Upload_LongerThanTheIndexTakes_IndexesTheBeginning()
    {
        var agent = new FakeAgentClient();

        var document = await UploadAsync(agent, File("uzun.txt", new string('a', KnowledgeDocumentRules.MaxText + 50)));

        Assert.True(document.Truncated);
        Assert.Equal(KnowledgeDocumentRules.MaxText, agent.IndexedDocuments.Single().Text.Length);
    }

    [Fact]
    public async Task Upload_IndexFails_KeepsTheDocumentAsFailedAndReindexFixesIt()
    {
        var agent = new FakeAgentClient { KnowledgeFailure = new ServiceUnavailableException("Dizin kapalı.") };
        var title = $"Başarısız {Guid.NewGuid():N}";

        var error = await Assert.ThrowsAsync<ServiceUnavailableException>(() => UploadAsync(agent, File("a.txt", title: title)));

        Assert.Equal($"Dizin kapalı. {KnowledgeBaseService.NotIndexedMessage}", error.Message);
        var failed = (await ListAsync()).Single(d => d.Title == title);
        Assert.Equal(KnowledgeDocumentStatus.Failed, failed.Status);
        Assert.Equal(0, failed.ChunkCount);

        agent.KnowledgeFailure = null;
        var reindexed = await AsAsync(agent, s => s.ReindexAsync(failed.Id, CancellationToken.None));

        Assert.Equal(KnowledgeDocumentStatus.Indexed, reindexed.Status);
        Assert.Equal(3, reindexed.ChunkCount);
        Assert.Equal(LeaveText, agent.IndexedDocuments.Last().Text);
    }

    [Fact]
    public async Task Upload_KnowledgeBaseNotOnTheService_Is503()
    {
        var error = await Assert.ThrowsAsync<ServiceUnavailableException>(
            () => UploadAsync(new FakeAgentClient { IsKnowledgeAvailable = false }, File("a.txt")));

        Assert.Equal(KnowledgeBaseService.NotAvailableMessage, error.Message);
    }

    [Fact]
    public async Task Upload_CompanyWithAiOff_Is503AndNothingIsIndexed()
    {
        var agent = new FakeAgentClient();

        var error = await Assert.ThrowsAsync<ServiceUnavailableException>(() => AsAsync(
            agent, s => s.UploadAsync(File("a.txt"), CancellationToken.None), TestTenants.DenemeManager, true, database.DenemeId));

        Assert.Equal(CompanyAiRules.ClosedMessage, error.Message);
        Assert.Empty(agent.IndexedDocuments);
    }

    // ---- Remove, download, another company ----

    [Fact]
    public async Task Remove_TakesTheDocumentOutOfTheIndexAndTheListButKeepsTheRecord()
    {
        var agent = new FakeAgentClient();
        var document = await UploadAsync(agent, File("kaldir.txt"));

        await AsAsync(agent, s => s.RemoveAsync(document.Id, CancellationToken.None));

        Assert.Equal([(Tenant.IthinkaId, document.Id)], agent.RemovedDocuments);
        Assert.DoesNotContain(await ListAsync(), d => d.Id == document.Id);
        Assert.NotNull((await LoadAsync(document.Id)).RemovedAt);
        await Assert.ThrowsAsync<NotFoundException>(
            () => AsAsync(agent, s => s.OpenAsync(document.Id, CancellationToken.None)));
        await Assert.ThrowsAsync<NotFoundException>(
            () => AsAsync(agent, s => s.ReindexAsync(document.Id, CancellationToken.None)));
    }

    [Fact]
    public async Task Remove_IndexUnreachable_StillRemovesTheDocument()
    {
        var agent = new FakeAgentClient();
        var document = await UploadAsync(agent, File("kaldir2.txt"));
        agent.KnowledgeFailure = new ServiceUnavailableException("Dizin kapalı.");

        await AsAsync(agent, s => s.RemoveAsync(document.Id, CancellationToken.None));

        Assert.DoesNotContain(await ListAsync(), d => d.Id == document.Id);
    }

    [Fact]
    public async Task Remove_NotACompanyAdministrator_IsForbidden()
    {
        var agent = new FakeAgentClient();
        var document = await UploadAsync(agent, File("a.txt"));

        await Assert.ThrowsAsync<ForbiddenException>(() => AsAsync(
            agent, s => s.RemoveAsync(document.Id, CancellationToken.None), TestProjects.Analyst, isTenantAdmin: false));
    }

    [Fact]
    public async Task AnotherCompany_DoesNotSeeListDownloadOrRemoveTheDocument()
    {
        var agent = new FakeAgentClient();
        var document = await UploadAsync(agent, File("gizli.txt"));

        Assert.DoesNotContain(await ListAsync(database.DenemeId, TestTenants.DenemeDeveloper), d => d.Id == document.Id);
        await Assert.ThrowsAsync<NotFoundException>(() => AsAsync(
            agent, s => s.OpenAsync(document.Id, CancellationToken.None), TestTenants.DenemeDeveloper, false, database.DenemeId));
        await Assert.ThrowsAsync<NotFoundException>(() => AsAsync(
            agent, s => s.RemoveAsync(document.Id, CancellationToken.None), TestTenants.DenemeManager, true, database.DenemeId));
    }

    // ---- Ask ----

    [Fact]
    public async Task Ask_AnyoneInTheCompany_GetsTheAnswerWithItsDocumentsAndTheCompanyIsSent()
    {
        var agent = new FakeAgentClient();
        var document = await UploadAsync(agent, File("İzin.md"));
        agent.KnowledgeAnswer = new KnowledgeAgentAnswer(
            true, "İki hafta önce portaldan.", [new(document.Id, 0, LeaveText, 0.8)], ["Uyarı."], "gemini-test",
            new AgentUsage("gemini-test", 200, 30, null));

        var answer = await AsAsync(agent, s => s.AskAsync(new AskKnowledgeDto { Question = "  İzin ne zaman?  " }, CancellationToken.None),
            TestProjects.Developer, isTenantAdmin: false);

        Assert.True(answer.Found);
        Assert.Equal("İki hafta önce portaldan.", answer.Answer);
        Assert.Equal([new KnowledgeSourceDto(document.Id, "İzin", "İzin.md", LeaveText)], answer.Sources);
        Assert.Equal(["Uyarı."], answer.Warnings);
        Assert.Equal(new KnowledgeAgentQuestion(Tenant.IthinkaId, "İzin ne zaman?", agent.LastKnowledgeQuestion!.Model),
            agent.LastKnowledgeQuestion);
    }

    [Fact]
    public async Task Ask_AnswerOnlyFromARemovedDocument_IsNotShown()
    {
        var agent = new FakeAgentClient();
        var document = await UploadAsync(agent, File("eski.md"));
        await AsAsync(agent, s => s.RemoveAsync(document.Id, CancellationToken.None));
        agent.KnowledgeAnswer = new KnowledgeAgentAnswer(true, "Eski bilgi.", [new(document.Id, 0, LeaveText, 0.8)], [], "gemini-test");

        var answer = await AsAsync(agent, s => s.AskAsync(new AskKnowledgeDto { Question = "?" }, CancellationToken.None));

        Assert.False(answer.Found);
        Assert.Null(answer.Answer);
        Assert.Empty(answer.Sources);
    }

    [Fact]
    public async Task Ask_IsRecordedInTheCompanysAiUsage()
    {
        var developerId = await TestProjects.UserIdAsync(database, TestProjects.Developer);
        int Count(IApplicationDbContext db) =>
            db.AiUsages.AsNoTracking().Count(u => u.UserId == developerId && u.Assistant == AiAssistant.KnowledgeAnswer);
        int before;
        await using (var scope = database.CreateScope())
        {
            before = Count(scope.ServiceProvider.GetRequiredService<IApplicationDbContext>());
        }

        await AsAsync(new FakeAgentClient(), s => s.AskAsync(new AskKnowledgeDto { Question = "?" }, CancellationToken.None),
            TestProjects.Developer, isTenantAdmin: false);

        await using (var scope = database.CreateScope())
        {
            Assert.Equal(before + 1, Count(scope.ServiceProvider.GetRequiredService<IApplicationDbContext>()));
        }
    }

    [Fact]
    public async Task Ask_CompanyWithAiOff_Is503AndTheServiceIsNotCalled()
    {
        var agent = new FakeAgentClient();

        await Assert.ThrowsAsync<ServiceUnavailableException>(() => AsAsync(
            agent, s => s.AskAsync(new AskKnowledgeDto { Question = "?" }, CancellationToken.None),
            TestTenants.DenemeDeveloper, false, database.DenemeId));

        Assert.Null(agent.LastKnowledgeQuestion);
    }

    [Fact]
    public async Task Ask_NobodySignedIn_IsForbidden()
    {
        await Assert.ThrowsAsync<ForbiddenException>(() => AsAsync(
            new FakeAgentClient(), s => s.AskAsync(new AskKnowledgeDto { Question = "?" }, CancellationToken.None), null, false));
    }

    // ---- Status ----

    [Theory]
    [InlineData(true, true, true, true, true)]
    [InlineData(true, false, true, true, false)]
    [InlineData(false, true, false, false, false)]
    public async Task Status_SaysWhatThePageMayOffer(
        bool knowledgeAvailable, bool isTenantAdmin, bool available, bool ask, bool manage)
    {
        var status = await AsAsync(new FakeAgentClient { IsKnowledgeAvailable = knowledgeAvailable },
            s => s.GetStatusAsync(CancellationToken.None), TestProjects.Manager, isTenantAdmin);

        Assert.Equal(new KnowledgeBaseStatusDto(available, ask, manage), status);
    }

    [Fact]
    public async Task Status_CompanyWithAiOff_OffersNothing()
    {
        var status = await AsAsync(new FakeAgentClient(), s => s.GetStatusAsync(CancellationToken.None),
            TestTenants.DenemeManager, true, database.DenemeId);

        Assert.Equal(new KnowledgeBaseStatusDto(true, false, false), status);
    }
}
