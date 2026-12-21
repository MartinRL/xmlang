using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;

namespace Emlang.Linting;

/// <summary>One finding of an analysis, before the linter gives it its severity.</summary>
internal sealed record Finding(string Rule, string Message, int Line, int Column);

/// <summary>Syntax nodes are records and compare by value; an analysis keys by the node itself.</summary>
internal sealed class ByReference<T> : IEqualityComparer<T>
    where T : class
{
    public static readonly ByReference<T> Instance = new();

    public bool Equals(T? x, T? y) => ReferenceEquals(x, y);

    public int GetHashCode(T obj) => RuntimeHelpers.GetHashCode(obj);
}

/// <summary>
/// Everything the library concludes from one YAML document, computed once per parsed
/// document: its types and typed props, its declared lifecycle, its derived props and
/// invariants, and the findings of all three. `em lint` reports the findings, `em matrix`
/// prints the lifecycle, and <see cref="EmSpec"/> is the same data as a public model. So the
/// linter and a generator never read a type, a predicate or a lifecycle key twice, or apart.
/// </summary>
internal sealed class Resolution
{
    private static readonly ConditionalWeakTable<EmSubDoc, Resolution> Cache = new();

    private Resolution(EmSubDoc doc)
    {
        Types = new TypeAnalysis(doc);
        Lifecycle = new LifecycleAnalysis(doc, Types);
        Invariants = new InvariantAnalysis(doc, Types, Lifecycle);
    }

    public TypeAnalysis Types { get; }

    public LifecycleAnalysis Lifecycle { get; }

    public InvariantAnalysis Invariants { get; }

    public IEnumerable<Finding> Findings => Types.Findings.Concat(Lifecycle.Findings).Concat(Invariants.Findings);

    public static Resolution Of(EmSubDoc doc) => Cache.GetValue(doc, d => new Resolution(d));
}

/// <summary>
/// The types of one YAML document (emlang-dialect.md, "Types"): the root `types:` section,
/// every prop annotation in `steps` parsed in the closed grammar, the signatures under
/// `derived:`, and every prop value in a test checked against the type its element declares,
/// as far as the document alone can say. With the findings of the seven type rules.
/// </summary>
internal sealed class TypeAnalysis
{
    private static readonly Regex DateTimeLiteral = new(
        @"^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}(:\d{2}(\.\d+)?)?(Z|[+-]\d{2}:\d{2})$", RegexOptions.Compiled);

    private readonly Dictionary<EmNode, IReadOnlyList<EmField>> fields = new(ByReference<EmNode>.Instance);
    private readonly Dictionary<EmNode, IReadOnlyList<EmDerived>> derived = new(ByReference<EmNode>.Instance);
    private readonly Dictionary<(EmElementType Type, string Name), List<EmNode>> steps = new();
    private readonly Dictionary<string, bool> kinds = new();
    private readonly HashSet<string> reached = [];

    public TypeAnalysis(EmSubDoc doc)
    {
        Types = ReadTypes(doc);
        foreach (var element in doc.Slices.SelectMany(s => s.Elements).Where(e => !e.Type.IsInitiator()))
        {
            fields[element] = TypeElement(element);
            if (!steps.TryGetValue((element.Type, element.Name), out var occurrences))
                steps[(element.Type, element.Name)] = occurrences = [];
            occurrences.Add(element);
            if (element.Type == EmElementType.State)
                derived[element] = ReadDerived(element);
        }

        foreach (var test in doc.Slices.SelectMany(s => s.Tests))
            foreach (var element in test.Given.Concat(test.When).Concat(test.Then))
                CheckTestElement(test, element);

        // A type name misspelled at its only use is one mistake: the prop names a type that is
        // not declared, and the declaration is then reached by nothing. Only the first is said.
        if (Findings.Any(f => f.Rule == "em-type-unknown"))
            return;
        foreach (var entry in doc.Types.Where(t => kinds.ContainsKey(t.Name) && !reached.Contains(t.Name)))
            Add("em-type-unused", $"type '{entry.Name}' is declared and no prop reaches it", entry.Line, entry.Column);
    }

    public List<Finding> Findings { get; } = [];

    public EmTypes Types { get; }

    /// <summary>The typed props of an element written in `steps`; empty for any other element.</summary>
    public IReadOnlyList<EmField> Fields(EmNode element) =>
        fields.TryGetValue(element, out var typed) ? typed : [];

