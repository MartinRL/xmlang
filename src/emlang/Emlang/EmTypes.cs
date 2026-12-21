using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace Emlang;

// The typed props of the dialect (emlang-dialect.md, "Types"): a closed grammar, a root
// `types:` section, defaults and ranges. A type is data. Nothing here knows C#, Lean or any
// other target: what a type maps to is a generator's convention.

/// <summary>The eight scalars of the grammar, in the order the dialect lists them.</summary>
public enum EmScalar { Bool, Int, Byte, Decimal, String, Guid, DateTimeOffset, DateOnly }

/// <summary>An inclusive numeric range, `(lo..hi)`; an end that is not written is open.
/// What it means depends on where the type stands (see <see cref="IsLawOn"/>).</summary>
public sealed record EmRange(decimal? Min, decimal? Max)
{
    public bool Contains(decimal value) =>
        (Min is not { } min || value >= min) && (Max is not { } max || value <= max);

    /// <summary>A range has two meanings by where it stands. On a command prop it is the
    /// domain the business expects: a value outside it can arrive, and the body answers with a
    /// rejection. On an event prop, a state prop, a view prop or a field of a record they
    /// hold it is a law: no accepted decision emits or folds a value outside it.</summary>
    public static bool IsLawOn(char elementKind) => elementKind != 'c';

    public override string ToString() => $"({Number(Min)}..{Number(Max)})";

    private static string Number(decimal? value) => value?.ToString(CultureInfo.InvariantCulture) ?? "";
}

/// <summary>A type of the grammar: a scalar (with an optional range), an enum or a record
/// named in `types:`, or one of the three shapes over them: optional, list, map. Shapes are
/// one level deep by the grammar; the model does not forbid nesting, the parser never
/// produces it. <see cref="object.ToString"/> gives the type as the grammar spells it.</summary>
public abstract record EmType
{
    public sealed override string ToString() => Spell();

    protected abstract string Spell();
}

public sealed record EmScalarType(EmScalar Scalar, EmRange? Range = null) : EmType
{
    // Methods, not properties: the snapshot tests serialize data, never derivations.
    public bool IsNumeric() => Scalar is EmScalar.Int or EmScalar.Byte or EmScalar.Decimal;

    protected override string Spell() =>
        Range is null ? EmTypeSyntax.NameOf(Scalar) : $"{EmTypeSyntax.NameOf(Scalar)} {Range}";
}

/// <summary>A name that `types:` declares as an enum.</summary>
public sealed record EmEnumType(string Name) : EmType
{
    protected override string Spell() => Name;
}

/// <summary>A name that `types:` declares as a record.</summary>
public sealed record EmRecordType(string Name) : EmType
{
    protected override string Spell() => Name;
}

/// <summary>A name that `types:` does not declare (`em-type-unknown`). It is kept so that
/// one missing declaration is one finding: nothing else is concluded from it.</summary>
public sealed record EmUnknownType(string Name) : EmType
{
    protected override string Spell() => Name;
}

/// <summary>`T?`: none, or one value.</summary>
public sealed record EmOptionalType(EmType Of) : EmType
{
    protected override string Spell() => $"{Of}?";
}

/// <summary>`T[]`: an ordered list.</summary>
public sealed record EmListType(EmType Of) : EmType
{
    protected override string Spell() => $"{Of}[]";
}

/// <summary>`map&lt;K, T&gt;`: keyed, one entry per key, in insertion order.</summary>
public sealed record EmMapType(EmType Key, EmType Value) : EmType
{
    protected override string Spell() => $"map<{Key}, {Value}>";
}

/// <summary>A literal of the grammar: the default of a prop (`= literal`), or a constant in
/// a predicate. <see cref="object.ToString"/> gives it as it is written.</summary>
public abstract record EmLiteral
{
    public sealed override string ToString() => Spell();

    protected abstract string Spell();
}

public sealed record EmNumberLiteral(decimal Value, bool IsInteger) : EmLiteral
{
    protected override string Spell() => Value.ToString(CultureInfo.InvariantCulture);
}

