using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace Emlang.Predicates;

// The predicate language of the dialect (emlang-dialect.md, "Invariants"): what `holds:` is
// written in. A predicate denotes a total function to a bool. The tree below is what the
// parser produces and what the checker returns with every term typed and every name
// resolved; an emitter walks the checked tree (to a C# expression, to a Lean Prop) by
// matching on these records. Nothing in it is specific to invariants: a name is a prop of the
// implicit root, a named root, a derived prop or a bound variable, so a predicate over
// `before`, `command`, `events` and `after` (a decision law) is the same tree with four roots.

/// <summary>A predicate. <see cref="Offset"/> is where it starts in the text it was parsed from.</summary>
public abstract record Predicate
{
    public int Offset { get; init; }

    public sealed override string ToString() => PredicateText.Of(this);
}

/// <summary>`a implies b`. Right-associative, binds loosest.</summary>
public sealed record ImpliesPredicate(Predicate Premise, Predicate Conclusion) : Predicate;

public sealed record OrPredicate(Predicate Left, Predicate Right) : Predicate;

/// <summary>`a and b`. A chain `a &lt;= b &lt; c` is parsed to the conjunction of its comparisons.</summary>
public sealed record AndPredicate(Predicate Left, Predicate Right) : Predicate;

public sealed record NotPredicate(Predicate Operand) : Predicate;

public enum Quantifier { All, Any }

/// <summary>What a quantifier, a membership test or a count ranges over, by the type of its
/// term: a list, an optional (a list of none or one), or a map (its entries; for `in`, its keys).</summary>
public enum CollectionKind { Unknown, List, Optional, Map }

/// <summary>`all x in t [where w], p` and `any x in t [where w], p`. Over nothing, `all` is
/// true and `any` is false. <see cref="Over"/> is set by the checker.</summary>
public sealed record QuantifiedPredicate(
    Quantifier Quantifier, Binder Binder, Term In, Predicate? Where, Predicate Body) : Predicate
{
    public CollectionKind Over { get; init; }
}

public abstract record Binder;

/// <summary>`x`, an element of a list or of an optional; `x at i` also binds its position in a list.</summary>
public sealed record ElementBinder(string Name, string? Index) : Binder;

/// <summary>`(k, v)`, the key and the value of a map entry; null where `_` is written.</summary>
public sealed record EntryBinder(string? Key, string? Value) : Binder;

public enum Comparison { Equal, NotEqual, Less, LessOrEqual, Greater, GreaterOrEqual }

public sealed record ComparePredicate(Term Left, Comparison Operator, Term Right) : Predicate;

/// <summary>`a in t` and `a not in t`: an element of a list, or a key of a map.
/// <see cref="Over"/> is set by the checker.</summary>
public sealed record MemberPredicate(Term Item, Term In, bool Negated) : Predicate
{
    public CollectionKind Over { get; init; }
}

public enum Presence { Set, None, Empty }

/// <summary>`t is set`, `t is none` (an optional), `t is empty` (a list or a map).</summary>
public sealed record IsPredicate(Term Subject, Presence Is) : Predicate;

/// <summary>A term of type bool standing as a predicate: `l.resolved`.</summary>
public sealed record TermPredicate(Term Term) : Predicate;

/// <summary>A term. <see cref="Type"/> is set by the checker; null on an unchecked tree and
/// on a term the checker could not type (the finding says why).</summary>
public abstract record Term
{
    public EmType? Type { get; init; }

    public int Offset { get; init; }

    public sealed override string ToString() => PredicateText.Of(this);
}

/// <summary>A number, `true`, `false` or a quoted string.</summary>
public sealed record LiteralTerm(EmLiteral Value) : Term;

/// <summary>A case of an enum. The parser reads a bare name; the checker makes it a case
/// when the other side of its comparison (or the collection of its `in`) is of that enum.</summary>
public sealed record EnumCaseTerm(string Enum, string Case) : Term;

public enum NameKind
{
    /// <summary>Not resolved: the tree is unchecked, or the checker reported the name.</summary>
    Unresolved,

    /// <summary>A prop of the implicit root: for an invariant, the state.</summary>
    Prop,

    /// <summary>A derived prop without parameters.</summary>
    Derived,

    /// <summary>A name a quantifier or a count binds.</summary>
    Variable,

    /// <summary>A named root of the scope (`before`, `command`, `events`, `after` for a
    /// decision law). An invariant has none.</summary>
    Root,
}

public sealed record NameTerm(string Name, NameKind Kind = NameKind.Unresolved) : Term;

