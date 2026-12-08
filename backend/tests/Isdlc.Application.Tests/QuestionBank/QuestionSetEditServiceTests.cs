using Isdlc.Application.Common.Exceptions;
using Isdlc.Application.Common.Interfaces;
using Isdlc.Application.QuestionBank;
using Isdlc.Application.QuestionBank.Dtos;
using Isdlc.Application.Tests.Common;
using Isdlc.Application.Tests.Identity;
using Isdlc.Domain.Identity;
using Isdlc.Domain.Projects;
using Isdlc.Domain.Tenants;
using Isdlc.Infrastructure.Persistence;
using Isdlc.Infrastructure.QuestionBank;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Isdlc.Application.Tests.QuestionBank;

/// <summary>
/// Editing question sets on a real database (Faz 8 · B6). Each test opens its own company, so Ithinka's seed sets, which
/// other tests read, are never changed. Contract: docs/question-bank-api.md → B6-2 – B6-9.
/// </summary>
[Collection("Database")]
public class QuestionSetEditServiceTests(DatabaseFixture database)
{
    private const string Risk = "risk-analysis";

    private sealed record Company(int TenantId, int AdminId);

    /// <summary>A company with the three empty sets (or, seeded, a copy of the seed files) and its administrator.</summary>
    private async Task<Company> NewCompanyAsync(bool seeded = false)
    {
        int tenantId;
        await using (var scope = database.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<IsdlcDbContext>();
            var tenant = new Tenant
            {
                Code = $"soru-{Guid.NewGuid():N}"[..20], Name = "Soru A.Ş.", IsActive = true, CreatedAt = DateTime.UtcNow,
            };
            db.Tenants.Add(tenant);
            await db.SaveChangesAsync();
            tenantId = tenant.Id;
        }

        await using (var scope = database.CreateScope(tenantId))
        {
            if (seeded)
            {
                await scope.ServiceProvider.GetRequiredService<QuestionSetSeeder>().SeedAsync();
            }
            else
            {
                await scope.ServiceProvider.GetRequiredService<IQuestionSetDefaults>().AddMissingAsync(default);
                await scope.ServiceProvider.GetRequiredService<IsdlcDbContext>().SaveChangesAsync();
            }
        }

        var admin = await TestUsers.CreateAsync(
            database, password: null, tenantId: tenantId, isTenantAdmin: true,
            permissions: [Permission.Analysis, Permission.ProjectManagement]);
        return new Company(tenantId, admin.Id);
    }

    private async Task<T> EditAsync<T>(Company company, Func<IQuestionSetEditService, Task<T>> action, bool isTenantAdmin = true)
    {
        await using var scope = database.CreateScope(company.TenantId);
        var service = new QuestionSetEditService(
            scope.ServiceProvider.GetRequiredService<IApplicationDbContext>(),
            new TestUser(company.AdminId, company.TenantId, isTenantAdmin: isTenantAdmin));
        return await action(service);
    }

    private async Task<T> FormsAsync<T>(Company company, Func<IQuestionnaireService, Task<T>> action)
    {
        await using var scope = database.CreateScope(company.TenantId);
        var service = new QuestionnaireService(
            scope.ServiceProvider.GetRequiredService<IApplicationDbContext>(), new TestUser(company.AdminId, company.TenantId));
        return await action(service);
    }

    private static SaveQuestionDto Question(string text = "Kapsam belli mi?") => new() { Text = text };

    private static SaveQuestionDto Edited(QuestionEditDto question, bool? isActive = null) => new()
    {
        Text = question.Text,
        Section = question.Section,
        Subcategory = question.Subcategory,
        IsActive = isActive ?? question.IsActive,
    };

    // ---- Who ----