public sealed record EmBoolLiteral(bool Value) : EmLiteral
{
    protected override string Spell() => Value ? "true" : "false";
}

public sealed record EmStringLiteral(string Value) : EmLiteral
{
    protected override string Spell() => "\"" + Value.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";
}

/// <summary>A bare word where a value is expected: a case of the enum the type names.</summary>
public sealed record EmEnumLiteral(string Case) : EmLiteral
{
    protected override string Spell() => Case;
}

/// <summary>`none`: the empty optional.</summary>
public sealed record EmNoneLiteral : EmLiteral
{
    protected override string Spell() => "none";
}

/// <summary>`[]`: the empty list.</summary>
public sealed record EmEmptyListLiteral : EmLiteral
{
    protected override string Spell() => "[]";
}

/// <summary>`{}`: the empty map.</summary>
public sealed record EmEmptyMapLiteral : EmLiteral
{
    protected override string Spell() => "{}";
}

/// <summary>A declared prop of an element, or a field of a record in `types:`. Annotation is
/// the text as written; Type is what it parses to (null when it is not in the grammar:
/// `em-type-malformed`); Default is the literal after `=`. IsParam marks a projection
/// argument, the `(@param)` note: an input the projection takes, never a projected datum.</summary>
public record EmField(string Name, string Annotation)
{
    public EmType? Type { get; init; }

    public EmLiteral? Default { get; init; }

    public int Line { get; init; }

    public int Column { get; init; }

    public bool IsParam => Annotation.IndexOf("(@param)", StringComparison.Ordinal) >= 0;
}

/// <summary>An enum of `types:`: its cases in the order written.</summary>
public sealed record EmEnum(string Name, IReadOnlyList<string> Cases, int Line, int Column);

/// <summary>A record of `types:`: its fields in the order written (the order is part of the
/// declaration: a generator may emit it positionally).</summary>
public sealed record EmRecord(string Name, IReadOnlyList<EmField> Fields, int Line, int Column)
{
    public EmField? Find(string field) => Fields.FirstOrDefault(f => f.Name == field);
}

/// <summary>The root `types:` section of one document: the enums and the records, each in
/// document order.</summary>
public sealed record EmTypes(IReadOnlyList<EmEnum> Enums, IReadOnlyList<EmRecord> Records)
{
    public static EmTypes None { get; } = new([], []);

    public EmEnum? Enum(string name) => Enums.FirstOrDefault(e => e.Name == name);

    public EmRecord? Record(string name) => Records.FirstOrDefault(r => r.Name == name);

    /// <summary>What a name in a type position refers to.</summary>
    public EmType Resolve(string name) =>
        Enum(name) is not null ? new EmEnumType(name)
        : Record(name) is not null ? new EmRecordType(name)
        : new EmUnknownType(name);

    /// <summary>The cases of the enum a type names; empty for every other type.</summary>
    public IReadOnlyList<string> CasesOf(EmType? type) =>
        type is EmEnumType named && Enum(named.Name) is { } declared ? declared.Cases : [];

    /// <summary>The record a type names; null for every other type.</summary>
    public EmRecord? RecordOf(EmType? type) => type is EmRecordType named ? Record(named.Name) : null;

    // Methods, not properties: the snapshot tests serialize data, never derivations.

    /// <summary>Every declared name, enums and records together, in document order.</summary>
    public IReadOnlyList<string> Names() =>
        [.. Enums.Select(e => (e.Name, e.Line, e.Column)).Concat(Records.Select(r => (r.Name, r.Line, r.Column)))
            .OrderBy(t => t.Line).ThenBy(t => t.Column).Select(t => t.Name)];

