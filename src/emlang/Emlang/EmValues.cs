using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using Emlang.Linting;

namespace Emlang;

// What a value written in a test IS (emlang-dialect.md, "Values in tests"). A prop in a test
// is a value, and the document says what kind of value only through the type its element
// declares in `steps`: the same `anna` is a text on a `string`, the name of a fixture on a
// `Guid`, and no value at all on an enum that has no such case. One function reads a value
// against its type. The linter's check (`em-test-value-type`) is that function, asked
// whether the reading is a value; a target (the C# of an application, the Lean notation)
// renders the reading. So two targets cannot read one scenario two ways.

/// <summary>A value of a test as read against its declared type. <see cref="object.ToString"/>
/// gives the reading in words (`text "tea"`, `fixture anna`, `case Phase.open`), for a report
/// and for a test.</summary>
public abstract record EmReading
{
    /// <summary>Where the value stands in the document.</summary>
    public int Line { get; init; }

    public int Column { get; init; }

    public sealed override string ToString() => Spell();

    protected abstract string Spell();
}

/// <summary>A text: any scalar on a `string` prop, quoted or not.</summary>
public sealed record EmTextReading(string Text) : EmReading
{
    protected override string Spell() => "text \"" + Text + "\"";
}

/// <summary>A number on `int`, `byte` or `decimal`; IsInteger says it was written without a fraction.</summary>
public sealed record EmNumberReading(decimal Value, bool IsInteger) : EmReading
{
    protected override string Spell() => "number " + Value.ToString(CultureInfo.InvariantCulture);
}

/// <summary>`true` or `false` on a `bool`.</summary>
public sealed record EmBoolReading(bool Value) : EmReading
{
    protected override string Spell() => Value ? "true" : "false";
}

/// <summary>A case of the enum the prop names.</summary>
public sealed record EmCaseReading(string Enum, string Case) : EmReading
{
    protected override string Spell() => $"case {Enum}.{Case}";
}

/// <summary>A YAML null on an optional: none.</summary>
public sealed record EmNoneReading : EmReading
{
    protected override string Spell() => "none";
}

/// <summary>The pin of presence: the bare word `minted` in a `then`. The prop has a value the
/// test does not name (an id the decision mints, a time the context gives).</summary>
public sealed record EmMintedReading : EmReading
{
    protected override string Spell() => "minted";
}

/// <summary>A Guid written out.</summary>
public sealed record EmGuidReading(Guid Value) : EmReading
{
    protected override string Spell() => "guid " + Value.ToString("D");
}

/// <summary>A day, `yyyy-MM-dd`, on a `DateOnly`.</summary>
public sealed record EmDayReading(int Year, int Month, int Day) : EmReading
{
    protected override string Spell() =>
        string.Format(CultureInfo.InvariantCulture, "day {0:0000}-{1:00}-{2:00}", Year, Month, Day);
}

/// <summary>An instant, a date and time with its offset, on a `DateTimeOffset`.</summary>
public sealed record EmInstantReading(DateTimeOffset Value) : EmReading
{
    protected override string Spell() => "instant " + Value.ToString("yyyy-MM-ddTHH:mm:ss.FFFFFFFzzz", CultureInfo.InvariantCulture);
}

/// <summary>A bare word that is no literal of the type: the name of a fixture of the
/// application. Whether the fixture exists, and what it holds, is not in the document.</summary>
public sealed record EmFixtureReading(string Name) : EmReading
{
    protected override string Spell() => "fixture " + Name;
}

/// <summary>A sequence on a list, item by item.</summary>
public sealed record EmListReading(IReadOnlyList<EmReading> Items) : EmReading
{
    protected override string Spell() => "[" + string.Join(", ", Items) + "]";
}

/// <summary>A mapping on a record, field by field, in the order written.</summary>
public sealed record EmRecordReading(string Record, IReadOnlyList<KeyValuePair<string, EmReading>> Fields) : EmReading
{
    protected override string Spell() => Record + " { " + string.Join(", ", Fields.Select(f => $"{f.Key}: {f.Value}")) + " }";
}

/// <summary>A mapping on a map, entry by entry, in the order written.</summary>
public sealed record EmMapReading(IReadOnlyList<KeyValuePair<EmReading, EmReading>> Entries) : EmReading
{
    protected override string Spell() => "{" + string.Join(", ", Entries.Select(e => $"{e.Key}: {e.Value}")) + "}";
}

/// <summary>What is written is no value of the type, as far as the document alone can say:
/// <paramref name="Problem"/> says why, in the words of `em-test-value-type`. A document that
/// lints has none.</summary>
public sealed record EmNotAValue(string Problem) : EmReading
{
    protected override string Spell() => "not a value: " + Problem;
}

