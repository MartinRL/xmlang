using System.Collections.Generic;
using System.Linq;

namespace Emlang.Predicates;

/// <summary>What a predicate may read. <see cref="Props"/> are the props of the implicit root
/// (for an invariant: the state), read by their bare names; <see cref="Derived"/> are the
/// declared derived props; <see cref="Roots"/> are named roots (none for an invariant; a
/// decision law would add `before`, `command`, `events` and `after`). A prop whose type is
/// null, or a derived prop whose signature is null, is declared and could not be typed: the
/// checker says nothing more about what is read through it.</summary>
public sealed class PredicateScope(
    EmTypes types,
    IReadOnlyDictionary<string, EmType?> props,
    IReadOnlyDictionary<string, EmSignature?> derived,
    IReadOnlyDictionary<string, EmType?>? roots = null)
{
    public EmTypes Types { get; } = types;

    public IReadOnlyDictionary<string, EmType?> Props { get; } = props;

    public IReadOnlyDictionary<string, EmSignature?> Derived { get; } = derived;

    public IReadOnlyDictionary<string, EmType?> Roots { get; } = roots ?? new Dictionary<string, EmType?>();

    /// <summary>What the implicit root is called in a message: "'Game'".</summary>
    public string Owner { get; init; } = "the state";
}

/// <summary>
/// The type checker of the predicate language (emlang-dialect.md, "Typing"). It returns the
/// tree with every term typed, every name resolved (a prop, a derived prop, a bound variable,
/// a root, or an enum case typed by the other side of its comparison) and every quantifier,
/// membership test and count told what it ranges over. Every form is defined on every state:
/// what would be partial (a field of an optional, an optional compared with a value) is
/// refused here, with the reason.
/// </summary>
public static class PredicateChecker
{
    public const string PastRefused =
        "the past is not in the predicate language: an invariant reads one state. If a rule is about what happened before, the state has to remember what the rule needs (who approved, on which total); then the rule is a plain predicate, and `decide` can enforce it too";

    public const string ContextRefused =
        "a predicate reads the state and nothing else: not the clock, not the acting user, not the context a decision is given. A rule that needs them is a rule about a decision, not about the state";

    public const string LawRootRefused =
        "is a root of a decision law (a predicate over `before`, `command`, `events` and `after`), and laws are not built yet: an invariant reads one state, and its props are written without a root";

    public const string AggregateRefused =
        "aggregates are not in the predicate language: that is the body written a second time, with its own rounding. A function goes into a derived prop (`derived:`), where it has a name and one body";

    public const string OptionalRefused =
        "an optional is not compared with a value: there is no null. Ask it `is set` or `is none`, or enter it with a quantifier (`all v in t, v == ...`, `any v in t, v == ...`)";

    /// <summary>Names that are no prop and that people reach for: each gets its reason.</summary>
    private static readonly Dictionary<string, string> RefusedNames = new()
    {
        ["now"] = ContextRefused, ["today"] = ContextRefused, ["clock"] = ContextRefused,
        ["context"] = ContextRefused, ["ctx"] = ContextRefused, ["user"] = ContextRefused, ["currentUser"] = ContextRefused,
        ["previous"] = PastRefused, ["prev"] = PastRefused, ["old"] = PastRefused, ["once"] = PastRefused,
        ["since"] = PastRefused, ["ever"] = PastRefused, ["always"] = PastRefused, ["eventually"] = PastRefused,
        ["until"] = PastRefused, ["was"] = PastRefused, ["history"] = PastRefused,
    };

    private static readonly HashSet<string> LawRoots = ["before", "command", "events", "after"];

    private static readonly HashSet<string> Aggregates =
        ["sum", "max", "min", "avg", "average", "round", "floor", "ceil", "ceiling", "abs", "total", "product", "mod", "div"];

    private static readonly EmType Bool = new EmScalarType(EmScalar.Bool);
    private static readonly EmType Int = new EmScalarType(EmScalar.Int);
    private static readonly EmType Decimal = new EmScalarType(EmScalar.Decimal);
    private static readonly EmType String = new EmScalarType(EmScalar.String);

    /// <summary>Checks a parsed predicate against a scope. The tree comes back typed as far as
    /// it could be; a term the checker could not type has a null type and one issue.</summary>
    public static Predicate Check(Predicate predicate, PredicateScope scope, out IReadOnlyList<PredicateIssue> issues)
    {
        var run = new Run(scope);
        var typed = run.Check(predicate);
        // A chain `a <= b < c` is two comparisons that share `b`: what is wrong with `b` is said once.
        issues = [.. run.Issues.Distinct()];
        return typed;
    }

