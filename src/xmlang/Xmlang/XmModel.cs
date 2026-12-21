using System.Collections.Generic;
using System.Linq;

namespace Xmlang;

/// <summary>A parsed xmlang document (see xmlang-spec.md). Purely structural: resolution against
/// the Event Model lives in <see cref="XmLinter"/> (what is wrong) and <see cref="XmResolver"/>
/// (what a viewer is shown); rendering is the application's.</summary>
public record XmSpec(
    string? Version,
    IReadOnlyList<string> Models,
    IReadOnlyList<XmPersona> Personas,
    IReadOnlyList<XmSurface> Surfaces,
    IReadOnlyList<XmJourney> Journeys,
    IReadOnlyDictionary<string, XmLabelMap> Labels,
    IReadOnlyList<XmToken> Tokens)
{
    /// <summary>The locales of <see cref="Labels"/> in document order: the first is the one a
    /// transformer uses when it has none to prefer.</summary>
    public IReadOnlyList<string> Locales { get; init; } = [];

    /// <summary>What the parser read and could not place: a key the specification does not
    /// define where it fixes the keys (`xm-unknown-key`), and a value that has not the shape
    /// the specification fixes (`xm-malformed`). The parser never drops such a thing without
    /// a word; <see cref="XmLinter"/> reports each as an error.</summary>
    public IReadOnlyList<XmShapeFinding> Shape { get; init; } = [];
}

/// <summary>One thing the parser could not place: the rule it breaks and the sentence.</summary>
public record XmShapeFinding(string Rule, string Message);

/// <summary>A persona and the Event Model actor roles she holds, as written. Several roles: one
/// person acting in several capacities (a host who also plays). None: an observer.</summary>
public record XmPersona(string Name, IReadOnlyList<string> Roles);

/// <summary>`during` in either form: a bare list of positions (valid when each belongs to
/// exactly one decision model), or a map from a decision model's name to its positions.
/// Empty means the surface carries no `during`: it is about no instance.</summary>
public record XmDuring(IReadOnlyList<string> Bare, IReadOnlyDictionary<string, IReadOnlyList<string>> PerModel)
{
    public static readonly XmDuring All = new([], new Dictionary<string, IReadOnlyList<string>>());

    // Methods, not properties: the snapshot tests serialize data, never derivations.
    public bool IsAll() => Bare.Count == 0 && PerModel.Count == 0;

    /// <summary>Every claimed position, whichever form declared it.</summary>
    public IEnumerable<string> AllValues() => Bare.Concat(PerModel.Values.SelectMany(v => v));
}

/// <summary>during × for = the activation lattice; an empty `For` means every persona, an
/// empty `During` means the surface is about no instance.</summary>
public record XmSurface(
    string Name,
    IReadOnlyList<string> For,
    XmDuring During,
    IReadOnlyList<XmComposeItem> Compose);

/// <summary>Exactly one of View or Command is non-null (spec: a composition item MUST
/// contain exactly one of v:/c:). A plain pair keeps compose an ordered list.</summary>
public record XmComposeItem(XmViewItem? View, XmCommandItem? Command);

public record XmViewItem(
    string Name,
    IReadOnlyList<string> Primary,
    IReadOnlyList<string> Secondary,
    IReadOnlyList<string> OnDemand,
    string? Self)
{
    /// <summary>True when the item writes a `primary` list (even an empty one): the author
    /// enumerated what matters, which is what `xm-field-untiered` looks for.</summary>
    public bool WritesPrimary { get; init; }
}

/// <summary>Confirm is the raw scalar so the linter can report a non-boolean; Then names the
/// surface the viewer is returned to (a return, never an advance).</summary>
public record XmCommandItem(string Name, string Prominence, string? Confirm = null, string? Then = null)
{
    public bool IsConfirmed() => Confirm == "true";
}

public record XmJourney(string Name, IReadOnlyList<string> For, IReadOnlyList<string> Slices);

/// <summary>One locale's label map: element name → entry (nested exact-name keys, no paths).</summary>
public record XmLabelMap(string? Register, IReadOnlyDictionary<string, XmLabelEntry> Elements);

/// <summary>Self = the element's/field's own label ($self or the string form); Empty = $empty
/// empty-state copy; Confirm = $confirm assent question (commands); Values = $values enum value
/// labels (fields); Fields = field name → entry (views/commands only); IsMap records the form,
/// since a rejection key takes the string form only.</summary>
public record XmLabelEntry(
    string? Self,
    string? Empty,
    IReadOnlyDictionary<string, XmLabelEntry> Fields,
    string? Confirm = null,
    IReadOnlyDictionary<string, string>? Values = null,
    bool IsMap = false)
{
    /// <summary>Every label string this entry carries, for ICU argument checks.</summary>
    public IEnumerable<string> AllStrings() =>
        new[] { Self, Empty, Confirm }.Where(s => s is not null)!.Concat(Values?.Values ?? []).Cast<string>();
}

/// <summary>A DTCG token leaf flattened to a dotted path + its $value.</summary>
public record XmToken(string Path, string Value);
