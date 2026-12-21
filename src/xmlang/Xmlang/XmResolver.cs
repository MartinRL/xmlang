using System;
using System.Collections.Generic;
using System.Linq;
using Emlang;
using Emlang.Linting;

namespace Xmlang;

/// <summary>
/// The Defaults of the specification as a function (xmlang-spec.md, "Defaults"): from the two
/// models, a viewer and a position to what that viewer is shown, the abstract surface. Pure
/// and total: no IO, no clock, no copy, no geometry. Where the Experience Model is silent the
/// answer is derived from the Event Model; where it speaks it arranges, and it never grants a
/// command the Event Model's initiator set excludes, nor takes one from a persona who holds
/// its role.
///
/// What it cannot decide is asked of whoever knows: which persona the viewer is (the
/// transformer), where the instance is and which slice last advanced the viewer (the
/// instance's state and history), and whether a state guard holds now (the decider).
/// </summary>
public static class XmResolver
{
    /// <summary>The personas written, or (D1) one implicit persona per actor role of the Event
    /// Model: named by the role as first written without its decoration, holding that one role.</summary>
    public static IReadOnlyList<XmPersona> Personas(EmSpec em, XmSpec xm) => new XmWorld(em, xm).Personas;

    /// <summary>Every position a viewer can be asked about: no instance in view, then decision
    /// model by decision model its phases, or `present` for a model without phases.</summary>
    public static IReadOnlyList<XmPosition> Positions(EmSpec em) => XmWorld.PositionsOf(em);

    /// <summary>Which persona a viewer is, where roles are taken by acting: the persona with
    /// the fewest roles that holds every role she has acted in, ties by document order. Null
    /// when she has acted in none (she is unidentified) or no persona holds them all.</summary>
    public static XmPersona? PersonaFor(EmSpec em, XmSpec xm, IReadOnlyCollection<string> rolesActedIn)
    {
        var acted = rolesActedIn.Select(EmNames.NormalizeRole).Where(r => r.Length > 0).Distinct().ToList();
        if (acted.Count == 0)
            return null;
        return Personas(em, xm)
            .Where(p => acted.All(XmWorld.RolesOf(p).Contains))
            .OrderBy(p => XmWorld.RolesOf(p).Count)
            .FirstOrDefault();
    }

    /// <summary>What the viewer of <paramref name="situation"/> has: the surfaces that apply to
    /// her and are active in the position, with their views by tier and their commands with
    /// prominence, confirm, the role clause, enablement and destination; and the surface she is on.</summary>
    public static XmResolved Resolve(EmSpec em, XmSpec xm, XmSituation situation) =>
        new XmWorld(em, xm).Resolve(situation);

    /// <summary>D15, one event: does an event of <paramref name="slice"/> advance the viewer?
    /// Every event does, with one exception: a peer's. It does not advance a viewer who holds
    /// one of the roles of the slice's actors when someone else was its actor (she has that
    /// act of her own to do, and another's doing it leaves her where she is). So an event of
    /// a slice without an actor initiator (an automation's, a translator's) advances
    /// everyone, and a viewer who holds no role (an observer, a viewer without a persona) is
    /// advanced by every event: she has no act of her own, and follows the instance.</summary>
    public static bool Advances(EmSpec em, XmPersona? viewer, string slice, bool viewerIsActor)
    {
        if (viewerIsActor)
            return true;
        var actors = em.Initiators.Where(i => i.Slice == slice && i.IsActor()).Select(i => i.NormalizedRole);
        return !XmWorld.RolesOf(viewer).Any(actors.Contains);
    }

    /// <summary>D15 over a history: the slice of the most recent event that advanced the viewer
    /// and whose slice's terminal view some surface of her cell composes. Null when no event
    /// qualifies. It is what <see cref="XmSituation.LastSlice"/> asks for.</summary>
    public static string? LastAdvancing(EmSpec em, XmSpec xm, XmPersona? viewer, XmPosition position, IEnumerable<XmHistoryEvent> history)
    {
        var world = new XmWorld(em, xm);
        var cell = world.Cell(viewer, position);
        return history.Reverse()
            .FirstOrDefault(e => Advances(em, viewer, e.Slice, e.ViewerIsActor)
                                 && world.TerminalViewOf(e.Slice) is { } view && cell.Any(s => world.Composes(s, view)))
            ?.Slice;
    }