    private enum Relation { None, Equality, Ordered, Structure }

    private sealed class Run(PredicateScope scope)
    {
        private readonly List<(string Name, EmType? Type)> variables = [];

        public List<PredicateIssue> Issues { get; } = [];

        private void Type(string message, int offset) => Issues.Add(new PredicateIssue(PredicateIssueKind.Type, message, offset));

        private void Refuse(string message, int offset) => Issues.Add(new PredicateIssue(PredicateIssueKind.Refused, message, offset));

        // --- predicates -----------------------------------------------------------------

        public Predicate Check(Predicate predicate)
        {
            switch (predicate)
            {
                case ImpliesPredicate p:
                    return p with { Premise = Check(p.Premise), Conclusion = Check(p.Conclusion) };
                case OrPredicate p:
                    return p with { Left = Check(p.Left), Right = Check(p.Right) };
                case AndPredicate p:
                    return p with { Left = Check(p.Left), Right = Check(p.Right) };
                case NotPredicate p:
                    return p with { Operand = Check(p.Operand) };
                case QuantifiedPredicate p:
                    return Quantified(p);
                case ComparePredicate p:
                    return Compare(p);
                case MemberPredicate p:
                    return Member(p);
                case IsPredicate p:
                    return Is(p);
                case TermPredicate p:
                    var term = Check(p.Term);
                    if (term.Type is not null && !IsBool(term.Type))
                        Type($"`{term}` is `{term.Type}`; a term that stands as a predicate is a `bool`", term.Offset);
                    return p with { Term = term };
                default:
                    return predicate;
            }
        }

        private Predicate Quantified(QuantifiedPredicate p)
        {
            var collection = Check(p.In);
            var kind = KindOf(collection.Type);
            if (collection.Type is not (null or EmUnknownType) && kind == CollectionKind.Unknown)
                Type($"a quantifier ranges over a list, an optional or a map; `{collection}` is `{collection.Type}`", collection.Offset);

            var bound = 0;
            switch (p.Binder)
            {
                case ElementBinder element:
                    if (kind == CollectionKind.Map)
                        Type($"`{collection}` is a map (`{collection.Type}`) and is entered with a key and a value: `{Word(p.Quantifier)} (k, v) in {collection}, ...`", collection.Offset);
                    if (element.Index is not null && kind == CollectionKind.Optional)
                        Type($"`at` binds the position in a list; `{collection}` is an optional (`{collection.Type}`)", collection.Offset);
                    bound += Bind(element.Name, ElementOf(collection.Type), p.Offset);
                    if (element.Index is not null)
                        bound += Bind(element.Index, Int, p.Offset);
                    break;
                case EntryBinder entry:
                    if (kind is CollectionKind.List or CollectionKind.Optional)
                        Type($"`(k, v)` enters a map; `{collection}` is `{collection.Type}` and binds one name: `{Word(p.Quantifier)} x in {collection}, ...`", collection.Offset);
                    var map = collection.Type as EmMapType;
                    if (entry.Key is not null)
                        bound += Bind(entry.Key, map?.Key, p.Offset);
                    if (entry.Value is not null)
                        bound += Bind(entry.Value, map?.Value, p.Offset);
                    break;
            }

            var where = p.Where is null ? null : Check(p.Where);
            var body = Check(p.Body);
            variables.RemoveRange(variables.Count - bound, bound);
            return p with { In = collection, Where = where, Body = body, Over = kind };
        }

        private static string Word(Quantifier quantifier) => quantifier == Quantifier.All ? "all" : "any";

        private Predicate Compare(ComparePredicate p)
        {
            var rawLeft = Check(p.Left, mayBeCase: true);
            var rawRight = Check(p.Right, mayBeCase: true);
            var left = AsCase(rawLeft, rawRight.Type, silent: rawRight is not NameTerm { Kind: NameKind.Unresolved } && rawRight.Type is null);
            var right = AsCase(rawRight, rawLeft.Type, silent: rawLeft is not NameTerm { Kind: NameKind.Unresolved } && rawLeft.Type is null);
            var result = p with { Left = left, Right = right };
            if (left.Type is not { } l || right.Type is not { } r)
                return result;

            var symbol = PredicateText.Of(p.Operator);
            if (l is EmOptionalType || r is EmOptionalType)
            {
                var optional = l is EmOptionalType ? left : right;
                Refuse($"`{left} {symbol} {right}`: `{optional}` is an optional (`{optional.Type}`); {OptionalRefused}", p.Offset);
                return result;
            }

            var ordering = p.Operator is not (Comparison.Equal or Comparison.NotEqual);
            switch (Related(l, r))
            {
                case Relation.None:
                    Type($"`{left} {symbol} {right}` compares `{l}` with `{r}`: both sides of a comparison are of one type", p.Offset);
                    break;
                case Relation.Structure:
                    Type($"`{left} {symbol} {right}` compares `{l}` values: `==` and `!=` compare scalars and enum cases; say what must hold of the fields or of the elements", p.Offset);
                    break;
                case Relation.Equality when ordering:
                    Type($"`{left} {symbol} {right}` orders `{l}` values: the four orders are for numbers, `DateTimeOffset` and `DateOnly`", p.Offset);
                    break;
            }

            return result;
        }

