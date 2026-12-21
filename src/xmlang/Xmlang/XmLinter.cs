using System.Collections.Generic;
using System.Linq;
using Emlang;
using Emlang.Linting;

namespace Xmlang;

public enum XmSeverity { Error, Warning, Info }

public record XmFinding(string Rule, XmSeverity Severity, string Message);

/// <summary>The xmlang rule set (xmlang-spec.md "Lint rules"). Pure: XmSpec + EmSpec in,
/// findings out. Duplicate findings (a view composed on several surfaces) collapse via record
/// equality. Everything that depends on who may send a command, where a command is taken or
/// where a surface is active is asked of the same code the resolver runs
/// (<see cref="XmWorld"/>): what the linter reports is what <see cref="XmResolver"/> does.</summary>
public static class XmLinter
{
    private static readonly string[] Prominences = ["primary", "secondary", "overflow"];

    public static IReadOnlyList<XmFinding> Lint(XmSpec xm, EmSpec em)
    {
        var world = new XmWorld(em, xm);
        var findings = new List<XmFinding>();
        foreach (var shape in xm.Shape)
            findings.Add(new(shape.Rule, XmSeverity.Error, shape.Message));
        LintVersion(xm, findings);
        LintModels(em, findings);
        LintPersonas(world, findings);
        foreach (var surface in xm.Surfaces)
            LintSurface(surface, world, findings);
        LintCells(world, findings);
        LintEmptyCells(world, findings);
        LintWaiting(world, findings);
        LintComposedElsewhere(world, findings);
        LintOrigins(world, findings);
        LintJourneys(world, findings);
        LintLabels(xm, em, findings);
        return [.. findings.Distinct()];
    }

    private static void LintVersion(XmSpec xm, List<XmFinding> findings)
    {
        if (xm.Version is null)
            findings.Add(new("xm-version-missing", XmSeverity.Warning, "document carries no 'xmlang' version key"));
    }

    /// <summary>Several `model` documents are read as one; a slice two of them declare is an error.</summary>
    private static void LintModels(EmSpec em, List<XmFinding> findings)
    {
        foreach (var slice in em.Slices.GroupBy(s => s).Where(g => g.Count() > 1))
            findings.Add(new("xm-model-collision", XmSeverity.Error,
                $"slice '{slice.Key}' is declared by {slice.Count()} of the model documents"));
    }

    /// <summary>One finding per role of a persona that no actor holds. An automation's or a
    /// translator's role is no role a person holds: no command is ever rendered for it.</summary>
    private static void LintPersonas(XmWorld world, List<XmFinding> findings)
    {
        var actors = world.Em.ActorRoles();
        foreach (var persona in world.Xm.Personas)
            foreach (var role in persona.Roles.Where(r => !actors.Contains(EmNames.NormalizeRole(r))))
                findings.Add(new("xm-unknown-role", XmSeverity.Warning,
                    world.Em.InitiatorRoles.Contains(EmNames.NormalizeRole(role))
                        ? $"persona '{persona.Name}' role '{role}' matches no actor initiator role in the Event Model: it is the role of an automation or a translator, and no command is rendered for it"
                        : $"persona '{persona.Name}' role '{role}' matches no actor initiator role in the Event Model"));
    }

    // --- surfaces -------------------------------------------------------------------------

