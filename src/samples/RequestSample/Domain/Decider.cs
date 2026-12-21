namespace RequestSample.Domain;

// The vocabulary of Specs/time-off.em.yaml. This sample carries no generator: the records and
// the guards below are written by hand, in the shape a generator derives from the spec.

public abstract record RequestCommand;
public sealed record SubmitRequest(Guid EmployeeId, DateOnly StartDate, DateOnly EndDate, string Reason) : RequestCommand;
public sealed record AssignReviewer(Guid RequestId, Guid ManagerId) : RequestCommand;
public sealed record ApproveRequest(Guid RequestId, Guid ManagerId) : RequestCommand;
public sealed record RejectRequest(Guid RequestId, Guid ManagerId, string Reason) : RequestCommand;

public abstract record RequestEvent;
public sealed record Created(Guid RequestId, Guid EmployeeId, DateOnly StartDate, DateOnly EndDate, string Reason, Guid CreatedBy, DateTimeOffset CreatedAt) : RequestEvent;
public sealed record ReviewerAssigned(Guid RequestId, Guid ManagerId, DateTimeOffset AssignedAt) : RequestEvent;
public sealed record Approved(Guid RequestId, Guid ApprovedBy, DateTimeOffset ApprovedAt) : RequestEvent;
public sealed record Rejected(Guid RequestId, string Reason, Guid RejectedBy, DateTimeOffset RejectedAt) : RequestEvent;

// Railway-oriented programming: a command ends in events or in exactly one named rejection.
public abstract record RequestError;

// Lifecycle rejections: named by `absent:` and `otherwise:` in the spec. The guard in Decide
// returns them, and nothing else does.
public sealed record RequestNotFound : RequestError;
public sealed record RequestAlreadySubmitted : RequestError;
public sealed record RequestNotPending : RequestError;
public sealed record RequestNotAwaitingReview : RequestError;

// Rejections of the bodies: guards on data.
public sealed record InvalidDateRange : RequestError;
public sealed record NotAssignedToYou : RequestError;

public static class Decider
{
    /// <summary>The body folds the data; the phase is the one the event's `enters:` declares.</summary>
    public static RequestState Evolve(RequestState state, RequestEvent @event) =>
        @event switch
        {
            // enters: pending
            Created e => state with
            {
                RequestId = e.RequestId,
                EmployeeId = e.EmployeeId,
                StartDate = e.StartDate,
                EndDate = e.EndDate,
                Reason = e.Reason,
                CreatedAt = e.CreatedAt,
                Phase = RequestPhase.Pending
            },
            // enters: awaiting_review
            ReviewerAssigned e => state with
            {
                ManagerId = e.ManagerId,
                Phase = RequestPhase.AwaitingReview
            },
            // enters: approved
            Approved e => state with
            {
                ApprovedAt = e.ApprovedAt,
                Phase = RequestPhase.Approved
            },
            // enters: rejected
            Rejected e => state with
            {
                RejectionReason = e.Reason,
                RejectedAt = e.RejectedAt,
                Phase = RequestPhase.Rejected
            },
            _ => throw new ArgumentOutOfRangeException(nameof(@event))
        };

    /// <summary>The guard, as the lifecycle declares it and in its fixed order: absent first,
    /// then the phase, then the body. Every position is listed for every command; a body runs
    /// only where its command's `during:` says the command is taken.</summary>
    public static OneOf<RequestEvent[], RequestError> Decide(
        RequestState state,
        RequestCommand command,
        DateTimeOffset now) =>
        command switch
        {
            // during: absent, otherwise: RequestAlreadySubmitted
            SubmitRequest c => state.Phase switch
            {
                RequestPhase.NotCreated => Submit(c, now),
                RequestPhase.Pending or RequestPhase.AwaitingReview or RequestPhase.Approved or RequestPhase.Rejected
                    => Refuse(new RequestAlreadySubmitted()),
                _ => throw new ArgumentOutOfRangeException(nameof(state))
            },

            // during: pending, otherwise: RequestNotPending
            AssignReviewer c => state.Phase switch
            {
                RequestPhase.NotCreated => Refuse(new RequestNotFound()),
                RequestPhase.Pending => Assign(c, now),
                RequestPhase.AwaitingReview or RequestPhase.Approved or RequestPhase.Rejected
                    => Refuse(new RequestNotPending()),
                _ => throw new ArgumentOutOfRangeException(nameof(state))
            },

            // during: awaiting_review, otherwise: RequestNotAwaitingReview
            ApproveRequest c => state.Phase switch
            {
                RequestPhase.NotCreated => Refuse(new RequestNotFound()),
                RequestPhase.AwaitingReview => Approve(state, c, now),
                RequestPhase.Pending or RequestPhase.Approved or RequestPhase.Rejected
                    => Refuse(new RequestNotAwaitingReview()),
                _ => throw new ArgumentOutOfRangeException(nameof(state))
            },

            // during: awaiting_review, otherwise: RequestNotAwaitingReview
            RejectRequest c => state.Phase switch
            {
                RequestPhase.NotCreated => Refuse(new RequestNotFound()),
                RequestPhase.AwaitingReview => Reject(state, c, now),
                RequestPhase.Pending or RequestPhase.Approved or RequestPhase.Rejected
                    => Refuse(new RequestNotAwaitingReview()),
                _ => throw new ArgumentOutOfRangeException(nameof(state))
            },

            _ => throw new ArgumentOutOfRangeException(nameof(command))
        };

    // --- the bodies: no guard on absent or on the phase is left in them ----------------------

    private static OneOf<RequestEvent[], RequestError> Submit(SubmitRequest c, DateTimeOffset now) =>
        c.StartDate >= c.EndDate
            ? new InvalidDateRange()
            : new RequestEvent[]
            {
                new Created(Guid.NewGuid(), c.EmployeeId, c.StartDate, c.EndDate, c.Reason, c.EmployeeId, now)
            };

    private static OneOf<RequestEvent[], RequestError> Assign(AssignReviewer c, DateTimeOffset now) =>
        new RequestEvent[] { new ReviewerAssigned(c.RequestId, c.ManagerId, now) };

    private static OneOf<RequestEvent[], RequestError> Approve(RequestState state, ApproveRequest c, DateTimeOffset now) =>
        state.ManagerId != c.ManagerId
            ? new NotAssignedToYou()
            : new RequestEvent[] { new Approved(c.RequestId, c.ManagerId, now) };

    private static OneOf<RequestEvent[], RequestError> Reject(RequestState state, RejectRequest c, DateTimeOffset now) =>
        state.ManagerId != c.ManagerId
            ? new NotAssignedToYou()
            : new RequestEvent[] { new Rejected(c.RequestId, c.Reason, c.ManagerId, now) };

    private static OneOf<RequestEvent[], RequestError> Refuse(RequestError rejection) => rejection;
}

public class OneOf<T1, T2>
{
    public required object Value { get; init; }
    public bool IsSuccess => Value is T1;
    public bool IsError => Value is T2;
    public T1? AsSuccess => Value is T1 ? (T1)Value : default;
    public T2? AsError => Value is T2 ? (T2)Value : default;

    public static implicit operator OneOf<T1, T2>(T1 value) => new() { Value = value! };
    public static implicit operator OneOf<T1, T2>(T2 error) => new() { Value = error! };
}

public static class ResultExt
{
    public static OneOf<T1, T2> Match<T1, T2>(
        this OneOf<T1, T2> result,
        Action<T1> onSuccess,
        Action<T2> onError)
    {
        if (result.IsSuccess)
            onSuccess(result.AsSuccess!);
        else
            onError(result.AsError!);
        return result;
    }
}