    /// <summary>The derived props written on one state element in `steps`.</summary>
    public IReadOnlyList<EmDerived> Derived(EmNode state) =>
        derived.TryGetValue(state, out var declared) ? declared : [];

    /// <summary>The `steps` occurrence that declares what <paramref name="reference"/> names:
    /// the one with the most props, among those in its swimlane when there are any (two views
    /// may share a name across swimlanes; a state's swimlane carries no meaning). Null when
    /// no step writes the element.</summary>
    public EmNode? Declared(EmNode reference)
    {
        if (!steps.TryGetValue((reference.Type, reference.Name), out var occurrences))
            return null;
        var sameLane = occurrences.Where(o => o.Swimlane == reference.Swimlane).ToList();
        var candidates = reference.Type == EmElementType.State || sameLane.Count == 0 ? occurrences : sameLane;
        var declared = candidates[0];
        foreach (var candidate in candidates.Where(c => c.Props.Count > declared.Props.Count))
            declared = candidate;
        return declared;
    }

    // --- the root `types:` section -------------------------------------------------------

    private EmTypes ReadTypes(EmSubDoc doc)
    {
        // First the names and what each is, so that a record may hold a record declared after it.
        foreach (var entry in doc.Types)
        {
            if (!EmTypeSyntax.IsTypeName(entry.Name))
                Add("em-type-malformed", EmTypeSyntax.TryScalar(entry.Name, out _)
                    ? $"type '{entry.Name}' has the name of a scalar"
                    : $"type '{entry.Name}' is not a PascalCase name", entry.Line, entry.Column);
            else if (entry.Value is EmScalarValue { IsNull: false })
                kinds[entry.Name] = true;
            else if (entry.Value is EmMapValue { Entries.Count: > 0 })
                kinds[entry.Name] = false;
            else
                Add("em-type-malformed",
                    $"type '{entry.Name}' is neither an enum (`a | b | c`) nor a record (a mapping from field to type)", entry.Line, entry.Column);
        }

        var enums = new List<EmEnum>();
        var records = new List<EmRecord>();
        foreach (var entry in doc.Types.Where(t => kinds.ContainsKey(t.Name)))
        {
            if (entry.Value is EmScalarValue scalar)
                enums.Add(new EmEnum(entry.Name, ReadCases(entry, scalar.Text), entry.Line, entry.Column));
            else
                records.Add(new EmRecord(entry.Name, ReadFields(entry, (EmMapValue)entry.Value), entry.Line, entry.Column));
        }

        return new EmTypes(enums, records);
    }

    private IReadOnlyList<string> ReadCases(EmTypeEntry entry, string text)
    {
        var cases = new List<string>();
        foreach (var written in text.Split('|').Select(c => c.Trim()))
        {
            if (!EmTypeSyntax.IsIdentifier(written))
                Add("em-type-malformed", written.Length == 0
                    ? $"enum '{entry.Name}' has an empty case: an enum is written `a | b | c`"
                    : $"enum '{entry.Name}': '{written}' is not a case name; an enum is written `a | b | c`", entry.Line, entry.Column);
            else if (EmTypeSyntax.ReservedWords.Contains(written))
                Add("em-type-malformed", $"enum '{entry.Name}': '{written}' is a reserved word and cannot be a case", entry.Line, entry.Column);
            else if (cases.Contains(written))
                Add("em-type-malformed", $"enum '{entry.Name}' lists the case '{written}' twice", entry.Line, entry.Column);
            else
                cases.Add(written);
        }

        return cases;
    }

    private IReadOnlyList<EmField> ReadFields(EmTypeEntry entry, EmMapValue mapping)
    {
        var read = new List<EmField>();
        foreach (var field in mapping.Entries)
        {
            var what = $"field '{field.Key}' of record '{entry.Name}'";
            if (!EmTypeSyntax.IsIdentifier(field.Key))
                Add("em-type-malformed", $"{what} is not a field name", field.Line, field.Column);
            var typed = TypeProp(field, what);
            if (typed.Type is not null && typed.IsParam)
                Add("em-type-malformed", $"{what}: `(@param)` marks a projection argument and belongs on a view prop", field.Line, field.Column);
            read.Add(typed);
        }

        return read;
    }

    // --- props in steps ------------------------------------------------------------------