    [Fact]
    public async Task Edit_NotTenantAdmin_IsForbidden()
    {
        var company = await NewCompanyAsync();

        var error = await Assert.ThrowsAsync<ForbiddenException>(() =>
            EditAsync(company, s => s.GetAsync(Risk, default), isTenantAdmin: false));
        Assert.Equal("Bu işlem için şirket yöneticisi olmalısınız.", error.Message);
        await Assert.ThrowsAsync<ForbiddenException>(() =>
            EditAsync(company, s => s.AddQuestionAsync(Risk, Question(), default), isTenantAdmin: false));
    }

    [Fact]
    public async Task Edit_UnknownSet_IsNotFound()
    {
        var company = await NewCompanyAsync();

        var error = await Assert.ThrowsAsync<NotFoundException>(() => EditAsync(company, s => s.GetAsync("no-such-set", default)));
        Assert.Equal("Soru seti bulunamadı.", error.Message);
    }

    // ---- The view ----

    [Fact]
    public async Task Get_NewCompany_EmptySetWithSharedOptionsAndBands()
    {
        var company = await NewCompanyAsync();

        var risk = await EditAsync(company, s => s.GetAsync(Risk, default));

        Assert.Empty(risk.Questions);
        Assert.False(risk.IsCustomized);
        Assert.Equal(["risk-present", "uncertain", "no-risk", "not-applicable"], risk.SharedOptions.Select(o => o.Code));
        Assert.Equal(5, Assert.Single(risk.Bands).Ranges.Count);
    }

    // ---- Questions ----

    [Fact]
    public async Task AddQuestion_TakesTheNextNumberAndACustomKey()
    {
        var company = await NewCompanyAsync();

        await EditAsync(company, s => s.AddQuestionAsync(Risk, Question("Birinci?"), default));
        var view = await EditAsync(company, s => s.AddQuestionAsync(Risk, Question("İkinci?"), default));

        Assert.True(view.IsCustomized);
        Assert.Equal(
            [("custom/001", 1, 1, "Birinci?"), ("custom/002", 2, 2, "İkinci?")],
            view.Questions.Select(q => (q.Code, q.No, q.Order, q.Text)));
    }

    [Fact]
    public async Task AddQuestion_IsListedOnTheCompanysForms()
    {
        var company = await NewCompanyAsync();
        await EditAsync(company, s => s.AddQuestionAsync(Risk, new SaveQuestionDto { Text = "Bütçe belli mi?", Topic = "Bütçe" }, default));
        await EditAsync(company, s => s.AddQuestionAsync(Risk, new SaveQuestionDto
        {
            Text = "Yalnızca dış talepte?", Subcategory = RequestSource.External,
        }, default));
        var projectId = await TestProjects.CreateAsync(database, tenantId: company.TenantId);

        var form = await FormsAsync(company, s => s.GetAsync(projectId, Risk, default));

        var question = Assert.Single(form.Questions).Question;
        Assert.Equal(("Bütçe belli mi?", "Bütçe"), (question.Text, question.Topic));
        Assert.Equal(4, question.Options.Count); // the set's shared options
    }

    [Fact]
    public async Task AddQuestion_TopicOutsideRiskAnalysis_IsNotKept()
    {
        var company = await NewCompanyAsync();

        var view = await EditAsync(company, s => s.AddQuestionAsync(
            "request-analysis", new SaveQuestionDto { Text = "Hedef ne?", Topic = "Konu" }, default));

        Assert.Null(Assert.Single(view.Questions).Topic);
    }

    [Fact]
    public async Task UpdateQuestion_Deactivated_IsNoLongerListed_ButKept()
    {
        var company = await NewCompanyAsync();
        var question = (await EditAsync(company, s => s.AddQuestionAsync(Risk, Question(), default))).Questions[0];

        var view = await EditAsync(company, s => s.UpdateQuestionAsync(Risk, question.Id, Edited(question, isActive: false), default));
        var projectId = await TestProjects.CreateAsync(database, tenantId: company.TenantId);
        var form = await FormsAsync(company, s => s.GetAsync(projectId, Risk, default));

        Assert.False(Assert.Single(view.Questions).IsActive);
        Assert.Empty(form.Questions);
    }

