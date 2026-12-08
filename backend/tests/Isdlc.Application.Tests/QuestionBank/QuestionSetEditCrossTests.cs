using System.ComponentModel.DataAnnotations;
using Isdlc.Application.Common.Interfaces;
using Isdlc.Application.QuestionBank;
using Isdlc.Application.QuestionBank.Dtos;
using Isdlc.Application.Tests.Common;
using Isdlc.Application.Tests.Identity;
using Isdlc.Domain.Identity;
using Isdlc.Domain.Projects;
using Isdlc.Domain.Tenants;
using Isdlc.Infrastructure.Persistence;
using Microsoft.Extensions.DependencyInjection;

namespace Isdlc.Application.Tests.QuestionBank;

/// <summary>
/// Cross tests of Faz 8 · B6 (Baran's work, written by Erva): what an edit does to the forms people fill in. The rules
/// and the editing service themselves are in QuestionSetEditRulesTests and QuestionSetEditServiceTests. Every test opens
/// its own company with the three empty sets. Contract: docs/question-bank-api.md → B6-1 – B6-8a.
/// </summary>
[Collection("Database")]
public class QuestionSetEditCrossTests(DatabaseFixture database)
{
    private const string Risk = "risk-analysis";

    private sealed record Company(int TenantId, int AdminId);

    private async Task<Company> NewCompanyAsync()
    {
        int tenantId;
        await using (var scope = database.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<IsdlcDbContext>();
            var tenant = new Tenant
            {
                Code = $"capraz-{Guid.NewGuid():N}"[..20], Name = "Çapraz A.Ş.", IsActive = true, CreatedAt = DateTime.UtcNow,
            };
            db.Tenants.Add(tenant);
            await db.SaveChangesAsync();
            tenantId = tenant.Id;
        }

        await using (var scope = database.CreateScope(tenantId))
        {
            await scope.ServiceProvider.GetRequiredService<IQuestionSetDefaults>().AddMissingAsync(default);
            await scope.ServiceProvider.GetRequiredService<IsdlcDbContext>().SaveChangesAsync();
        }

        var admin = await TestUsers.CreateAsync(
            database, password: null, tenantId: tenantId, isTenantAdmin: true,
            permissions: [Permission.Analysis, Permission.ProjectManagement]);
        return new Company(tenantId, admin.Id);
    }

    private async Task<QuestionSetEditDto> EditAsync(Company company, Func<IQuestionSetEditService, Task<QuestionSetEditDto>> action)
    {
        await using var scope = database.CreateScope(company.TenantId);
        return await action(new QuestionSetEditService(
            scope.ServiceProvider.GetRequiredService<IApplicationDbContext>(),
            new TestUser(company.AdminId, company.TenantId, isTenantAdmin: true)));
    }

    private async Task<QuestionnaireDto> FormAsync(Company company, Func<IQuestionnaireService, Task<QuestionnaireDto>> action)
    {
        await using var scope = database.CreateScope(company.TenantId);
        return await action(new QuestionnaireService(
            scope.ServiceProvider.GetRequiredService<IApplicationDbContext>(), new TestUser(company.AdminId, company.TenantId)));
    }

    private Task<QuestionnaireDto> AnswerAsync(Company company, int projectId, string set, int questionId, int optionId) =>
        FormAsync(company, s => s.SaveAnswerAsync(projectId, set, questionId, new SaveAnswerDto { OptionId = optionId }, default));

    private static SaveQuestionDto Same(QuestionEditDto q) => new()
    {
        Subcategory = q.Subcategory, Section = q.Section, Group = q.Group, Topic = q.Topic, Text = q.Text,
        Requirement = q.Requirement, ExpectedInfo = q.ExpectedInfo, RiskDescription = q.RiskDescription,
        SuggestedAction = q.SuggestedAction, Reference = q.Reference, IsActive = q.IsActive,
    };

    // ---- B6-2: a question moved to another subcategory leaves the old forms, its answer stays ----

    [Fact]
    public async Task ChangedSubcategory_QuestionLeavesTheInternalForm_ItsAnswerIsKept()
    {
        var company = await NewCompanyAsync();
        var view = await EditAsync(company, s => s.AddQuestionAsync(Risk, new SaveQuestionDto { Text = "Bütçe belli mi?" }, default));
        var question = view.Questions[0];
        var projectId = await TestProjects.CreateAsync(database, tenantId: company.TenantId);
        var form = await AnswerAsync(company, projectId, Risk, question.Id, view.SharedOptions[0].Id);
        Assert.Single(form.Questions);

        view = await EditAsync(company, s => s.UpdateQuestionAsync(
            Risk, question.Id, Same(question) with { Subcategory = RequestSource.External }, default));

        Assert.Empty((await FormAsync(company, s => s.GetAsync(projectId, Risk, default))).Questions);
        Assert.Equal(1, Assert.Single(view.Questions).AnswerCount);
    }

