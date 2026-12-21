using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Emlang.Linting;
using Emlang.Predicates;

namespace Emlang.Lean;

/// <summary>How a document is placed in a Lean project: the namespace its model is elaborated
/// in, the module the notation lives in, further modules to import, and the name of the
/// document for the first line of the file.</summary>
public sealed record LeanOptions(string Namespace)
{
    public string Notation { get; init; } = "Em.Notation";

    public IReadOnlyList<string> Imports { get; init; } = [];

    public string Source { get; init; } = "";
}

/// <summary>A generated Lean file, and what the tool wants said beside it (an invariant it
/// could not translate, with the reason).</summary>
public sealed record LeanOutput(string Text, IReadOnlyList<string> Notes);

/// <summary>
/// The Lean target: an em document printed in the Lean notation `em_model` elaborates
/// (`types`, the slices with their steps, typed props and lifecycle keys as written, the
/// scenarios with their values), followed by the command-by-position matrix as this library
/// resolved it (the elaborator must agree with it cell by cell) and by `em_laws`. It is a
/// printer: what the keys mean is the elaborator's to say, as it is the C# generator's.
/// The one thing it translates is a predicate of `holds:`, which it has as a checked tree:
/// one `Prop` over the state per declared invariant.
///
/// The notation holds one decision model. A document with one is printed as one `em_model`
/// in the namespace of the options. A document with several is printed as one `em_model` per
/// model, in `&lt;Namespace&gt;.&lt;Model&gt;`: every slice goes to the model it is of (the model of its
/// command; of its state element; of the events its steps and its tests name), and every
/// model gets the `types` of the document.
///
/// The output is a function of the text and the options: the same two give the same bytes.
/// A document with lint errors is not a document to generate from; ask <see cref="Linter"/>
/// first. What has no rendering is an <see cref="EmLeanException"/> with the line.
/// </summary>
public static class LeanTarget
{
    /// <summary>The document: one `em_model` per decision model, each with its matrix, its
    /// `em_laws` and one `Prop` per invariant it declares.</summary>
    public static LeanOutput Document(string yaml, LeanOptions options)
    {
        var (doc, spec) = Read(yaml);
        var models = Models(doc, spec);
        if (models.Count == 0)
            throw new EmLeanException("the document declares no decision model (no `s:` element): there is nothing for `em_model` to elaborate", 1, 1);

        var text = new StringBuilder();
        var tests = doc.Slices.SelectMany(s => s.Tests).ToList();
        text.Append("import ").Append(options.Notation).Append('\n');
        foreach (var import in options.Imports)
            text.Append("import ").Append(import).Append('\n');
        text.Append("\n/-!\n").Append(Stamp("em lean", yaml, options)).Append('\n');
        text.Append($"{doc.Slices.Count} slices, {tests.Count} scenarios ({Count(tests, EmTestKind.Decision)} decision, ")
            .Append($"{Count(tests, EmTestKind.Fold)} fold, {Count(tests, EmTestKind.Projection)} projection), {doc.Types.Count} types");
        text.Append(models.Count == 1 ? ".\n" : $"; {models.Count} decision models ({string.Join(", ", models)}), each an `em_model` of its own.\n");
        text.Append("-/\n");

        var notes = new List<string>();
        var writer = new Writer(spec, text);
        foreach (var model in models)
        {
            var name = models.Count == 1 ? options.Namespace : $"{options.Namespace}.{LeanText.Name(model)}";
            text.Append("\nem_model ").Append(name).Append(" where\n");
            writer.Types(doc);
            foreach (var slice in doc.Slices.Where(slice => ModelOf(slice, spec, models) == model))
                writer.Slice(slice);
            writer.Matrix(spec.Lifecycles.Single(l => l.Model == model));
            text.Append("\n/-! What follows from the lifecycle declared above, for any bodies and any context. -/\n");
            text.Append("em_laws ").Append(name).Append('\n');
            if (spec.Model(model) is { Invariants.Count: > 0 } declared)
            {
                text.Append('\n');
                InvariantsOf(spec, declared, name, text, notes);
            }
        }

        return new LeanOutput(text.ToString(), Summed(notes));
    }