    /// <summary>The declared names in an order a target can emit from the top: document
    /// order, except that a record stands after the records its fields hold, in whatever
    /// shape (`T`, `T?`, `T[]`, the value of a `map`). The dialect lets a record name a
    /// record declared after it; a target that reads a file from the top (Lean, F#) does
    /// not. Records that hold each other have no such order: they come last, as written, and
    /// <see cref="Recursive"/> names them.</summary>
    public IReadOnlyList<string> EmitOrder()
    {
        var (placed, unplaced) = Ordered();
        return [.. placed, .. unplaced];
    }

    /// <summary>The records that hold each other (through any number of records), and the
    /// records that hold one of those: what <see cref="EmitOrder"/> could not place. Empty for
    /// the types of every document here. A record that holds only itself is not among them.</summary>
    public IReadOnlyList<string> Recursive() => Ordered().Unplaced;

    /// <summary>Repeatedly the first name, in document order, all of whose held records are
    /// placed already (or are not declared at all, which the linter reports).</summary>
    private (IReadOnlyList<string> Placed, IReadOnlyList<string> Unplaced) Ordered()
    {
        var waiting = Names().ToList();
        var placed = new List<string>();
        while (waiting.FirstOrDefault(name => Held(name).All(held => placed.Contains(held) || !waiting.Contains(held))) is { } next)
        {
            waiting.Remove(next);
            placed.Add(next);
        }

        return (placed, waiting);
    }

    /// <summary>The other records a record holds in its fields; none for an enum.</summary>
    private IEnumerable<string> Held(string name) =>
        (Record(name)?.Fields ?? []).Select(field => field.Type switch
        {
            EmOptionalType optional => optional.Of,
            EmListType list => list.Of,
            EmMapType map => map.Value,
            var type => type,
        }).OfType<EmRecordType>().Select(record => record.Name).Where(held => held != name);
}

/// <summary>What one prop annotation says: `type [ = literal ] [ (@param) ]`.</summary>
public sealed record EmAnnotation(EmType Type, EmLiteral? Default, bool IsParam);

/// <summary>The type of a derived prop: `T`, or `T1, ..., Tn -> T`. Parameters are
/// positional and have types; a signature MAY also name them, each after its type
/// (`Guid playerId -> int`): all of them, or none.</summary>
public sealed record EmSignature(IReadOnlyList<EmType> Parameters, EmType Result)
{
    /// <summary>The names of the parameters, one for each in order, when the signature writes
    /// them; null when it writes none. A predicate passes arguments by position either way:
    /// the names are for a reader, and for a generator that declares the member (it cannot
    /// from types alone).</summary>
    public IReadOnlyList<string>? Names { get; init; }

    public override string ToString() =>
        Parameters.Count == 0 ? Result.ToString()
        : $"{string.Join(", ", Parameters.Select((type, i) => Names is null ? type.ToString() : $"{type} {Names[i]}"))} -> {Result}";
}

/// <summary>
/// The parser of the type grammar (emlang-dialect.md, "Types"):
/// <code>
/// prop      ::= type [ "=" literal ] [ "(@param)" ]
/// type      ::= simple | simple "?" | simple "[]" | "map&lt;" key "," simple "&gt;"
/// simple    ::= scalar [ range ] | Name
/// scalar    ::= "bool" | "int" | "byte" | "decimal" | "string" | "Guid" | "DateTimeOffset" | "DateOnly"
/// range     ::= "(" [ number ] ".." [ number ] ")"
/// key       ::= "Guid" | "string" | "int" | Name
/// literal   ::= number | "true" | "false" | quoted-string | enum-case | "none" | "[]" | "{}"
/// signature ::= type | type { "," type } "->" type
/// </code>
/// It reads text and nothing else: whether a range stands on a numeric scalar, whether a
/// default is a value of its type and whether a name is declared are the linter's rules.
/// </summary>
public static class EmTypeSyntax
{
    /// <summary>The scalars as they are written, in the order of <see cref="EmScalar"/>.</summary>
    public static IReadOnlyList<string> Scalars { get; } =
        ["bool", "int", "byte", "decimal", "string", "Guid", "DateTimeOffset", "DateOnly"];

