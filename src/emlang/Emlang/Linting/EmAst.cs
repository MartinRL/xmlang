using YamlDotNet.Core;
using YamlDotNet.RepresentationModel;

namespace Emlang.Linting;

/// <summary>
/// Line/column-aware AST over emlang YAML, ported from the Go reference parser
/// (github.com/emlang-project/emlang internal/parser + internal/ast) and extended with the
/// dialect's kinds: `s:` state (RFC emlang-0002) and `a:`/`auto:` initiators (RFC emlang-0005),
/// with the four lifecycle keys (`absent:`, `during:`, `otherwise:`, `enters:`) an element
/// may carry beside `props:`, with `derived:` and `invariants:` on a state element, and with
/// the root `types:` section. Slices in document order, per-YAML-document sub-docs
/// (--- separated), swimlane split at the first '/', GWT test sections with type validation.
/// Every prop and every value keeps its line and column.
/// This is the ONE reader of the YAML: `em lint`, `em parse`, `em fmt` and `em matrix` operate
/// on it, and <see cref="Emlang.EmSpec"/> (what xmlang and a generator resolve against) is
/// built from it. Nothing else in the library walks a YAML node.
/// </summary>
public enum EmElementType { Translator, Command, Event, Rejection, View, State, Actor, Automation }

public static class EmElementTypes
{
    public static string Display(this EmElementType type) => type switch
    {
        EmElementType.Translator => "translator",
        EmElementType.Command => "command",
        EmElementType.Event => "event",
        EmElementType.Rejection => "rejection",
        EmElementType.View => "view",
        EmElementType.State => "state",
        EmElementType.Actor => "actor",
        EmElementType.Automation => "automation",
        _ => "unknown",
    };

    /// <summary>Initiators (RFC emlang-0005): actors, automations, and translators.</summary>
    public static bool IsInitiator(this EmElementType type) =>
        type is EmElementType.Translator or EmElementType.Actor or EmElementType.Automation;

    /// <summary>The one-letter kind the model (<see cref="Emlang.EmElement"/>) uses: `c`, `e`,
    /// `x`, `v` or `s`; `?` for an initiator, which is no element of the model.</summary>
    public static char Kind(this EmElementType type) => type switch
    {
        EmElementType.Command => 'c',
        EmElementType.Event => 'e',
        EmElementType.Rejection => 'x',
        EmElementType.View => 'v',
        EmElementType.State => 's',
        _ => '?',
    };
}

/// <summary>What a test is, by its shape ("Decision models", 2 and 4): a decision test has a
/// `when`; a fold test has none, gives events and nothing else, and pins exactly one state; a
/// projection test has none, gives events and nothing else, and pins exactly one view.</summary>
public enum EmTestKind { Decision, Fold, Projection, Other }

public static class EmTests
{
    /// <summary>The kind of a test, as the linter's rules read it.</summary>
    public static EmTestKind Kind(this EmTest test)
    {
        if (test.When.Count > 0)
            return EmTestKind.Decision;
        if (test.Then.Count != 1 || test.Given.Count == 0 || test.Given.Any(e => e.Type != EmElementType.Event))
            return EmTestKind.Other;
        return test.Then[0].Type switch
        {
            EmElementType.State => EmTestKind.Fold,
            EmElementType.View => EmTestKind.Projection,
            _ => EmTestKind.Other,
        };
    }
}

/// <summary>Name conventions shared by the linter, the formatter and xmlang (RFC emlang-0004
/// role normalization; RFC emlang-0005 legacy-trigger classification).</summary>
public static class EmNames
{
    /// <summary>Strip leading non-letter/digit characters (emoji, joiners, whitespace), trim, lowercase.</summary>
    public static string NormalizeRole(string swimlane)
    {
        var i = 0;
        while (i < swimlane.Length && !char.IsLetterOrDigit(swimlane[i]))
            i++;
        return swimlane.Substring(i).Trim().ToLowerInvariant();
    }

