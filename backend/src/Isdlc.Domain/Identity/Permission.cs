namespace Isdlc.Domain.Identity;

/// <summary>
/// Yetki: a fixed, short list, the same in every company; a user can have any number of them, or none. Everything else in a
/// project (adding and editing work items, assignees, labels, attachments, risks, open issues…) is open to every user of the
/// company. Faz 8 · B9 kept three of Faz 7's six: Sales, Development and Testing became labels.
/// Contract: docs/work-items.md → Kim ne yapabilir.
/// </summary>
public enum Permission
{
    /// <summary>Opening a request (a project from a template too).</summary>
    Analysis,

    /// <summary>Adding, editing, ordering and deactivating milestones; waiting links; closing a project.</summary>
    ProjectManagement,

    /// <summary>Rejecting, postponing and taking back a request; completing a work item marked "Onay gerekir" and changing that mark.</summary>
    Approval,
}