    /// <summary>Words an enum case, a record field or a binder cannot be: the literals of the
    /// type grammar and the reserved words of the predicate language.</summary>
    public static IReadOnlyList<string> ReservedWords { get; } =
        ["true", "false", "none", "all", "any", "in", "where", "is", "not", "and", "or", "implies", "count"];

    public static string NameOf(EmScalar scalar) => Scalars[(int)scalar];

    public static bool TryScalar(string word, out EmScalar scalar)
    {
        for (var i = 0; i < Scalars.Count; i++)
        {
            if (Scalars[i] == word)
            {
                scalar = (EmScalar)i;
                return true;
            }
        }

        scalar = default;
        return false;
    }

    /// <summary>A PascalCase identifier that is no scalar: what a type in `types:` may be called.</summary>
    public static bool IsTypeName(string text) =>
        IsIdentifier(text) && char.IsUpper(text[0]) && !TryScalar(text, out _);

    /// <summary>A letter or `_`, then letters, digits and `_` (letters of any alphabet: `svår` is a case).</summary>
    public static bool IsIdentifier(string text) =>
        text.Length > 0 && IsIdentifierStart(text[0]) && text.All(IsIdentifierPart);

    internal static bool IsIdentifierStart(char c) => char.IsLetter(c) || c == '_';

    internal static bool IsIdentifierPart(char c) => char.IsLetterOrDigit(c) || c == '_';

    /// <summary>A number as the grammar writes it: `-?digits[.digits]`.</summary>
    public static bool TryNumber(string text, out decimal value, out bool isInteger)
    {
        value = 0;
        isInteger = false;
        var i = text.Length > 0 && text[0] == '-' ? 1 : 0;
        var digits = 0;
        while (i < text.Length && text[i] >= '0' && text[i] <= '9')
        {
            i++;
            digits++;
        }

        if (digits == 0)
            return false;
        isInteger = i == text.Length;
        if (!isInteger)
        {
            if (text[i] != '.' || i + 1 == text.Length)
                return false;
            for (i++; i < text.Length; i++)
                if (text[i] < '0' || text[i] > '9')
                    return false;
        }

        return decimal.TryParse(text, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out value);
    }

    /// <summary>Parses one prop annotation. <paramref name="resolve"/> says what a Name refers
    /// to (<see cref="EmTypes.Resolve"/>). Returns null, and says why in
    /// <paramref name="error"/>, when the text is not in the grammar.</summary>
    public static EmAnnotation? ParseProp(string text, Func<string, EmType> resolve, out string? error)
    {
        error = null;
        var body = text.Trim();
        var isParam = body.EndsWith("(@param)", StringComparison.Ordinal);
        if (isParam)
            body = body.Substring(0, body.Length - "(@param)".Length).TrimEnd();
        try
        {
            var cursor = new Cursor(body);
            var type = ParseType(cursor, resolve);
            cursor.SkipSpace();
            EmLiteral? @default = null;
            if (cursor.TryEat("="))
                @default = ParseLiteral(cursor);
            cursor.SkipSpace();
            if (!cursor.AtEnd)
                throw Trailing(cursor);
            return new EmAnnotation(type, @default, isParam);
        }
        catch (SyntaxError refused)
        {
            error = refused.Message;
            return null;
        }
    }