        private Predicate Member(MemberPredicate p)
        {
            var collection = Check(p.In);
            var kind = collection.Type switch
            {
                EmListType => CollectionKind.List,
                EmMapType => CollectionKind.Map,
                _ => CollectionKind.Unknown,
            };
            var expected = collection.Type switch
            {
                EmListType list => list.Of,
                EmMapType map => map.Key,
                _ => null,
            };
            if (collection.Type is not (null or EmUnknownType) && kind == CollectionKind.Unknown)
                Type(collection.Type is EmOptionalType
                    ? $"`in` asks a list for an element or a map for a key; `{collection}` is an optional (`{collection.Type}`): enter it with a quantifier (`any v in {collection}, v == ...`)"
                    : $"`in` asks a list for an element or a map for a key; `{collection}` is `{collection.Type}`", collection.Offset);

            var item = AsCase(Check(p.Item, mayBeCase: true), expected, silent: expected is null);
            if (item.Type is { } i && expected is { } e && Related(i, e) is Relation.None or Relation.Structure)
                Type(kind == CollectionKind.Map
                    ? $"`{item}` is `{i}`, and the keys of `{collection}` are `{e}`"
                    : $"`{item}` is `{i}`, and the elements of `{collection}` are `{e}`", p.Offset);
            return p with { Item = item, In = collection, Over = kind };
        }

        private Predicate Is(IsPredicate p)
        {
            var subject = Check(p.Subject);
            switch (subject.Type)
            {
                case null or EmUnknownType:
                    break;
                case EmOptionalType when p.Is is Presence.Set or Presence.None:
                case EmListType or EmMapType when p.Is is Presence.Empty:
                    break;
                case EmListType or EmMapType:
                    Type($"`is {Word(p.Is)}` asks an optional; `{subject}` is `{subject.Type}` and is asked `is empty`", subject.Offset);
                    break;
                case EmOptionalType:
                    Type($"`is empty` asks a list or a map; `{subject}` is an optional (`{subject.Type}`) and is asked `is none`", subject.Offset);
                    break;
                default:
                    Type(p.Is == Presence.Empty
                        ? $"`is empty` asks a list or a map; `{subject}` is `{subject.Type}`"
                        : $"`is {Word(p.Is)}` asks an optional; `{subject}` is `{subject.Type}`, which always has a value", subject.Offset);
                    break;
            }

            return p with { Subject = subject };
        }

        private static string Word(Presence presence) => presence.ToString().ToLowerInvariant();

        // --- terms ----------------------------------------------------------------------

        /// <summary>With <paramref name="mayBeCase"/>, a bare name that is nothing in scope is
        /// returned unresolved and unreported: the caller knows the type it stands against.</summary>
        private Term Check(Term term, bool mayBeCase = false)
        {
            switch (term)
            {
                case LiteralTerm literal:
                    return literal with
                    {
                        Type = literal.Value switch
                        {
                            EmNumberLiteral number => number.IsInteger ? Int : Decimal,
                            EmBoolLiteral => Bool,
                            EmStringLiteral => String,
                            _ => null,
                        },
                    };
                case EnumCaseTerm enumCase:
                    return enumCase with { Type = new EmEnumType(enumCase.Enum) };
                case NameTerm name:
                    return Name(name, mayBeCase);
                case CallTerm call:
                    return Call(call);
                case FieldTerm field:
                    return Field(field);
                case CountTerm count:
                    var counted = Check(count.Of);
                    var kind = counted.Type switch
                    {
                        EmListType => CollectionKind.List,
                        EmMapType => CollectionKind.Map,
                        _ => CollectionKind.Unknown,
                    };
                    if (counted.Type is not (null or EmUnknownType) && kind == CollectionKind.Unknown)
                        Type($"`count` counts the elements of a list or the entries of a map; `{counted}` is `{counted.Type}`", counted.Offset);
                    return count with { Of = counted, Over = kind, Type = Int };
                case CountWhereTerm count:
                    var collection = Check(count.In);
                    if (collection.Type is not (null or EmUnknownType or EmListType))
                        Type($"`count(x in t where ...)` counts the elements of a list; `{collection}` is `{collection.Type}`", collection.Offset);
                    var bound = Bind(count.Variable, (collection.Type as EmListType)?.Of, count.Offset);
                    var where = Check(count.Where);
                    variables.RemoveRange(variables.Count - bound, bound);
                    return count with { In = collection, Where = where, Type = Int };
                case GroupTerm group:
                    return group with { Predicate = Check(group.Predicate), Type = Bool };
                default:
                    return term;
            }
        }

