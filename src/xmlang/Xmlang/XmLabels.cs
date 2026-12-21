using System.Collections.Generic;
using System.Linq;

namespace Xmlang;

/// <summary>
/// D11: the resolver returns names, never copy; this is the lookup from a name to its label
/// in a locale. An element without a label is called by its name. The locale is the
/// transformer's choice; with none (null) it is the first of the document. Nothing here is
/// derived from the Event Model.
/// </summary>
public static class XmLabels
{
    /// <summary>The locale a transformer uses when it has none to prefer: the first in
    /// document order. Null for a document without labels.</summary>
    public static string? DefaultLocale(XmSpec xm) => xm.Locales.FirstOrDefault();

    /// <summary>The label of a command, view, surface, journey, persona or rejection; its name
    /// when the locale has none.</summary>
    public static string Of(XmSpec xm, string? locale, string element) =>
        Entry(xm, locale, element)?.Self ?? element;

    /// <summary>The label of a field of a view or a command; the field's name when there is none.</summary>
    public static string Of(XmSpec xm, string? locale, string element, string field) =>
        Field(xm, locale, element, field)?.Self ?? field;

    /// <summary>The assent question of a command composed with `confirm: true`: its `$confirm`
    /// label, else the command's own label as a question.</summary>
    public static string Confirm(XmSpec xm, string? locale, string command) =>
        Entry(xm, locale, command)?.Confirm ?? Of(xm, locale, command) + "?";

    /// <summary>The `$empty` copy of an element, or of one of its fields; null when none is written.</summary>
    public static string? Empty(XmSpec xm, string? locale, string element, string? field = null) =>
        field is null ? Entry(xm, locale, element)?.Empty : Field(xm, locale, element, field)?.Empty;

    /// <summary>The label of one enum value of a field (`$values`); the value itself when there is none.</summary>
    public static string Value(XmSpec xm, string? locale, string element, string field, string value) =>
        Field(xm, locale, element, field)?.Values is { } values && values.TryGetValue(value, out var label) ? label : value;

    private static XmLabelEntry? Entry(XmSpec xm, string? locale, string element) =>
        (locale ?? DefaultLocale(xm)) is { } tag && xm.Labels.TryGetValue(tag, out var map) && map.Elements.TryGetValue(element, out var entry)
            ? entry
            : null;

    private static XmLabelEntry? Field(XmSpec xm, string? locale, string element, string field) =>
        Entry(xm, locale, element) is { } entry && entry.Fields.TryGetValue(field, out var found) ? found : null;
}