    /// <summary>The slice an event belongs to: the first slice in which it follows a command.
    /// Null for an event no command of the document writes.</summary>
    public static string? SliceOf(EmSpec em, string @event) =>
        em.Chains.FirstOrDefault(c => c.Steps.SkipWhile(e => e.Kind != 'c').Any(e => e.Kind == 'e' && e.Name == @event))?.Slice;

    /// <summary>D12: the viewer's entry surface. The first surface in document order that
    /// applies to her and carries no `during`; else the bare form (named by its slice) of the
    /// first command, in Event Model order, that she may send and that is taken in `absent`;
    /// else of the first command she may send; else null.</summary>
    public static string? Entry(EmSpec em, XmSpec xm, XmPersona? viewer) => new XmWorld(em, xm).Entry(viewer);

    /// <summary>D13: global navigation. The `during`-less surfaces that apply to the viewer, in
    /// document order. `during`-bound surfaces are reached through destinations and links.</summary>
    public static IReadOnlyList<string> Navigation(XmSpec xm, XmPersona? viewer) =>
        [.. xm.Surfaces.Where(s => s.During.IsAll() && XmWorld.Applies(s, viewer)).Select(s => s.Name)];

    /// <summary>D8, first layer, for one instance: what the lifecycle says of
    /// <paramref name="command"/> where that instance is. It is what
    /// <see cref="XmEnablement.PerInstance"/> defers to: the transformer knows the position of
    /// the row the command addresses.
    ///
    /// What it costs: it reads the command's lifecycle and, where the command is taken, walks
    /// its scenarios for state guards, on every call (it builds no world, and keeps nothing).
    /// Ask it per row of a worklist. Do not ask it for a command <see cref="Resolve"/> already
    /// gave you: on a surface bound by a `during`, and on a surface without one when an
    /// instance of the command's model is in view (a bare form reached at an instance),
    /// <see cref="XmResolvedCommand.Enablement"/> is this answer, and a second table beside
    /// the resolved one is a second place to be wrong.</summary>
    public static XmEnablement Enablement(EmSpec em, string command, XmPosition position)
    {
        var model = em.LifecycleOf(command)?.Model;
        return XmWorld.EnablementAt(em, command, position switch
        {
            XmPosition.In at when at.Model == model => at.Phase,
            XmPosition.Absent => XmWorld.Absent,
            _ => null,
        });
    }
}

/// <summary>A view as a surface composes it and as a slice ends in it: its kind (`v`, or `s`
/// for a decision model composed by name), lane and name.</summary>
internal readonly record struct XmViewKey(char Kind, string Lane, string Name);

/// <summary>A surface as the resolver ranges over it: written, or derived by the Defaults.</summary>
internal sealed record XmPlaced(XmSurface Surface, XmSurfaceKind Kind);

/// <summary>One pair of models and everything the resolver and the linter read off it. Both
/// work on this, so that what the linter reports is what the resolver does.</summary>
internal sealed class XmWorld
{
    public const string Absent = EmLifecycle.AbsentPosition;

    private readonly HashSet<XmViewKey> automationInputs;
    private readonly HashSet<XmViewKey> composedViews;
    private readonly Dictionary<XmSurface, IReadOnlyList<(string Model, string Position)>> claims =
        new(ReferenceEqualityComparer.Instance);

    public XmWorld(EmSpec em, XmSpec xm)
    {
        Em = em;
        Xm = xm;
        Models = [.. em.Lifecycles.Where(l => em.FindState(l.Model) is not null)];
        Personas = xm.Personas.Count > 0 ? xm.Personas : ImplicitPersonas(em);
        automationInputs = [.. em.AutomationInputs().Select(Key)];
        composedViews = [.. xm.Surfaces.SelectMany(s => s.Compose).Where(i => i.View is not null)
            .Select(i => KeyOf(i.View!.Name)).Where(k => k is not null).Select(k => k!.Value)];
    }