    /// <summary>One `Prop` over the state per invariant the document declares, in the
    /// namespace `&lt;Namespace&gt;.Invariant`. The state is the `State` of the model the options'
    /// imports bring in; a derived prop an invariant reads is a parameter of its `Prop`.</summary>
    public static LeanOutput Invariants(string yaml, LeanOptions options)
    {
        var (_, spec) = Read(yaml);
        var text = new StringBuilder();
        foreach (var import in options.Imports)
            text.Append("import ").Append(import).Append('\n');
        text.Append("\n/-!\n").Append(Stamp("em lean --invariants", yaml, options)).Append("-/\n");
        var notes = new List<string>();
        var declaring = spec.Models.Where(m => m.Invariants.Count > 0).ToList();
        foreach (var model in declaring)
        {
            text.Append('\n');
            InvariantsOf(spec, model, declaring.Count == 1 ? options.Namespace : $"{options.Namespace}.{LeanText.Name(model.Name)}", text, notes);
        }

        return new LeanOutput(text.ToString(), Summed(notes));
    }

    private static (EmSubDoc Doc, EmSpec Spec) Read(string yaml)
    {
        var document = EmAst.Parse(yaml);
        if (document.SubDocs.Count != 1)
            throw new EmLeanException($"the text holds {document.SubDocs.Count} YAML documents; the Lean target takes one", 1, 1);
        return (document.SubDocs[0], EmSpec.Of(document.SubDocs[0]));
    }

    private static int Count(IEnumerable<EmTest> tests, EmTestKind kind) => tests.Count(t => t.Kind() == kind);

    /// <summary>The first lines of a generated file: where it came from. The hash is of the
    /// text with its line ends as `\n`, so a checkout that rewrites them does not change it.</summary>
    private static string Stamp(string command, string yaml, LeanOptions options)
    {
        using var sha = System.Security.Cryptography.SHA256.Create();
        var hash = sha.ComputeHash(Encoding.UTF8.GetBytes(yaml.Replace("\r\n", "\n")));
        var hex = string.Concat(hash.Take(8).Select(b => b.ToString("x2", System.Globalization.CultureInfo.InvariantCulture)));
        var source = options.Source.Length == 0 ? "an em document" : options.Source;
        return $"Generated by `{command}` from {source} (sha256 {hex}...). Do not edit: change the document and run the tool again.\n";
    }

    // --- several decision models ----------------------------------------------------------------

    /// <summary>The decision models, in the order the document first has a slice of each.</summary>
    private static IReadOnlyList<string> Models(EmSubDoc doc, EmSpec spec)
    {
        var declared = doc.Slices.SelectMany(s => s.Elements).Where(e => e.Type == EmElementType.State).Select(e => e.Name).Distinct().ToList();
        if (declared.Count == 0)
            return [];
        return [.. doc.Slices.Select(slice => ModelOf(slice, spec, declared)).Distinct()
            .Concat(declared).Distinct().Where(declared.Contains)];
    }

    /// <summary>The model a slice is of: the model whose state element it holds; else the model
    /// of its command (the one its decision tests give); else the model that writes the events
    /// its steps or its tests name; else, for a slice that names none of these, the first.</summary>
    private static string ModelOf(EmSlice slice, EmSpec spec, IReadOnlyList<string> models)
    {
        if (models.Count == 1)
            return models[0];
        if (slice.Elements.FirstOrDefault(e => e.Type == EmElementType.State) is { } state)
            return state.Name;
        if (slice.Elements.FirstOrDefault(e => e.Type == EmElementType.Command) is { } command && spec.LifecycleOf(command.Name) is { } lifecycle)
            return lifecycle.Model;
        var events = slice.Elements.Concat(slice.Tests.SelectMany(t => t.Given)).Where(e => e.Type == EmElementType.Event).Select(e => e.Name);
        var states = slice.Tests.SelectMany(t => t.Given.Concat(t.Then)).Where(e => e.Type == EmElementType.State).Select(e => e.Name);
        return states.Concat(events.Select(name => spec.Lifecycles.FirstOrDefault(l => l.Events.Any(e => e.Event == name))?.Model))
            .FirstOrDefault(model => model is not null && models.Contains(model)) ?? models[0];
    }

    // --- invariants -----------------------------------------------------------------------------

    private static IReadOnlyList<string> Summed(List<string> notes)
    {
        var declared = notes.Count(note => note.StartsWith("+", StringComparison.Ordinal) || note.StartsWith("-", StringComparison.Ordinal));
        if (declared == 0)
            return [];
        var translated = notes.Count(note => note.StartsWith("+", StringComparison.Ordinal));
        return [$"{declared} invariant(s) declared, {translated} translated to a Prop", .. notes.Where(note => note.StartsWith("-", StringComparison.Ordinal)).Select(note => note.Substring(1))];
    }