    /// <summary>A role as a name: the leading decoration stripped, trimmed, the case kept
    /// (`🧑‍🎓 Player` is `Player`). What an implicit persona is called.</summary>
    public static string UndecoratedRole(string swimlane)
    {
        var i = 0;
        while (i < swimlane.Length && !char.IsLetterOrDigit(swimlane[i]))
            i++;
        return swimlane.Substring(i).Trim();
    }

    /// <summary>What is left of a name once a generator has made a member name of it: its
    /// letters and digits, case ignored. Two invariant sentences, two derived props, or a
    /// derived prop and a state prop with one key would be one member (`the deck is full.` and
    /// `The deck is full`; `totalScore` and `TotalScore`): the linter refuses the second
    /// (`em-invariant-malformed`), so that no generator has to number it.</summary>
    public static string NameKey(string name) =>
        new([.. name.Where(char.IsLetterOrDigit).Select(char.ToLowerInvariant)]);

    /// <summary>Decider rule 8: an actor prop of an event is `&lt;verb&gt;By`, or `&lt;role&gt;Id` for one
    /// of the normalized roles of its slice's actors. One definition: `em-actor-identity`
    /// counts them, and <see cref="Emlang.EmSpec.ActorPropsOf"/> names them.</summary>
    public static bool IsActorProp(string prop, IReadOnlyList<string> actorRoles) =>
        prop.EndsWith("By", StringComparison.Ordinal)
        || actorRoles.Any(role => prop.ToLowerInvariant().StartsWith(role, StringComparison.Ordinal)
                                  && prop.EndsWith("Id", StringComparison.OrdinalIgnoreCase));
}

/// <summary>The four lifecycle keys (emlang-dialect.md, "The lifecycle"): what a model answers
/// while it is absent, the positions a command is taken in, what the command answers
/// elsewhere, and the phase an event leads to.</summary>
public enum EmLifecycleKey { Absent, During, Otherwise, Enters }

public static class EmLifecycleKeys
{
    public static string Display(this EmLifecycleKey key) => key switch
    {
        EmLifecycleKey.Absent => "absent",
        EmLifecycleKey.During => "during",
        EmLifecycleKey.Otherwise => "otherwise",
        _ => "enters",
    };

    /// <summary>The one element kind a lifecycle key belongs on.</summary>
    public static EmElementType Home(this EmLifecycleKey key) => key switch
    {
        EmLifecycleKey.Absent => EmElementType.State,
        EmLifecycleKey.Enters => EmElementType.Event,
        _ => EmElementType.Command,
    };
}

/// <summary>One lifecycle key as written on an element: its names (one for a scalar, several
/// for a list, the values for a mapping), whether it was written as a list, whether the value
/// has the shape of a name, a list of names or a mapping of names at all, whether it stood
/// before `props:` (the formatter keeps that), and where. The parser records the key on
/// whatever element carries it, in whatever of the three shapes; the linter refuses the ones
/// on the wrong kind of element or inside a test, and the shapes a key does not take
/// (`em-lifecycle-unknown`).</summary>
public sealed record EmLifecycleEntry(
    EmLifecycleKey Key,
    IReadOnlyList<string> Names,
    bool IsList,
    bool IsWellFormed,
    bool BeforeProps,
    int Line,
    int Column)
{
    /// <summary>The value written as a mapping (`otherwise: { lobby: NotStarted, ended: AlreadyEnded }`),
    /// position to rejection name in document order; null for a name or a list.</summary>
    public IReadOnlyList<KeyValuePair<string, string>>? ByPosition { get; init; }
}

/// <summary>A value as it is written: a scalar, a sequence or a mapping, with its position.</summary>
public abstract record EmValue(int Line, int Column);

/// <summary>A scalar. <paramref name="Text"/> is what YAML reads; <paramref name="IsQuoted"/>
/// says it was not written plain (quotes, or a block scalar): a quoted `"5"` is a string, a
/// plain `5` a number; <paramref name="IsNull"/> says it was a plain `null`, `~` or nothing.</summary>
public sealed record EmScalarValue(string Text, bool IsQuoted, bool IsNull, int Line, int Column) : EmValue(Line, Column);