    public EmSpec Em { get; }

    public XmSpec Xm { get; }

    /// <summary>The decision models the document declares (a state element in `steps`).</summary>
    public IReadOnlyList<EmLifecycle> Models { get; }

    /// <summary>D1.</summary>
    public IReadOnlyList<XmPersona> Personas { get; }

    // --- who --------------------------------------------------------------------------------

    private static IReadOnlyList<XmPersona> ImplicitPersonas(EmSpec em)
    {
        var personas = new List<XmPersona>();
        var seen = new HashSet<string>();
        foreach (var initiator in em.Initiators.Where(i => i.IsActor() && i.NormalizedRole.Length > 0))
            if (seen.Add(initiator.NormalizedRole))
                personas.Add(new XmPersona(EmNames.UndecoratedRole(initiator.Role), [EmNames.UndecoratedRole(initiator.Role)]));
        return personas;
    }

    /// <summary>D2: the roles a viewer holds, normalized as the decider dialect's rule 8 says.</summary>
    public static IReadOnlyList<string> RolesOf(XmPersona? viewer) =>
        viewer is null ? [] : [.. viewer.Roles.Select(EmNames.NormalizeRole).Where(r => r.Length > 0).Distinct()];

    /// <summary>The normalized roles of the actors who may send <paramref name="command"/>.</summary>
    public IReadOnlyList<string> ActorRolesOf(string command) =>
        [.. Em.InitiatorsOf(command).Where(i => i.IsActor()).Select(i => i.NormalizedRole).Distinct()];

    /// <summary>D3, D7: the role clause. One of the persona's roles is the role of one of the
    /// command's actor initiators.</summary>
    public bool Admits(XmPersona persona, string command) => RolesOf(persona).Any(ActorRolesOf(command).Contains);

    /// <summary>D16: a person may send it, and it carries no actor identity (its event mints
    /// one), so a viewer who has no identity yet can send it.</summary>
    public bool SendableWithoutIdentity(string command) =>
        ActorRolesOf(command).Count > 0 && !Em.CarriesActorIdentity(command);

    /// <summary>The role clause for any viewer: a persona by her roles, a viewer without one by D16.</summary>
    public bool Renders(XmPersona? viewer, string command) =>
        viewer is null ? SendableWithoutIdentity(command) : Admits(viewer, command);

    public static bool Applies(XmSurface surface, XmPersona? viewer) =>
        surface.For.Count == 0 || (viewer is not null && surface.For.Contains(viewer.Name));

    // --- where ------------------------------------------------------------------------------

    public static IReadOnlyList<XmPosition> PositionsOf(EmSpec em) =>
        [new XmPosition.Absent(), .. em.Lifecycles.Where(l => em.FindState(l.Model) is not null)
            .SelectMany(l => l.Positions.Where(p => p != Absent).Select(p => (XmPosition)new XmPosition.In(l.Model, p)))];

    /// <summary>D4, D5: the (decision model, position) pairs a `during` resolves to. A bare
    /// value belongs to the one model that has it; a map key is a model's name, exactly. A
    /// value that resolves to nothing activates nothing (the linter reports it), and so does
    /// `absent`: a surface about no instance carries no `during`.</summary>
    public IReadOnlyList<(string Model, string Position)> Claims(XmSurface surface)
    {
        if (claims.TryGetValue(surface, out var known))
            return known;
        var resolved = new List<(string, string)>();
        foreach (var value in surface.During.Bare.Where(v => v != Absent))
            if (Models.Where(m => m.Positions.Contains(value)).ToList() is [var owner])
                resolved.Add((owner.Model, value));
        foreach (var (model, values) in surface.During.PerModel)
            if (Models.FirstOrDefault(m => m.Model == model) is { } declared)
                resolved.AddRange(values.Where(v => v != Absent && declared.Positions.Contains(v)).Select(v => (model, v)));
        return claims[surface] = resolved;
    }

    public bool Active(XmSurface surface, XmPosition position) =>
        surface.During.IsAll() || (position is XmPosition.In at && Claims(surface).Contains((at.Model, at.Phase)));

