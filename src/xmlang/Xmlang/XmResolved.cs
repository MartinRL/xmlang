using System.Collections.Generic;

namespace Xmlang;

/// <summary>Where the instance in view is: nowhere (no instance in view, so every decision
/// model is `absent`), or one decision model in one of its positions.</summary>
public abstract record XmPosition
{
    private XmPosition()
    {
    }

    /// <summary>No instance in view: every decision model is absent.</summary>
    public sealed record Absent : XmPosition
    {
        public override string ToString() => "absent";
    }

    /// <summary>An instance of <paramref name="Model"/> in <paramref name="Phase"/>: a declared
    /// phase value, or `present` for a model without phases.</summary>
    public sealed record In(string Model, string Phase) : XmPosition
    {
        public override string ToString() => $"{Model}.{Phase}";
    }
}

/// <summary>What the resolver is asked about: a viewer (a persona, or null for a viewer the
/// transformer has no persona for), the position of the instance in view and, for selection
/// only, the slice whose event last advanced this viewer (null: none known). The last two are
/// facts of an instance and its history; neither model holds them. A persona that is taken by
/// acting in an instance is held at that instance: with no instance in view (a catalog) such
/// a viewer has none, and the situation is asked with a null viewer.</summary>
public sealed record XmSituation(XmPersona? Viewer, XmPosition Position, string? LastSlice = null);

/// <summary>What a viewer has in a situation: every surface that applies to her and is active
/// there (the written ones in document order, then the default ones in Event Model order),
/// and the one she is on. Names and label keys only: no copy, no geometry.</summary>
/// <param name="Surfaces">Every surface active for the viewer in the position.</param>
/// <param name="Current">The surface she is on, one of <paramref name="Surfaces"/>: the one
/// the selection default picks among the `during`-bound ones; for a viewer without a persona
/// at an instance, the form she is routed to where one exists. Null when nothing is bound
/// here (then she is on her entry surface or wherever navigation took her: see
/// <see cref="XmResolver.Entry"/>).</param>
/// <param name="Routed">For a viewer without a persona at an instance: the command of the
/// form she is routed to (the first command, in Event Model order, that she can send without
/// an identity and that is taken where the instance is), as <paramref name="Current"/> holds
/// it, with its enablement and destination. Null for a persona, with no instance in view, and
/// where no such command exists.</param>
public sealed record XmResolved(
    IReadOnlyList<XmResolvedSurface> Surfaces,
    XmResolvedSurface? Current,
    XmResolvedCommand? Routed = null);

/// <summary>Written in the Experience Model, or derived from the Event Model by the Defaults:
/// a default surface holds what a slice still owes, and one with no view is a bare form.</summary>
public enum XmSurfaceKind
{
    Written,
    Default,
    BareForm,
}

/// <summary>One surface as a viewer has it in a position.</summary>
/// <param name="Name">The surface's name (a default surface is named by its slice). Its
/// heading is the label of that name.</param>
/// <param name="Kind">Written, or derived by the Defaults (with a view, or a bare form).</param>
/// <param name="Bound">Active by a `during`, not by having none.</param>
/// <param name="Views">The composed views, in compose order.</param>
/// <param name="Commands">The composed commands, in compose order; they come after the views.</param>
public sealed record XmResolvedSurface(
    string Name,
    XmSurfaceKind Kind,
    bool Bound,
    IReadOnlyList<XmResolvedView> Views,
    IReadOnlyList<XmResolvedCommand> Commands);

/// <summary>One composed view with its fields by salience tier, each tier in descending importance.</summary>
/// <param name="View">The view as the composition names it; it is also its label key.</param>
/// <param name="Self">Where the viewer's identity lives, as written.</param>
/// <param name="Primary">The listed primary fields, then the defaulted ones.</param>
/// <param name="Secondary">The secondary fields, as written.</param>
/// <param name="OnDemand">The on-demand fields, as written.</param>
/// <param name="Defaulted">The part of <paramref name="Primary"/> no tier listed.</param>
public sealed record XmResolvedView(
    string View,
    string? Self,
    IReadOnlyList<string> Primary,
    IReadOnlyList<string> Secondary,
    IReadOnlyList<string> OnDemand,
    IReadOnlyList<string> Defaulted);

/// <summary>One composed command as a viewer has it in a position.</summary>
/// <param name="Command">The command's name; it is also its label key.</param>
/// <param name="Prominence">`primary`, `secondary` or `overflow`.</param>
/// <param name="Confirm">The viewer's assent is asked first; the copy is the `$confirm` label.</param>
/// <param name="Rendered">The role clause. A command the viewer may not send is absent from
/// her experience; it stays in this list with false so that a test and a linter see it.</param>
/// <param name="Enablement">What the lifecycle says of it where the viewer stands.</param>
/// <param name="Destination">Where she is once it is accepted.</param>
public sealed record XmResolvedCommand(
    string Command,
    string Prominence,
    bool Confirm,
    bool Rendered,
    XmEnablement Enablement,
    XmDestination Destination);

/// <summary>What the Event Model says about a rendered command where the viewer stands.</summary>
public abstract record XmEnablement
{
    private XmEnablement()
    {
    }

    /// <summary>The lifecycle takes it here. A state guard may still refuse it:
    /// <paramref name="StateGuards"/> are the rejections to ask the decider about (decide on
    /// the current state, append nothing) where the command can be formed without the
    /// viewer's input; the one that answers disables the command with its label. The list is
    /// what the scenarios show (a rejection scenario and a success scenario in one position
    /// with equal `when` props): an empty list says no scenario pair names a guard, not that
    /// the body has none.</summary>
    public sealed record Taken(IReadOnlyList<string> StateGuards) : XmEnablement;

    /// <summary>The lifecycle refuses it here: rendered disabled with the label of
    /// <paramref name="Rejection"/> (null when the Event Model declares none there, which
    /// `em lint` reports).</summary>
    public sealed record Refused(string? Rejection) : XmEnablement;

    /// <summary>The surface carries no `during` and no instance of the command's decision
    /// model is in view (a row of a worklist, a form reached from a catalog): it is decided
    /// for the instance the command addresses, by <see cref="XmResolver.Enablement"/> with
    /// that instance's position. With an instance of the command's model in view the
    /// resolver never answers this: the position is known, and the lifecycle answers.</summary>
    public sealed record PerInstance : XmEnablement;
}

/// <summary>Where the viewer is after the command is accepted. A rejected command always
/// re-presents the issuing surface.</summary>
public abstract record XmDestination
{
    private XmDestination()
    {
    }

    /// <summary>The issuing surface.</summary>
    public sealed record Stay : XmDestination;

    /// <summary>One surface: a written `then`, or the default.</summary>
    public sealed record To(string Surface) : XmDestination;

    /// <summary>The command leads to one of several phases and the body says which: the phase
    /// the instance is in afterwards picks. A phase in which she stays maps to the issuing surface.</summary>
    public sealed record ByPhase(IReadOnlyDictionary<string, string> SurfaceByPhase) : XmDestination;
}

/// <summary>One event of an instance's history, as selection needs it: the slice it belongs
/// to and whether the viewer was its actor.</summary>
public sealed record XmHistoryEvent(string Slice, bool ViewerIsActor);
