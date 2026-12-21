using System.Collections.Generic;
using System.IO;
using System.Linq;
using YamlDotNet.Core;
using YamlDotNet.RepresentationModel;

namespace Xmlang;

/// <summary>
/// Parses an xmlang document into <see cref="XmSpec"/>. RepresentationModel, so quoted
/// "Todo / Outstanding bids" keys survive verbatim. Structural only: whether a reference
/// resolves is <see cref="XmLinter"/>'s to say. What the parser cannot place it does not drop:
/// a key the specification does not define where it fixes the keys, and a value that has not
/// the shape it fixes, are recorded in <see cref="XmSpec.Shape"/> (a leftover `role: host`
/// would otherwise parse to a persona with no roles, who is rendered nothing, silently).
/// One YAML document per file.
/// </summary>
public static class XmParser
{
    private static readonly string[] RootKeys = ["xmlang", "model", "personas", "surfaces", "journeys", "labels", "tokens"];
    private static readonly string[] PersonaKeys = ["roles", "props"];
    private static readonly string[] SurfaceKeys = ["compose", "for", "during", "props"];
    private static readonly string[] ViewItemKeys = ["v", "fields", "self"];
    private static readonly string[] CommandItemKeys = ["c", "prominence", "confirm", "then"];
    private static readonly string[] TierKeys = ["primary", "secondary", "on-demand"];
    private static readonly string[] JourneyKeys = ["slices", "for", "props"];
    private static readonly string[] ReservedLabelKeys = ["$self", "$empty", "$confirm", "$values"];

    public static XmSpec Parse(string yamlText)
    {
        var stream = new YamlStream();
        stream.Load(new StringReader(yamlText));
        var shape = new List<XmShapeFinding>();
        if (stream.Documents.Count > 1)
            Malformed(shape, $"the file holds {stream.Documents.Count} YAML documents; an Experience Model is one document, and only the first is read");

        var root = new YamlMappingNode();
        if (stream.Documents.Count > 0 && !IsNull(stream.Documents[0].RootNode))
        {
            if (stream.Documents[0].RootNode is YamlMappingNode mapping)
                root = mapping;
            else
                Malformed(shape, "the root of the document must be a mapping");
        }

        UnknownKeys(root, "the root", RootKeys, shape);
        var labels = Labels(root, shape);
        return new XmSpec(
            Scalar(root, "xmlang"),
            Models(root, shape),
            Personas(root, shape),
            Surfaces(root, shape),
            Journeys(root, shape),
            labels.ToDictionary(l => l.Key, l => l.Value),
            Tokens(root))
        {
            Locales = [.. labels.Select(l => l.Key)],
            Shape = shape,
        };
    }

    private static IReadOnlyList<string> Models(YamlMappingNode root, List<XmShapeFinding> shape)
    {
        switch (Child(root, "model"))
        {
            case null:
                return [];
            case YamlScalarNode { Value: { } single } scalar when !IsNull(scalar):
                return [single];
            case YamlSequenceNode list:
                return Strings(list, "'model'", shape);
            default:
                Malformed(shape, "'model' must be a string or a list of strings");
                return [];
        }
    }

    private static IReadOnlyList<XmPersona> Personas(YamlMappingNode root, List<XmShapeFinding> shape) =>
        [.. Entries(root, "personas", shape).Select(p => Persona(Name(p.Key), p.Value, shape))];

    private static XmPersona Persona(string name, YamlNode value, List<XmShapeFinding> shape)
    {
        var owner = $"persona '{name}'";
        if (Definition(value, owner, shape) is not { } definition)
            return new XmPersona(name, []);
        UnknownKeys(definition, owner, PersonaKeys, shape);
        return new XmPersona(name, StringList(definition, "roles", owner, shape));
    }

    private static IReadOnlyList<XmSurface> Surfaces(YamlMappingNode root, List<XmShapeFinding> shape) =>
        [.. Entries(root, "surfaces", shape).Select(s => Surface(Name(s.Key), s.Value, shape))];