    private static void LintSurface(XmSurface surface, XmWorld world, List<XmFinding> findings)
    {
        var em = world.Em;
        LintUnknownPersonas(surface.For, $"surface '{surface.Name}'", world.Xm, findings);
        LintDuring(surface, world, findings);
        if (surface.Compose.All(item => item.View is null))
            findings.Add(new("xm-surface-without-view", XmSeverity.Error,
                $"surface '{surface.Name}' composes no view"));
        foreach (var item in surface.Compose)
        {
            if (item.View is { } view)
                LintViewItem(surface.Name, view, em, findings);
            if (item.Command is { } command)
                LintCommandItem(surface, command, world, findings);
        }

        // `self:` says the viewer has an entry of her own in the view: the surface tells her
        // something about herself. Without `for:` it is also a surface of a viewer without a
        // persona, who has no entry and is told the same.
        if (surface.For.Count == 0)
            foreach (var view in surface.Compose.Select(i => i.View).Where(v => v?.Self is not null))
                findings.Add(new("xm-self-without-for", XmSeverity.Info,
                    $"surface '{surface.Name}' composes '{view!.Name}' with self '{view.Self}' and declares no `for:`: it tells the viewer something about herself, and it is also shown to a viewer without a persona, who has no entry of her own"));

        if (em.Elements.Any(e => e.Kind is 'v' or 's'
                                 && (e.Name == surface.Name || $"{e.Lane} / {e.Name}" == surface.Name
                                     || e.Kind == 's' && EmSpec.Split(surface.Name).Name == e.Name)))
            findings.Add(new("xm-surface-shadows-view", XmSeverity.Warning,
                $"surface '{surface.Name}' shares its name with an Event Model view"));

        // One of one is "more than half": the rule is about a habit, and a habit needs two.
        var commands = surface.Compose.Where(i => i.Command is not null).Select(i => i.Command!).ToList();
        if (commands.Count >= 2 && commands.Count(c => c.IsConfirmed()) * 2 > commands.Count)
            findings.Add(new("xm-confirm-habituation", XmSeverity.Warning,
                $"surface '{surface.Name}': more than half of its commands ask for confirmation"));
    }

    /// <summary>`during` names positions of the one decision model the surface is about: a bare
    /// value must belong to exactly one model; a map key must be a model's name, exactly; every
    /// value must be a position of that model, `present` included and `absent` never.</summary>
    private static void LintDuring(XmSurface surface, XmWorld world, List<XmFinding> findings)
    {
        void Absent() => findings.Add(new("xm-unknown-phase", XmSeverity.Error,
            $"surface '{surface.Name}' during 'absent': a surface about no instance carries no `during`"));

        foreach (var value in surface.During.Bare)
        {
            if (value == XmWorld.Absent)
            {
                Absent();
                continue;
            }

            var owners = world.Models.Where(m => m.Positions.Contains(value)).Select(m => m.Model).ToList();
            if (owners.Count == 0)
                findings.Add(new("xm-unknown-phase", XmSeverity.Error,
                    $"surface '{surface.Name}' during '{value}' is not a declared phase value"));
            else if (owners.Count > 1)
                findings.Add(new("xm-ambiguous-phase", XmSeverity.Error,
                    $"surface '{surface.Name}' during '{value}' is declared by {owners.Count} decision models ({string.Join(", ", owners)}); use the map form"));
        }

        foreach (var (model, values) in surface.During.PerModel)
        {
            if (world.Models.FirstOrDefault(m => m.Model == model) is not { } declared)
            {
                findings.Add(new("xm-unknown-phase", XmSeverity.Error,
                    $"surface '{surface.Name}' during '{model}' names no decision model"));
                continue;
            }

            foreach (var value in values)
                if (value == XmWorld.Absent)
                    Absent();
                else if (!declared.Positions.Contains(value))
                    findings.Add(new("xm-unknown-phase", XmSeverity.Error,
                        $"surface '{surface.Name}' during '{model}: {value}' is not a declared phase value of '{model}'"));
        }
    }

    private static void LintCommandItem(XmSurface surface, XmCommandItem command, XmWorld world, List<XmFinding> findings)
    {
        if (world.Em.FindCommand(command.Name) is null)
        {
            findings.Add(new("xm-dangling-ref", XmSeverity.Error,
                $"surface '{surface.Name}' composes unknown command '{command.Name}'"));
            return;
        }

        if (command.Confirm is not (null or "true" or "false"))
            findings.Add(new("xm-confirm-not-boolean", XmSeverity.Error,
                $"surface '{surface.Name}': command '{command.Name}' confirm '{command.Confirm}' is not true or false"));
        if (!Prominences.Contains(command.Prominence))
            findings.Add(new("xm-malformed", XmSeverity.Error,
                $"surface '{surface.Name}': command '{command.Name}' prominence '{command.Prominence}' is not one of {string.Join(", ", Prominences)}"));

        LintThen(surface, command, world, findings);
        LintCommandTriggers(surface, command, world, findings);
        LintCommandPhases(surface, command, world, findings);
    }

