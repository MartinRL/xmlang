using System;
using System.Collections.Generic;
using System.Linq;
using Emlang.Predicates;

namespace Emlang.Lean;

/// <summary>
/// A checked predicate of the dialect (emlang-dialect.md, "Invariants") as a Lean `Prop` over
/// the state of its decision model. One walk over the checked tree: every name is resolved
/// and every collection knows what it ranges over, so nothing is inferred here.
///
/// <code>
/// a implies b                  a → b
/// a or b, a and b, not a       a ∨ b, a ∧ b, ¬a
/// all x in t where w, p        ∀ x ∈ t, w → p                     a list
/// all x at i in t, p           ∀ (i : Nat) x, t[i]? = some x → p
/// all x in t, p                ∀ x, t = some x → p                an optional
/// all (k, v) in t, p           ∀ k v, (k, v) ∈ t → p              a map: an association list
/// any ...                      ∃ ..., ... ∧ p
/// a in t, a not in t           a ∈ t, a ∉ t                       a list
///                              a ∈ t.map Prod.fst                 the keys of a map
/// t is set, is none, is empty  t ≠ none, t = none, t = []
/// count(t)                     t.length
/// count(x in t where w)        (t.filter fun x => Decidable.decide (w)).length
/// f(a)                         f s a                              a derived prop: a parameter of the Prop
/// </code>
///
/// The phase of the model is an `Option` in Lean (`none` is the position `absent`), so a
/// comparison of `phase` with a case compares with `some` of it. `Decidable.decide` is written
/// in full: a model is free to call a function of its own `decide`, and a decider does.
/// </summary>
internal sealed class LeanPredicate
{
    private const int Loosest = 0, Implies = 1, Or = 2, And = 3, Unit = 4;

    private readonly string state;
    private readonly string? phaseEnum;
    private int fresh;

    private LeanPredicate(string state, string? phaseEnum)
    {
        this.state = state;
        this.phaseEnum = phaseEnum;
    }

    /// <summary>The predicate as a Lean term of type `Prop`. <paramref name="state"/> is the
    /// name the state is bound to; <paramref name="phaseEnum"/> the enum of the model's `phase`.</summary>
    public static string Of(Predicate predicate, string state, string? phaseEnum) =>
        new LeanPredicate(state, phaseEnum).Write(predicate, Loosest, tail: true);

    /// <summary>Every name a predicate binds: the state must be called something else.</summary>
    public static IEnumerable<string> Bound(Predicate predicate) => predicate switch
    {
        ImpliesPredicate p => Bound(p.Premise).Concat(Bound(p.Conclusion)),
        OrPredicate p => Bound(p.Left).Concat(Bound(p.Right)),
        AndPredicate p => Bound(p.Left).Concat(Bound(p.Right)),
        NotPredicate p => Bound(p.Operand),
        QuantifiedPredicate p => Names(p.Binder).Concat(p.Where is null ? [] : Bound(p.Where)).Concat(Bound(p.Body)),
        _ => PredicateWalk.Terms(predicate).SelectMany(term => term switch
        {
            CountWhereTerm count => new[] { count.Variable }.Concat(Bound(count.Where)),
            GroupTerm group => Bound(group.Predicate),
            _ => [],
        }),
    };

    private static IEnumerable<string> Names(Binder binder) => binder switch
    {
        ElementBinder element => element.Index is null ? [element.Name] : [element.Name, element.Index],
        EntryBinder entry => new[] { entry.Key, entry.Value }.OfType<string>(),
        _ => [],
    };

    /// <summary>A quantifier runs to the end of what it stands in, in Lean as in em, so one
    /// that does not stand last is written in parentheses.</summary>
    private string Write(Predicate predicate, int level, bool tail)
    {
        var own = predicate switch
        {
            ImpliesPredicate => Implies,
            OrPredicate => Or,
            AndPredicate => And,
            _ => Unit,
        };
        var grouped = own < level || (predicate is QuantifiedPredicate && !tail);
        var last = tail || grouped;
        var text = predicate switch
        {
            ImpliesPredicate p => $"{Write(p.Premise, Or, tail: false)} → {Write(p.Conclusion, Implies, last)}",
            OrPredicate p => $"{Write(p.Left, Or, tail: false)} ∨ {Write(p.Right, And, last)}",
            AndPredicate p => $"{Write(p.Left, And, tail: false)} ∧ {Write(p.Right, Unit, last)}",
            NotPredicate p => $"¬{Write(p.Operand, Unit, tail: false)}",
            QuantifiedPredicate p => Quantified(p),
            ComparePredicate p => Compare(p),
            MemberPredicate p => $"{Write(p.Item)} {(p.Negated ? "∉" : "∈")} {(p.Over == CollectionKind.Map ? Write(p.In) + ".map Prod.fst" : Write(p.In))}",
            IsPredicate { Is: Presence.Set } p => $"{Write(p.Subject)} ≠ none",
            IsPredicate { Is: Presence.None } p => $"{Write(p.Subject)} = none",
            IsPredicate p => $"{Write(p.Subject)} = []",
            TermPredicate p => $"{Write(p.Term)} = true",
            _ => throw new NotSupportedException($"a {predicate.GetType().Name} has no Lean form"),
        };
        return grouped ? $"({text})" : text;
    }