    private static void InvariantsOf(EmSpec spec, EmDecisionModel model, string @namespace, StringBuilder text, List<string> notes)
    {
        text.Append("namespace ").Append(@namespace).Append(".Invariant\n");
        foreach (var invariant in model.Invariants)
        {
            text.Append('\n');
            try
            {
                text.Append(Invariant(model, invariant));
                notes.Add("+");
            }
            catch (NotSupportedException refused)
            {
                notes.Add($"-invariant \"{invariant.Sentence}\" (line {invariant.Line}) is not translated: {refused.Message}");
                text.Append("-- NOT TRANSLATED: \"").Append(invariant.Sentence).Append("\": ").Append(refused.Message).Append('\n');
            }
        }

        text.Append("\nend ").Append(@namespace).Append(".Invariant\n");
    }

    private static string Invariant(EmDecisionModel model, EmInvariant invariant)
    {
        var predicates = invariant.Holds.Select(h => h.Predicate ?? throw new NotSupportedException($"`{h.Text}` is not a predicate of the language")).ToList();
        var bound = new HashSet<string>(predicates.SelectMany(LeanPredicate.Bound));
        var state = new[] { "s", "state" }.FirstOrDefault(name => !bound.Contains(name)) ?? "em_state";

        var derived = string.Concat(invariant.ReadsDerived().Select(name =>
            model.Derived.FirstOrDefault(d => d.Name == name)?.Signature is { } signature
                ? $" ({LeanText.Name(name)} : State → {string.Concat(signature.Parameters.Select(p => Type(p) + " → "))}{Type(signature.Result)})"
                : throw new NotSupportedException($"the derived prop `{name}` has no type")));

        // The position of a model is its `phase` in Lean, `none` while it is absent.
        string guard;
        if (invariant.During is not { } during)
        {
            guard = $"{state}.phase ≠ none";
        }
        else if (model.PhaseEnum is { } phaseEnum)
        {
            var positions = during.Select(p => $"{state}.phase = some {LeanText.Name(phaseEnum)}.{LeanText.Name(p)}").ToList();
            guard = positions.Count == 1 ? positions[0] : "(" + string.Join(" ∨ ", positions) + ")";
        }
        else
        {
            throw new NotSupportedException("`during:` on a model without phases has no Lean form");
        }

        var holds = predicates.Select(p => LeanPredicate.Of(p, state, model.PhaseEnum)).ToList();
        var text = new StringBuilder();
        text.Append("/-- ").Append(invariant.Sentence);
        text.Append(invariant.During is { } written ? $" (during: {string.Join(", ", written)})" : " (in every position but absent)");
        text.Append(". -/\n");
        text.Append("def ").Append(LeanText.Sentence(invariant.Sentence)).Append(derived).Append($" ({state} : State) : Prop :=\n");
        text.Append("  ").Append(guard).Append(" →\n");
        text.Append(string.Join(" ∧\n", holds.Select(h => "    " + (holds.Count == 1 ? h : $"({h})")))).Append('\n');
        return text.ToString();
    }

    /// <summary>The Lean type an em type is read as, where the tool has to write one itself: the
    /// signature of a derived prop. It is the table of the notation (`scalarTypes`): `decimal`
    /// is an integer count of one unit, a map an association list.</summary>
    internal static string Type(EmType type) => type switch
    {
        EmScalarType scalar => scalar.Scalar switch
        {
            EmScalar.Bool => "Bool",
            EmScalar.Int or EmScalar.Decimal => "Int",
            EmScalar.Byte => "Nat",
            EmScalar.String => "String",
            _ => EmTypeSyntax.NameOf(scalar.Scalar),
        },
        EmEnumType named => LeanText.Name(named.Name),
        EmRecordType named => LeanText.Name(named.Name),
        EmOptionalType optional => $"(Option {Type(optional.Of)})",
        EmListType list => $"(List {Type(list.Of)})",
        EmMapType map => $"(List ({Type(map.Key)} × {Type(map.Value)}))",
        _ => throw new NotSupportedException($"the type `{type}` is not declared"),
    };

    // --- the document ---------------------------------------------------------------------------