    private static XmSurface Surface(string name, YamlNode value, List<XmShapeFinding> shape)
    {
        var owner = $"surface '{name}'";
        if (Definition(value, owner, shape) is not { } definition)
            return new XmSurface(name, [], XmDuring.All, []);
        UnknownKeys(definition, owner, SurfaceKeys, shape);

        var compose = new List<XmComposeItem>();
        switch (Child(definition, "compose"))
        {
            case null:
                break;
            case YamlSequenceNode items:
                for (var i = 0; i < items.Children.Count; i++)
                    if (ComposeItem(items.Children[i], $"{owner}, composition item {i + 1}", shape) is { } item)
                        compose.Add(item);
                break;
            case var other when !IsNull(other):
                Malformed(shape, $"{owner}: 'compose' must be a list of composition items");
                break;
        }

        return new XmSurface(name, StringList(definition, "for", owner, shape), During(Child(definition, "during"), owner, shape), compose);
    }

    /// <summary>List form `[lobby, started]` or map form `{ Game: [lobby, started] }`. A scalar
    /// is refused (`xm-malformed`) and read as a list of one, so that a slip does not turn a
    /// bound surface into one that is active everywhere.</summary>
    private static XmDuring During(YamlNode? node, string owner, List<XmShapeFinding> shape)
    {
        switch (node)
        {
            case null:
                return XmDuring.All;
            case YamlSequenceNode list:
                return new XmDuring(Strings(list, $"{owner}: 'during'", shape), XmDuring.All.PerModel);
            case YamlMappingNode map:
                return new XmDuring([], map.Children.ToDictionary(
                    e => Name(e.Key),
                    e => ListValue(e.Value, $"{owner}: 'during' of '{Name(e.Key)}'", shape)));
            case YamlScalarNode { Value: { } single } scalar when !IsNull(scalar):
                Malformed(shape, $"{owner}: 'during' must be a list of positions or a map from a decision model to a list of its positions");
                return new XmDuring([single], XmDuring.All.PerModel);
            default:
                Malformed(shape, $"{owner}: 'during' is written and names no position");
                return XmDuring.All;
        }
    }

    private static XmComposeItem? ComposeItem(YamlNode node, string owner, List<XmShapeFinding> shape)
    {
        if (node is not YamlMappingNode item)
        {
            Malformed(shape, $"{owner} must be a mapping with a 'v:' or a 'c:' key");
            return null;
        }

        if (Scalar(item, "v") is { } view)
        {
            UnknownKeys(item, $"{owner} (v: {view})", ViewItemKeys, shape);
            return new XmComposeItem(ViewItem(view, item, $"{owner} (v: {view})", shape), null);
        }

        if (Scalar(item, "c") is { } command)
        {
            UnknownKeys(item, $"{owner} (c: {command})", CommandItemKeys, shape);
            return new XmComposeItem(null, new XmCommandItem(
                command,
                Scalar(item, "prominence") ?? "primary",
                Scalar(item, "confirm"),
                Scalar(item, "then")));
        }

        Malformed(shape, $"{owner} names neither a view ('v:') nor a command ('c:')");
        return null;
    }

    private static XmViewItem ViewItem(string view, YamlMappingNode item, string owner, List<XmShapeFinding> shape)
    {
        var tiers = new YamlMappingNode();
        switch (Child(item, "fields"))
        {
            case YamlMappingNode written:
                tiers = written;
                UnknownKeys(tiers, $"{owner}, 'fields'", TierKeys, shape);
                break;
            case { } other when !IsNull(other):
                Malformed(shape, $"{owner}: 'fields' must be a mapping of the tiers primary, secondary and on-demand");
                break;
        }

        return new XmViewItem(
            view,
            StringList(tiers, "primary", $"{owner}, 'fields'", shape),
            StringList(tiers, "secondary", $"{owner}, 'fields'", shape),
            StringList(tiers, "on-demand", $"{owner}, 'fields'", shape),
            Scalar(item, "self"))
        {
            WritesPrimary = Child(tiers, "primary") is not null,
        };
    }