    private IReadOnlyList<EmField> TypeElement(EmNode element)
    {
        var typed = new List<EmField>();
        foreach (var prop in element.Props)
        {
            var what = $"prop '{prop.Key}' of {Describe(element)}";
            var field = TypeProp(prop, what);
            typed.Add(field);
            if (field.Type is not { } type)
                continue;
            Reach(type);
            if (element.Type == EmElementType.State)
            {
                if (type is EmRecordType)
                    Add("em-type-default",
                        $"{what} is a record (`{type}`), and the empty state has no value for it: a state prop of a record type is optional (`{type}?`)",
                        prop.Line, prop.Column);
            }
            else
            {
                if (field.Default is not null)
                    Add("em-type-default",
                        $"{what} has a default: a default is written on a state prop or on a record field, and means nothing on {Article(element.Type)}",
                        prop.Line, prop.Column);
                if (MapWithin(type, []) is { } path)
                    Add("em-type-map-on-wire",
                        $"{what} {path}: a map belongs to the folded state, and {Article(element.Type)} stays flat (a list of records that carry the key)",
                        prop.Line, prop.Column);
            }
        }

        return typed;
    }

    /// <summary>One annotation, parsed and held to the rules that need no context: the names
    /// it uses are declared, its ranges make sense and its default is a value of its type.</summary>
    private EmField TypeProp(EmProp prop, string what)
    {
        if (prop.Value is not EmScalarValue { IsNull: false } scalar)
        {
            Add("em-type-malformed", prop.Value is EmScalarValue
                ? $"{what} has no type: a prop in `steps` is one type annotation"
                : $"{what} is a {(prop.Value is EmListValue ? "list" : "mapping")}, not a type: a prop in `steps` is one type annotation; a record is declared in the root `types:` section and named here",
                prop.Line, prop.Column);
            return new EmField(prop.Key, prop.Text ?? "") { Line = prop.Line, Column = prop.Column };
        }

        var unknown = new List<string>();
        var annotation = EmTypeSyntax.ParseProp(scalar.Text, name => Resolve(name, unknown), out var error);
        if (annotation is null)
        {
            Add("em-type-malformed", $"{what}: {error}", prop.Line, prop.Column);
            return new EmField(prop.Key, scalar.Text) { Line = prop.Line, Column = prop.Column };
        }

        foreach (var name in unknown.Distinct())
            Add("em-type-unknown", $"{what} names the type '{name}', which `types:` does not declare", prop.Line, prop.Column);
        foreach (var problem in RangeProblems(annotation.Type))
            Add("em-type-default", $"{what}: {problem}", prop.Line, prop.Column);
        if (annotation.Default is { } @default && ValueOf(@default, annotation.Type) is { } reason)
            Add("em-type-default", $"{what}: the default `{@default}` is not a value of `{annotation.Type}`: {reason}", prop.Line, prop.Column);
        return new EmField(prop.Key, scalar.Text)
        {
            Type = annotation.Type,
            Default = annotation.Default,
            Line = prop.Line,
            Column = prop.Column,
        };
    }

    private EmType Resolve(string name, List<string> unknown)
    {
        if (kinds.TryGetValue(name, out var isEnum))
            return isEnum ? new EmEnumType(name) : new EmRecordType(name);
        unknown.Add(name);
        return new EmUnknownType(name);
    }

    private static IEnumerable<string> RangeProblems(EmType type)
    {
        foreach (var scalar in Scalars(type).Where(s => s.Range is not null))
        {
            var range = scalar.Range!;
            var name = EmTypeSyntax.NameOf(scalar.Scalar);
            if (!scalar.IsNumeric())
                yield return $"the range {range} stands on `{name}`: a range is for `int`, `byte` and `decimal`";
            else if (range.Min is null && range.Max is null)
                yield return $"the range {range} has no end and says nothing";
            else if (range.Min > range.Max)
                yield return $"the range {range} is empty: its lower end is above its upper end";
            else if (scalar.Scalar != EmScalar.Decimal && (range.Min is { } min && min != decimal.Truncate(min) || range.Max is { } max && max != decimal.Truncate(max)))
                yield return $"the range {range} stands on `{name}` and its ends are not whole numbers";
            else if (scalar.Scalar == EmScalar.Byte && (range.Min < 0 || range.Max > 255))
                yield return $"the range {range} stands on `byte`, which is within (0..255)";
        }
    }

