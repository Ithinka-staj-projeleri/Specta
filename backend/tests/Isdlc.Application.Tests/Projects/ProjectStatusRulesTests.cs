using Isdlc.Application.Common;
using Isdlc.Application.Identity;
using Isdlc.Application.Projects;
using Isdlc.Domain.Identity;
using Isdlc.Domain.Projects;

namespace Isdlc.Application.Tests.Projects;

/// <summary>
/// Project status rules (no database): categories, which statuses take records, who may move a project.
/// Expectations: docs/work-items.md → 3.4 Projenin durumu, 3.5 Kayıt yazılabilen proje; docs/phase-8-plan.md → 17, 17a, 17b.
/// </summary>
public class ProjectStatusRulesTests
{
    private static readonly string[] Admins = ["Deniz Aydın"];

    private static readonly ProjectStatus[] AllStatuses = Enum.GetValues<ProjectStatus>();

    private static UserAccess As(params Permission[] permissions) => new(1, permissions.ToHashSet(), Admins);

    public static TheoryData<ProjectStatus, ProjectStatus> AllTransitions()
    {
        var data = new TheoryData<ProjectStatus, ProjectStatus>();
        foreach (var from in AllStatuses)
        {
            foreach (var to in AllStatuses)
            {
                data.Add(from, to);
            }
        }

        return data;
    }

    // --- Categories (karar 17a) ---

    [Theory]
    [InlineData(ProjectStatus.UnderReview, ProjectStatusCategory.Waiting)]
    [InlineData(ProjectStatus.Planned, ProjectStatusCategory.Planned)]
    [InlineData(ProjectStatus.Postponed, ProjectStatusCategory.Planned)]
    [InlineData(ProjectStatus.Active, ProjectStatusCategory.Started)]
    [InlineData(ProjectStatus.Closed, ProjectStatusCategory.Completed)]
    [InlineData(ProjectStatus.Rejected, ProjectStatusCategory.Canceled)]
    public void CategoryOf_EveryStatus_HasItsCategory(ProjectStatus status, ProjectStatusCategory expected) =>
        Assert.Equal(expected, ProjectStatusRules.CategoryOf(status));

    [Fact]
    public void CategoryOf_CoversEveryStatus() =>
        Assert.Equal(AllStatuses.Length, AllStatuses.Select(ProjectStatusRules.CategoryOf).Count());

    [Fact]
    public void ToDisplayName_EveryStatusHasATurkishName() =>
        Assert.All(AllStatuses, s => Assert.NotEqual(s.ToString(), s.ToDisplayName()));

    [Fact]
    public void InitialStatus_IsUnderReview() => Assert.Equal(ProjectStatus.UnderReview, ProjectStatusRules.InitialStatus);

    // --- Records (3.5) ---

    [Theory]
    [InlineData(ProjectStatus.UnderReview, true)]
    [InlineData(ProjectStatus.Planned, true)]
    [InlineData(ProjectStatus.Active, true)]
    [InlineData(ProjectStatus.Postponed, false)]
    [InlineData(ProjectStatus.Closed, false)]
    [InlineData(ProjectStatus.Rejected, false)]
    public void TakesRecords_OnlyOpenStatuses(ProjectStatus status, bool expected) =>
        Assert.Equal(expected, ProjectStatusRules.TakesRecords(status));

    // --- Status endpoint (karar 17b) ---

    [Theory]
    [InlineData(ProjectStatus.Rejected)]
    [InlineData(ProjectStatus.Postponed)]
    public void WhyNotOnStatusEndpoint_DecisionStatuses_GoThroughTheForm(ProjectStatus to) =>
        Assert.Equal(ProjectStatusRules.UseDecisionFormMessage, ProjectStatusRules.WhyNotOnStatusEndpoint(to));

    [Theory]
    [InlineData(ProjectStatus.UnderReview)]
    [InlineData(ProjectStatus.Planned)]
    [InlineData(ProjectStatus.Active)]
    [InlineData(ProjectStatus.Closed)]
    public void WhyNotOnStatusEndpoint_OtherStatuses_AreAllowed(ProjectStatus to) =>
        Assert.Null(ProjectStatusRules.WhyNotOnStatusEndpoint(to));

    // --- Permissions (karar 17b): every transition ---

    [Theory]
    [MemberData(nameof(AllTransitions))]
    public void PermissionFor_EveryTransition_MatchesTheContract(ProjectStatus from, ProjectStatus to)
    {
        Permission? expected =
            from == to ? null
            : from is ProjectStatus.Rejected or ProjectStatus.Postponed || to is ProjectStatus.Rejected or ProjectStatus.Postponed
                ? Permission.Approval
            : from == ProjectStatus.Closed || to == ProjectStatus.Closed ? Permission.ProjectManagement
            : null;

        Assert.Equal(expected, ProjectStatusRules.PermissionFor(from, to));
    }