    private static void LintThen(XmSurface surface, XmCommandItem command, XmWorld world, List<XmFinding> findings)
    {
        if (command.Then is not { } then)
            return;
        if (world.Xm.Surfaces.FirstOrDefault(s => s.Name == then) is not { } target)
        {
            findings.Add(new("xm-dangling-ref", XmSeverity.Error,
                $"surface '{surface.Name}': command '{command.Name}' then '{then}' names no surface"));
            return;
        }

        // The target must apply to every persona who takes this `then`: those of the composing
        // surface to whom the command is rendered. A persona who is not rendered it never does.
        var audience = world.Personas.Where(p => XmWorld.Applies(surface, p)).ToList();
        var senders = audience.Where(p => world.Admits(p, command.Name)).ToList();
        var excluded = senders.Where(p => !XmWorld.Applies(target, p)).Select(p => p.Name).ToList();
        if (excluded.Count > 0)
            findings.Add(new("xm-then-persona-mismatch", XmSeverity.Error,
                $"surface '{surface.Name}': command '{command.Name}' then '{then}' does not apply to {string.Join(", ", excluded)}, to whom '{surface.Name}' renders the command"));

        // A `then` naming the surface the destination default gives restates the default. It is
        // judged for the personas who are rendered the command; if nobody is, for those who see
        // the surface.
        var viewers = new List<XmPersona?>(senders.Count > 0 ? senders : audience);
        if (viewers.Count == 0)
            viewers.Add(null);
        IReadOnlyList<XmPosition> positions = surface.During.IsAll()
            ? [new XmPosition.Absent()]
            : [.. world.Claims(surface).Select(c => new XmPosition.In(c.Model, c.Position))];
        var defaults = viewers
            .SelectMany(viewer => positions.Select(position =>
                world.DefaultDestination(surface, command.Name, world.Surfaces(viewer), viewer, position)))
            .ToList();
        if (defaults.Count > 0 && defaults.All(d => d is XmDestination.To to && to.Surface == then
                                                    || d is XmDestination.ByPhase by && by.SurfaceByPhase.Values.All(s => s == then)))
            findings.Add(new("xm-then-restates-default", XmSeverity.Info,
                $"surface '{surface.Name}': command '{command.Name}' then '{then}' is the destination default"));
    }

    /// <summary>A composed command that is rendered to none of the personas its surface
    /// applies to: none of them holds the role of one of its actor initiators.</summary>
    private static void LintCommandTriggers(XmSurface surface, XmCommandItem command, XmWorld world, List<XmFinding> findings)
    {
        var audience = world.Personas.Where(p => XmWorld.Applies(surface, p)).ToList();
        if (audience.Count == 0 || audience.Any(p => world.Admits(p, command.Name)))
            return;
        var initiators = world.Em.InitiatorsOf(command.Name)
            .Select(i => (i.IsAutomation ? "auto " : i.IsTranslator ? "translator " : "") + i.NormalizedRole).Distinct().ToList();
        findings.Add(new("xm-command-trigger-mismatch", XmSeverity.Warning,
            $"surface '{surface.Name}' composes '{command.Name}' for {string.Join(", ", audience.Select(p => p.Name))}, and none of them holds the role of one of its actor initiators ({string.Join("|", initiators.DefaultIfEmpty("none"))}): it is rendered to nobody there"));
    }

