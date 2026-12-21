using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using Emlang;

namespace Xmlang;

/// <summary>
/// The resolved experience of a pair of models, as text or as JSON: what `xm resolve` prints
/// and what the snapshot tests pin. Pure: strings out, nothing written. Names and label keys
/// only.
///
/// As text, with no position asked for, it is an overview per viewer: her entry surface and
/// navigation, the surfaces that carry no `during` once (as they resolve with no instance in
/// view), and per position the surface she is on, the surfaces bound there, and again any
/// surface without `during` that resolves differently with that instance in view (a bare
/// form whose command the lifecycle takes or refuses there). With a position it is that one
/// situation in full. As JSON it is every situation in full.
/// </summary>
public static class XmReport
{
    /// <summary>The name that selects the viewer without a persona.</summary>
    public const string Unidentified = "none";

    /// <summary>`absent`, `Model.position`, or a bare position that exactly one decision model
    /// has. Null when the text names no position of the Event Model.</summary>
    public static XmPosition? ParsePosition(EmSpec em, string text)
    {
        var positions = XmResolver.Positions(em);
        if (text == XmWorld.Absent)
            return positions[0];
        var named = positions.OfType<XmPosition.In>().Where(p => p.ToString() == text || p.Phase == text).ToList();
        return named.Count == 1 ? named[0] : named.FirstOrDefault(p => p.ToString() == text);
    }

    public static string Text(EmSpec em, XmSpec xm, string? persona = null, XmPosition? position = null, string? lastSlice = null)
    {
        var world = new XmWorld(em, xm);
        var text = new StringBuilder();
        foreach (var viewer in Viewers(world, persona))
        {
            text.Append(viewer is null
                ? "viewer without a persona\n"
                : $"persona {viewer.Name} (roles: {Join(viewer.Roles, "none: an observer")})\n");
            if (position is not null)
            {
                var resolved = world.Resolve(new XmSituation(viewer, position, lastSlice));
                text.Append($"  {position}{(lastSlice is null ? "" : $", after {lastSlice}")}: {On(resolved.Current?.Name, resolved.Routed?.Command)}\n");
                foreach (var surface in resolved.Surfaces)
                    text.Append(Render(surface));
                continue;
            }

            text.Append($"  entry: {world.Entry(viewer) ?? "none"}\n");
            text.Append($"  navigation: {Join(XmResolver.Navigation(xm, viewer), "none")}\n");
            var all = world.Surfaces(viewer);
            var anywhere = all.Where(s => s.Surface.During.IsAll() && XmWorld.Applies(s.Surface, viewer))
                .Select(placed => (Placed: placed, Unbound: Render(world.Resolve(placed, all, viewer, new XmPosition.Absent())))).ToList();
            if (anywhere.Count > 0)
                text.Append("  in every position\n");
            foreach (var (_, unbound) in anywhere)
                text.Append(unbound);

            foreach (var at in XmWorld.PositionsOf(em).OfType<XmPosition.In>())
            {
                var cell = world.Cell(viewer, at);
                text.Append($"  {at}: {On(world.Current(viewer, at, null), world.Routed(viewer, at)?.Commands.First().Name)}\n");
                // Several surfaces in one cell: which one, after which slice's event.
                if (cell.Count > 1)
                    foreach (var chain in em.Chains.Where(c => c.TerminalView is { } view && cell.Any(s => world.Composes(s, XmWorld.Key(view)))))
                        text.Append($"    after {chain.Slice} ({Moves(em, viewer, chain.Slice)}): {world.Current(viewer, at, chain.Slice)}\n");
                foreach (var surface in cell)
                    text.Append(Render(world.Resolve(new XmPlaced(surface, XmSurfaceKind.Written), all, viewer, at)));
                // A surface without `during` is printed once, above, as it is with no instance
                // in view. With an instance of a command's model in view the command addresses
                // that instance and the lifecycle answers: the surface is printed again here,
                // where that makes it differ.
                foreach (var (placed, unbound) in anywhere)
                    if (Render(world.Resolve(placed, all, viewer, at)) is var here && here != unbound)
                        text.Append(here);
            }
        }

        return text.ToString();
    }