/// <summary>A sequence, in document order.</summary>
public sealed record EmListValue(IReadOnlyList<EmValue> Items, int Line, int Column) : EmValue(Line, Column);

/// <summary>A mapping, in document order.</summary>
public sealed record EmMapValue(IReadOnlyList<EmProp> Entries, int Line, int Column) : EmValue(Line, Column);

/// <summary>One entry of a `props:` mapping (or of any mapping value): the key, the value as
/// written and where the key stands. In `steps` the value is a type annotation; in a test it
/// is a fixture value.</summary>
public sealed record EmProp(string Key, EmValue Value, int Line, int Column)
{
    /// <summary>The scalar text; null when the value is a null, a sequence or a mapping.</summary>
    public string? Text => Value is EmScalarValue { IsNull: false } scalar ? scalar.Text : null;
}

/// <summary>One entry of the root `types:` section as written: an enum (a scalar,
/// `lobby | started | ended`) or a record (a mapping from field to annotation). What the value
/// means, and whether it is either, is the type analysis's to say (`em-type-malformed`).</summary>
public sealed record EmTypeEntry(string Name, EmValue Value, int Line, int Column);

public sealed record EmNode(
    EmElementType Type,
    string Name,
    string Swimlane,
    IReadOnlyList<EmProp> Props,
    int Line,
    int Column)
{
    /// <summary>The lifecycle keys written beside `props:`, in document order.</summary>
    public IReadOnlyList<EmLifecycleEntry> Lifecycle { get; init; } = [];

    /// <summary>`derived:` as written beside `props:` (a mapping from a name to `T` or to
    /// `T1, ..., Tn -> T`); null when the key is not there. It belongs on a state element in
    /// `steps`; the parser records it wherever it is written and the linter refuses the rest.</summary>
    public EmProp? Derived { get; init; }

    /// <summary>`invariants:` as written beside `props:` (a mapping from a sentence to
    /// `holds:` and an optional `during:`); null when the key is not there. Same placement rule.</summary>
    public EmProp? Invariants { get; init; }
}

/// <summary>The Has* flags record which section keys were present in the source
/// (the Go AST's HasGiven/HasWhen/HasThen), so fmt can round-trip empty sections.</summary>
public sealed record EmTest(
    string Name,
    IReadOnlyList<EmNode> Given,
    IReadOnlyList<EmNode> When,
    IReadOnlyList<EmNode> Then,
    bool HasGiven = false,
    bool HasWhen = false,
    bool HasThen = false)
{
    /// <summary>Where the test's name stands.</summary>
    public int Line { get; init; }
    public int Column { get; init; }
}

public sealed record EmSlice(
    string Name,
    IReadOnlyList<EmNode> Elements,
    IReadOnlyList<EmTest> Tests)
{
    /// <summary>Where the slice's name stands.</summary>
    public int Line { get; init; }
    public int Column { get; init; }
}

public sealed record EmSubDoc(IReadOnlyList<EmSlice> Slices)
{
    /// <summary>The root `types:` section, in document order; empty when there is none.</summary>
    public IReadOnlyList<EmTypeEntry> Types { get; init; } = [];
}

public sealed record EmDocument(IReadOnlyList<EmSubDoc> SubDocs)
{
    /// <summary>Distinct slice names across all sub-documents (later docs shadow earlier
    /// ones by name, mirroring the Go parser's merged map).</summary>
    public int SliceCount =>
        SubDocs.SelectMany(d => d.Slices).Select(s => s.Name).Distinct().Count();
}

