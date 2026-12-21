using System.Collections.Generic;
using System.Linq;

namespace Emlang;

/// <summary>What one command declares about the lifecycle of its decision model: the
/// positions it is taken in (null when the document does not say), and what answers in the
/// other positions but `absent`: one rejection for all of them (<paramref name="Otherwise"/>),
/// or one per position (<paramref name="OtherwiseIn"/>, `otherwise:` written as a mapping).</summary>
public record EmCommandLifecycle(
    string Command,
    IReadOnlyList<string>? During,
    string? Otherwise,
    IReadOnlyDictionary<string, string>? OtherwiseIn = null)
{
    // Methods, not properties: the snapshot tests serialize data, never derivations.

    /// <summary>The rejection `otherwise:` names for <paramref name="position"/>; null when it names none.</summary>
    public string? Refusal(string position) =>
        OtherwiseIn is { } byPosition
            ? byPosition.TryGetValue(position, out var rejection) ? rejection : null
            : Otherwise;

    /// <summary>Every rejection `otherwise:` names, each once: with the `absent:` of the model
    /// they are the command's lifecycle rejections, which its guard returns and its body never does.</summary>
    public IReadOnlyList<string> Refusals() =>
        OtherwiseIn is { } byPosition ? [.. byPosition.Values.Distinct()] : Otherwise is null ? [] : [Otherwise];
}

/// <summary>The phase an event leads to: one value, several ("one of these, the body says
/// which"), or none (the phase stays as it is).</summary>
public record EmEventLifecycle(string Event, IReadOnlyList<string> Enters);

/// <summary>One cell of the command-by-position matrix: what a command is answered in one
/// position, by declaration. Three cases and no null: "taken here" and "nothing is declared
/// here" cannot be mistaken for each other.</summary>
public abstract record EmAnswer
{
    private EmAnswer()
    {
    }

    /// <summary>The command is taken there: the position is in its `during:`, and its body runs.</summary>
    public sealed record Taken : EmAnswer
    {
        public override string ToString() => "taken";
    }

    /// <summary>The lifecycle refuses the command there with <paramref name="Rejection"/>,
    /// before its body runs: the model's `absent:` in `absent`, the command's `otherwise:` elsewhere.</summary>
    public sealed record Refused(string Rejection) : EmAnswer
    {
        public override string ToString() => Rejection;
    }

    /// <summary>The document does not say: the command is none of the model's, or declares no
    /// `during:`, or the position is none of the model's, or the command is not taken there
    /// and no rejection is declared for the position (`em-lifecycle-missing`). A document
    /// that lints has no such cell.</summary>
    public sealed record Undeclared : EmAnswer
    {
        public override string ToString() => "?";
    }
}

/// <summary>The declared lifecycle of one decision model (emlang-dialect.md, "The lifecycle"):
/// its positions (`absent`, then its phase values, or `present` for a model without a `phase`
/// prop), the rejection that answers while it is absent, and what its commands and events
/// declare. A command is of the model its decision tests give; an event is of the model of the
/// command it follows in its slice.</summary>
public record EmLifecycle(
    string Model,
    IReadOnlyList<string> Positions,
    string? Absent,
    IReadOnlyList<EmCommandLifecycle> Commands,
    IReadOnlyList<EmEventLifecycle> Events)
{
    /// <summary>The model's query has matched no event. Reserved: never a phase value.</summary>
    public const string AbsentPosition = "absent";

    /// <summary>The one position, besides `absent`, of a model without a `phase` prop. Reserved.</summary>
    public const string PresentPosition = "present";

    public static IReadOnlyList<string> PositionsOf(IReadOnlyList<string> phases) =>
        phases.Count > 0 ? [AbsentPosition, .. phases] : [AbsentPosition, PresentPosition];

    // Methods, not properties: the snapshot tests serialize data, never derivations.
    public EmCommandLifecycle? Find(string command) => Commands.FirstOrDefault(c => c.Command == command);

    /// <summary>What <paramref name="command"/> is answered in <paramref name="position"/>, by
    /// declaration: it is taken, it is refused with a rejection, or the document does not say.</summary>
    public EmAnswer Answer(string command, string position)
    {
        if (Find(command) is not { During: { } during } declared || !Positions.Contains(position))
            return new EmAnswer.Undeclared();
        if (during.Contains(position))
            return new EmAnswer.Taken();
        return (position == AbsentPosition ? Absent : declared.Refusal(position)) is { } rejection
            ? new EmAnswer.Refused(rejection)
            : new EmAnswer.Undeclared();
    }

    /// <summary>True where <paramref name="command"/> is taken by declaration: the position is in its `during:`.</summary>
    public bool IsTaken(string command, string position) =>
        Find(command)?.During?.Contains(position) == true;

    /// <summary>One row of the command-by-position matrix: every position of the model, in
    /// order (`absent` first), with what the command is answered there. A guard is this row,
    /// read left to right.</summary>
    public IReadOnlyList<KeyValuePair<string, EmAnswer>> Row(string command) =>
        [.. Positions.Select(position => new KeyValuePair<string, EmAnswer>(position, Answer(command, position)))];

    /// <summary>The lifecycle rejections of <paramref name="command"/>: the model's `absent:`
    /// and every rejection the command's `otherwise:` names. The guard returns them and a
    /// body never does; they are no `x:` step of the command's slice.</summary>
    public IReadOnlyList<string> RejectionsOf(string command) =>
        [.. new[] { Absent }.OfType<string>().Concat(Find(command)?.Refusals() ?? []).Distinct()];

    /// <summary>The one phase <paramref name="event"/> leads to; null when it declares a list
    /// ("one of these, the body says which"), none (the phase stays), or is not written by the model.</summary>
    public string? Entered(string @event) =>
        Events.FirstOrDefault(e => e.Event == @event) is { Enters.Count: 1 } single ? single.Enters[0] : null;

    /// <summary>The phases of the model: its positions without `absent` and `present`.</summary>
    public IReadOnlyList<string> Phases() =>
        [.. Positions.Where(position => position is not (AbsentPosition or PresentPosition))];
}