    private static string On(string? surface, string? routed) =>
        surface is null ? "nothing is bound here"
        : routed is null ? $"on {surface}"
        : $"on {surface}, routed there to send {routed}";

    private static string Render(XmResolvedSurface surface)
    {
        var text = new StringBuilder();
        Surface(text, surface);
        return text.ToString();
    }

    /// <summary>How an event of a slice moves a viewer (D15).</summary>
    private static string Moves(EmSpec em, XmPersona? viewer, string slice) =>
        XmResolver.Advances(em, viewer, slice, viewerIsActor: false)
            ? em.Initiators.Any(i => i.Slice == slice && i.IsActor()) ? "another role's: it moves her" : "no actor: it moves everyone"
            : "her role's: it moves her when she sends it, not when a peer does";

    private static void Surface(StringBuilder text, XmResolvedSurface surface)
    {
        text.Append($"    {surface.Name} ({Kind(surface.Kind)}{(surface.Bound ? ", bound" : "")})\n");
        foreach (var view in surface.Views)
        {
            var tiers = new List<string>();
            if (view.Primary.Count > 0)
                tiers.Add($"primary {string.Join(", ", view.Primary.Take(view.Primary.Count - view.Defaulted.Count))}"
                          + (view.Defaulted.Count == 0 ? "" : $"{(view.Primary.Count == view.Defaulted.Count ? "" : " ")}(defaulted: {string.Join(", ", view.Defaulted)})"));
            if (view.Secondary.Count > 0)
                tiers.Add($"secondary {string.Join(", ", view.Secondary)}");
            if (view.OnDemand.Count > 0)
                tiers.Add($"on-demand {string.Join(", ", view.OnDemand)}");
            if (view.Self is not null)
                tiers.Add($"self {view.Self}");
            text.Append($"      v {view.View}: {Join(tiers, "no fields", "; ")}\n");
        }

        foreach (var command in surface.Commands)
            text.Append($"      c {command.Command}: {command.Prominence}{(command.Confirm ? ", confirm" : "")}; "
                        + $"{(command.Rendered ? "rendered" : "withheld")}; {Text(command.Enablement)}; {Text(command.Destination)}\n");
    }

    private static string Kind(XmSurfaceKind kind) => kind switch
    {
        XmSurfaceKind.Written => "written",
        XmSurfaceKind.Default => "default",
        _ => "bare form",
    };

    private static string Text(XmEnablement enablement) => enablement switch
    {
        XmEnablement.Taken { StateGuards.Count: 0 } => "taken",
        XmEnablement.Taken taken => $"taken, ask the decider about {string.Join(", ", taken.StateGuards)}",
        XmEnablement.Refused refused => $"refused: {refused.Rejection ?? "no rejection declared"}",
        _ => "per instance",
    };

    private static string Text(XmDestination destination) => destination switch
    {
        XmDestination.To to => $"to {to.Surface}",
        XmDestination.ByPhase by => "by phase: " + string.Join(", ", by.SurfaceByPhase.Select(p => $"{p.Key} to {p.Value}")),
        _ => "stay",
    };

    public static string Json(EmSpec em, XmSpec xm, string? persona = null, XmPosition? position = null, string? lastSlice = null)
    {
        var world = new XmWorld(em, xm);
        using var stream = new MemoryStream();
        using (var json = new Utf8JsonWriter(stream, new JsonWriterOptions { Indented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping }))
        {
            json.WriteStartObject();
            json.WriteStartArray("viewers");
            foreach (var viewer in Viewers(world, persona))
            {
                json.WriteStartObject();
                if (viewer is null)
                    json.WriteNull("persona");
                else
                    json.WriteString("persona", viewer.Name);
                Strings(json, "roles", viewer?.Roles ?? []);
                String(json, "entry", world.Entry(viewer));
                Strings(json, "navigation", XmResolver.Navigation(xm, viewer));
                json.WriteStartArray("situations");
                foreach (var at in position is null ? XmWorld.PositionsOf(em) : [position])
                {
                    var resolved = world.Resolve(new XmSituation(viewer, at, lastSlice));
                    json.WriteStartObject();
                    json.WriteString("position", at.ToString());
                    String(json, "lastSlice", lastSlice);
                    String(json, "current", resolved.Current?.Name);
                    String(json, "routed", resolved.Routed?.Command);
                    json.WriteStartArray("surfaces");
                    foreach (var surface in resolved.Surfaces)
                        Surface(json, surface);
                    json.WriteEndArray();
                    json.WriteEndObject();
                }

                json.WriteEndArray();
                json.WriteEndObject();
            }

            json.WriteEndArray();
            json.WriteEndObject();
        }

        return Encoding.UTF8.GetString(stream.ToArray()).Replace("\r\n", "\n") + "\n";
    }