    /// <summary>Parses the type of a derived prop: `T`, or `T1, ..., Tn -> T`, where every
    /// parameter may be followed by its name (`Guid playerId, int round -> bool`): all of
    /// them, or none. The name stands after the type and not before it with a colon: `: `
    /// ends a plain YAML scalar, which is why a quantifier's separator is a comma too.</summary>
    public static EmSignature? ParseSignature(string text, Func<string, EmType> resolve, out string? error)
    {
        error = null;
        try
        {
            var cursor = new Cursor(text.Trim());
            var types = new List<EmType>();
            var names = new List<string>();
            void Parameter()
            {
                types.Add(ParseType(cursor, resolve));
                cursor.SkipSpace();
                names.Add(cursor.ReadIdentifier());
                cursor.SkipSpace();
            }

            Parameter();
            if (cursor.AtEnd)
                return names[0].Length == 0
                    ? new EmSignature([], types[0])
                    : throw new SyntaxError($"`{names[0]}` follows the type and no `->` follows it: a derived prop without parameters is its type alone, and one with parameters is `T1 name1, ..., Tn nameN -> T`");
            while (cursor.TryEat(","))
                Parameter();

            if (!cursor.TryEat("->"))
                throw new SyntaxError($"expected `->` and the result type at '{cursor.Rest}': a derived prop is `T`, or `T1, ..., Tn -> T`");
            var result = ParseType(cursor, resolve);
            cursor.SkipSpace();
            if (!cursor.AtEnd)
                throw Trailing(cursor);

            var named = names.Where(name => name.Length > 0).ToList();
            if (named.Count == 0)
                return new EmSignature(types, result);
            if (named.Count != names.Count)
                throw new SyntaxError($"{named.Count} of its {names.Count} parameters are named: name every parameter (`T1 name1, ..., Tn nameN -> T`) or none (`T1, ..., Tn -> T`)");
            if (named.FirstOrDefault(ReservedWords.Contains) is { } reserved)
                throw new SyntaxError($"`{reserved}` is a reserved word and cannot name a parameter");
            if (named.GroupBy(name => name).FirstOrDefault(group => group.Count() > 1) is { } twice)
                throw new SyntaxError($"two parameters are named `{twice.Key}`");
            return new EmSignature(types, result) { Names = named };
        }
        catch (SyntaxError refused)
        {
            error = refused.Message;
            return null;
        }
    }

    private static EmType ParseType(Cursor cursor, Func<string, EmType> resolve)
    {
        cursor.SkipSpace();
        if (cursor.TryEat("map<"))
        {
            var key = ParseSimple(cursor, resolve, isKey: true);
            cursor.SkipSpace();
            if (!cursor.TryEat(","))
                throw new SyntaxError($"expected `,` after the key type of a map at '{cursor.Rest}': a map is `map<K, T>`");
            var value = ParseSimple(cursor, resolve, isKey: false);
            cursor.SkipSpace();
            if (!cursor.TryEat(">"))
                throw new SyntaxError($"expected `>` to close the map at '{cursor.Rest}': a map holds a scalar, an enum or a record, one level deep");
            return new EmMapType(key, value);
        }

        var simple = ParseSimple(cursor, resolve, isKey: false);
        if (cursor.TryEat("[]"))
            return new EmListType(simple);
        if (cursor.TryEat("?"))
            return new EmOptionalType(simple);
        return simple;
    }

    private static EmType ParseSimple(Cursor cursor, Func<string, EmType> resolve, bool isKey)
    {
        cursor.SkipSpace();
        var word = cursor.ReadIdentifier();
        if (word.Length == 0)
            throw new SyntaxError(cursor.AtEnd
                ? "a type is expected and nothing is written"
                : $"a type is expected at '{cursor.Rest}'");

        if (TryScalar(word, out var scalar))
        {
            if (isKey && scalar is not (EmScalar.Guid or EmScalar.String or EmScalar.Int))
                throw new SyntaxError($"`{word}` cannot be the key of a map: a key is `Guid`, `string`, `int` or an enum");
            var mark = cursor.At;
            cursor.SkipSpace();
            if (cursor.Peek != '(')
            {
                cursor.At = mark;
                return new EmScalarType(scalar);
            }

            if (isKey)
                throw new SyntaxError("the key of a map takes no range");
            return new EmScalarType(scalar, ParseRange(cursor));
        }

        if (word is "IReadOnlyList" or "List" or "IList" or "IEnumerable" or "IReadOnlyCollection" or "ICollection" or "Array")
            throw new SyntaxError($"`{word}<...>` is a C# type: a list is written `T[]`");
        if (word is "IReadOnlyDictionary" or "Dictionary" or "IDictionary")
            throw new SyntaxError($"`{word}<...>` is a C# type: a map is written `map<K, T>`");
        if (word is "Nullable" or "Option" or "Maybe")
            throw new SyntaxError($"`{word}<...>` is not in the grammar: an optional is written `T?`");
        if (!char.IsUpper(word[0]))
            throw new SyntaxError(
                $"`{word}` is not a scalar ({string.Join(", ", Scalars)}) and not a PascalCase name declared in `types:`");

        var after = cursor.At;
        cursor.SkipSpace();
        if (cursor.Peek == '(')
            throw Note(cursor, word);
        if (cursor.Peek == '<')
            throw new SyntaxError($"`{word}<...>` is not in the grammar: the shapes are `T`, `T?`, `T[]` and `map<K, T>`");
        cursor.At = after;

        var named = resolve(word);
        if (isKey && named is EmRecordType)
            throw new SyntaxError($"`{word}` is a record and cannot be the key of a map: a key is `Guid`, `string`, `int` or an enum");
        return named;
    }