/// <summary>`f(t1, ..., tn)`: a derived prop with parameters. <see cref="On"/> is the term it
/// is called on, null for a derived prop of the implicit root; the grammar of an invariant
/// never writes one, a law will (`after.totalScore(e.playerId)`).</summary>
public sealed record CallTerm(string Name, IReadOnlyList<Term> Arguments) : Term
{
    public Term? On { get; init; }
}

/// <summary>`x.f`: a field of a record.</summary>
public sealed record FieldTerm(Term Of, string Field) : Term;

/// <summary>`count(t)`: the length of a list or the number of entries of a map.</summary>
public sealed record CountTerm(Term Of) : Term
{
    public CollectionKind Over { get; init; }
}

/// <summary>`count(x in t where w)`: how many elements of a list satisfy `w`.</summary>
public sealed record CountWhereTerm(string Variable, Term In, Predicate Where) : Term;

/// <summary>`( predicate )` where a term is expected: a bool.</summary>
public sealed record GroupTerm(Predicate Predicate) : Term;

/// <summary>Walks over a predicate, for the questions a tool asks of it without emitting it:
/// which props it reads, which derived props it stands on.</summary>
public static class PredicateWalk
{
    /// <summary>Every term of the predicate, outermost first.</summary>
    public static IEnumerable<Term> Terms(Predicate predicate) => predicate switch
    {
        ImpliesPredicate p => Terms(p.Premise).Concat(Terms(p.Conclusion)),
        OrPredicate p => Terms(p.Left).Concat(Terms(p.Right)),
        AndPredicate p => Terms(p.Left).Concat(Terms(p.Right)),
        NotPredicate p => Terms(p.Operand),
        QuantifiedPredicate p => Terms(p.In).Concat(p.Where is null ? [] : Terms(p.Where)).Concat(Terms(p.Body)),
        ComparePredicate p => Terms(p.Left).Concat(Terms(p.Right)),
        MemberPredicate p => Terms(p.Item).Concat(Terms(p.In)),
        IsPredicate p => Terms(p.Subject),
        TermPredicate p => Terms(p.Term),
        _ => [],
    };

    public static IEnumerable<Term> Terms(Term term) => new[] { term }.Concat(term switch
    {
        CallTerm t => (t.On is null ? [] : Terms(t.On)).Concat(t.Arguments.SelectMany(Terms)),
        FieldTerm t => Terms(t.Of),
        CountTerm t => Terms(t.Of),
        CountWhereTerm t => Terms(t.In).Concat(Terms(t.Where)),
        GroupTerm t => Terms(t.Predicate),
        _ => [],
    });

    /// <summary>The props of the implicit root a checked predicate reads, each once, in the order first read.</summary>
    public static IReadOnlyList<string> Props(Predicate predicate) =>
        [.. Terms(predicate).OfType<NameTerm>().Where(n => n.Kind == NameKind.Prop).Select(n => n.Name).Distinct()];

    /// <summary>The derived props a checked predicate reads, each once, in the order first read.</summary>
    public static IReadOnlyList<string> Derived(Predicate predicate) =>
        [.. Terms(predicate).Select(t => t switch
        {
            NameTerm { Kind: NameKind.Derived } name => name.Name,
            CallTerm { On: null } call => call.Name,
            _ => null,
        }).OfType<string>().Distinct()];
}

/// <summary>A predicate as the grammar writes it, with no more parentheses than it needs.
/// Parsing the text gives the same tree again.</summary>
public static class PredicateText
{
    private const int Loosest = 0, ImpliesLevel = 1, OrLevel = 2, AndLevel = 3, UnitLevel = 4;

    public static string Of(Predicate predicate)
    {
        var text = new StringBuilder();
        Write(text, predicate, Loosest, tail: true);
        return text.ToString();
    }

    public static string Of(Term term)
    {
        var text = new StringBuilder();
        Write(text, term);
        return text.ToString();
    }

    /// <summary>The text of a predicate on one line: every run of white space outside a quoted
    /// string is one space, and none stands at either end. A predicate written over several
    /// lines of YAML (folded, or in a block scalar) is then the sentence its author wrote, and
    /// an offset into it is an offset a report can show.</summary>
    public static string OneLine(string text)
    {
        var line = new StringBuilder(text.Length);
        var quoted = false;
        var pending = false;
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (quoted)
            {
                line.Append(c);
                if (c == '\\' && i + 1 < text.Length)
                    line.Append(text[++i]);
                else if (c == '"')
                    quoted = false;
                continue;
            }

            if (char.IsWhiteSpace(c))
            {
                pending = line.Length > 0;
                continue;
            }

            if (pending)
                line.Append(' ');
            pending = false;
            quoted = c == '"';
            line.Append(c);
        }