    private static IReadOnlyList<XmJourney> Journeys(YamlMappingNode root, List<XmShapeFinding> shape) =>
        [.. Entries(root, "journeys", shape).Select(j => Journey(Name(j.Key), j.Value, shape))];

    private static XmJourney Journey(string name, YamlNode value, List<XmShapeFinding> shape)
    {
        var owner = $"journey '{name}'";
        if (Definition(value, owner, shape) is not { } definition)
            return new XmJourney(name, [], []);
        UnknownKeys(definition, owner, JourneyKeys, shape);
        return new XmJourney(name, StringList(definition, "for", owner, shape), StringList(definition, "slices", owner, shape));
    }

    /// <summary>The label maps in document order.</summary>
    private static List<KeyValuePair<string, XmLabelMap>> Labels(YamlMappingNode root, List<XmShapeFinding> shape)
    {
        var maps = new List<KeyValuePair<string, XmLabelMap>>();
        foreach (var locale in Entries(root, "labels", shape))
        {
            var tag = Name(locale.Key);
            if (locale.Value is not YamlMappingNode map)
            {
                if (!IsNull(locale.Value))
                    Malformed(shape, $"labels of locale '{tag}' must be a mapping");
                map = new YamlMappingNode();
            }

            maps.Add(new(tag, new XmLabelMap(
                Scalar(map, "register"),
                map.Children.Where(e => Name(e.Key) != "register")
                    .ToDictionary(e => Name(e.Key), e => LabelEntry(e.Value, $"label '{Name(e.Key)}' ({tag})", isField: false, shape)))));
        }

        return maps;
    }