    [Fact]
    public async Task Get_AnsweredQuestion_CountsTheAnswersOfTheQuestionAndTheOption()
    {
        var company = await NewCompanyAsync();
        var view = await EditAsync(company, s => s.AddQuestionAsync(Risk, Question(), default));
        var (question, noRisk) = (view.Questions[0], view.SharedOptions.Single(o => o.Code == "no-risk"));
        var projectId = await TestProjects.CreateAsync(database, tenantId: company.TenantId);
        await FormsAsync(company, s => s.SaveAnswerAsync(
            projectId, Risk, question.Id, new SaveAnswerDto { OptionId = noRisk.Id }, default));

        view = await EditAsync(company, s => s.GetAsync(Risk, default));

        Assert.Equal(1, view.Questions[0].AnswerCount);
        Assert.Equal([0, 0, 1, 0], view.SharedOptions.Select(o => o.AnswerCount));
    }

    [Fact]
    public async Task UpdateQuestion_QuestionOfAnotherSet_IsNotFound()
    {
        var company = await NewCompanyAsync();
        var question = (await EditAsync(company, s => s.AddQuestionAsync(Risk, Question(), default))).Questions[0];

        var error = await Assert.ThrowsAsync<NotFoundException>(() =>
            EditAsync(company, s => s.UpdateQuestionAsync("request-analysis", question.Id, Edited(question), default)));
        Assert.Equal("Soru bulunamadı.", error.Message);
    }

    [Fact]
    public async Task UpdateQuestion_AnotherCompanysQuestion_IsNotFound()
    {
        var owner = await NewCompanyAsync();
        var other = await NewCompanyAsync();
        var question = (await EditAsync(owner, s => s.AddQuestionAsync(Risk, Question(), default))).Questions[0];

        await Assert.ThrowsAsync<NotFoundException>(() =>
            EditAsync(other, s => s.UpdateQuestionAsync(Risk, question.Id, Edited(question), default)));
        Assert.Empty((await EditAsync(other, s => s.GetAsync(Risk, default))).Questions);
    }

    // ---- Order ----

    [Fact]
    public async Task Reorder_EveryQuestion_TakesTheNewOrder_NumbersStay()
    {
        var company = await NewCompanyAsync();
        await EditAsync(company, s => s.AddQuestionAsync(Risk, new SaveQuestionDto { Text = "A?" }, default));
        await EditAsync(company, s => s.AddQuestionAsync(Risk, new SaveQuestionDto { Text = "B?" }, default));
        var ids = (await EditAsync(company, s => s.AddQuestionAsync(Risk, new SaveQuestionDto { Text = "C?" }, default)))
            .Questions.Select(q => q.Id).ToList();

        var view = await EditAsync(company, s => s.ReorderAsync(
            Risk, new ReorderQuestionsDto { QuestionIds = [ids[2], ids[0], ids[1]] }, default));

        Assert.Equal([("C?", 3), ("A?", 1), ("B?", 2)], view.Questions.Select(q => (q.Text, q.No)));
    }

    [Fact]
    public async Task Reorder_MissingAQuestion_IsRefused()
    {
        var company = await NewCompanyAsync();
        await EditAsync(company, s => s.AddQuestionAsync(Risk, new SaveQuestionDto { Text = "A?" }, default));
        var ids = (await EditAsync(company, s => s.AddQuestionAsync(Risk, new SaveQuestionDto { Text = "B?" }, default)))
            .Questions.Select(q => q.Id).ToList();

        var error = await Assert.ThrowsAsync<BusinessRuleException>(() =>
            EditAsync(company, s => s.ReorderAsync(Risk, new ReorderQuestionsDto { QuestionIds = [ids[0]] }, default)));
        Assert.Equal("Sıra listesi setin bütün sorularını bir kez içermelidir.", error.Message);
    }

    // ---- Shared options and bands ----