    // ---- B6-3: a shared option's new label is what the forms show; its meaning stays ----

    [Fact]
    public async Task SharedOptionLabel_IsShownOnTheForms_WithTheSameMeaning()
    {
        var company = await NewCompanyAsync();
        var view = await EditAsync(company, s => s.AddQuestionAsync(Risk, new SaveQuestionDto { Text = "Veri taşınacak mı?" }, default));
        var option = view.SharedOptions[0];

        await EditAsync(company, s => s.UpdateSetAsync(Risk, new UpdateQuestionSetDto
        {
            SharedOptions = [new SharedOptionInputDto { Id = option.Id, Label = "Risk mevcut", RequiresNote = true }],
        }, default));
        var projectId = await TestProjects.CreateAsync(database, tenantId: company.TenantId);

        var shown = (await FormAsync(company, s => s.GetAsync(projectId, Risk, default))).Questions[0].Question.Options
            .Single(o => o.Id == option.Id);
        Assert.Equal(("Risk mevcut", true, option.Meaning, option.IsScored), (shown.Label, shown.RequiresNote, shown.Meaning, shown.IsScored));
    }

    // ---- B6-1, B10: every company has its own sets of the same codes ----

    [Fact]
    public async Task EditingOneCompanysSet_LeavesTheOtherCompanysSetOfTheSameCode()
    {
        var first = await NewCompanyAsync();
        var second = await NewCompanyAsync();
        var before = await EditAsync(second, s => s.GetAsync(Risk, default));
        var option = (await EditAsync(first, s => s.GetAsync(Risk, default))).SharedOptions[0];

        await EditAsync(first, s => s.AddQuestionAsync(Risk, new SaveQuestionDto { Text = "Yalnızca birinci şirkette" }, default));
        await EditAsync(first, s => s.UpdateSetAsync(Risk, new UpdateQuestionSetDto
        {
            SharedOptions = [new SharedOptionInputDto { Id = option.Id, Label = "Birinci şirketin adı" }],
        }, default));

        var after = await EditAsync(second, s => s.GetAsync(Risk, default));
        Assert.Empty(after.Questions);
        Assert.Equal(before.SharedOptions.Select(o => o.Label), after.SharedOptions.Select(o => o.Label));
        Assert.DoesNotContain(after.SharedOptions, o => o.Id == option.Id);
    }

    // ---- B6-2: numbers are never given twice ----

    [Fact]
    public async Task DeactivatedQuestion_KeepsItsNumber_TheNextQuestionTakesANewOne()
    {
        var company = await NewCompanyAsync();
        await EditAsync(company, s => s.AddQuestionAsync(Risk, new SaveQuestionDto { Text = "Bir" }, default));
        var view = await EditAsync(company, s => s.AddQuestionAsync(Risk, new SaveQuestionDto { Text = "İki" }, default));
        var second = view.Questions.Single(q => q.Text == "İki");
        await EditAsync(company, s => s.UpdateQuestionAsync(Risk, second.Id, Same(second) with { IsActive = false }, default));

        view = await EditAsync(company, s => s.AddQuestionAsync(Risk, new SaveQuestionDto { Text = "Üç" }, default));

        Assert.Equal([1, 2, 3], view.Questions.OrderBy(q => q.No).Select(q => q.No));
        Assert.Equal(["custom/001", "custom/002", "custom/003"], view.Questions.OrderBy(q => q.No).Select(q => q.Code));
        Assert.False(view.Questions.Single(q => q.No == 2).IsActive);
    }

    // ---- B6-8a: the limits the contract gives the fields ----

    public static TheoryData<object, string> InvalidDtos => new()
    {
        { new SaveQuestionDto { Text = "" }, nameof(SaveQuestionDto.Text) },
        { new SaveQuestionDto { Text = new string('a', 1001) }, nameof(SaveQuestionDto.Text) },
        { new SaveQuestionDto { Text = "Soru", Reference = new string('a', 1001) }, nameof(SaveQuestionDto.Reference) },
        { new SaveQuestionDto { Text = "Soru", ExpectedInfo = new string('a', 2001) }, nameof(SaveQuestionDto.ExpectedInfo) },
        { new SharedOptionInputDto { Id = 1, Label = "" }, nameof(SharedOptionInputDto.Label) },
    };

    [Theory]
    [MemberData(nameof(InvalidDtos))]
    public void Dto_OutsideTheContractsLimits_IsAFieldError(object dto, string field)
    {
        var results = new List<ValidationResult>();

        Assert.False(Validator.TryValidateObject(dto, new ValidationContext(dto), results, validateAllProperties: true));
        Assert.Contains(results, r => r.MemberNames.Contains(field));
    }
}