    /// <summary>A command on a surface bound to a phase in which the lifecycle does not take
    /// it: there it is always disabled.</summary>
    private static void LintCommandPhases(XmSurface surface, XmCommandItem command, XmWorld world, List<XmFinding> findings)
    {
        if (world.Em.LifecycleOf(command.Name) is not { } lifecycle || world.Em.During(command.Name) is not { } taken)
            return;
        foreach (var (_, phase) in world.Claims(surface).Where(c => c.Model == lifecycle.Model && !taken.Contains(c.Position)).Distinct())
            findings.Add(new("xm-command-phase-mismatch", XmSeverity.Warning,
                $"surface '{surface.Name}' offers '{command.Name}' during '{phase}', where the Event Model does not take it (during: {string.Join(", ", taken)})"));
    }

    private static void LintViewItem(string surface, XmViewItem item, EmSpec em, List<XmFinding> findings)
    {
        // A composed `v:` names a read model, or a decision model by name (its phase is what a
        // surface shows of it; RFC xmlang-0002 maps `s:` to a status badge).
        if ((em.FindView(item.Name) ?? em.FindState(item.Name)) is not { } view)
        {
            findings.Add(new("xm-dangling-ref", XmSeverity.Error,
                $"surface '{surface}' composes unknown view '{item.Name}'"));
            return;
        }

        var listed = item.Primary.Concat(item.Secondary).Concat(item.OnDemand).ToList();
        foreach (var field in listed)
            if (view.Fields.All(f => f.Name != field))
                findings.Add(new("xm-dangling-ref", XmSeverity.Error,
                    $"surface '{surface}': view '{item.Name}' has no field '{field}'"));
        if (item.Self is { } self && view.Fields.All(f => f.Name != FirstSegment(self)))
            findings.Add(new("xm-self-field-missing", XmSeverity.Error,
                $"surface '{surface}': self '{self}' resolves to no field on '{item.Name}'"));
        if (view.Lane == "Screen")
            findings.Add(new("xm-screen-lane-view", XmSeverity.Info,
                $"view '{item.Name}' sits in a screen-shaped lane; the Event Model names a surface, not data"));

        // An item that writes a `primary` list enumerates what matters; what it leaves out
        // joins `primary` all the same. An item that writes no `primary` takes the default on purpose.
        var untiered = view.Fields.Where(f => !f.IsParam && !listed.Contains(f.Name)).Select(f => f.Name).ToList();
        if (item.WritesPrimary && untiered.Count > 0)
            findings.Add(new("xm-field-untiered", XmSeverity.Warning,
                $"surface '{surface}': view '{item.Name}' writes a primary list and leaves {string.Join(", ", untiered)} in no tier; {(untiered.Count == 1 ? "it joins" : "they join")} primary"));
    }

    private static string FirstSegment(string self)
    {
        var dot = self.IndexOf('.');
        return dot < 0 ? self : self[..dot];
    }

    // --- cells ------------------------------------------------------------------------------

    /// <summary>Two surfaces in one during × for cell composing the same view, neither with a
    /// command: the selection default has nothing to tell them apart by but document order.
    /// A cell is a persona in a position, so only `during`-bound surfaces are in one: a
    /// surface without a `during` is about no instance and is never selected against.</summary>
    private static void LintCells(XmWorld world, List<XmFinding> findings)
    {
        var viewOnly = world.Xm.Surfaces.Where(s => !s.During.IsAll() && s.Compose.All(i => i.Command is null)).ToList();
        for (var i = 0; i < viewOnly.Count; i++)
            for (var j = i + 1; j < viewOnly.Count; j++)
            {
                var (a, b) = (viewOnly[i], viewOnly[j]);
                if (!a.For.OrderBy(x => x).SequenceEqual(b.For.OrderBy(x => x)))
                    continue;
                if (!world.Claims(a).Intersect(world.Claims(b)).Any())
                    continue;
                var shared = a.Compose.Select(x => x.View!.Name).Intersect(b.Compose.Select(x => x.View!.Name)).ToList();
                if (shared.Count > 0)
                    findings.Add(new("xm-cell-ambiguous", XmSeverity.Info,
                        $"surfaces '{a.Name}' and '{b.Name}' share a during × for cell and compose '{shared[0]}'; neither composes a command"));
            }
    }

