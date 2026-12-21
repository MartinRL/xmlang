namespace RequestSample.Domain;

/// <summary>The positions of the Request decision model (Specs/time-off.em.yaml): NotCreated
/// is the spec's `absent`, the others are the cases of its `RequestPhase` enum.</summary>
public enum RequestPhase
{
    NotCreated,
    Pending,
    AwaitingReview,
    Approved,
    Rejected
}

/// <summary>The state element of the spec, prop for prop: a prop the spec types `T?` is
/// nullable here, and one it gives no default starts at the zero value of its type.</summary>
public record RequestState(
    Guid RequestId,
    Guid EmployeeId,
    DateOnly StartDate,
    DateOnly EndDate,
    string Reason,
    RequestPhase Phase,
    Guid? ManagerId = null,
    string? RejectionReason = null,
    DateTimeOffset? CreatedAt = null,
    DateTimeOffset? ApprovedAt = null,
    DateTimeOffset? RejectedAt = null)
{
    public static RequestState Initial => new(
        Guid.Empty, Guid.Empty, default, default, string.Empty, RequestPhase.NotCreated);
}

/// <summary>The invariants the spec declares on `s: Request`, written by hand in the shape a
/// generator derives from each `holds:`: one predicate per sentence, true in every position
/// its `during:` does not name, and never asked while the request is absent.</summary>
public static class RequestInvariants
{
    /// <summary>a request ends no earlier than it starts: `startDate &lt;= endDate`</summary>
    public static bool ARequestEndsNoEarlierThanItStarts(RequestState s) =>
        s.Phase == RequestPhase.NotCreated || s.StartDate <= s.EndDate;

    /// <summary>a request under review or decided has a reviewer
    /// (during: awaiting_review, approved, rejected): `managerId is set`</summary>
    public static bool ARequestUnderReviewOrDecidedHasAReviewer(RequestState s) =>
        s.Phase is not (RequestPhase.AwaitingReview or RequestPhase.Approved or RequestPhase.Rejected)
        || s.ManagerId is not null;

    /// <summary>The sentences of the invariants a state breaks; empty when it breaks none.</summary>
    public static IReadOnlyList<string> Broken(RequestState s) =>
    [
        .. new (string Sentence, bool Holds)[]
        {
            ("a request ends no earlier than it starts", ARequestEndsNoEarlierThanItStarts(s)),
            ("a request under review or decided has a reviewer", ARequestUnderReviewOrDecidedHasAReviewer(s)),
        }.Where(i => !i.Holds).Select(i => i.Sentence),
    ];
}