        private Term Name(NameTerm name, bool mayBeCase)
        {
            for (var i = variables.Count - 1; i >= 0; i--)
                if (variables[i].Name == name.Name)
                    return name with { Kind = NameKind.Variable, Type = variables[i].Type };
            if (scope.Props.TryGetValue(name.Name, out var prop))
                return name with { Kind = NameKind.Prop, Type = prop };
            if (scope.Derived.TryGetValue(name.Name, out var signature))
            {
                if (signature is { Parameters.Count: > 0 })
                    Type($"derived prop '{name.Name}' takes {Count(signature.Parameters.Count, "argument")} (`{signature}`) and is written `{name.Name}(...)`", name.Offset);
                return name with { Kind = NameKind.Derived, Type = signature?.Result };
            }

            if (scope.Roots.TryGetValue(name.Name, out var root))
                return name with { Kind = NameKind.Root, Type = root };
            if (!mayBeCase)
                Unknown(name);
            return name;
        }

        private void Unknown(NameTerm name)
        {
            if (LawRoots.Contains(name.Name))
            {
                Refuse($"`{name.Name}` {LawRootRefused}", name.Offset);
                return;
            }

            if (RefusedNames.TryGetValue(name.Name, out var reason))
            {
                Refuse($"`{name.Name}`: {reason}", name.Offset);
                return;
            }

            var enums = scope.Types.Enums.Where(e => e.Cases.Contains(name.Name)).Select(e => e.Name).ToList();
            Type(enums.Count > 0
                ? $"'{name.Name}' is a case of {string.Join(" and of ", enums)} and stands where nothing types it: an enum case is typed by the other side of its comparison (`phase == {name.Name}`) or by the collection of its `in`"
                : $"'{name.Name}' is no prop of {scope.Owner}, no derived prop and no bound name", name.Offset);
        }

        /// <summary>A bare name that is nothing in scope is a case of the enum it stands against.</summary>
        private Term AsCase(Term term, EmType? against, bool silent)
        {
            if (term is not NameTerm { Kind: NameKind.Unresolved } name)
                return term;
            if (against is EmEnumType named && scope.Types.Enum(named.Name) is { } declared)
            {
                if (declared.Cases.Contains(name.Name))
                    return new EnumCaseTerm(named.Name, name.Name) { Offset = name.Offset, Type = named };
                if (LawRoots.Contains(name.Name) || RefusedNames.ContainsKey(name.Name))
                    Unknown(name);
                else
                    Type($"'{name.Name}' is no case of {named.Name} ({string.Join(", ", declared.Cases)}), and no prop, derived prop or bound name", name.Offset);
                return term;
            }

            if (!silent)
                Unknown(name);
            return term;
        }

        private Term Call(CallTerm call)
        {
            if (!scope.Derived.TryGetValue(call.Name, out var signature))
            {
                if (Aggregates.Contains(call.Name))
                    Refuse($"`{call.Name}(...)`: {AggregateRefused}", call.Offset);
                else if (scope.Props.ContainsKey(call.Name) || variables.Any(v => v.Name == call.Name))
                    Type($"'{call.Name}' is not a function: only a derived prop takes arguments", call.Offset);
                else
                    Type($"'{call.Name}' is no derived prop of {scope.Owner}: the only functions a predicate may call are the ones declared under `derived:`", call.Offset);
                return call with { Arguments = [.. call.Arguments.Select(a => Check(a))] };
            }

            var arguments = call.Arguments.Select(a => Check(a, mayBeCase: true)).ToList();
            if (signature is null)
                return call with { Arguments = arguments };
            if (signature.Parameters.Count == 0)
            {
                Type($"derived prop '{call.Name}' takes no argument and is written without parentheses", call.Offset);
            }
            else if (signature.Parameters.Count != arguments.Count)
            {
                Type($"derived prop '{call.Name}' takes {Count(signature.Parameters.Count, "argument")} (`{signature}`), and {arguments.Count} {(arguments.Count == 1 ? "is" : "are")} given", call.Offset);
            }
            else
            {
                for (var i = 0; i < arguments.Count; i++)
                {
                    var parameter = signature.Parameters[i];
                    arguments[i] = AsCase(arguments[i], parameter, silent: false);
                    if (arguments[i].Type is { } given && Related(given, parameter) is Relation.None or Relation.Structure && !Same(given, parameter))
                        Type($"argument {i + 1} of '{call.Name}' is `{given}`, and `{parameter}` is declared (`{signature}`)", arguments[i].Offset);
                }
            }

            for (var i = 0; i < arguments.Count; i++)
                if (arguments[i] is NameTerm { Kind: NameKind.Unresolved } unresolved && signature.Parameters.Count != arguments.Count)
                    Unknown(unresolved);
            return call with { Arguments = arguments, Type = signature.Result };
        }