    /// <summary>A persona has a `during`-bound surface in some phase of a decision model and
    /// none in another: an instance she can open in one phase leaves her with nothing in the next.</summary>
    private static void LintEmptyCells(XmWorld world, List<XmFinding> findings)
    {
        foreach (var persona in world.Personas)
            foreach (var model in world.Models)
            {
                var phases = model.Positions.Where(p => p != XmWorld.Absent).ToList();
                var covered = phases.Where(p => world.Cell(persona, model.Model, p).Count > 0).ToList();
                if (covered.Count == 0)
                    continue;
                foreach (var phase in phases.Except(covered))
                    findings.Add(new("xm-cell-empty", XmSeverity.Warning,
                        $"persona '{persona.Name}' has no surface in phase '{phase}' of '{model.Model}'; she has one in {string.Join(", ", covered)}"));
            }
    }

    /// <summary>In a phase where some command is taken, the surfaces bound to it render a
    /// persona none of the commands taken there: she waits. Waiting is a design, not a defect.</summary>
    private static void LintWaiting(XmWorld world, List<XmFinding> findings)
    {
        // An observer (no roles) waits everywhere by definition: nothing to report.
        foreach (var persona in world.Personas.Where(p => XmWorld.RolesOf(p).Count > 0))
            foreach (var model in world.Models)
                foreach (var phase in model.Positions.Where(p => p != XmWorld.Absent))
                {
                    var taken = model.Commands.Where(c => c.During?.Contains(phase) == true).Select(c => c.Command).ToList();
                    var cell = world.Cell(persona, model.Model, phase);
                    if (taken.Count == 0 || cell.Count == 0)
                        continue;
                    if (!taken.Any(c => world.Admits(persona, c) && cell.Any(s => XmWorld.ComposesCommand(s, c))))
                        findings.Add(new("xm-persona-waits", XmSeverity.Info,
                            $"persona '{persona.Name}' waits in phase '{phase}' of '{model.Model}': {string.Join(", ", taken)} {(taken.Count == 1 ? "is" : "are")} taken there, and her surfaces ({string.Join(", ", cell.Select(s => s.Name))}) render her none of them"));
                }
    }

    /// <summary>A persona may send a command by the Event Model, and every surface that
    /// composes it excludes her by `for`. The command is not lost (she keeps its bare form),
    /// and that is seldom what the author meant.</summary>
    private static void LintComposedElsewhere(XmWorld world, List<XmFinding> findings)
    {
        foreach (var command in world.Em.Chains.Select(c => c.Commands.FirstOrDefault()?.Name).OfType<string>().Distinct())
        {
            var composing = world.Xm.Surfaces.Where(s => XmWorld.ComposesCommand(s, command)).ToList();
            if (composing.Count == 0)
                continue;
            foreach (var persona in world.Personas.Where(p => world.Admits(p, command) && !composing.Any(s => XmWorld.Applies(s, p))))
                findings.Add(new("xm-command-composed-elsewhere", XmSeverity.Warning,
                    $"persona '{persona.Name}' may send '{command}' by the Event Model, and every surface that composes it ({string.Join(", ", composing.Select(s => s.Name))}) excludes her by `for`: she is left its bare form"));
        }
    }