    /// <summary>An element entry is a string or a map of field keys and reserved keys; a field
    /// entry is a string or a map of reserved keys only.</summary>
    private static XmLabelEntry LabelEntry(YamlNode value, string owner, bool isField, List<XmShapeFinding> shape)
    {
        switch (value)
        {
            case YamlScalarNode scalar:
                return new(scalar.Value, null, NoFields);
            case YamlMappingNode map:
                foreach (var key in map.Children.Keys.Select(Name).Where(k => k.StartsWith('$') ? !ReservedLabelKeys.Contains(k) : isField))
                    shape.Add(new("xm-unknown-key",
                        $"{owner} carries the key '{key}'; {(isField ? "a field's label map takes" : "the reserved keys are")} {string.Join(", ", ReservedLabelKeys)}"));
                return new(
                    Scalar(map, "$self"),
                    Scalar(map, "$empty"),
                    isField
                        ? NoFields
                        : map.Children.Where(f => !Name(f.Key).StartsWith('$'))
                            .ToDictionary(f => Name(f.Key), f => LabelEntry(f.Value, $"{owner}, field '{Name(f.Key)}'", isField: true, shape)),
                    Scalar(map, "$confirm"),
                    Child(map, "$values") is YamlMappingNode values
                        ? values.Children.ToDictionary(v => Name(v.Key), v => (v.Value as YamlScalarNode)?.Value ?? "")
                        : null,
                    IsMap: true);
            default:
                Malformed(shape, $"{owner} must be a string or a mapping");
                return new(null, null, NoFields);
        }
    }

    private static readonly IReadOnlyDictionary<string, XmLabelEntry> NoFields =
        new Dictionary<string, XmLabelEntry>();

    private static IReadOnlyList<XmToken> Tokens(YamlMappingNode root)
    {
        var tokens = new List<XmToken>();
        if (Child(root, "tokens") is YamlMappingNode top)
            CollectTokens(top, "", tokens);
        return tokens;
    }

    private static void CollectTokens(YamlMappingNode node, string path, List<XmToken> tokens)
    {
        if (Child(node, "$value") is { } value)
        {
            tokens.Add(new XmToken(path, TokenValue(value)));
            return;
        }
        foreach (var child in node.Children)
            if (child.Value is YamlMappingNode group)
                CollectTokens(group, path.Length == 0 ? Name(child.Key) : $"{path}.{Name(child.Key)}", tokens);
    }

    private static string TokenValue(YamlNode value) => value switch
    {
        YamlScalarNode scalar => scalar.Value ?? "",
        YamlSequenceNode list => string.Join(", ", list.Children.OfType<YamlScalarNode>().Select(n => n.Value ?? "")),
        _ => "",
    };

    // --- shape ---------------------------------------------------------------------------------

    private static void Malformed(List<XmShapeFinding> shape, string message) =>
        shape.Add(new("xm-malformed", message));

    private static void UnknownKeys(YamlMappingNode map, string owner, string[] allowed, List<XmShapeFinding> shape)
    {
        foreach (var key in map.Children.Keys.Select(Name).Where(k => !allowed.Contains(k)))
            shape.Add(new("xm-unknown-key", key == "role" && allowed == PersonaKeys
                ? $"{owner} carries the key 'role'; a persona's roles are a list: write `roles: [...]`"
                : $"{owner} carries the key '{key}'; its keys are {string.Join(", ", allowed)}"));
    }

    /// <summary>The entries of a root section that maps names to definitions.</summary>
    private static IEnumerable<KeyValuePair<YamlNode, YamlNode>> Entries(YamlMappingNode root, string section, List<XmShapeFinding> shape)
    {
        switch (Child(root, section))
        {
            case YamlMappingNode map:
                return map.Children;
            case { } other when !IsNull(other):
                Malformed(shape, $"'{section}' must be a mapping from names to definitions");
                return [];
            default:
                return [];
        }
    }

    /// <summary>A definition: a mapping, or nothing (an empty definition is allowed for a
    /// persona and is reported by its own rule elsewhere for a surface or a journey).</summary>
    private static YamlMappingNode? Definition(YamlNode value, string owner, List<XmShapeFinding> shape)
    {
        if (value is YamlMappingNode definition)
            return definition;
        if (!IsNull(value))
            Malformed(shape, $"{owner} must be a mapping");
        return null;
    }

    private static IReadOnlyList<string> StringList(YamlMappingNode map, string key, string owner, List<XmShapeFinding> shape) =>
        Child(map, key) is { } value ? ListValue(value, $"{owner}: '{key}'", shape) : [];

    private static IReadOnlyList<string> ListValue(YamlNode value, string what, List<XmShapeFinding> shape)
    {
        if (value is YamlSequenceNode list)
            return Strings(list, what, shape);
        if (!IsNull(value))
            Malformed(shape, $"{what} must be a list");
        // A scalar where a list is asked is read as a list of one: the finding is an error
        // either way, and the rest of the document is then linted against what was meant.
        return value is YamlScalarNode { Value: { } single } scalar && !IsNull(scalar) ? [single] : [];
    }

    private static IReadOnlyList<string> Strings(YamlSequenceNode list, string what, List<XmShapeFinding> shape)
    {
        if (list.Children.Any(n => n is not YamlScalarNode))
            Malformed(shape, $"{what} must be a list of plain names");
        return [.. list.Children.OfType<YamlScalarNode>().Select(n => n.Value ?? "")];
    }

    private static bool IsNull(YamlNode? node) =>
        node is YamlScalarNode { Style: ScalarStyle.Plain } scalar
        && (string.IsNullOrEmpty(scalar.Value) || scalar.Value == "~" || scalar.Value == "null");

    private static string Name(YamlNode key) => (key as YamlScalarNode)?.Value ?? "";

    private static YamlNode? Child(YamlMappingNode map, string key) =>
        map.Children.TryGetValue(new YamlScalarNode(key), out var value) ? value : null;

    private static string? Scalar(YamlMappingNode map, string key) =>
        Child(map, key) is YamlScalarNode { Value: { } value } ? value : null;
}
