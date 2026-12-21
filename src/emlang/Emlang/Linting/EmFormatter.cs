using System.Text;

namespace Emlang.Linting;

/// <summary>
/// Canonical emlang YAML formatter: renders from the AST (comments are dropped), 2-space
/// indent, the root `types:` section first (entries and record fields in document order: the
/// order of a record's fields is part of its declaration), slices in document order, the
/// props of every element in the order written (a generator emits positional records from
/// them, so their order is part of the declaration too), test names sorted, element type keys
/// normalized to "long" (command/event/...) or "short" (c/e/...). The lifecycle keys (`absent:`, `during:`, `otherwise:`, `enters:`) are
/// kept in document order on the side of `props:` they were written on; `derived:` and
/// `invariants:` follow, in document order. A value is written as YAML that reads back as the
/// same value: a list as a flow list, a mapping as a flow mapping, a null as `null`, and a
/// scalar that was quoted stays quoted (a quoted `"5"` is a string, a plain `5` a number).
/// </summary>
public static class EmFormatter
{
    public static string Format(EmDocument document, string keyStyle = "long")
    {
        var buf = new StringBuilder();
        for (var i = 0; i < document.SubDocs.Count; i++)
        {
            if (i > 0)
                buf.Append("---\n");
            WriteSubDoc(buf, document.SubDocs[i], keyStyle);
        }

        return buf.ToString();
    }

    private static void WriteSubDoc(StringBuilder buf, EmSubDoc subDoc, string style)
    {
        if (subDoc.Types.Count > 0)
        {
            buf.Append("types:\n");
            foreach (var type in subDoc.Types)
                WriteType(buf, type);
        }

        buf.Append("slices:\n");
        foreach (var slice in subDoc.Slices)
            WriteSlice(buf, slice, style);
    }

    /// <summary>An enum on one line, its cases spaced; a record in block style, one field a
    /// line (a type holding `[`, `{` or `,` cannot sit unquoted in a flow mapping).</summary>
    private static void WriteType(StringBuilder buf, EmTypeEntry type)
    {
        switch (type.Value)
        {
            case EmScalarValue { IsNull: false } cases:
                Line(buf, 1, $"{type.Name}: {string.Join(" | ", cases.Text.Split('|').Select(c => c.Trim()))}");
                break;
            case EmMapValue { Entries.Count: > 0 } record:
                Line(buf, 1, $"{type.Name}:");
                foreach (var field in record.Entries)
                    Line(buf, 2, $"{Scalar(field.Key, flow: false)}: {Annotation(field.Value)}");
                break;
            default:
                Line(buf, 1, $"{type.Name}: {Value(type.Value)}");
                break;
        }
    }

    private static void WriteSlice(StringBuilder buf, EmSlice slice, string style)
    {
        Line(buf, 1, $"{slice.Name}:");

        if (slice.Tests.Count > 0)
        {
            if (slice.Elements.Count > 0)
            {
                Line(buf, 2, "steps:");
                WriteElements(buf, 3, slice.Elements, style, inSteps: true);
            }

            Line(buf, 2, "tests:");
            foreach (var test in slice.Tests.OrderBy(t => t.Name, StringComparer.Ordinal))
                WriteTest(buf, test, style);
        }
        else
        {
            WriteElements(buf, 2, slice.Elements, style, inSteps: true);
        }
    }

    private static void WriteTest(StringBuilder buf, EmTest test, string style)
    {
        Line(buf, 3, $"{test.Name}:");
        WriteTestSection(buf, "given", test.HasGiven, test.Given, style);
        WriteTestSection(buf, "when", test.HasWhen, test.When, style);
        WriteTestSection(buf, "then", test.HasThen, test.Then, style);
    }

    private static void WriteTestSection(
        StringBuilder buf, string label, bool present, IReadOnlyList<EmNode> elements, string style)
    {
        if (!present)
            return;
        Line(buf, 4, $"{label}:");
        WriteElements(buf, 5, elements, style, inSteps: false);
    }

    private static void WriteElements(
        StringBuilder buf, int level, IReadOnlyList<EmNode> elements, string style, bool inSteps)
    {
        foreach (var element in elements)
            WriteElement(buf, level, element, style, inSteps);
    }

    private static void WriteElement(StringBuilder buf, int level, EmNode element, string style, bool inSteps)
    {
        var name = element.Swimlane.Length == 0 ? element.Name : $"{element.Swimlane}/{element.Name}";
        Line(buf, level, $"- {TypeKey(element.Type, style)}: {name}");

        WriteLifecycle(buf, level + 1, element.Lifecycle.Where(e => e.BeforeProps));
        if (element.Props.Count > 0)
        {
            Line(buf, level + 1, "props:");
            // In the order written: the Go reference sorted them, and a generator that emits a
            // positional record from a spec would have its constructor reordered by a format.
            foreach (var prop in element.Props)
                Line(buf, level + 2, $"{prop.Key}: {(inSteps ? Annotation(prop.Value) : Value(prop.Value))}");
        }

        WriteLifecycle(buf, level + 1, element.Lifecycle.Where(e => !e.BeforeProps));
        if (element.Derived is { } derived)
            WriteKey(buf, level + 1, derived);
        if (element.Invariants is { } invariants)
            WriteKey(buf, level + 1, invariants);
    }