    private static IEnumerable<EmScalarType> Scalars(EmType type) => type switch
    {
        EmScalarType scalar => [scalar],
        EmOptionalType optional => Scalars(optional.Of),
        EmListType list => Scalars(list.Of),
        EmMapType map => Scalars(map.Key).Concat(Scalars(map.Value)),
        _ => [],
    };

    /// <summary>Why a default is not a value of a type; null when it is one.</summary>
    private string? ValueOf(EmLiteral literal, EmType type)
    {
        switch (literal, type)
        {
            case (_, EmUnknownType):
            case (EmNoneLiteral, EmOptionalType):
            case (EmEmptyListLiteral, EmListType):
            case (EmEmptyMapLiteral, EmMapType):
            case (EmBoolLiteral, EmScalarType { Scalar: EmScalar.Bool }):
            case (EmStringLiteral, EmScalarType { Scalar: EmScalar.String }):
                return null;
            case (EmNoneLiteral, _):
                return $"`none` is the empty optional, and `{type}` always has a value";
            case (_, EmOptionalType optional):
                return ValueOf(literal, optional.Of);
            case (EmNumberLiteral number, EmScalarType scalar) when scalar.IsNumeric():
                return NumberProblem(number.Value, number.IsInteger, scalar, inRange: true);
            case (EmEnumLiteral written, EmEnumType named):
                var cases = Types.CasesOf(named);
                return cases.Contains(written.Case) ? null : $"'{written.Case}' is no case of {named.Name} ({string.Join(", ", cases)})";
            case (EmEnumLiteral written, _):
                return $"'{written.Case}' is a bare word, and only an enum has cases";
            default:
                return type switch
                {
                    EmListType => "the only default of a list is `[]`",
                    EmMapType => "the only default of a map is `{}`",
                    EmRecordType => "a record has no literal; a state prop of a record type is optional",
                    EmEnumType named => $"a case of {named.Name} is expected ({string.Join(", ", Types.CasesOf(named))})",
                    EmScalarType { Scalar: EmScalar.Guid or EmScalar.DateTimeOffset or EmScalar.DateOnly } scalar =>
                        $"`{EmTypeSyntax.NameOf(scalar.Scalar)}` has no literal: a state prop starts at its zero value, and a record field without a default must be given",
                    _ => "it is of another type",
                };
        }
    }

    private static string? NumberProblem(decimal value, bool isInteger, EmScalarType scalar, bool inRange)
    {
        var text = value.ToString(CultureInfo.InvariantCulture);
        if (scalar.Scalar != EmScalar.Decimal && (!isInteger || value != decimal.Truncate(value)))
            return $"`{text}` is not a whole number";
        if (scalar.Scalar == EmScalar.Int && (value < int.MinValue || value > int.MaxValue))
            return $"`{text}` does not fit an `int`";
        if (scalar.Scalar == EmScalar.Byte && (value < 0 || value > 255))
            return $"`{text}` does not fit a `byte` (0..255)";
        if (inRange && scalar.Range is { } range && !range.Contains(value))
            return $"`{text}` is outside the range {range}";
        return null;
    }

    /// <summary>Says how a map is reached from a type; null when none is.</summary>
    private string? MapWithin(EmType type, HashSet<string> visited)
    {
        switch (type)
        {
            case EmMapType:
                return $"is a map (`{type}`)";
            case EmOptionalType optional:
                return MapWithin(optional.Of, visited);
            case EmListType list:
                return MapWithin(list.Of, visited);
            case EmRecordType named when visited.Add(named.Name) && Types.Record(named.Name) is { } record:
                foreach (var field in record.Fields.Where(f => f.Type is not null))
                    if (MapWithin(field.Type!, visited) is { } inner)
                        return inner.StartsWith("is a map", StringComparison.Ordinal)
                            ? $"reaches a map through record '{record.Name}' (field '{field.Name}': `{field.Type}`)"
                            : $"reaches a map through record '{record.Name}', whose field '{field.Name}' {inner}";
                return null;
            default:
                return null;
        }
    }

    private void Reach(EmType type)
    {
        switch (type)
        {
            case EmEnumType named:
                reached.Add(named.Name);
                break;
            case EmRecordType named when reached.Add(named.Name):
                foreach (var field in Types.Record(named.Name)?.Fields.Where(f => f.Type is not null) ?? [])
                    Reach(field.Type!);
                break;
            case EmOptionalType optional:
                Reach(optional.Of);
                break;
            case EmListType list:
                Reach(list.Of);
                break;
            case EmMapType map:
                Reach(map.Key);
                Reach(map.Value);
                break;
        }
    }