    /// <summary>An actor initiator's origin that names a surface must be admitted there: the
    /// surface applies to a persona who holds the initiator's role.</summary>
    private static void LintOrigins(XmWorld world, List<XmFinding> findings)
    {
        foreach (var initiator in world.Em.Initiators.Where(i => i.IsActor() && i.Origin.Length > 0))
        {
            if (world.Xm.Surfaces.FirstOrDefault(s => s.Name == initiator.Origin) is not { } surface)
                continue;
            if (!world.Personas.Any(p => XmWorld.Applies(surface, p) && XmWorld.RolesOf(p).Contains(initiator.NormalizedRole)))
                findings.Add(new("xm-origin-mismatch", XmSeverity.Warning,
                    $"initiator '{initiator.Role} /{initiator.Origin}' names surface '{surface.Name}', which admits no persona with role '{initiator.NormalizedRole}'"));
        }
    }

    private static void LintJourneys(XmWorld world, List<XmFinding> findings)
    {
        var em = world.Em;
        foreach (var journey in world.Xm.Journeys)
        {
            LintUnknownPersonas(journey.For, $"journey '{journey.Name}'", world.Xm, findings);
            foreach (var slice in journey.Slices.Where(s => !em.Slices.Contains(s)))
                findings.Add(new("xm-dangling-ref", XmSeverity.Error,
                    $"journey '{journey.Name}' walks unknown slice '{slice}'"));

            // A step only people perform, and none of the journey's personas is one of them.
            // A step an automation performs is observed, not performed; a journey for several
            // personas is a relay, and a step is fine if any of them performs it.
            var walkers = world.Personas.Where(p => journey.For.Count == 0 || journey.For.Contains(p.Name)).ToList();
            foreach (var slice in journey.Slices.Where(em.Slices.Contains).Distinct())
            {
                var initiators = em.Initiators.Where(i => i.Slice == slice).ToList();
                var command = em.Chains.FirstOrDefault(c => c.Slice == slice)?.Commands.FirstOrDefault()?.Name;
                if (command is null || walkers.Count == 0 || initiators.Count == 0 || initiators.Any(i => !i.IsActor()))
                    continue;
                var roles = initiators.Select(i => i.NormalizedRole).Distinct().ToList();
                if (!walkers.Any(p => XmWorld.RolesOf(p).Any(roles.Contains)))
                    findings.Add(new("xm-journey-step-unperformable", XmSeverity.Warning,
                        $"journey '{journey.Name}' step '{slice}': '{command}' is sent by {string.Join("|", roles)}, and no persona of the journey ({string.Join(", ", walkers.Select(p => p.Name))}) holds that role"));
            }
        }
    }

    private static void LintUnknownPersonas(IReadOnlyList<string> personas, string owner, XmSpec xm, List<XmFinding> findings)
    {
        foreach (var persona in personas.Where(p => xm.Personas.All(d => d.Name != p)))
            findings.Add(new("xm-unknown-persona", XmSeverity.Error,
                $"{owner} is for undeclared persona '{persona}'"));
    }

    // --- labels --------------------------------------------------------------------------------

    private static void LintLabels(XmSpec xm, EmSpec em, List<XmFinding> findings)
    {
        foreach (var locale in xm.Locales)
            foreach (var (element, entry) in xm.Labels[locale].Elements)
                LintLabelEntry(locale, element, entry, xm, em, findings);
    }

    private static void LintLabelEntry(
        string locale, string element, XmLabelEntry entry, XmSpec xm, EmSpec em, List<XmFinding> findings)
    {
        // A rejection the Event Model declares: by an `x:` step, or by naming it in `absent:`
        // or `otherwise:` (emlang-dialect.md, "declared by naming").
        if (em.FindRejection(element) is not null)
        {
            if (entry.IsMap)
                findings.Add(new("xm-orphan-label", XmSeverity.Error,
                    $"label '{element}' ({locale}) is a rejection and takes the string form only"));
            LintArguments(locale, element, entry, new Dictionary<string, EmField>(), findings);
            return;
        }

        if (LabelableFields(element, xm, em) is not { } fields)
        {
            findings.Add(new("xm-orphan-label", XmSeverity.Error,
                $"label '{element}' ({locale}) resolves to no element"));
            return;
        }

        foreach (var field in entry.Fields.Keys.Where(f => !fields.ContainsKey(f)))
            findings.Add(new("xm-orphan-label", XmSeverity.Error,
                $"label '{element}' field '{field}' ({locale}) resolves to no field"));
        foreach (var (field, fieldEntry) in entry.Fields.Where(f => fields.ContainsKey(f.Key)))
        {
            var declared = em.Types.CasesOf(fields[field].Type);
            foreach (var value in fieldEntry.Values?.Keys.Where(v => !declared.Contains(v)) ?? [])
                findings.Add(new("xm-orphan-label", XmSeverity.Error,
                    $"label '{element}' field '{field}' $values '{value}' ({locale}) is not a declared enum value"));
            LintArguments(locale, $"{element}.{field}", fieldEntry, fields, findings);
        }

        LintArguments(locale, element, entry, fields, findings);
    }