    private string Quantified(QuantifiedPredicate p)
    {
        var all = p.Quantifier == Quantifier.All;
        var source = Write(p.In);
        string binders, bound;
        switch (p.Over, p.Binder)
        {
            case (CollectionKind.List, ElementBinder { Index: null } element):
                binders = $"{LeanText.Name(element.Name)} ∈ {source}";
                bound = "";
                break;
            case (CollectionKind.List, ElementBinder { Index: { } index } element):
                binders = $"({LeanText.Name(index)} : Nat) {LeanText.Name(element.Name)}";
                bound = $"{source}[{LeanText.Name(index)}]? = some {LeanText.Name(element.Name)}";
                break;
            case (CollectionKind.Optional, ElementBinder { Index: null } element):
                binders = LeanText.Name(element.Name);
                bound = $"{source} = some {LeanText.Name(element.Name)}";
                break;
            case (CollectionKind.Map, EntryBinder entry):
                var (key, value) = (entry.Key is null ? Fresh("key") : LeanText.Name(entry.Key), entry.Value is null ? Fresh("value") : LeanText.Name(entry.Value));
                binders = $"{key} {value}";
                bound = $"({key}, {value}) ∈ {source}";
                break;
            default:
                throw new NotSupportedException($"`{p.Binder}` over a {p.Over.ToString().ToLowerInvariant()} has no Lean form");
        }

        // all: bound → where → body.   any: bound ∧ where ∧ body.
        var conditions = new List<string>();
        if (bound.Length > 0)
            conditions.Add(bound);
        if (p.Where is not null)
            conditions.Add(Write(p.Where, all ? Or : Unit, tail: false));
        var body = all ? Write(p.Body, Implies, tail: true) : Write(p.Body, conditions.Count > 0 ? Unit : Loosest, tail: true);
        var joined = string.Concat(conditions.Select(condition => condition + (all ? " → " : " ∧ "))) + body;
        return $"{(all ? "∀" : "∃")} {binders}, {joined}";
    }

    private string Compare(ComparePredicate p)
    {
        var (left, right) = (Write(p.Left), Write(p.Right));
        if (IsPhase(p.Left))
            right = $"some {right}";
        else if (IsPhase(p.Right))
            left = $"some {left}";
        var sign = p.Operator switch
        {
            Comparison.Equal => "=",
            Comparison.NotEqual => "≠",
            Comparison.Less => "<",
            Comparison.LessOrEqual => "≤",
            Comparison.Greater => ">",
            _ => "≥",
        };
        return $"{left} {sign} {right}";
    }

    private bool IsPhase(Term term) =>
        term is NameTerm { Kind: NameKind.Prop, Name: "phase", Type: EmEnumType named } && named.Name == phaseEnum;

    private string Fresh(string stem) => $"{stem}{++fresh}";

    private string Write(Term term) => term switch
    {
        LiteralTerm { Value: EmNumberLiteral number } => LeanText.Whole(number.Value) is { } whole
            ? number.Value < 0 ? $"({whole})" : whole
            : throw new NotSupportedException($"the number {number} is not whole: a decimal is read as an integer count of one unit"),
        LiteralTerm { Value: EmStringLiteral text } => LeanText.Quote(text.Value),
        LiteralTerm literal => literal.Value.ToString(),
        EnumCaseTerm enumCase => $"{LeanText.Name(enumCase.Enum)}.{LeanText.Name(enumCase.Case)}",
        NameTerm { Kind: NameKind.Prop } name => $"{state}.{LeanText.Name(name.Name)}",
        NameTerm { Kind: NameKind.Derived } name => $"{LeanText.Name(name.Name)} {state}",
        NameTerm { Kind: NameKind.Variable } name => LeanText.Name(name.Name),
        NameTerm name => throw new NotSupportedException($"the name `{name.Name}` is not resolved"),
        CallTerm { On: null } call => $"{LeanText.Name(call.Name)} {state}{string.Concat(call.Arguments.Select(argument => " " + Atom(argument)))}",
        CallTerm call => throw new NotSupportedException($"`{call}` is called on a term: an invariant reads the derived props of its own state"),
        FieldTerm field => $"{Atom(field.Of)}.{LeanText.Name(field.Field)}",
        CountTerm count => $"{Atom(count.Of)}.length",
        CountWhereTerm count => $"({Atom(count.In)}.filter fun {LeanText.Name(count.Variable)} => {Bool(count.Where)}).length",
        GroupTerm group => $"Decidable.decide ({Write(group.Predicate, Loosest, tail: true)})",
        _ => throw new NotSupportedException($"a {term.GetType().Name} has no Lean form"),
    };

    /// <summary>A term where Lean wants one word: an application is written in parentheses.</summary>
    private string Atom(Term term)
    {
        var text = Write(term);
        return term is CallTerm or GroupTerm or NameTerm { Kind: NameKind.Derived } ? $"({text})" : text;
    }

    /// <summary>The `where` of a count as a `Bool`: a bool term as it is, anything else decided.</summary>
    private string Bool(Predicate predicate) => predicate is TermPredicate term
        ? Write(term.Term)
        : $"Decidable.decide ({Write(predicate, Loosest, tail: true)})";
}
