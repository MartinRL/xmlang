using System.Collections.Generic;
using System.Linq;

namespace Emlang.Predicates;

/// <summary>
/// What it takes for a state to EXERCISE a predicate (emlang-dialect.md, "What a predicate
/// means, and when it is checked"). An invariant that held of every state of a run and was
/// exercised by none has said nothing, and fails the run like a broken one. Exercised is
/// followed inward:
/// <list type="bullet">
/// <item>`all x in t [where w], p`: some element of `t` (that satisfies `w`) exercises `p`; an
/// optional has to be set;</item>
/// <item>`a implies b`: `a` is true and `b` is exercised;</item>
/// <item>`a and b`: both sides are exercised, by the same state (and the same element);</item>
/// <item>everything else (`any`, `or`, `not`, a comparison, `in`, `is`, a bool term): whenever
/// it is checked.</item>
/// </list>
/// The definition is evaluated by a generated test, on states. One consequence of it needs no
/// state and is found here: a conjunction of two implications whose premises exclude each
/// other is true of every state for which each half holds and is exercised by none, since no
/// state makes both premises true.
/// </summary>
public static class PredicateExercise
{
    /// <summary>Two implications that stand in one conjunction a state has to exercise as a
    /// whole, and whose premises are written as negations of each other.</summary>
    public sealed record Exclusion(ImpliesPredicate First, ImpliesPredicate Second);

    /// <summary>Every such pair of <paramref name="predicate"/>, at any depth the definition
    /// reaches: inside the body of an `all`, a side of an `and`, the conclusion of an
    /// `implies`. Empty for a predicate some state could exercise, as far as its text alone
    /// says: the check is syntactic and solves nothing (`x &gt; 0` and `x &lt; 0` are not found).</summary>
    public static IReadOnlyList<Exclusion> NeverExercised(Predicate predicate)
    {
        var found = new List<Exclusion>();
        Visit(predicate, found);
        return found;
    }

    private static void Visit(Predicate predicate, List<Exclusion> found)
    {
        switch (predicate)
        {
            case AndPredicate:
                var members = Conjuncts(predicate).ToList();
                var implications = members.OfType<ImpliesPredicate>().ToList();
                for (var i = 0; i < implications.Count; i++)
                    for (var j = i + 1; j < implications.Count; j++)
                        if (Excludes(implications[i].Premise, implications[j].Premise))
                            found.Add(new Exclusion(implications[i], implications[j]));
                foreach (var member in members)
                    Visit(member, found);
                break;
            case ImpliesPredicate implies:
                Visit(implies.Conclusion, found);
                break;
            case QuantifiedPredicate { Quantifier: Quantifier.All } all:
                Visit(all.Body, found);
                break;
        }
    }

    /// <summary>The members of a conjunction, however it is nested: `a and (b and c)` has three.</summary>
    private static IEnumerable<Predicate> Conjuncts(Predicate predicate) =>
        predicate is AndPredicate both ? Conjuncts(both.Left).Concat(Conjuncts(both.Right)) : [predicate];

    /// <summary>True when one predicate is written as the negation of the other: `p` and
    /// `not p`; a comparison and its complement (`a &lt;= b` and `a &gt; b`, also with the
    /// sides exchanged: `b &lt; a`); `t is set` and `t is none`; `a in t` and `a not in t`.
    /// No state makes both true.</summary>
    public static bool Excludes(Predicate a, Predicate b) => Negates(a, b) || Negates(b, a);

    private static bool Negates(Predicate a, Predicate b) => (a, b) switch
    {
        (_, NotPredicate not) when Same(a, not.Operand) => true,
        (ComparePredicate x, ComparePredicate y) =>
            (y.Operator == Complement(x.Operator) && Same(x.Left, y.Left) && Same(x.Right, y.Right))
            || (y.Operator == Exchanged(Complement(x.Operator)) && Same(x.Left, y.Right) && Same(x.Right, y.Left)),
        (IsPredicate { Is: Presence.Set } x, IsPredicate { Is: Presence.None } y) => Same(x.Subject, y.Subject),
        (MemberPredicate x, MemberPredicate y) => x.Negated != y.Negated && Same(x.Item, y.Item) && Same(x.In, y.In),
        _ => false,
    };

    private static Comparison Complement(Comparison comparison) => comparison switch
    {
        Comparison.Equal => Comparison.NotEqual,
        Comparison.NotEqual => Comparison.Equal,
        Comparison.Less => Comparison.GreaterOrEqual,
        Comparison.LessOrEqual => Comparison.Greater,
        Comparison.Greater => Comparison.LessOrEqual,
        _ => Comparison.Less,
    };

    /// <summary>The same comparison with its sides exchanged: `a &lt; b` is `b &gt; a`.</summary>
    private static Comparison Exchanged(Comparison comparison) => comparison switch
    {
        Comparison.Less => Comparison.Greater,
        Comparison.LessOrEqual => Comparison.GreaterOrEqual,
        Comparison.Greater => Comparison.Less,
        Comparison.GreaterOrEqual => Comparison.LessOrEqual,
        _ => comparison,
    };

    // A tree carries offsets and types; what is written is compared as it is written.
    private static bool Same(Predicate a, Predicate b) => PredicateText.Of(a) == PredicateText.Of(b);

    private static bool Same(Term a, Term b) => PredicateText.Of(a) == PredicateText.Of(b);
}