public static class EmAst
{
    private static readonly Dictionary<string, EmElementType> Prefixes = new()
    {
        ["t"] = EmElementType.Translator,
        ["translator"] = EmElementType.Translator,
        ["c"] = EmElementType.Command,
        ["cmd"] = EmElementType.Command,
        ["command"] = EmElementType.Command,
        ["e"] = EmElementType.Event,
        ["evt"] = EmElementType.Event,
        ["event"] = EmElementType.Event,
        ["x"] = EmElementType.Rejection,
        ["rej"] = EmElementType.Rejection,
        ["rejection"] = EmElementType.Rejection,
        ["v"] = EmElementType.View,
        ["view"] = EmElementType.View,
        ["s"] = EmElementType.State,
        ["st"] = EmElementType.State,
        ["state"] = EmElementType.State,
        ["a"] = EmElementType.Actor,
        ["actor"] = EmElementType.Actor,
        ["auto"] = EmElementType.Automation,
        ["automation"] = EmElementType.Automation,
    };

    private static readonly Dictionary<string, EmLifecycleKey> LifecycleKeys = new()
    {
        ["absent"] = EmLifecycleKey.Absent,
        ["during"] = EmLifecycleKey.During,
        ["otherwise"] = EmLifecycleKey.Otherwise,
        ["enters"] = EmLifecycleKey.Enters,
    };

    /// <summary>Parses emlang YAML. Throws <see cref="EmSyntaxException"/> (a
    /// <see cref="FormatException"/>) with the line and the column when the text is not YAML
    /// or its structure is not the dialect's; the wording is the Go parser's.</summary>
    public static EmDocument Parse(string yaml)
    {
        var subDocs = new List<EmSubDoc>();
        foreach (var document in Load(yaml).Documents)
            subDocs.Add(ParseDocument(document.RootNode));

        return new EmDocument(subDocs);
    }

    /// <summary>Any YAML text as a value (its first document; null for an empty text): what
    /// <see cref="LintConfig"/> reads the tool's configuration through, so that this stays the
    /// one file that names the YAML parser.</summary>
    internal static EmValue? ParseValue(string yaml) =>
        Load(yaml).Documents is { Count: > 0 } documents && !IsNull(documents[0].RootNode) ? Convert(documents[0].RootNode) : null;

    private static EmSyntaxException At(YamlNode node, string message) =>
        new(message, LineOf(node), ColumnOf(node));

    private static YamlStream Load(string yaml)
    {
        var stream = new YamlStream();
        try
        {
            stream.Load(new StringReader(yaml));
        }
        catch (YamlException ex)
        {
            throw new EmSyntaxException(
                $"yaml parse error at line {ex.Start.Line}, column {ex.Start.Column}: {ex.Message}",
                (int)ex.Start.Line, (int)ex.Start.Column, ex);
        }

        return stream;
    }

    private static EmSubDoc ParseDocument(YamlNode root)
    {
        if (IsNull(root))
            return new EmSubDoc([]);
        if (root is not YamlMappingNode mapping)
            throw At(root, $"expected mapping at root, got {root.NodeType} at line {LineOf(root)}");

        IReadOnlyList<EmSlice> slices = [];
        IReadOnlyList<EmTypeEntry> types = [];
        foreach (var entry in mapping.Children)
        {
            var key = KeyOf(entry.Key);
            if (key == "slices")
                slices = ParseSlices(entry.Value);
            else if (key == "types")
                types = ParseTypes(entry.Value);
            else
                throw At(entry.Key, $"unknown top-level key \"{key}\" at line {LineOf(entry.Key)}");
        }

        return new EmSubDoc(slices) { Types = types };
    }

    /// <summary>The root `types:` section: a mapping from a name to an enum or a record. The
    /// entries are kept as written; only a section that is no mapping at all is a parse error.</summary>
    private static IReadOnlyList<EmTypeEntry> ParseTypes(YamlNode node)
    {
        if (IsNull(node))
            return [];
        if (node is not YamlMappingNode mapping)
            throw At(node, $"types must be a mapping at line {LineOf(node)}");

        return [.. mapping.Children.Select(entry =>
            new EmTypeEntry(KeyOf(entry.Key), Convert(entry.Value), LineOf(entry.Key), ColumnOf(entry.Key)))];
    }