    [Theory]
    [MemberData(nameof(AllTransitions))]
    public void WhyCannotChangeStatus_WithEveryPermission_IsAllowed(ProjectStatus from, ProjectStatus to) =>
        Assert.Null(ProjectStatusRules.WhyCannotChangeStatus(from, to, As(Enum.GetValues<Permission>())));

    [Theory]
    [MemberData(nameof(AllTransitions))]
    public void WhyCannotChangeStatus_WithoutPermissions_OnlyFreeTransitionsPass(ProjectStatus from, ProjectStatus to)
    {
        var reason = ProjectStatusRules.WhyCannotChangeStatus(from, to, As());

        Assert.Equal(ProjectStatusRules.PermissionFor(from, to) is null, reason is null);
    }

    [Theory]
    [InlineData(ProjectStatus.UnderReview, ProjectStatus.Planned)]
    [InlineData(ProjectStatus.Planned, ProjectStatus.Active)]
    [InlineData(ProjectStatus.Active, ProjectStatus.UnderReview)]
    public void WhyCannotChangeStatus_FreeTransitions_NeedNoPermission(ProjectStatus from, ProjectStatus to) =>
        Assert.Null(ProjectStatusRules.WhyCannotChangeStatus(from, to, As()));

    [Theory]
    [InlineData(ProjectStatus.Active, ProjectStatus.Closed)]
    [InlineData(ProjectStatus.Closed, ProjectStatus.Active)]
    public void WhyCannotChangeStatus_ClosingAndReopening_NeedProjectManagement(ProjectStatus from, ProjectStatus to)
    {
        Assert.Null(ProjectStatusRules.WhyCannotChangeStatus(from, to, As(Permission.ProjectManagement)));
        Assert.Equal(
            PermissionMessages.ForProjectStatus(Permission.ProjectManagement, from, to, Admins),
            ProjectStatusRules.WhyCannotChangeStatus(from, to, As(Permission.Approval, Permission.Analysis)));
    }

    [Theory]
    [InlineData(ProjectStatus.Postponed, ProjectStatus.Active)]
    [InlineData(ProjectStatus.Rejected, ProjectStatus.UnderReview)]
    [InlineData(ProjectStatus.Active, ProjectStatus.Postponed)]
    [InlineData(ProjectStatus.UnderReview, ProjectStatus.Rejected)]
    public void WhyCannotChangeStatus_DecisionsAndTakingBack_NeedApproval(ProjectStatus from, ProjectStatus to)
    {
        Assert.Null(ProjectStatusRules.WhyCannotChangeStatus(from, to, As(Permission.Approval)));
        Assert.Equal(
            PermissionMessages.ForProjectStatus(Permission.Approval, from, to, Admins),
            ProjectStatusRules.WhyCannotChangeStatus(from, to, As(Permission.ProjectManagement)));
    }

    [Fact]
    public void WhyCannotChangeStatus_Message_NamesBothStatusesThePermissionAndTheAdmins() =>
        Assert.Equal(
            $"Projeyi «{ProjectStatus.Active.ToDisplayName()}» durumundan «{ProjectStatus.Closed.ToDisplayName()}» durumuna " +
            $"almak için «{Permission.ProjectManagement.ToDisplayName()}» yetkisi gerekir. {PermissionMessages.AskAdmins(Admins)}",
            ProjectStatusRules.WhyCannotChangeStatus(ProjectStatus.Active, ProjectStatus.Closed, As()));

    // --- Resume ("Geri al") ---

    [Theory]
    [InlineData(ProjectStatus.Postponed, ProjectStatus.UnderReview)]
    [InlineData(ProjectStatus.Postponed, ProjectStatus.Planned)]
    [InlineData(ProjectStatus.Rejected, ProjectStatus.Active)]
    public void WhyCannotResume_FromHoldToAnOpenStatus_IsAllowed(ProjectStatus from, ProjectStatus to) =>
        Assert.Null(ProjectStatusRules.WhyCannotResume(from, to));

    [Theory]
    [InlineData(ProjectStatus.Active)]
    [InlineData(ProjectStatus.Closed)]
    public void WhyCannotResume_ProjectNotOnHold_IsRefused(ProjectStatus from) =>
        Assert.Equal(ProjectStatusRules.NotOnHoldMessage, ProjectStatusRules.WhyCannotResume(from, ProjectStatus.Active));

    [Theory]
    [InlineData(ProjectStatus.Closed)]
    [InlineData(ProjectStatus.Rejected)]
    [InlineData(ProjectStatus.Postponed)]
    public void WhyCannotResume_ToAStatusThatTakesNoRecords_IsRefused(ProjectStatus to) =>
        Assert.Equal(ProjectStatusRules.ResumeTargetMessage, ProjectStatusRules.WhyCannotResume(ProjectStatus.Postponed, to));
}