        return line.ToString();
    }

    public static string Of(Comparison comparison) => comparison switch
    {
        Comparison.Equal => "==",
        Comparison.NotEqual => "!=",
        Comparison.Less => "<",
        Comparison.LessOrEqual => "<=",
        Comparison.Greater => ">",
        _ => ">=",
    };

    /// <summary>A quantifier's body runs to the end of the predicate or to the parenthesis it
    /// is in, so one that does not stand last (<paramref name="tail"/>) is written in parentheses.</summary>
    private static void Write(StringBuilder text, Predicate predicate, int level, bool tail)
    {
        var own = predicate switch
        {
            ImpliesPredicate => ImpliesLevel,
            OrPredicate => OrLevel,
            AndPredicate => AndLevel,
            _ => UnitLevel,
        };
        var grouped = own < level || (predicate is QuantifiedPredicate && !tail);
        if (grouped)
        {
            text.Append('(');
            tail = true;
        }

        switch (predicate)
        {
            case ImpliesPredicate p:
                Write(text, p.Premise, OrLevel, tail: false);
                text.Append(" implies ");
                Write(text, p.Conclusion, ImpliesLevel, tail);
                break;
            case OrPredicate p:
                Write(text, p.Left, OrLevel, tail: false);
                text.Append(" or ");
                Write(text, p.Right, AndLevel, tail);
                break;
            case AndPredicate p:
                Write(text, p.Left, AndLevel, tail: false);
                text.Append(" and ");
                Write(text, p.Right, UnitLevel, tail);
                break;
            case NotPredicate p:
                text.Append("not ");
                Write(text, p.Operand, UnitLevel, tail);
                break;
            case QuantifiedPredicate p:
                text.Append(p.Quantifier == Quantifier.All ? "all " : "any ");
                Write(text, p.Binder);
                text.Append(" in ");
                Write(text, p.In);
                if (p.Where is not null)
                {
                    text.Append(" where ");
                    Write(text, p.Where, Loosest, tail: false);
                }

                text.Append(", ");
                Write(text, p.Body, Loosest, tail: true);
                break;
            case ComparePredicate p:
                Write(text, p.Left);
                text.Append(' ').Append(Of(p.Operator)).Append(' ');
                Write(text, p.Right);
                break;
            case MemberPredicate p:
                Write(text, p.Item);
                text.Append(p.Negated ? " not in " : " in ");
                Write(text, p.In);
                break;
            case IsPredicate p:
                Write(text, p.Subject);
                text.Append(" is ").Append(p.Is.ToString().ToLowerInvariant());
                break;
            case TermPredicate p:
                Write(text, p.Term);
                break;
        }

        if (grouped)
            text.Append(')');
    }

    private static void Write(StringBuilder text, Binder binder)
    {
        switch (binder)
        {
            case ElementBinder { Index: null } element:
                text.Append(element.Name);
                break;
            case ElementBinder element:
                text.Append(element.Name).Append(" at ").Append(element.Index);
                break;
            case EntryBinder entry:
                text.Append('(').Append(entry.Key ?? "_").Append(", ").Append(entry.Value ?? "_").Append(')');
                break;
        }
    }

    private static void Write(StringBuilder text, Term term)
    {
        switch (term)
        {
            case LiteralTerm literal:
                text.Append(literal.Value);
                break;
            case EnumCaseTerm enumCase:
                text.Append(enumCase.Case);
                break;
            case NameTerm name:
                text.Append(name.Name);
                break;
            case CallTerm call:
                if (call.On is not null)
                {
                    Write(text, call.On);
                    text.Append('.');
                }

                text.Append(call.Name).Append('(');
                for (var i = 0; i < call.Arguments.Count; i++)
                {
                    if (i > 0)
                        text.Append(", ");
                    Write(text, call.Arguments[i]);
                }

                text.Append(')');
                break;
            case FieldTerm field:
                Write(text, field.Of);
                text.Append('.').Append(field.Field);
                break;
            case CountTerm count:
                text.Append("count(");
                Write(text, count.Of);
                text.Append(')');
                break;
            case CountWhereTerm count:
                text.Append("count(").Append(count.Variable).Append(" in ");
                Write(text, count.In);
                text.Append(" where ");
                Write(text, count.Where, Loosest, tail: false);
                text.Append(')');
                break;
            case GroupTerm group:
                text.Append('(');
                Write(text, group.Predicate, Loosest, tail: true);
                text.Append(')');
                break;
        }
    }
}