    private static void WriteLifecycle(StringBuilder buf, int level, IEnumerable<EmLifecycleEntry> entries)
    {
        foreach (var entry in entries)
            Line(buf, level, entry.ByPosition is { } byPosition
                ? $"{entry.Key.Display()}: {{ {string.Join(", ", byPosition.Select(p => $"{p.Key}: {p.Value}"))} }}"
                : entry.IsList || entry.Names.Count != 1
                    ? $"{entry.Key.Display()}: [{string.Join(", ", entry.Names)}]"
                    : $"{entry.Key.Display()}: {entry.Names[0]}");
    }

    /// <summary>`derived:` and `invariants:` in block style, in document order: a mapping one
    /// entry a line, `holds:` written as a list one predicate a line, any other list of names
    /// (a `during:`) as a flow list.</summary>
    private static void WriteKey(StringBuilder buf, int level, EmProp entry)
    {
        var key = Scalar(entry.Key, flow: false);
        switch (entry.Value)
        {
            case EmMapValue { Entries.Count: > 0 } mapping:
                Line(buf, level, $"{key}:");
                foreach (var inner in mapping.Entries)
                    WriteKey(buf, level + 1, inner);
                break;
            case EmListValue { Items.Count: > 0 } list when entry.Key == "holds":
                Line(buf, level, $"{key}:");
                foreach (var item in list.Items)
                    Line(buf, level + 1, $"- {(item is EmScalarValue scalar ? Scalar(scalar, flow: false) : Value(item))}");
                break;
            case EmScalarValue scalar:
                Line(buf, level, $"{key}: {Scalar(scalar, flow: false)}");
                break;
            default:
                Line(buf, level, $"{key}: {Value(entry.Value)}");
                break;
        }
    }

    private static string TypeKey(EmElementType type, string style) =>
        style == "short"
            ? type switch
            {
                EmElementType.Translator => "t",
                EmElementType.Command => "c",
                EmElementType.Event => "e",
                EmElementType.Rejection => "x",
                EmElementType.View => "v",
                EmElementType.State => "s",
                EmElementType.Actor => "a",
                EmElementType.Automation => "auto",
                _ => "unknown",
            }
            : type.Display();

    /// <summary>A type annotation (a prop in `steps`, a field in `types:`): always a string,
    /// so it is written plain wherever a plain scalar can hold it.</summary>
    private static string Annotation(EmValue value) =>
        value is EmScalarValue { IsNull: false } scalar ? Scalar(scalar.Text, flow: false) : Value(value);

    /// <summary>A value on the right of `key:`, as YAML that reads back as the same value.</summary>
    private static string Value(EmValue value) => value switch
    {
        EmScalarValue scalar => Scalar(scalar, flow: false),
        _ => Flow(value),
    };

    private static string Flow(EmValue value) => value switch
    {
        EmScalarValue scalar => Scalar(scalar, flow: true),
        EmListValue list => "[" + string.Join(", ", list.Items.Select(Flow)) + "]",
        EmMapValue { Entries.Count: 0 } => "{}",
        EmMapValue mapping =>
            "{ " + string.Join(", ", mapping.Entries.Select(e => $"{Scalar(e.Key, flow: true)}: {Flow(e.Value)}")) + " }",
        _ => "null",
    };

    private static string Scalar(EmScalarValue scalar, bool flow) =>
        scalar.IsNull ? "null"
        : scalar.IsQuoted ? Quoted(scalar.Text)
        : Scalar(scalar.Text, flow);

    /// <summary>Plain where a plain scalar holds the text, double-quoted where it does not.</summary>
    private static string Scalar(string text, bool flow) => NeedsQuotes(text, flow) ? Quoted(text) : text;

    private static bool NeedsQuotes(string text, bool flow)
    {
        if (text.Length == 0 || char.IsWhiteSpace(text[0]) || char.IsWhiteSpace(text[text.Length - 1]))
            return true;
        if ("!&*?|>@`%{}[],#\"'".IndexOf(text[0]) >= 0)
            return true;
        if (text[0] == '-' && (text.Length == 1 || text[1] == ' '))
            return true;
        if (text.IndexOf(": ", StringComparison.Ordinal) >= 0 || text.IndexOf(" #", StringComparison.Ordinal) >= 0
            || text[text.Length - 1] == ':' || text.IndexOf('\n') >= 0)
            return true;
        return flow && text.IndexOfAny([',', '[', ']', '{', '}']) >= 0;
    }

    private static string Quoted(string text) =>
        "\"" + text.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\n", "\\n").Replace("\t", "\\t") + "\"";

    private static void Line(StringBuilder buf, int level, string text) =>
        buf.Append(' ', level * 2).Append(text).Append('\n');
}