    private static IReadOnlyList<EmSlice> ParseSlices(YamlNode node)
    {
        if (IsNull(node))
            return [];
        if (node is not YamlMappingNode mapping)
            throw At(node, $"slices must be a mapping at line {LineOf(node)}");

        var slices = new List<EmSlice>();
        foreach (var entry in mapping.Children)
        {
            var name = KeyOf(entry.Key);
            try
            {
                slices.Add(ParseSlice(name, entry.Value) with { Line = LineOf(entry.Key), Column = ColumnOf(entry.Key) });
            }
            catch (EmSyntaxException ex)
            {
                throw new EmSyntaxException($"slice \"{name}\": {ex.Message}", ex.Line, ex.Column, ex);
            }
        }

        return slices;
    }

    private static EmSlice ParseSlice(string name, YamlNode node)
    {
        if (IsNull(node))
            return new EmSlice(name, [], []);

        switch (node)
        {
            case YamlSequenceNode sequence:
                var elements = ParseElementList(sequence);
                if (elements.Count == 0)
                    throw At(node, $"slice must have at least one element at line {LineOf(node)}");
                return new EmSlice(name, elements, []);

            case YamlMappingNode mapping:
                IReadOnlyList<EmNode>? steps = null;
                IReadOnlyList<EmTest> tests = [];
                foreach (var entry in mapping.Children)
                {
                    var key = KeyOf(entry.Key);
                    switch (key)
                    {
                        case "steps":
                            if (IsNull(entry.Value))
                            {
                                steps = [];
                            }
                            else
                            {
                                steps = Wrap("steps", () => ParseElementList(entry.Value));
                                if (steps.Count == 0)
                                    throw At(entry.Value, $"steps must have at least one element at line {LineOf(entry.Value)}");
                            }
                            break;
                        case "tests":
                            tests = Wrap("tests", () => ParseTests(entry.Value));
                            break;
                        default:
                            throw At(entry.Key, $"unknown slice key \"{key}\" at line {LineOf(entry.Key)}");
                    }
                }

                if (steps is null)
                    throw At(node, $"extended slice must have 'steps' at line {LineOf(node)}");
                return new EmSlice(name, steps, tests);

            default:
                throw At(node, $"slice must be a sequence or mapping at line {LineOf(node)}");
        }
    }

    private static IReadOnlyList<EmTest> ParseTests(YamlNode node)
    {
        if (IsNull(node))
            return [];
        if (node is not YamlMappingNode mapping)
            throw At(node, $"tests must be a mapping at line {LineOf(node)}");

        var tests = new List<EmTest>();
        foreach (var entry in mapping.Children)
        {
            var name = KeyOf(entry.Key);
            try
            {
                tests.Add(ParseTest(name, entry.Value) with { Line = LineOf(entry.Key), Column = ColumnOf(entry.Key) });
            }
            catch (EmSyntaxException ex)
            {
                throw new EmSyntaxException($"test \"{name}\": {ex.Message}", ex.Line, ex.Column, ex);
            }
        }

        return tests;
    }

    private static readonly EmElementType[] AllowedGiven =
        [EmElementType.Event, EmElementType.View, EmElementType.State];
    private static readonly EmElementType[] AllowedWhen = [EmElementType.Command];
    private static readonly EmElementType[] AllowedThen =
        [EmElementType.Event, EmElementType.View, EmElementType.Rejection, EmElementType.State];