    private sealed class Writer(EmSpec spec, StringBuilder text)
    {
        /// <summary>The `types:` section, in document order, except that a record stands after
        /// the records its fields hold: Lean reads a file from the top.</summary>
        public void Types(EmSubDoc doc)
        {
            if (doc.Types.Count == 0)
                return;
            text.Append("\ntypes\n");
            var written = new HashSet<string>();
            var waiting = doc.Types.ToList();
            while (waiting.Count > 0)
            {
                var next = waiting.FirstOrDefault(entry => Held(entry.Name).All(name => written.Contains(name) || waiting.All(w => w.Name != name)))
                    ?? throw new EmLeanException($"the records {string.Join(", ", waiting.Select(w => w.Name))} hold each other: Lean has no structure that holds itself", waiting[0].Line, waiting[0].Column);
                waiting.Remove(next);
                written.Add(next.Name);
                Type(next);
            }
        }

        /// <summary>The records a record holds in its fields (in any shape); none for an enum.</summary>
        private IEnumerable<string> Held(string name) =>
            (spec.Types.Record(name)?.Fields ?? []).Select(field => Base(field.Type)).OfType<EmRecordType>().Select(record => record.Name).Where(held => held != name);

        private static EmType? Base(EmType? type) => type switch
        {
            EmOptionalType optional => optional.Of,
            EmListType list => list.Of,
            EmMapType map => map.Value,
            _ => type,
        };

        private void Type(EmTypeEntry entry)
        {
            var head = $"  {LeanText.Name(entry.Name)}:";
            if (spec.Types.Enum(entry.Name) is { } declared)
                text.Append(head).Append(' ').Append(string.Join(" | ", declared.Cases.Select(LeanText.Name))).Append('\n');
            else if (spec.Types.Record(entry.Name) is { } record)
                text.Append(head).Append(LeanText.Braces([.. record.Fields.Select(f => Declared(f, entry.Line))], 2, head.Length)).Append('\n');
            else
                throw new EmLeanException($"type '{entry.Name}' is neither an enum nor a record", entry.Line, entry.Column);
        }

        public void Slice(EmSlice slice)
        {
            text.Append("\nslice ").Append(LeanText.Quote(slice.Name)).Append('\n');
            foreach (var step in slice.Elements)
                Step(step);
            foreach (var test in slice.Tests)
                Test(test);
        }

        public void Matrix(EmLifecycle lifecycle)
        {
            if (lifecycle.Commands.Count == 0)
                return;
            text.Append("\nmatrix\n");
            foreach (var command in lifecycle.Commands)
            {
                var cells = lifecycle.Positions.Select(position =>
                    lifecycle.IsTaken(command.Command, position) ? "taken"
                    : lifecycle.Answer(command.Command, position) is { } rejection ? LeanText.Name(rejection)
                    : throw new EmLeanException($"command '{command.Command}' does not declare what answers in '{position}'", 1, 1));
                text.Append("  ").Append(LeanText.Name(command.Command)).Append(": ").Append(string.Join(", ", cells)).Append('\n');
            }
        }

        private void Step(EmNode step)
        {
            var head = Head(step);
            text.Append("  ").Append(head);
            if (!step.Type.IsInitiator())
                text.Append(LeanText.Braces([.. step.Props.Select(p => Declared(step, p))], 2, 2 + head.Length));
            text.Append('\n');
            foreach (var key in step.Lifecycle.Where(k => k.Key.Home() == step.Type))
                text.Append("    ").Append(key.Key.Display()).Append(": ").Append(Written(key)).Append('\n');
        }

        /// <summary>The kind key and the name of an element: `c: PlaceBid`, `e: Game / BidPlaced`,
        /// `v: Todo / "Outstanding bids"`, `a: "host" / "Auction catalog"`.</summary>
        private static string Head(EmNode node) => node.Type switch
        {
            EmElementType.Actor => $"a: {LeanText.Quote(node.Swimlane)} / {LeanText.Quote(node.Name)}",
            EmElementType.Automation => $"auto: {LeanText.Quote(node.Swimlane)} / {LeanText.Quote(node.Name)}",
            EmElementType.Command => $"c: {LeanText.Name(node.Name)}",
            EmElementType.Rejection => $"x: {LeanText.Name(node.Name)}",
            EmElementType.Event when node.Swimlane.Length > 0 => $"e: {LeanText.Name(node.Swimlane)} / {LeanText.Name(node.Name)}",
            EmElementType.View => $"v: {(node.Swimlane.Length == 0 ? "" : LeanText.Name(node.Swimlane) + " / ")}{LeanText.Quote(node.Name)}",
            EmElementType.State => $"s: {LeanText.Name(node.Name)}",
            EmElementType.Event => throw new EmLeanException($"event '{node.Name}' names no stream: the notation writes an event as `Stream / Name`", node.Line, node.Column),
            _ => throw new EmLeanException($"a {node.Type.Display()} has no rendering in the Lean notation", node.Line, node.Column),
        };

