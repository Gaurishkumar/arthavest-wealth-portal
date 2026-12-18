namespace WealthPortal.Domain.Applications;

public enum ApplicationStatus
{
    Draft,
    Submitted,
    UnderReview,
    InfoRequired,
    Approved,
    Rejected,
    Withdrawn,
}

public static class ApplicationStatusRules
{
    /// <summary>The whole state machine in one table. Anything not listed is illegal.</summary>
    private static readonly Dictionary<ApplicationStatus, ApplicationStatus[]> Allowed = new()
    {
        [ApplicationStatus.Draft] = [ApplicationStatus.Submitted, ApplicationStatus.Withdrawn],
        [ApplicationStatus.Submitted] = [ApplicationStatus.UnderReview, ApplicationStatus.Withdrawn],
        [ApplicationStatus.UnderReview] =
            [ApplicationStatus.InfoRequired, ApplicationStatus.Approved, ApplicationStatus.Rejected, ApplicationStatus.Withdrawn],
        [ApplicationStatus.InfoRequired] = [ApplicationStatus.Submitted, ApplicationStatus.Withdrawn],
        [ApplicationStatus.Approved] = [],
        [ApplicationStatus.Rejected] = [],
        [ApplicationStatus.Withdrawn] = [],
    };

    public static bool CanMoveTo(this ApplicationStatus from, ApplicationStatus to) => Allowed[from].Contains(to);

    public static bool IsFinal(this ApplicationStatus status) => Allowed[status].Length == 0;
}