        private Term Field(FieldTerm field)
        {
            var of = Check(field.Of);
            EmType? type = null;
            switch (of.Type)
            {
                case null or EmUnknownType:
                    break;
                case EmRecordType record:
                    if (scope.Types.Record(record.Name) is not { } declared)
                        break;
                    if (declared.Find(field.Field) is { } found)
                        type = found.Type;
                    else
                        Type($"record '{record.Name}' has no field '{field.Field}' ({string.Join(", ", declared.Fields.Select(f => f.Name))})", field.Offset);
                    break;
                case EmOptionalType:
                    Type($"`{of}` is an optional (`{of.Type}`) and has no field to read: there is no null. Enter it with a quantifier (`all v in {of}, v.{field.Field} ...`) or ask it `is set`", field.Offset);
                    break;
                case EmListType or EmMapType:
                    Type($"`{of}` is `{of.Type}` and has no field '{field.Field}': enter it with a quantifier, or count it", field.Offset);
                    break;
                default:
                    Type($"`{of}` is `{of.Type}`, not a record: it has no field '{field.Field}'", field.Offset);
                    break;
            }

            return field with { Of = of, Type = type };
        }

        // --- helpers --------------------------------------------------------------------

        private int Bind(string name, EmType? type, int offset)
        {
            if (variables.Any(v => v.Name == name))
                Type($"'{name}' is bound twice: an inner binder takes another name", offset);
            else if (scope.Props.ContainsKey(name) || scope.Derived.ContainsKey(name) || scope.Roots.ContainsKey(name))
                Type($"the bound name '{name}' hides the prop of the same name: a binder takes a name of its own", offset);
            variables.Add((name, type));
            return 1;
        }

        private static string Count(int count, string noun) => count == 1 ? $"1 {noun}" : $"{count} {noun}s";

        private static bool IsBool(EmType type) => type is EmScalarType { Scalar: EmScalar.Bool } or EmUnknownType;

        private static CollectionKind KindOf(EmType? type) => type switch
        {
            EmListType => CollectionKind.List,
            EmOptionalType => CollectionKind.Optional,
            EmMapType => CollectionKind.Map,
            _ => CollectionKind.Unknown,
        };

        private static EmType? ElementOf(EmType? type) => type switch
        {
            EmListType list => list.Of,
            EmOptionalType optional => optional.Of,
            _ => null,
        };

        private static bool Same(EmType a, EmType b) => a is EmUnknownType || b is EmUnknownType || WithoutRange(a) == WithoutRange(b);

        private static EmType WithoutRange(EmType type) => type switch
        {
            EmScalarType scalar => new EmScalarType(scalar.Scalar),
            EmOptionalType optional => new EmOptionalType(WithoutRange(optional.Of)),
            EmListType list => new EmListType(WithoutRange(list.Of)),
            EmMapType map => new EmMapType(WithoutRange(map.Key), WithoutRange(map.Value)),
            _ => type,
        };

        /// <summary>How two types stand to each other: not at all, for `==` and `!=`, for the
        /// four orders as well, or as two records, lists or maps (which no operator compares).
        /// Numbers are mixed freely; a range is no part of a type here.</summary>
        private static Relation Related(EmType a, EmType b)
        {
            if (a is EmUnknownType || b is EmUnknownType)
                return Relation.Ordered;
            if (a is EmScalarType x && b is EmScalarType y)
            {
                if (x.IsNumeric() && y.IsNumeric())
                    return Relation.Ordered;
                if (x.Scalar != y.Scalar)
                    return Relation.None;
                return x.Scalar is EmScalar.DateTimeOffset or EmScalar.DateOnly ? Relation.Ordered : Relation.Equality;
            }

            if (a is EmEnumType e && b is EmEnumType f)
                return e.Name == f.Name ? Relation.Equality : Relation.None;
            return Same(a, b) ? Relation.Structure : Relation.None;
        }
    }
}