        private static string Written(EmLifecycleEntry key) =>
            key.ByPosition is { } byPosition ? "{ " + string.Join(", ", byPosition.Select(e => $"{LeanText.Name(e.Key)}: {LeanText.Name(e.Value)}")) + " }"
            : key.IsList ? "[" + string.Join(", ", key.Names.Select(LeanText.Name)) + "]"
            : LeanText.Name(key.Names[0]);

        private string Declared(EmNode step, EmProp prop)
        {
            if (prop.Text is not { } annotation || EmTypeSyntax.ParseProp(annotation, spec.Types.Resolve, out _) is not { } parsed)
                throw new EmLeanException($"prop '{prop.Key}' of {step.Type.Display()} '{step.Name}' has no type of the grammar", prop.Line, prop.Column);
            // A projection argument: an input the projection takes, written `name: type param`.
            return Declared(prop.Key, parsed.Type, parsed.Default, prop.Line) + (parsed.IsParam ? " param" : "");
        }

        private static string Declared(EmField field, int line) =>
            field.Type is { } type ? Declared(field.Name, type, field.Default, field.Line == 0 ? line : field.Line)
            : throw new EmLeanException($"field '{field.Name}' has no type of the grammar", line, 1);

        private static string Declared(string name, EmType type, EmLiteral? @default, int line) =>
            $"{LeanText.Name(name)}: {Spell(type, line)}" + (@default is null ? "" : " = " + Literal(@default, line));

        /// <summary>A type as the grammar spells it, which the notation reads as it stands.</summary>
        private static string Spell(EmType type, int line) => type switch
        {
            EmScalarType { Range: null } scalar => EmTypeSyntax.NameOf(scalar.Scalar),
            EmScalarType { Range: { } range } scalar => $"{EmTypeSyntax.NameOf(scalar.Scalar)} ({Bound(range.Min, line)}..{Bound(range.Max, line)})",
            EmEnumType named => LeanText.Name(named.Name),
            EmRecordType named => LeanText.Name(named.Name),
            EmOptionalType optional => Spell(optional.Of, line) + "?",
            EmListType list => Spell(list.Of, line) + "[]",
            EmMapType map => $"map<{Spell(map.Key, line)}, {Spell(map.Value, line)}>",
            _ => throw new EmLeanException($"the type `{type}` is not declared in `types:`", line, 1),
        };

        private static string Bound(decimal? bound, int line) =>
            bound is not { } value ? ""
            : LeanText.Whole(value) ?? throw new EmLeanException($"the bound {value} of a range is not a whole number", line, 1);

        private static string Literal(EmLiteral literal, int line) => literal switch
        {
            EmNumberLiteral number => LeanText.Whole(number.Value)
                ?? throw new EmLeanException($"the default {number} is not a whole number: a decimal is read as an integer count of one unit", line, 1),
            EmStringLiteral text => LeanText.Quote(text.Value),
            EmEnumLiteral enumCase => LeanText.Name(enumCase.Case),
            _ => literal.ToString(),
        };

        // --- scenarios --------------------------------------------------------------------------

        private void Test(EmTest test)
        {
            text.Append("  test ").Append(LeanText.Quote(test.Name)).Append('\n');
            Section("given", test.Given, pins: false);
            Section("when", test.When, pins: false);
            Section("then", test.Then, pins: true);
        }

        private void Section(string keyword, IReadOnlyList<EmNode> elements, bool pins)
        {
            var pad = new string(' ', 4 + keyword.Length + 1);
            for (var i = 0; i < elements.Count; i++)
            {
                var head = Head(elements[i]);
                var lead = i == 0 ? "    " + keyword + " " : pad;
                text.Append(lead).Append(head)
                    .Append(LeanText.Braces(Values(elements[i], pins), pad.Length, lead.Length + head.Length)).Append('\n');
            }
        }

        private IReadOnlyList<string> Values(EmNode element, bool pins)
        {
            if (element.Props.Count == 0)
                return [];
            var declared = element.Type switch
            {
                EmElementType.Command => spec.FindCommand(element.Name),
                EmElementType.Event => spec.FindEvent(element.Name),
                EmElementType.View => spec.FindView(element.Swimlane.Length == 0 ? element.Name : element.Swimlane + " / " + element.Name),
                EmElementType.State => spec.FindState(element.Name),
                _ => null,
            } ?? throw new EmLeanException($"{element.Type.Display()} '{element.Name}' is used in a test and declared in no slice", element.Line, element.Column);
            return [.. element.Props.Select(prop =>
                declared.Fields.FirstOrDefault(f => f.Name == prop.Key)?.Type is { } type
                    ? $"{LeanText.Name(prop.Key)}: {Value(prop.Value, type, pins)}"
                    : throw new EmLeanException($"prop '{prop.Key}' is not a typed prop of {element.Type.Display()} '{element.Name}'", prop.Line, prop.Column))];
        }