    private static EmRange ParseRange(Cursor cursor)
    {
        var open = cursor.At;
        cursor.TryEat("(");
        cursor.SkipSpace();
        var min = cursor.ReadNumber();
        cursor.SkipSpace();
        if (!cursor.TryEat(".."))
        {
            cursor.At = open;
            throw Note(cursor, null);
        }

        cursor.SkipSpace();
        var max = cursor.ReadNumber();
        cursor.SkipSpace();
        if (!cursor.TryEat(")"))
        {
            cursor.At = open;
            throw Note(cursor, null);
        }

        return new EmRange(min, max);
    }

    /// <summary>A parenthesized note that is no range: say which of the old habits it is.</summary>
    private static SyntaxError Note(Cursor cursor, string? name)
    {
        var rest = cursor.Rest;
        var close = rest.IndexOf(')');
        var note = close < 0 ? rest.Substring(1) : rest.Substring(1, close - 1);
        var written = close < 0 ? rest : rest.Substring(0, close + 1);
        if (note.IndexOf('|') >= 0)
        {
            var cases = string.Join(" | ", note.Split('|').Select(c => c.Trim()));
            return new SyntaxError(name is null
                ? $"`{written}` lists cases: an enum is declared once in the root `types:` section and named here"
                : $"`{name} {written}` declares an enum inline: declare it once in the root `types:` section (`{name}: {cases}`) and name it here (`{name}`)");
        }

        if (note.Trim() == "@param")
            return new SyntaxError("`(@param)` is the last note of a view prop; nothing follows it");
        if (name is null && note.IndexOf("..", StringComparison.Ordinal) < 0 && LooksLikeDashRange(note))
            return new SyntaxError($"`{written}` is not a range: a range is written with two dots, `({note.Trim().Replace("-", "..")})`");
        return new SyntaxError(name is null
            ? $"`{written}` is not a range `(lo..hi)`: a type is followed by no free text, prose goes in a YAML comment"
            : $"`{name}` is followed by `{written}`: a type is followed by no free text, prose goes in a YAML comment");
    }

    private static bool LooksLikeDashRange(string note)
    {
        var parts = note.Trim().Split('-');
        return parts.Length == 2 && TryNumber(parts[0].Trim(), out _, out _) && TryNumber(parts[1].Trim(), out _, out _);
    }

    private static SyntaxError Trailing(Cursor cursor)
    {
        var rest = cursor.Rest;
        if (rest.StartsWith("[]", StringComparison.Ordinal) || rest.StartsWith("?", StringComparison.Ordinal))
            return new SyntaxError(
                $"`{rest}` adds a second shape: a type has one shape, one level deep (`T`, `T?`, `T[]`, `map<K, T>`); a list of lists or an optional list is written by naming a record");
        if (rest.StartsWith("(", StringComparison.Ordinal))
        {
            var close = rest.IndexOf(')');
            var note = close < 0 ? rest : rest.Substring(0, close + 1);
            return new SyntaxError(note.IndexOf("..", StringComparison.Ordinal) >= 0
                ? $"the range `{note}` stands after the shape: a range belongs to the scalar, as in `int (0..100)?`"
                : $"`{note}` follows the type: a type is followed by no free text, prose goes in a YAML comment");
        }

        return new SyntaxError($"`{rest}` follows the type: a type is followed by no free text, prose goes in a YAML comment");
    }