/// <summary>One prop of a test element, read: the prop as written, the typed prop its element
/// declares in `steps` (null when it declares none of that name: `em-test-prop-undeclared`),
/// and the reading.</summary>
public sealed record EmPropReading(EmProp Prop, EmField? Field, EmReading Reading);

/// <summary>The one reader of test values.</summary>
public static class EmValues
{
    /// <summary>The bare word that pins presence in a `then`.</summary>
    public const string Minted = "minted";

    private static readonly Regex DateTimeLiteral = new(
        @"^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}(:\d{2}(\.\d+)?)?(Z|[+-]\d{2}:\d{2})$", RegexOptions.Compiled);

    /// <summary>Reads <paramref name="value"/> against <paramref name="type"/>.
    /// <list type="bullet">
    /// <item>A YAML null is none on an optional, and no value of anything else.</item>
    /// <item>On a `string`, every scalar is a text.</item>
    /// <item>On a number, a number (whole on `int` and `byte`, within `byte`, and within the
    /// range where <paramref name="rangeIsLaw"/>: on an event, a state or a view; a command is
    /// untrusted input and a scenario may send a value outside its range).</item>
    /// <item>On a `bool`, `true` or `false`. On an enum, one of its cases, and nothing else.</item>
    /// <item>On a `Guid`, a `DateOnly` or a `DateTimeOffset`, the literal.</item>
    /// <item>A sequence on a list, a mapping on a record or on a map, part by part.</item>
    /// <item>A bare word that is none of these names a fixture. A quoted scalar never does.</item>
    /// <item>With <paramref name="pins"/> (the value stands in a `then`), the bare word
    /// `minted` pins presence, whatever the type; an enum has cases only.</item>
    /// </list>
    /// What is none of these is an <see cref="EmNotAValue"/>, also when it is a part of a list,
    /// a record or a map: the problem then says which part.</summary>
    public static EmReading Read(EmValue value, EmType type, EmTypes types, bool rangeIsLaw = false, bool pins = false) =>
        ReadValue(value, type, types, rangeIsLaw, pins) with { Line = value.Line, Column = value.Column };

    private static EmReading ReadValue(EmValue value, EmType type, EmTypes types, bool rangeIsLaw, bool pins)
    {
        var inner = type is EmOptionalType optional ? optional.Of : type;
        switch (value)
        {
            case EmScalarValue { IsNull: true }:
                return type is EmOptionalType or EmUnknownType
                    ? new EmNoneReading()
                    : new EmNotAValue($"`null` is not a value of it: only an optional (`{type}?`) can be none");
            case EmScalarValue scalar:
                return ReadScalar(scalar, inner, types, rangeIsLaw, pins);
            case EmListValue list when inner is EmListType listType:
                var items = new List<EmReading>();
                for (var i = 0; i < list.Items.Count; i++)
                {
                    var item = Read(list.Items[i], listType.Of, types, rangeIsLaw, pins);
                    if (item is EmNotAValue no)
                        return new EmNotAValue($"item {i + 1}: {(listType.Of is EmScalarType or EmEnumType ? "" : $"an element is `{listType.Of}`, and ")}{no.Problem}");
                    items.Add(item);
                }

                return new EmListReading(items);
            case EmListValue list:
                return inner is EmUnknownType
                    ? new EmListReading([.. list.Items.Select(item => Read(item, inner, types, rangeIsLaw, pins))])
                    : new EmNotAValue("a list is not a value of it");
            case EmMapValue mapping when inner is EmRecordType recordType && types.Record(recordType.Name) is { } record:
                var fields = new List<KeyValuePair<string, EmReading>>();
                foreach (var entry in mapping.Entries)
                {
                    if (record.Find(entry.Key) is not { } field)
                        return new EmNotAValue($"record '{record.Name}' has no field '{entry.Key}' ({string.Join(", ", record.Fields.Select(f => f.Name))})");
                    // A field whose annotation is not in the grammar is reported where it is declared.
                    var read = Read(entry.Value, field.Type ?? new EmUnknownType(field.Annotation), types, rangeIsLaw, pins);
                    if (read is EmNotAValue no)
                        return new EmNotAValue($"field '{entry.Key}' is `{field.Type}`, and {no.Problem}");
                    fields.Add(new KeyValuePair<string, EmReading>(entry.Key, read));
                }

                return new EmRecordReading(record.Name, fields);
            case EmMapValue mapping when inner is EmMapType mapType:
                var entries = new List<KeyValuePair<EmReading, EmReading>>();
                foreach (var entry in mapping.Entries)
                {
                    var written = new EmScalarValue(entry.Key, false, false, entry.Line, entry.Column);
                    var key = ReadScalar(written, mapType.Key, types, rangeIsLaw, pins: false) with { Line = entry.Line, Column = entry.Column };
                    if (key is EmNotAValue noKey)
                        return new EmNotAValue($"key '{entry.Key}': a key is `{mapType.Key}`, and {noKey.Problem}");
                    var read = Read(entry.Value, mapType.Value, types, rangeIsLaw, pins);
                    if (read is EmNotAValue no)
                        return new EmNotAValue($"entry '{entry.Key}': a value is `{mapType.Value}`, and {no.Problem}");
                    entries.Add(new KeyValuePair<EmReading, EmReading>(key, read));
                }

                return new EmMapReading(entries);
            case EmMapValue mapping when inner is EmUnknownType:
                return new EmRecordReading(inner.ToString(),
                    [.. mapping.Entries.Select(e => new KeyValuePair<string, EmReading>(e.Key, Read(e.Value, inner, types, rangeIsLaw, pins)))]);
            default:
                return new EmNotAValue("a mapping is not a value of it");
        }
    }