    [Fact]
    public async Task UpdateSet_SharedOptionLabelsAndBands_MeaningsAndResultsStay()
    {
        var company = await NewCompanyAsync();
        var before = await EditAsync(company, s => s.GetAsync(Risk, default));
        var option = before.SharedOptions[0];

        var view = await EditAsync(company, s => s.UpdateSetAsync(Risk, new UpdateQuestionSetDto
        {
            SharedOptions = [new SharedOptionInputDto { Id = option.Id, Label = "Risk mevcut", RequiresNote = true }],
            Bands =
            [
                new BandInputDto
                {
                    Ranges = [new() { Min = 1, Max = 2 }, new() { Min = 3, Max = 3 }, new() { Min = 4, Max = 5 },
                        new() { Min = 6, Max = 8 }, new() { Min = 9, Max = 9 }],
                },
            ],
        }, default));

        var changed = view.SharedOptions[0];
        Assert.Equal(("Risk mevcut", true, option.Meaning, option.IsScored), (changed.Label, changed.RequiresNote, changed.Meaning, changed.IsScored));
        var ranges = Assert.Single(view.Bands).Ranges;
        Assert.Equal([(1, 2), (3, 3), (4, 5), (6, 8), (9, 9)], ranges.Select(r => (r.Min, r.Max)));
        Assert.Equal(before.Bands[0].Ranges.Select(r => (r.Result, r.Priority)), ranges.Select(r => (r.Result, r.Priority)));
    }

    [Fact]
    public async Task UpdateSet_BandsWithAGap_IsAFieldError_AndNothingChanges()
    {
        var company = await NewCompanyAsync();

        var error = await Assert.ThrowsAsync<FieldValidationException>(() => EditAsync(company, s => s.UpdateSetAsync(
            Risk, new UpdateQuestionSetDto
            {
                Bands = [new BandInputDto { Ranges = [new() { Min = 1, Max = 1 }, new() { Min = 3, Max = 3 },
                    new() { Min = 4, Max = 5 }, new() { Min = 6, Max = 8 }, new() { Min = 9, Max = 9 }] }],
            }, default)));

        Assert.Equal(["Aralıklar boşluksuz ve çakışmasız olmalıdır."], error.Errors["bands"]);
        Assert.False((await EditAsync(company, s => s.GetAsync(Risk, default))).IsCustomized);
    }

    [Fact]
    public async Task UpdateSet_OptionOfAnotherSet_IsAFieldError()
    {
        var company = await NewCompanyAsync();
        var other = (await EditAsync(company, s => s.GetAsync("request-analysis", default))).SharedOptions[0];

        var error = await Assert.ThrowsAsync<FieldValidationException>(() => EditAsync(company, s => s.UpdateSetAsync(
            Risk, new UpdateQuestionSetDto { SharedOptions = [new SharedOptionInputDto { Id = other.Id, Label = "x" }] }, default)));
        Assert.Equal(["Seçenek bu sette yok."], error.Errors["sharedOptions"]);
    }

    // ---- Seed copies (Ithinka) ----

    [Fact]
    public async Task Edit_SeededSet_IsCustomized_AndTheStartupSyncLeavesIt()
    {
        var company = await NewCompanyAsync(seeded: true);
        var question = (await EditAsync(company, s => s.GetAsync(Risk, default))).Questions[0];

        await EditAsync(company, s => s.UpdateQuestionAsync(Risk, question.Id, new SaveQuestionDto { Text = "Değişti?" }, default));
        await using (var scope = database.CreateScope(company.TenantId))
        {
            await scope.ServiceProvider.GetRequiredService<QuestionSetSeeder>().SeedAsync();
        }

        var view = await EditAsync(company, s => s.GetAsync(Risk, default));
        Assert.True(view.IsCustomized);
        Assert.Equal("Değişti?", view.Questions.Single(q => q.Id == question.Id).Text);
        // The seeded key does not change.
        Assert.Equal(question.Code, view.Questions.Single(q => q.Id == question.Id).Code);
    }
}
