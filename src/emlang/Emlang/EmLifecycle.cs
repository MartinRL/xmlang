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
}

/// <summary>The phase an event leads to: one value, several ("one of these, the body says
/// which"), or none (the phase stays as it is).</summary>
public record EmEventLifecycle(string Event, IReadOnlyList<string> Enters);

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

    /// <summary>The rejection that answers <paramref name="command"/> in <paramref name="position"/>;
    /// null where the command is taken, and where the document does not declare it.</summary>
    public string? Answer(string command, string position)
    {
        if (Find(command) is not { During: { } during } declared || during.Contains(position))
            return null;
        return position == AbsentPosition ? Absent : declared.Refusal(position);
    }

    /// <summary>True where <paramref name="command"/> is taken by declaration: the position is in its `during:`.</summary>
    public bool IsTaken(string command, string position) =>
        Find(command)?.During?.Contains(position) == true;

    /// <summary>One row of the command-by-position matrix: every position of the model, in
    /// order (`absent` first), with the rejection that answers there, or null where the
    /// command is taken. A guard is this row, read left to right.</summary>
    public IReadOnlyList<KeyValuePair<string, string?>> Row(string command) =>
        [.. Positions.Select(position => new KeyValuePair<string, string?>(position, Answer(command, position)))];

    /// <summary>The one phase <paramref name="event"/> leads to; null when it declares a list
    /// ("one of these, the body says which"), none (the phase stays), or is not written by the model.</summary>
    public string? Entered(string @event) =>
        Events.FirstOrDefault(e => e.Event == @event) is { Enters.Count: 1 } single ? single.Enters[0] : null;

    /// <summary>The phases of the model: its positions without `absent` and `present`.</summary>
    public IReadOnlyList<string> Phases() =>
        [.. Positions.Where(position => position is not (AbsentPosition or PresentPosition))];
}