    private static EmTest ParseTest(string name, YamlNode node)
    {
        if (IsNull(node))
            return new EmTest(name, [], [], []);
        if (node is not YamlMappingNode mapping)
            throw At(node, $"test must be a mapping at line {LineOf(node)}");

        IReadOnlyList<EmNode> given = [], when = [], then = [];
        bool hasGiven = false, hasWhen = false, hasThen = false;
        foreach (var entry in mapping.Children)
        {
            var key = KeyOf(entry.Key);
            switch (key)
            {
                case "given":
                    given = ParseTestSection("given", entry.Value, AllowedGiven);
                    hasGiven = true;
                    break;
                case "when":
                    when = ParseTestSection("when", entry.Value, AllowedWhen);
                    hasWhen = true;
                    break;
                case "then":
                    then = ParseTestSection("then", entry.Value, AllowedThen);
                    hasThen = true;
                    break;
                default:
                    throw At(entry.Key, $"unknown test key \"{key}\" at line {LineOf(entry.Key)}");
            }
        }

        return new EmTest(name, given, when, then, hasGiven, hasWhen, hasThen);
    }

    private static IReadOnlyList<EmNode> ParseTestSection(
        string section, YamlNode node, EmElementType[] allowed)
    {
        if (IsNull(node))
            return [];
        var elements = Wrap(section, () => ParseElementList(node));
        foreach (var element in elements)
        {
            if (Array.IndexOf(allowed, element.Type) < 0)
                throw new EmSyntaxException($"{section}: {element.Type.Display()} not allowed at line {element.Line}", element.Line, element.Column);
        }

        return elements;
    }

    private static IReadOnlyList<EmNode> ParseElementList(YamlNode node)
    {
        if (node is not YamlSequenceNode sequence)
            throw At(node, $"expected sequence at line {LineOf(node)}");

        var elements = new List<EmNode>();
        foreach (var item in sequence.Children)
            elements.Add(ParseElement(item));

        return elements;
    }

    private static EmNode ParseElement(YamlNode node)
    {
        if (node is not YamlMappingNode mapping)
            throw At(node, $"element must be a mapping at line {LineOf(node)}");

        var line = LineOf(node);
        var column = ColumnOf(node);
        EmElementType? type = null;
        var name = "";
        var swimlane = "";
        IReadOnlyList<EmProp> props = [];
        var lifecycle = new List<EmLifecycleEntry>();
        var hasProps = false;
        EmProp? derived = null, invariants = null;

        foreach (var entry in mapping.Children)
        {
            var key = KeyOf(entry.Key);
            var keyLine = LineOf(entry.Key);

            if (key == "props")
            {
                props = Wrap($"props at line {LineOf(entry.Value)}", () => ParseProps(entry.Value));
                hasProps = true;
                continue;
            }

            if (LifecycleKeys.TryGetValue(key, out var lifecycleKey))
            {
                lifecycle.Add(ParseLifecycle(lifecycleKey, entry.Key, entry.Value, beforeProps: !hasProps));
                continue;
            }

            if (key is "derived" or "invariants")
            {
                var written = new EmProp(key, Convert(entry.Value), keyLine, ColumnOf(entry.Key));
                if (key == "derived")
                    derived = written;
                else
                    invariants = written;
                continue;
            }

            if (Prefixes.TryGetValue(key, out var elementType))
            {
                if (type is not null)
                    throw new EmSyntaxException($"element has multiple type keys at line {line}", line, column);
                type = elementType;

                name = (entry.Value as YamlScalarNode)?.Value?.Trim() ?? "";
                if (name.Length == 0)
                    throw At(entry.Key, $"element {elementType.Display()} has no name at line {keyLine}");
                if (name.EndsWith("/", StringComparison.Ordinal))
                    throw At(entry.Key, $"element name must not end with '/' at line {keyLine}");

                var slash = name.IndexOf('/');
                if (slash >= 0)
                {
                    swimlane = name.Substring(0, slash).Trim();
                    name = name.Substring(slash + 1).Trim();
                }

                if (swimlane.Length > 0 && name.Length == 0)
                    throw At(entry.Key, $"element {elementType.Display()} has empty name after swimlane at line {keyLine}");
            }
            else
            {
                throw At(entry.Key, $"unknown key \"{key}\" at line {keyLine}");
            }
        }

        if (type is null)
            throw new EmSyntaxException($"element missing type at line {line}", line, column);

        return new EmNode(type.Value, name, swimlane, props, line, column)
        {
            // Without a props key there is nothing to stand before.
            Lifecycle = hasProps ? lifecycle : [.. lifecycle.Select(e => e with { BeforeProps = false })],
            Derived = derived,
            Invariants = invariants,
        };
    }

