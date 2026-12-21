using System.Collections.Generic;
using System.Linq;
using Emlang.Predicates;

namespace Emlang;

/// <summary>A derived prop of a decision model (`derived:` on its state element): a function
/// of the state, and of arguments, whose body is hand-written and which a predicate may
/// read. The document declares its name and its type; Signature is null when the type as
/// written is not `T` or `T1, ..., Tn -> T` (`em-invariant-malformed`).</summary>
public sealed record EmDerived(string Name, EmSignature? Signature, int Line, int Column);

/// <summary>One predicate of an invariant: its text as written, and the checked tree (every
/// term typed, every name resolved). Predicate is null when the text does not parse.</summary>
public sealed record EmHolds(string Text, Predicate? Predicate, int Line, int Column);

/// <summary>An invariant of a decision model (`invariants:` on its state element), named by
/// its sentence. Holds is a conjunction whose members are reported one by one. During is the
/// `during:` as written: null means every position but `absent`.</summary>
public sealed record EmInvariant(
    string Sentence, IReadOnlyList<EmHolds> Holds, IReadOnlyList<string>? During, int Line, int Column)
{
    // Methods, not properties: the snapshot tests serialize data, never derivations.

    /// <summary>The positions it must hold in. Never `absent`.</summary>
    public IReadOnlyList<string> PositionsIn(EmLifecycle lifecycle) =>
        During ?? [.. lifecycle.Positions.Where(p => p != EmLifecycle.AbsentPosition)];

    /// <summary>The state props it reads: the free names of its predicates.</summary>
    public IReadOnlyList<string> Reads() =>
        [.. Holds.Select(h => h.Predicate).OfType<Predicate>().SelectMany(PredicateWalk.Props).Distinct()];

    /// <summary>The derived props it stands on. An invariant that reads one is independent of
    /// the body in its logic and not in its vocabulary: a report should count these.</summary>
    public IReadOnlyList<string> ReadsDerived() =>
        [.. Holds.Select(h => h.Predicate).OfType<Predicate>().SelectMany(PredicateWalk.Derived).Distinct()];
}

/// <summary>What a decision model declares beside its lifecycle: the enum that types its
/// `phase` prop (null for a model without phases), its derived props and its invariants.
/// Its typed props are the fields of its state element; its lifecycle is the
/// <see cref="EmLifecycle"/> of the same name.</summary>
public sealed record EmDecisionModel(
    string Name, string? PhaseEnum, IReadOnlyList<EmDerived> Derived, IReadOnlyList<EmInvariant> Invariants);