    /// <summary>The written `during`-bound surfaces that apply to the viewer in a position:
    /// her cell. Empty when no instance is in view.</summary>
    public IReadOnlyList<XmSurface> Cell(XmPersona? viewer, XmPosition position) =>
        position is XmPosition.In at ? Cell(viewer, at.Model, at.Phase) : [];

    public IReadOnlyList<XmSurface> Cell(XmPersona? viewer, string model, string phase) =>
        [.. Xm.Surfaces.Where(s => !s.During.IsAll() && Applies(s, viewer) && Claims(s).Contains((model, phase)))];

    // --- what -------------------------------------------------------------------------------

    public static XmViewKey Key(EmElement element) => new(element.Kind, element.Lane, element.Name);

    public XmViewKey? KeyOf(string reference) =>
        (Em.FindView(reference) ?? Em.FindState(reference)) is { } element ? Key(element) : null;

    public static string Reference(XmViewKey view) => view.Lane.Length == 0 ? view.Name : $"{view.Lane} / {view.Name}";

    public bool Composes(XmSurface surface, XmViewKey view) =>
        surface.Compose.Any(i => i.View is { } item && KeyOf(item.Name) == view);

    public static bool ComposesCommand(XmSurface surface, string command) =>
        surface.Compose.Any(i => i.Command?.Name == command);

    public EmSliceChain? ChainOf(string command) =>
        Em.Chains.FirstOrDefault(c => c.Commands.FirstOrDefault()?.Name == command);

    /// <summary>The terminal view of a slice: its last `v:` step, what its actor sees next.</summary>
    public XmViewKey? TerminalViewOf(string slice) =>
        Em.Chains.FirstOrDefault(c => c.Slice == slice)?.TerminalView is { } view ? Key(view) : null;

    /// <summary>D6: what the slices still owe this viewer once the Experience Model has
    /// composed what it composes. Per slice a person can use: its views that no written
    /// surface composes (views are owed globally) and are no automation's input, and its
    /// command if the viewer may send it and no written surface that applies to her composes
    /// it (commands are owed per persona). A slice with nothing left gives none.</summary>
    public IReadOnlyList<XmPlaced> DefaultSurfaces(XmPersona? viewer)
    {
        var defaults = new List<XmPlaced>();
        foreach (var chain in Em.Chains)
        {
            var command = chain.Commands.FirstOrDefault()?.Name;
            // (a) a slice a person can use: an actor initiates it, or it is a view slice.
            if (command is not null && !Em.Initiators.Any(i => i.Slice == chain.Slice && i.IsActor()))
                continue;
            var items = chain.Steps.Where(e => e.Kind == 'v').Select(Key).Distinct()
                .Where(view => !automationInputs.Contains(view) && !composedViews.Contains(view))
                .Select(view => new XmComposeItem(new XmViewItem(Reference(view), [], [], [], null), null))
                .ToList();
            var views = items.Count;
            if (command is not null && OwesBareForm(viewer, command))
                items.Add(new XmComposeItem(null, new XmCommandItem(command, "primary")));
            if (items.Count > 0)
                defaults.Add(new XmPlaced(
                    new XmSurface(chain.Slice, [], XmDuring.All, items),
                    views == 0 ? XmSurfaceKind.BareForm : XmSurfaceKind.Default));
        }

        return defaults;
    }

    /// <summary>D6 (b), D16. A persona keeps the bare form of a command she may send unless a
    /// surface that applies to her composes it: a `for:` cannot take a command from a persona
    /// who holds its role. A viewer without a persona holds no role, so for her a `for:` does
    /// scope it: she has the bare form only of a command no surface composes at all.</summary>
    public bool OwesBareForm(XmPersona? viewer, string command) =>
        viewer is null
            ? SendableWithoutIdentity(command) && !Xm.Surfaces.Any(s => ComposesCommand(s, command))
            : Admits(viewer, command) && !Xm.Surfaces.Any(s => Applies(s, viewer) && ComposesCommand(s, command));

    /// <summary>The surfaces written, then the default ones.</summary>
    public IReadOnlyList<XmPlaced> Surfaces(XmPersona? viewer) =>
        [.. Xm.Surfaces.Select(s => new XmPlaced(s, XmSurfaceKind.Written)), .. DefaultSurfaces(viewer)];