    /// <summary>A lifecycle value is one name, a list of names, or a mapping from name to
    /// name. Anything else is kept as far as it can be read, marked ill-formed, and left to
    /// the linter to refuse; so is the question which key takes which shape.</summary>
    private static EmLifecycleEntry ParseLifecycle(
        EmLifecycleKey key, YamlNode keyNode, YamlNode value, bool beforeProps)
    {
        var pairs = value is YamlMappingNode mapping
            ? mapping.Children.Select(e => (Key: NameOf(e.Key), Value: NameOf(e.Value))).ToList()
            : null;
        var names = value switch
        {
            YamlScalarNode => [NameOf(value)],
            YamlSequenceNode sequence => sequence.Children.Select(NameOf).ToList(),
            _ => pairs?.Select(p => p.Value).ToList() ?? [],
        };
        return new EmLifecycleEntry(
            key,
            [.. names.Where(n => n is not null).Select(n => n!)],
            value is YamlSequenceNode,
            names.Count > 0 && names.All(n => n is not null) && (pairs is null || pairs.All(p => p.Key is not null)),
            beforeProps,
            LineOf(keyNode),
            ColumnOf(keyNode))
        {
            ByPosition = pairs is null
                ? null
                : [.. pairs.Where(p => p.Key is not null && p.Value is not null)
                    .Select(p => new KeyValuePair<string, string>(p.Key!, p.Value!))],
        };
    }

    private static string? NameOf(YamlNode node) =>
        node is YamlScalarNode { Value: { } text } scalar && !IsNull(scalar) && text.Trim().Length > 0
            ? text.Trim()
            : null;

    private static IReadOnlyList<EmProp> ParseProps(YamlNode node)
    {
        if (IsNull(node))
            return [];
        if (node is not YamlMappingNode mapping)
            throw At(node, "props must be a mapping");

        return Entries(mapping);
    }

    private static IReadOnlyList<EmProp> Entries(YamlMappingNode mapping) =>
        [.. mapping.Children.Select(entry =>
            new EmProp(KeyOf(entry.Key), Convert(entry.Value), LineOf(entry.Key), ColumnOf(entry.Key)))];

    private static EmValue Convert(YamlNode node) => node switch
    {
        YamlScalarNode scalar => new EmScalarValue(
            scalar.Value ?? "", scalar.Style != ScalarStyle.Plain, IsNull(scalar), LineOf(node), ColumnOf(node)),
        YamlSequenceNode sequence => new EmListValue([.. sequence.Children.Select(Convert)], LineOf(node), ColumnOf(node)),
        YamlMappingNode mapping => new EmMapValue(Entries(mapping), LineOf(node), ColumnOf(node)),
        _ => new EmScalarValue("", false, true, LineOf(node), ColumnOf(node)),
    };

    private static T Wrap<T>(string context, Func<T> parse)
    {
        try
        {
            return parse();
        }
        catch (EmSyntaxException ex)
        {
            throw new EmSyntaxException($"{context}: {ex.Message}", ex.Line, ex.Column, ex);
        }
    }

    private static bool IsNull(YamlNode node) =>
        node is YamlScalarNode { Style: ScalarStyle.Plain } scalar
        && (string.IsNullOrEmpty(scalar.Value) || scalar.Value == "~" || scalar.Value == "null");

    private static string KeyOf(YamlNode key) =>
        (key as YamlScalarNode)?.Value ?? key.ToString() ?? "";

    private static int LineOf(YamlNode node) => (int)node.Start.Line;

    private static int ColumnOf(YamlNode node) => (int)node.Start.Column;
}
