using Isdlc.Application.Automations;
using Isdlc.Domain.Automations;
using Isdlc.Domain.OpenIssues;
using Isdlc.Domain.Projects;

namespace Isdlc.Application.Tests.Automations;

public class AutomationRulesTests
{
    [Fact]
    public void Catalog_HasEveryKindOnceWithItsTexts()
    {
        Assert.Equal(Enum.GetValues<AutomationKind>(), AutomationRules.Catalog.Select(d => d.Kind).Order());
        Assert.All(AutomationRules.Catalog, d =>
        {
            Assert.False(string.IsNullOrWhiteSpace(d.Name));
            Assert.False(string.IsNullOrWhiteSpace(d.Trigger));
            Assert.NotEmpty(d.Does);
            Assert.NotEmpty(d.Never);
        });
    }

    [Theory]
    [InlineData(AutomationKind.RequestTriage, ProjectStatus.UnderReview, true)]
    [InlineData(AutomationKind.RequestTriage, ProjectStatus.Active, false)]
    [InlineData(AutomationKind.MeetingActions, ProjectStatus.Active, true)]
    [InlineData(AutomationKind.MeetingActions, ProjectStatus.Planned, true)]
    [InlineData(AutomationKind.MeetingActions, ProjectStatus.Closed, false)]
    [InlineData(AutomationKind.MeetingActions, ProjectStatus.Postponed, false)]
    public void CanRetry_WhileTheRecordStillWaits(AutomationKind kind, ProjectStatus status, bool expected) =>
        Assert.Equal(expected, AutomationRules.CanRetry(kind, status));

    [Fact]
    public void ReadWrite_RoundTripsTheResult()
    {
        var result = new RequestTriageResult(RequestTriageOutcome.Duplicate, "Aynı.", RequestType.Bug, 7);

        Assert.Equal(result, AutomationRules.Read<RequestTriageResult>(AutomationRules.Write(result)));
        Assert.Null(AutomationRules.Read<RequestTriageResult>(null));
    }

    // ---- Request triage ----

    [Theory]
    [InlineData("Bug", RequestType.Unsure, RequestType.Bug)]
    [InlineData("Feature", RequestType.Bug, RequestType.Feature)]
    [InlineData("Bug", RequestType.Bug, null)] // the type it has
    [InlineData("Unsure", RequestType.Bug, null)] // never suggested
    [InlineData("bug", RequestType.Unsure, null)] // the exact name only
    [InlineData("1", RequestType.Unsure, null)]
    [InlineData("Story", RequestType.Unsure, null)]
    [InlineData(null, RequestType.Unsure, null)]
    public void SuggestedType_OnlyAnotherRealType(string? value, RequestType current, RequestType? expected) =>
        Assert.Equal(expected, RequestTriageRules.SuggestedType(value, current));

    [Theory]
    [InlineData(AutomationRunStatus.Pending, null, false, null, true)]
    [InlineData(AutomationRunStatus.Failed, null, false, null, true)]
    [InlineData(AutomationRunStatus.Done, RequestTriageOutcome.Ready, false, null, false)] // nothing to say
    [InlineData(AutomationRunStatus.Done, RequestTriageOutcome.Ready, true, null, true)]
    [InlineData(AutomationRunStatus.Done, RequestTriageOutcome.MissingInfo, false, null, true)]
    [InlineData(AutomationRunStatus.Done, RequestTriageOutcome.Duplicate, false, null, true)]
    [InlineData(AutomationRunStatus.Done, RequestTriageOutcome.Duplicate, false, AutomationRunResolution.Dismissed, false)]
    [InlineData(AutomationRunStatus.Done, RequestTriageOutcome.Ready, true, AutomationRunResolution.Applied, false)]
    [InlineData(AutomationRunStatus.Done, null, false, null, false)] // decided before the run
    public void TriageIsShown_WhileThereIsSomethingToShowAndNobodyClosedIt(
        AutomationRunStatus status, RequestTriageOutcome? outcome, bool suggestsType, AutomationRunResolution? resolution,
        bool expected)
    {
        var run = new AutomationRun { Status = status, Resolution = resolution };
        var result = outcome is { } o ? new RequestTriageResult(o, "x", suggestsType ? RequestType.Bug : null, null) : null;

        Assert.Equal(expected, RequestTriageRules.IsShown(run, result));
    }