    // --- the abstract surface -----------------------------------------------------------------

    public XmResolved Resolve(XmSituation situation)
    {
        var all = Surfaces(situation.Viewer);
        var shown = all.Where(s => Applies(s.Surface, situation.Viewer) && Active(s.Surface, situation.Position)).ToList();
        var resolved = shown.Select(s => Resolve(s, all, situation.Viewer, situation.Position)).ToList();

        // The surface she is on is handed over as the thing itself, not as a name to look up.
        // A viewer without a persona is first routed (D16): to the default surface of that
        // command's slice, a bare form unless the slice still owes a view.
        if (Routed(situation.Viewer, situation.Position) is { } routed)
        {
            var form = shown.FindIndex(s => s.Kind != XmSurfaceKind.Written && s.Surface.Name == routed.Slice);
            var command = routed.Commands.First().Name;
            if (form >= 0 && resolved[form].Commands.FirstOrDefault(c => c.Command == command) is { } sent)
                return new XmResolved(resolved, resolved[form], sent);
        }

        var on = Selected(situation.Viewer, situation.Position, situation.LastSlice);
        var current = on is null ? -1 : shown.FindIndex(s => ReferenceEquals(s.Surface, on));
        return new XmResolved(resolved, current < 0 ? null : resolved[current]);
    }

    public XmResolvedSurface Resolve(XmPlaced placed, IReadOnlyList<XmPlaced> all, XmPersona? viewer, XmPosition position) =>
        new(
            placed.Surface.Name,
            placed.Kind,
            !placed.Surface.During.IsAll(),
            // D10: views, then commands, each in compose order.
            [.. placed.Surface.Compose.Where(i => i.View is not null).Select(i => View(i.View!))],
            [.. placed.Surface.Compose.Where(i => i.Command is not null).Select(i => new XmResolvedCommand(
                i.Command!.Name,
                i.Command.Prominence,
                i.Command.IsConfirmed(),
                Renders(viewer, i.Command.Name),
                Enablement(placed.Surface, i.Command.Name, position),
                Destination(placed.Surface, i.Command, all, viewer, position)))]);

    /// <summary>D9: tiers as written; every projected prop no tier lists joins `primary`, after
    /// the listed ones, in Event Model order. A `(@param)` prop is an input of the projection:
    /// unlisted, it is no field.</summary>
    public XmResolvedView View(XmViewItem item)
    {
        var listed = item.Primary.Concat(item.Secondary).Concat(item.OnDemand).ToList();
        IReadOnlyList<string> defaulted =
            [.. ((Em.FindView(item.Name) ?? Em.FindState(item.Name))?.Fields ?? [])
                .Where(f => !f.IsParam && !listed.Contains(f.Name)).Select(f => f.Name)];
        return new XmResolvedView(item.Name, item.Self, [.. item.Primary, .. defaulted], item.Secondary, item.OnDemand, defaulted);
    }

    // --- enablement (D8) ----------------------------------------------------------------------

    /// <summary>On a surface bound by a `during` the position in view is the position of the
    /// instance the surface is about. A surface without one is about no instance: a command
    /// that is taken in `absent` needs none and is taken. Every other command addresses an
    /// instance: the one in view when it is of the command's model (a bare form reached at a
    /// game: the lifecycle answers for that game), and otherwise one the surface does not fix
    /// (a row of a worklist: per instance).</summary>
    public XmEnablement Enablement(XmSurface surface, string command, XmPosition position)
    {
        var model = Em.LifecycleOf(command)?.Model;
        var here = position is XmPosition.In at && at.Model == model ? at.Phase : null;
        if (!surface.During.IsAll())
            return EnablementAt(Em, command, here);
        var during = Em.During(command);
        return during is null || during.Contains(Absent) ? EnablementAt(Em, command, Absent) : EnablementAt(Em, command, here);
    }