    private static void Surface(Utf8JsonWriter json, XmResolvedSurface surface)
    {
        json.WriteStartObject();
        json.WriteString("name", surface.Name);
        json.WriteString("kind", surface.Kind switch
        {
            XmSurfaceKind.Written => "written",
            XmSurfaceKind.Default => "default",
            _ => "bareForm",
        });
        json.WriteBoolean("bound", surface.Bound);
        json.WriteStartArray("views");
        foreach (var view in surface.Views)
        {
            json.WriteStartObject();
            json.WriteString("view", view.View);
            String(json, "self", view.Self);
            Strings(json, "primary", view.Primary);
            Strings(json, "secondary", view.Secondary);
            Strings(json, "onDemand", view.OnDemand);
            Strings(json, "defaulted", view.Defaulted);
            json.WriteEndObject();
        }

        json.WriteEndArray();
        json.WriteStartArray("commands");
        foreach (var command in surface.Commands)
        {
            json.WriteStartObject();
            json.WriteString("command", command.Command);
            json.WriteString("prominence", command.Prominence);
            json.WriteBoolean("confirm", command.Confirm);
            json.WriteBoolean("rendered", command.Rendered);
            json.WriteStartObject("enablement");
            switch (command.Enablement)
            {
                case XmEnablement.Taken taken:
                    json.WriteString("kind", "taken");
                    Strings(json, "stateGuards", taken.StateGuards);
                    break;
                case XmEnablement.Refused refused:
                    json.WriteString("kind", "refused");
                    String(json, "rejection", refused.Rejection);
                    break;
                default:
                    json.WriteString("kind", "perInstance");
                    break;
            }

            json.WriteEndObject();
            json.WriteStartObject("destination");
            switch (command.Destination)
            {
                case XmDestination.To to:
                    json.WriteString("kind", "to");
                    json.WriteString("surface", to.Surface);
                    break;
                case XmDestination.ByPhase by:
                    json.WriteString("kind", "byPhase");
                    json.WriteStartObject("surfaces");
                    foreach (var (phase, target) in by.SurfaceByPhase)
                        json.WriteString(phase, target);
                    json.WriteEndObject();
                    break;
                default:
                    json.WriteString("kind", "stay");
                    break;
            }

            json.WriteEndObject();
            json.WriteEndObject();
        }

        json.WriteEndArray();
        json.WriteEndObject();
    }

    private static void String(Utf8JsonWriter json, string name, string? value)
    {
        if (value is null)
            json.WriteNull(name);
        else
            json.WriteString(name, value);
    }

    private static void Strings(Utf8JsonWriter json, string name, IEnumerable<string> values)
    {
        json.WriteStartArray(name);
        foreach (var value in values)
            json.WriteStringValue(value);
        json.WriteEndArray();
    }

    /// <summary>Every persona (written, or implicit) and then the viewer without one; or the one asked for.</summary>
    private static IReadOnlyList<XmPersona?> Viewers(XmWorld world, string? persona)
    {
        if (persona is null)
            return [.. world.Personas, null];
        if (persona == Unidentified)
            return [null];
        return world.Personas.FirstOrDefault(p => p.Name == persona) is { } named
            ? [named]
            : throw new ArgumentException($"no persona '{persona}' (the personas are {Join(world.Personas.Select(p => p.Name), "none")}; '{Unidentified}' is the viewer without one)");
    }

    private static string Join(IEnumerable<string> values, string none, string separator = ", ")
    {
        var joined = string.Join(separator, values);
        return joined.Length == 0 ? none : joined;
    }
}