    /// <summary>ICU MessageFormat, capped: simple `{name}` and `{name, plural, …}` arguments over scalar fields.</summary>
    private static void LintArguments(
        string locale, string element, XmLabelEntry entry, IReadOnlyDictionary<string, EmField> fields, List<XmFinding> findings)
    {
        foreach (var text in entry.AllStrings())
            foreach (var (name, type) in Arguments(text))
            {
                if (type is not (null or "plural"))
                {
                    findings.Add(new("xm-label-grammar", XmSeverity.Error,
                        $"label '{element}' ({locale}) uses ICU '{type}'; only simple and plural arguments are allowed"));
                    continue;
                }

                if (!fields.TryGetValue(name, out var field) || IsList(field))
                    findings.Add(new("xm-label-arg-missing", XmSeverity.Error,
                        $"label '{element}' ({locale}) argument '{{{name}}}' resolves to no scalar field"));
            }
    }

    /// <summary>Top-level `{…}` groups of a message: (argument name, type or null for a simple argument).</summary>
    private static IEnumerable<(string Name, string? Type)> Arguments(string text)
    {
        var depth = 0;
        var start = -1;
        for (var i = 0; i < text.Length; i++)
        {
            if (text[i] == '{' && depth++ == 0)
                start = i + 1;
            else if (text[i] == '}' && --depth == 0 && start >= 0)
            {
                var parts = text[start..i].Split(',', 3);
                yield return (parts[0].Trim(), parts.Length > 1 ? parts[1].Trim() : null);
            }
        }
    }

    /// <summary>A list or a map is no scalar argument. The type decides; an annotation that
    /// is not in the grammar is judged by how it is written.</summary>
    private static bool IsList(EmField field) =>
        field.Type is null
            ? field.Annotation.Trim().Split(' ', 2)[0].EndsWith("[]", System.StringComparison.Ordinal)
            : field.Type is EmListType or EmMapType;

    /// <summary>null = unknown element; empty map = a fieldless element (journey/persona); a surface
    /// offers the scalar fields of its composed views, unambiguous names only.</summary>
    private static IReadOnlyDictionary<string, EmField>? LabelableFields(string element, XmSpec xm, EmSpec em)
    {
        if (em.FindCommand(element) is { } command)
            return command.Fields.ToDictionary(f => f.Name);
        if ((em.FindView(element) ?? em.FindState(element)) is { } view)
            return view.Fields.ToDictionary(f => f.Name);
        if (xm.Surfaces.FirstOrDefault(s => s.Name == element) is { } surface)
            return surface.Compose.Where(i => i.View is not null)
                .Select(i => em.FindView(i.View!.Name) ?? em.FindState(i.View!.Name))
                .Where(v => v is not null)
                .SelectMany(v => v!.Fields)
                .GroupBy(f => f.Name)
                .Where(g => g.Count() == 1) // an ambiguous argument resolves to nothing
                .ToDictionary(g => g.Key, g => g.First());
        var known = xm.Journeys.Any(j => j.Name == element) || xm.Personas.Any(p => p.Name == element);
        return known ? new Dictionary<string, EmField>() : null;
    }
}