    /// <summary>What the lifecycle says of a command where its own model is; a null position is
    /// one the resolver does not know. A command whose model declares no lifecycle for it is
    /// refused by nothing the Event Model says.</summary>
    public static XmEnablement EnablementAt(EmSpec em, string command, string? position)
    {
        if (em.LifecycleOf(command) is not { } lifecycle || lifecycle.Find(command)?.During is not { } during)
            return new XmEnablement.Taken(StateGuards(em, command, null));
        if (position is null)
            return new XmEnablement.PerInstance();
        return during.Contains(position)
            ? new XmEnablement.Taken(StateGuards(em, command, position))
            : new XmEnablement.Refused((lifecycle.Answer(command, position) as EmAnswer.Refused)?.Rejection);
    }

    /// <summary>The state guards of a command in a position: the rejections, other than the
    /// lifecycle's, for which the Event Model holds a rejection scenario and a success scenario
    /// in the same position with equal `when` props and a different `given`. The state decides
    /// them, so the decider is asked. A null position ranges over all of them.</summary>
    public static IReadOnlyList<string> StateGuards(EmSpec em, string command, string? position)
    {
        var declared = em.LifecycleOf(command);
        var own = declared?.Find(command);
        var lifecycles = new HashSet<string?> { declared?.Absent, own?.Otherwise };
        foreach (var rejection in own?.OtherwiseIn?.Values ?? [])
            lifecycles.Add(rejection);

        var scenarios = em.Scenarios.Where(s => s.Command == command && (position is null || s.Position == position)).ToList();
        return [.. scenarios
            .Where(refused => !refused.Success && refused.Rejection is not null && !lifecycles.Contains(refused.Rejection)
                              && scenarios.Any(taken => taken.Success && taken.Position == refused.Position
                                                        && taken.When == refused.When && taken.Given != refused.Given))
            .Select(refused => refused.Rejection!).Distinct()];
    }

    public bool IsTaken(string command, string model, string phase) =>
        Em.LifecycleOf(command) is { } lifecycle && lifecycle.Model == model && lifecycle.IsTaken(command, phase);

    // --- destination (D14) --------------------------------------------------------------------

    public XmDestination Destination(XmSurface surface, XmCommandItem item, IReadOnlyList<XmPlaced> all, XmPersona? viewer, XmPosition position) =>
        item.Then is { } then ? new XmDestination.To(then) : DefaultDestination(surface, item.Name, all, viewer, position);

    /// <summary>The destination when no `then` is written. The command's resulting phases are
    /// those its slice's last event `enters`; if none does, the phase stays: the one in view on
    /// a surface bound to the command's model, else any of the phases the command is taken in.
    /// One resulting phase gives one destination, several give one each.</summary>
    public XmDestination DefaultDestination(XmSurface surface, string command, IReadOnlyList<XmPlaced> all, XmPersona? viewer, XmPosition position)
    {
        if (ChainOf(command) is not { } chain)
            return new XmDestination.Stay();
        var lifecycle = Em.LifecycleOf(command);
        var model = lifecycle?.Model ?? "";
        IReadOnlyList<string> resulting = lifecycle is null
            ? []
            : Em.EntersOf(command)
              ?? (position is XmPosition.In at && at.Model == model && Claims(surface).Contains((at.Model, at.Phase))
                  ? [at.Phase]
                  : [.. (lifecycle.Find(command)?.During ?? []).Where(p => p != Absent)]);

        // The Event Model does not say where the command leads (no lifecycle is declared for
        // it): no cell can be named, and what is left of the rule is the `during`-less half.
        if (resulting.Count == 0)
            return chain.TerminalView is { } terminal
                   && all.Select(p => p.Surface).FirstOrDefault(s => s.During.IsAll() && Applies(s, viewer) && Composes(s, Key(terminal))) is { } unbound
                   && unbound.Name != surface.Name
                ? new XmDestination.To(unbound.Name)
                : new XmDestination.Stay();

        var targets = resulting.Distinct()
            .ToDictionary(phase => phase, phase => DestinationIn(surface, chain, all, viewer, model, phase) ?? surface.Name);
        return targets.Values.Distinct().ToList() switch
        {
            [] => new XmDestination.Stay(),
            [var only] => only == surface.Name ? new XmDestination.Stay() : new XmDestination.To(only),
            _ => new XmDestination.ByPhase(targets),
        };
    }