        /// <summary>A value of a test, by the type its prop declares: a text is a string, a
        /// number a number, `true` and `false` a bool, a case of the enum a case, a day a day,
        /// an instant an instant, a YAML null `none`, and every other bare word the name of a
        /// fixture.</summary>
        private string Value(EmValue value, EmType type, bool pins)
        {
            switch (value)
            {
                case EmScalarValue { IsNull: true } when type is EmOptionalType:
                    return "none";
                case EmListValue list when type is EmListType of:
                    return "[" + string.Join(", ", list.Items.Select(item => Value(item, of.Of, pins))) + "]";
                case EmMapValue { Entries.Count: 0 } when type is EmMapType:
                    return "{}";
                case EmScalarValue { IsNull: false } scalar:
                    if (pins && !scalar.IsQuoted && scalar.Text == "minted")
                        return "minted";
                    return (type is EmOptionalType optional ? optional.Of : type) switch
                    {
                        EmScalarType { Scalar: EmScalar.String } => LeanText.Quote(scalar.Text),
                        EmScalarType numeric when numeric.IsNumeric() && EmTypeSyntax.TryNumber(scalar.Text, out var number, out _) =>
                            LeanText.Whole(number) ?? throw new EmLeanException(
                                $"the value {scalar.Text} is not a whole number: a decimal is read as an integer count of one unit", scalar.Line, scalar.Column),
                        EmScalarType { Scalar: EmScalar.Bool } when scalar.Text is "true" or "false" => scalar.Text,
                        EmScalarType { Scalar: EmScalar.DateOnly } when Day(scalar.Text) is { } day => day,
                        EmScalarType { Scalar: EmScalar.DateTimeOffset } when Instant(scalar.Text) is { } instant => instant,
                        EmEnumType named when spec.Types.CasesOf(named).Contains(scalar.Text) => LeanText.Name(scalar.Text),
                        _ => Fixture(scalar, type),
                    };
                default:
                    throw new EmLeanException($"a value of this shape has no rendering where a {type} is expected", value.Line, value.Column);
            }
        }

        /// <summary>`2026-09-30` as `ymd(2026, 9, 30)`; null for a text that is no day. (The word
        /// is not `date`: Lean's own library keeps `date(` as one token.)</summary>
        private static string? Day(string text)
        {
            var parts = text.Split('-');
            return parts.Length == 3 && parts[0].Length == 4 && parts[1].Length == 2 && parts[2].Length == 2
                   && parts.All(part => part.All(c => c >= '0' && c <= '9'))
                ? $"ymd({int.Parse(parts[0], System.Globalization.CultureInfo.InvariantCulture)}, {int.Parse(parts[1], System.Globalization.CultureInfo.InvariantCulture)}, {int.Parse(parts[2], System.Globalization.CultureInfo.InvariantCulture)})"
                : null;
        }

        /// <summary>`2026-09-01T09:00:00Z` as `utc(2026, 9, 1, 9, 0, 0)`, in UTC and to the
        /// second; null for a text that is no instant with an offset, or that holds a part of a second.</summary>
        private static string? Instant(string text)
        {
            var culture = System.Globalization.CultureInfo.InvariantCulture;
            if (text.IndexOf('T') != 10 || !(text.EndsWith("Z", StringComparison.Ordinal) || text.LastIndexOfAny(['+', '-']) > 10)
                || !DateTimeOffset.TryParse(text, culture, System.Globalization.DateTimeStyles.None, out var parsed))
                return null;
            var utc = parsed.UtcDateTime;
            return utc.Ticks % TimeSpan.TicksPerSecond != 0 ? null
                : $"utc({utc.Year}, {utc.Month}, {utc.Day}, {utc.Hour}, {utc.Minute}, {utc.Second})";
        }

        private static string Fixture(EmScalarValue scalar, EmType type) =>
            LeanText.IsPlain(scalar.Text) ? LeanText.Name(scalar.Text)
            : throw new EmLeanException($"'{scalar.Text}' is no value of {type} and no name of a fixture", scalar.Line, scalar.Column);
    }
}