    // --- derived props -------------------------------------------------------------------

    private IReadOnlyList<EmDerived> ReadDerived(EmNode state)
    {
        if (state.Derived is not { } written)
            return [];
        if (written.Value is not EmMapValue mapping)
        {
            Add("em-invariant-malformed",
                $"`derived:` of state '{state.Name}' is not a mapping from a name to `T` or to `T1, ..., Tn -> T`", written.Line, written.Column);
            return [];
        }

        var read = new List<EmDerived>();
        foreach (var entry in mapping.Entries)
        {
            var what = $"derived prop '{entry.Key}' of '{state.Name}'";
            if (!EmTypeSyntax.IsIdentifier(entry.Key) || EmTypeSyntax.ReservedWords.Contains(entry.Key))
                Add("em-invariant-malformed", $"{what}: '{entry.Key}' is not a name a predicate can read", entry.Line, entry.Column);
            else if (state.Props.Any(p => p.Key == entry.Key))
                Add("em-invariant-malformed", $"{what} has the name of a prop of '{state.Name}': a predicate could not tell them apart", entry.Line, entry.Column);

            EmSignature? signature = null;
            if (entry.Text is not { } text)
            {
                Add("em-invariant-malformed", $"{what} has no type: a derived prop is `T`, or `T1, ..., Tn -> T`", entry.Line, entry.Column);
            }
            else
            {
                var unknown = new List<string>();
                signature = EmTypeSyntax.ParseSignature(text, name => Resolve(name, unknown), out var error);
                if (signature is null)
                    Add("em-invariant-malformed", $"{what}: {error}", entry.Line, entry.Column);
                foreach (var name in unknown.Distinct())
                    Add("em-type-unknown", $"{what} names the type '{name}', which `types:` does not declare", entry.Line, entry.Column);
                foreach (var type in signature?.Parameters.Append(signature.Result) ?? [])
                    Reach(type);
            }

            read.Add(new EmDerived(entry.Key, signature, entry.Line, entry.Column));
        }

        return read;
    }

    // --- values in tests -----------------------------------------------------------------

    private void CheckTestElement(EmTest test, EmNode element)
    {
        if (Declared(element) is not { } declared)
            return;
        var typed = Fields(declared);
        foreach (var prop in element.Props)
        {
            if (typed.FirstOrDefault(f => f.Name == prop.Key) is not { } field)
            {
                Add("em-test-prop-undeclared",
                    $"test \"{test.Name}\": prop '{prop.Key}' is not declared on {Describe(declared)}"
                    + (typed.Count == 0 ? ", which declares no props" : $" ({string.Join(", ", typed.Select(f => f.Name))})"),
                    prop.Line, prop.Column);
                continue;
            }

            if (field.Type is { } type && ValueProblem(prop.Value, type, EmRange.IsLawOn(element.Type.Kind())) is { } problem)
                Add("em-test-value-type",
                    $"test \"{test.Name}\": prop '{prop.Key}' of {Describe(element)} is `{type}`, and {problem}",
                    prop.Value.Line, prop.Value.Column);
        }
    }