    private static EmLiteral ParseLiteral(Cursor cursor)
    {
        cursor.SkipSpace();
        if (cursor.TryEat("[]"))
            return new EmEmptyListLiteral();
        if (cursor.TryEat("{}"))
            return new EmEmptyMapLiteral();
        if (cursor.Peek == '"')
            return new EmStringLiteral(cursor.ReadQuoted());
        var numberAt = cursor.At;
        if (cursor.ReadNumber() is { } number)
            return new EmNumberLiteral(number, cursor.Text.Substring(numberAt, cursor.At - numberAt).IndexOf('.') < 0);
        var word = cursor.ReadIdentifier();
        return word switch
        {
            "" => throw new SyntaxError(cursor.AtEnd
                ? "a default is expected after `=`: a number, `true`, `false`, a quoted string, an enum case, `none`, `[]` or `{}`"
                : $"`{cursor.Rest}` is not a default: a default is a number, `true`, `false`, a quoted string, an enum case, `none`, `[]` or `{{}}`"),
            "true" => new EmBoolLiteral(true),
            "false" => new EmBoolLiteral(false),
            "none" => new EmNoneLiteral(),
            "null" => throw new SyntaxError("`null` is not a default: the empty optional is written `none`"),
            _ => new EmEnumLiteral(word),
        };
    }

    private sealed class SyntaxError(string message) : Exception(message);

    private sealed class Cursor(string text)
    {
        public string Text { get; } = text;

        public int At { get; set; }

        public bool AtEnd => At >= Text.Length;

        public char Peek => AtEnd ? '\0' : Text[At];

        public string Rest => Text.Substring(At);

        public void SkipSpace()
        {
            while (!AtEnd && char.IsWhiteSpace(Text[At]))
                At++;
        }

        public bool TryEat(string token)
        {
            if (string.CompareOrdinal(Text, At, token, 0, token.Length) != 0)
                return false;
            At += token.Length;
            return true;
        }

        public string ReadIdentifier()
        {
            var start = At;
            if (AtEnd || !IsIdentifierStart(Text[At]))
                return "";
            while (!AtEnd && IsIdentifierPart(Text[At]))
                At++;
            return Text.Substring(start, At - start);
        }

        /// <summary>`-?digits[.digits]`, where a dot that begins `..` is not part of the number.</summary>
        public decimal? ReadNumber()
        {
            var start = At;
            var i = At;
            if (i < Text.Length && Text[i] == '-')
                i++;
            var digits = i;
            while (i < Text.Length && Text[i] >= '0' && Text[i] <= '9')
                i++;
            if (i == digits)
                return null;
            if (i + 1 < Text.Length && Text[i] == '.' && Text[i + 1] >= '0' && Text[i + 1] <= '9')
            {
                i++;
                while (i < Text.Length && Text[i] >= '0' && Text[i] <= '9')
                    i++;
            }

            if (!decimal.TryParse(Text.Substring(start, i - start), NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var value))
                throw new SyntaxError($"`{Text.Substring(start, i - start)}` is too large to be a number");
            At = i;
            return value;
        }

        public string ReadQuoted()
        {
            var value = new StringBuilder();
            for (var i = At + 1; i < Text.Length; i++)
            {
                if (Text[i] == '\\' && i + 1 < Text.Length)
                {
                    value.Append(Text[++i]);
                }
                else if (Text[i] == '"')
                {
                    At = i + 1;
                    return value.ToString();
                }
                else
                {
                    value.Append(Text[i]);
                }
            }

            throw new SyntaxError($"the quoted string {Rest} is not closed");
        }
    }
}