    [Theory]
    [InlineData("ready", RequestTriageOutcome.Ready)]
    [InlineData("missing_info", RequestTriageOutcome.MissingInfo)]
    [InlineData("duplicate", RequestTriageOutcome.Duplicate)]
    [InlineData("Ready", null)]
    [InlineData(null, null)]
    public void OutcomeOf_TheServiceNames(string? value, RequestTriageOutcome? expected) =>
        Assert.Equal(expected, RequestTriageRules.OutcomeOf(value));

    [Fact]
    public void NotificationFor_EachOutcome()
    {
        var project = new Project { Code = "21", Name = "Şoför ekranı" };

        Assert.Equal(
            "21 · Şoför ekranı: Asistan talep için bir bilgi istiyor: Kaç şoför?",
            RequestTriageRules.NotificationFor(
                new(RequestTriageOutcome.MissingInfo, "Kaç şoför?", null, null), project, null, null));
        Assert.Equal(
            "21 · Şoför ekranı: Asistana göre 9 · Fotoğraf talebiyle aynı işi istiyor olabilir.",
            RequestTriageRules.NotificationFor(new(RequestTriageOutcome.Duplicate, null, null, 3), project, "9", "Fotoğraf"));
        Assert.Equal(
            "21 · Şoför ekranı: Asistan talebin türünün Hata olmasını öneriyor.",
            RequestTriageRules.NotificationFor(new(RequestTriageOutcome.Ready, null, RequestType.Bug, null), project, null, null));
        Assert.Null(RequestTriageRules.NotificationFor(new(RequestTriageOutcome.Ready, null, null, null), project, null, null));
    }

    // ---- Meeting actions ----

    [Fact]
    public void NotesOf_JoinsTheFilledPartsUnderHeadings()
    {
        Assert.Equal(
            "Gündem:\n- Teslimat\n\nSonraki adımlar:\nRapor",
            MeetingActionsRules.NotesOf(" - Teslimat ", "  ", "Rapor"));
        Assert.Equal(string.Empty, MeetingActionsRules.NotesOf("", null, null));
    }

    [Theory]
    [InlineData(AutomationRunStatus.Pending, null, null, true)]
    [InlineData(AutomationRunStatus.Failed, null, null, true)]
    [InlineData(AutomationRunStatus.Done, MeetingActionState.Pending, null, true)]
    [InlineData(AutomationRunStatus.Done, MeetingActionState.Added, null, false)] // all decided
    [InlineData(AutomationRunStatus.Done, null, null, false)] // no suggestions
    [InlineData(AutomationRunStatus.Done, MeetingActionState.Pending, AutomationRunResolution.Dismissed, false)]
    public void MeetingIsShown_WhileASuggestionWaits(
        AutomationRunStatus status, MeetingActionState? state, AutomationRunResolution? resolution, bool expected)
    {
        var run = new AutomationRun { Status = status, Resolution = resolution };
        var result = new MeetingActionsResult();
        if (state is { } s)
        {
            result.Items.Add(new MeetingActionItem { Type = OpenIssueType.Action, Title = "Rapor", State = s });
        }

        Assert.Equal(expected, MeetingActionsRules.IsShown(run, result));
    }

    [Fact]
    public void MeetingSummary_CountsTheSuggestionsAndTheAdded()
    {
        var result = new MeetingActionsResult();
        Assert.Equal("Öneri yok", MeetingActionsRules.Summary(result));
        result.Items.Add(new MeetingActionItem { State = MeetingActionState.Added });
        result.Items.Add(new MeetingActionItem());
        Assert.Equal("2 öneri, 1 tanesi eklendi", MeetingActionsRules.Summary(result));
    }
}
