namespace Isdlc.Domain.Requirements;

/// <summary>MoSCoW.</summary>
public enum RequirementPriority
{
    MustHave,
    ShouldHave,
    CouldHave,
    WontHave,
}

public enum RequirementStatus
{
    Draft,
    InReview,
    Approved,
    Cancelled,
}