    /// <summary>Where the viewer is once the instance is in <paramref name="phase"/> and this
    /// slice's event was the last to advance her; null for "stay". The surface of her cell
    /// that composes the slice's terminal view; if the cell has none, the first `during`-less
    /// surface applying to her that composes it. If that is none or the issuing surface, she
    /// stays, unless the issuing surface is not active in that phase: then the selection
    /// default of the cell picks.</summary>
    private string? DestinationIn(XmSurface issuing, EmSliceChain chain, IReadOnlyList<XmPlaced> all, XmPersona? viewer, string model, string phase)
    {
        var cell = Cell(viewer, model, phase);
        XmSurface? target = null;
        if (chain.TerminalView is { } terminal)
        {
            var view = Key(terminal);
            target = Preferred(cell.Where(s => Composes(s, view)), viewer, model, phase).FirstOrDefault()
                     ?? all.Select(p => p.Surface).FirstOrDefault(s => s.During.IsAll() && Applies(s, viewer) && Composes(s, view));
        }

        if (target is not null && target.Name != issuing.Name)
            return target.Name;
        var stillActive = issuing.During.IsAll() || Claims(issuing).Contains((model, phase));
        return stillActive ? null : Preferred(cell, viewer, model, phase).FirstOrDefault()?.Name;
    }

    // --- selection (D15), entry (D12) -----------------------------------------------------------

    /// <summary>A surface rendering the viewer a command that is taken in the cell's phase
    /// comes before one that does not; then document order.</summary>
    private IEnumerable<XmSurface> Preferred(IEnumerable<XmSurface> surfaces, XmPersona? viewer, string model, string phase) =>
        surfaces.OrderBy(s => s.Compose.Any(i => i.Command is { } c && Renders(viewer, c.Name) && IsTaken(c.Name, model, phase)) ? 0 : 1);

    /// <summary>The name of the surface the viewer is on at an instance: the form a viewer
    /// without a persona is routed to (D16), else the selection default's pick.</summary>
    public string? Current(XmPersona? viewer, XmPosition position, string? lastSlice) =>
        Routed(viewer, position)?.Slice ?? Selected(viewer, position, lastSlice)?.Name;

    /// <summary>The selection default (D15). One `during`-bound surface in her cell: that one.
    /// Several: the one composing the terminal view of the slice whose event last advanced
    /// her; where several compose it, or no such event is known, <see cref="Preferred"/>.</summary>
    public XmSurface? Selected(XmPersona? viewer, XmPosition position, string? lastSlice)
    {
        if (position is not XmPosition.In at)
            return null;
        var cell = Cell(viewer, at.Model, at.Phase);
        if (cell.Count <= 1)
            return cell.FirstOrDefault();
        var candidates = cell;
        if (lastSlice is not null && TerminalViewOf(lastSlice) is { } view && cell.Where(s => Composes(s, view)).ToList() is { Count: > 0 } composing)
            candidates = composing;
        return Preferred(candidates, viewer, at.Model, at.Phase).First();
    }

    /// <summary>D16: the slice of the first command, in Event Model order, that a viewer
    /// without a persona can send and that is taken where the instance is. She is routed to
    /// its form before any selection. Null for a persona, and with no instance in view.</summary>
    public EmSliceChain? Routed(XmPersona? viewer, XmPosition position) =>
        viewer is null && position is XmPosition.In at
            ? Em.Chains.FirstOrDefault(c => c.Commands.FirstOrDefault()?.Name is { } command
                                            && OwesBareForm(null, command) && IsTaken(command, at.Model, at.Phase))
            : null;

    public string? Entry(XmPersona? viewer)
    {
        if (Xm.Surfaces.FirstOrDefault(s => s.During.IsAll() && Applies(s, viewer)) is { } first)
            return first.Name;
        var forms = Em.Chains.Where(c => c.Commands.FirstOrDefault()?.Name is { } command && OwesBareForm(viewer, command)).ToList();
        return (forms.FirstOrDefault(c => Em.During(c.Commands.First().Name)?.Contains(Absent) == true) ?? forms.FirstOrDefault())?.Slice;
    }
}