    private static EmReading ReadScalar(EmScalarValue value, EmType type, EmTypes types, bool rangeIsLaw, bool pins)
    {
        var text = value.Text;
        var shown = value.IsQuoted ? $"the quoted string \"{text}\"" : $"`{text}`";
        var number = 0m;
        var isInteger = false;
        var isNumber = !value.IsQuoted && EmTypeSyntax.TryNumber(text, out number, out isInteger);
        var isBool = !value.IsQuoted && text is "true" or "false";
        var isFixture = !value.IsQuoted && !isBool && EmTypeSyntax.IsIdentifier(text);
        // In a `then`, `minted` pins presence. An enum prop takes a case and nothing else.
        if (pins && !value.IsQuoted && text == Minted && type is not EmEnumType)
            return new EmMintedReading();

        switch (type)
        {
            case EmUnknownType:
                return isFixture ? new EmFixtureReading(text) : new EmTextReading(text);
            case EmScalarType { Scalar: EmScalar.String }:
                return new EmTextReading(text);
            case EmEnumType named:
                var cases = types.CasesOf(named);
                return cases.Contains(text)
                    ? new EmCaseReading(named.Name, text)
                    : new EmNotAValue($"'{text}' is no case of {named.Name} ({string.Join(", ", cases)})");
            case EmListType or EmMapType or EmRecordType:
                var shape = type is EmListType ? "a list" : type is EmMapType ? "a mapping" : "a record";
                return isFixture ? new EmFixtureReading(text) : new EmNotAValue($"{shown} is neither {shape} nor the name of a fixture");
            case EmScalarType { Scalar: EmScalar.Bool }:
                return isBool ? new EmBoolReading(text == "true")
                    : isFixture ? new EmFixtureReading(text)
                    : new EmNotAValue($"{shown} is neither `true`, `false` nor the name of a fixture");
            case EmScalarType scalar when scalar.IsNumeric():
                if (isNumber)
                    return NumberProblem(number, isInteger, scalar, rangeIsLaw) is { } problem
                        ? new EmNotAValue(problem + (scalar.Range is not null && problem.Contains("outside") ? ", which is a law on an event, a state or a view" : ""))
                        : new EmNumberReading(number, isInteger);
                return isFixture ? new EmFixtureReading(text) : new EmNotAValue($"{shown} is neither a number nor the name of a fixture");
            case EmScalarType { Scalar: EmScalar.Guid }:
                return isFixture ? new EmFixtureReading(text)
                    : !isNumber && Guid.TryParse(text, out var guid) ? new EmGuidReading(guid)
                    : new EmNotAValue($"{shown} is neither a Guid nor the name of a fixture");
            case EmScalarType { Scalar: EmScalar.DateOnly }:
                return isFixture ? new EmFixtureReading(text)
                    : DateTime.TryParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day) ? new EmDayReading(day.Year, day.Month, day.Day)
                    : new EmNotAValue($"{shown} is neither a date (`yyyy-MM-dd`) nor the name of a fixture");
            case EmScalarType { Scalar: EmScalar.DateTimeOffset }:
                return isFixture ? new EmFixtureReading(text)
                    : DateTimeLiteral.IsMatch(text) && DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.None, out var instant) ? new EmInstantReading(instant)
                    : new EmNotAValue($"{shown} is neither a date and time with its offset (`2026-09-01T09:00:00Z`) nor the name of a fixture");
            default:
                return isFixture ? new EmFixtureReading(text) : new EmTextReading(text);
        }
    }

    /// <summary>Why a number is no value of a numeric scalar; null when it is one. The range
    /// counts where <paramref name="inRange"/>: for a default always, for a test value where
    /// the range is a law.</summary>
    internal static string? NumberProblem(decimal value, bool isInteger, EmScalarType scalar, bool inRange)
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
}