    /// <summary>Why a value written in a test is not a value of the declared type, as far as
    /// the document alone can say; null when it is one, or when it is a bare word that names
    /// a fixture (whether the fixture exists and what it holds is not in the document).</summary>
    private string? ValueProblem(EmValue value, EmType type, bool rangeIsLaw)
    {
        var inner = type is EmOptionalType optional ? optional.Of : type;
        switch (value)
        {
            case EmScalarValue { IsNull: true }:
                return type is EmOptionalType or EmUnknownType ? null : $"`null` is not a value of it: only an optional (`{type}?`) can be none";
            case EmScalarValue scalar:
                return ScalarProblem(scalar, inner, rangeIsLaw);
            case EmListValue list when inner is EmListType listType:
                for (var i = 0; i < list.Items.Count; i++)
                    if (ValueProblem(list.Items[i], listType.Of, rangeIsLaw) is { } problem)
                        return $"item {i + 1}: {(listType.Of is EmScalarType or EmEnumType ? "" : $"an element is `{listType.Of}`, and ")}{problem}";
                return null;
            case EmListValue:
                return inner is EmUnknownType ? null : "a list is not a value of it";
            case EmMapValue mapping when inner is EmRecordType recordType && Types.Record(recordType.Name) is { } record:
                foreach (var entry in mapping.Entries)
                {
                    if (record.Find(entry.Key) is not { } field)
                        return $"record '{record.Name}' has no field '{entry.Key}' ({string.Join(", ", record.Fields.Select(f => f.Name))})";
                    if (field.Type is { } fieldType && ValueProblem(entry.Value, fieldType, rangeIsLaw) is { } problem)
                        return $"field '{entry.Key}' is `{fieldType}`, and {problem}";
                }

                return null;
            case EmMapValue mapping when inner is EmMapType mapType:
                foreach (var entry in mapping.Entries)
                {
                    var key = new EmScalarValue(entry.Key, false, false, entry.Line, entry.Column);
                    if (ScalarProblem(key, mapType.Key, rangeIsLaw) is { } keyProblem)
                        return $"key '{entry.Key}': a key is `{mapType.Key}`, and {keyProblem}";
                    if (ValueProblem(entry.Value, mapType.Value, rangeIsLaw) is { } problem)
                        return $"entry '{entry.Key}': a value is `{mapType.Value}`, and {problem}";
                }

                return null;
            default:
                return inner is EmUnknownType ? null : "a mapping is not a value of it";
        }
    }

    private string? ScalarProblem(EmScalarValue value, EmType type, bool rangeIsLaw)
    {
        var text = value.Text;
        var shown = value.IsQuoted ? $"the quoted string \"{text}\"" : $"`{text}`";
        var isNumber = !value.IsQuoted && EmTypeSyntax.TryNumber(text, out _, out _);
        var isBool = !value.IsQuoted && text is "true" or "false";
        var isFixture = !value.IsQuoted && !isBool && EmTypeSyntax.IsIdentifier(text);
        switch (type)
        {
            case EmUnknownType:
            case EmScalarType { Scalar: EmScalar.String }:
                return null;
            case EmEnumType named:
                var cases = Types.CasesOf(named);
                return cases.Contains(text) ? null : $"'{text}' is no case of {named.Name} ({string.Join(", ", cases)})";
            case EmListType or EmMapType or EmRecordType:
                var shape = type is EmListType ? "a list" : type is EmMapType ? "a mapping" : "a record";
                return isFixture ? null : $"{shown} is neither {shape} nor the name of a fixture";
            case EmScalarType { Scalar: EmScalar.Bool }:
                return isBool || isFixture ? null : $"{shown} is neither `true`, `false` nor the name of a fixture";
            case EmScalarType scalar when scalar.IsNumeric():
                if (isNumber)
                {
                    EmTypeSyntax.TryNumber(text, out var number, out var isInteger);
                    return NumberProblem(number, isInteger, scalar, rangeIsLaw) is { } problem
                        ? problem + (scalar.Range is not null && problem.Contains("outside") ? ", which is a law on an event, a state or a view" : "")
                        : null;
                }

                return isFixture ? null : $"{shown} is neither a number nor the name of a fixture";
            case EmScalarType { Scalar: EmScalar.Guid }:
                return isFixture || (!isNumber && Guid.TryParse(text, out _)) ? null : $"{shown} is neither a Guid nor the name of a fixture";
            case EmScalarType { Scalar: EmScalar.DateOnly }:
                return isFixture || DateTime.TryParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _)
                    ? null
                    : $"{shown} is neither a date (`yyyy-MM-dd`) nor the name of a fixture";
            case EmScalarType { Scalar: EmScalar.DateTimeOffset }:
                return isFixture || (DateTimeLiteral.IsMatch(text) && DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.None, out _))
                    ? null
                    : $"{shown} is neither a date and time with its offset (`2026-09-01T09:00:00Z`) nor the name of a fixture";
            default:
                return null;
        }
    }

    // --- helpers -------------------------------------------------------------------------

    internal static string Describe(EmNode element) => $"{element.Type.Display()} '{element.Name}'";

    private static string Article(EmElementType type) =>
        type == EmElementType.Event ? "an event" : $"a {type.Display()}";

    private void Add(string rule, string message, int line, int column) =>
        Findings.Add(new Finding(rule, message, line, column));
}
