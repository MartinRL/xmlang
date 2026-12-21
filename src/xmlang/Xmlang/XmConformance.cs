using System.Collections.Generic;
using System.Linq;
using Emlang;
using Emlang.Linting;

namespace Xmlang;

/// <summary>
/// The conformance of the resolver, as a check over one pair of documents. In words: the
/// Experience Model arranges what the Event Model allows; the resolver neither grants a
/// command nor removes one. The statement was proved once for every pair of models, about an
/// independent implementation (prototypes/lean/s4-xm-interp, theorem `conformance`); here it
/// is checked for the pair at hand, over every viewer and every position, reading the Event
/// Model directly and the resolver only through <see cref="XmResolver.Resolve"/>.
/// </summary>
public static class XmConformance
{
    /// <summary>Every violation of the two statements; empty for a conforming resolver.
    /// <list type="bullet">
    /// <item>NEVER GRANTS. A command rendered to a persona, on a written or a default surface,
    /// in any position, is one for which the Event Model names an actor initiator whose role
    /// she holds. A command rendered to a viewer without a persona has an actor initiator and
    /// carries no actor identity.</item>
    /// <item>NEVER REMOVES. A persona who holds the role of an actor initiator of a command is
    /// rendered it wherever a surface that composes it is shown to her; and where no surface
    /// that applies to her composes it, she is rendered its bare form in every position.</item>
    /// </list></summary>
    public static IReadOnlyList<string> Violations(EmSpec em, XmSpec xm)
    {
        var violations = new List<string>();
        var positions = XmResolver.Positions(em);
        var commands = em.Chains.Select(c => c.Commands.FirstOrDefault()?.Name).OfType<string>().Distinct().ToList();

        foreach (var persona in XmResolver.Personas(em, xm))
        {
            var roles = persona.Roles.Select(EmNames.NormalizeRole).ToList();
            bool MaySend(string command) =>
                em.InitiatorsOf(command).Any(i => !i.IsAutomation && !i.IsTranslator && roles.Contains(i.NormalizedRole));

            var resolved = positions.ToDictionary(p => p, p => XmResolver.Resolve(em, xm, new XmSituation(persona, p)));
            foreach (var (position, result) in resolved)
                foreach (var surface in result.Surfaces)
                    foreach (var command in surface.Commands)
                    {
                        if (command.Rendered && !MaySend(command.Command))
                            violations.Add($"grants: '{command.Command}' is rendered to '{persona.Name}' on '{surface.Name}' at {position}, and no actor initiator of it has one of her roles");
                        if (!command.Rendered && MaySend(command.Command))
                            violations.Add($"removes: '{command.Command}' is withheld from '{persona.Name}' on '{surface.Name}' at {position}, though an actor initiator of it has one of her roles");
                    }

            foreach (var command in commands.Where(MaySend))
            {
                var composedForHer = xm.Surfaces.Any(s => (s.For.Count == 0 || s.For.Contains(persona.Name))
                                                          && s.Compose.Any(i => i.Command?.Name == command));
                if (composedForHer)
                    continue;
                foreach (var (position, result) in resolved)
                    if (!result.Surfaces.Any(s => s.Commands.Any(c => c.Command == command && c.Rendered)))
                        violations.Add($"removes: '{persona.Name}' may send '{command}', no surface that applies to her composes it, and at {position} she has no bare form of it");
            }
        }

        foreach (var position in positions)
            foreach (var surface in XmResolver.Resolve(em, xm, new XmSituation(null, position)).Surfaces)
                foreach (var command in surface.Commands.Where(c => c.Rendered))
                    if (!em.InitiatorsOf(command.Command).Any(i => !i.IsAutomation && !i.IsTranslator) || em.CarriesActorIdentity(command.Command))
                        violations.Add($"grants: '{command.Command}' is rendered to a viewer without a persona on '{surface.Name}' at {position}");

        return violations;
    }
}
