using System.Runtime.CompilerServices;
using AwesomeAssertions;
using Emlang;
using Emlang.Linting;
using Xunit;

namespace Xmlang.Tests;

/// <summary>
/// The two halves of the conformance statement, as properties over every persona and every
/// position of a pair of documents: the resolver never grants a command the Event Model's
/// initiator set excludes, and the Experience Model never removes a command from a persona
/// who holds its role. Proved once for all pairs about an independent implementation
/// (kvissig.se, prototypes/lean/s4-xm-interp, theorem `conformance`); checked here for the
/// toy pair, for mutated copies of it and for the documents this repository ships.
///
/// The second half is the strong form. The Lean resolver could only keep the bare form of a
/// command no surface composes: composing it where a persona is not hid it from her. Here a
/// `for:` cannot take a command from a persona who holds its role.
/// </summary>
public class XmConformanceTests
{
    private static string Read(string path, [CallerFilePath] string source = "") =>
        File.ReadAllText(Path.Combine(Path.GetDirectoryName(source)!, "..", "..", path));

    public static TheoryData<string> Pairs =>
    [
        "toy", "toy, silent", "toy, the shop given to the observer", "toy, the owner's surfaces given to the observer",
        "toy, a persona with two roles", "lob-ap", "time-off",
    ];

    private static (EmSpec Em, XmSpec Xm) Pair(string name) => name switch
    {
        "toy" => (Toy.Em, Toy.Xm),
        "toy, silent" => (Toy.Em, Toy.Silent),
        // The mutation of the Lean spike: a surface given to another persona.
        "toy, the shop given to the observer" =>
            (Toy.Em, Toy.Mutated(("  Butik:\n    compose:", "  Butik:\n    for: [Gäst]\n    compose:"))),
        "toy, the owner's surfaces given to the observer" => (Toy.Em, Stranded),
        "toy, a persona with two roles" =>
            (Toy.Em, Toy.Mutated(("personas:\n  Kund:", "personas:\n  Båda:\n    roles: [ägare, buyer]\n  Kund:"))),
        "lob-ap" => Document("rfcs/0001-evidence/lob-ap"),
        _ => Document("src/samples/RequestSample/Specs/time-off"),
    };

    private static (EmSpec Em, XmSpec Xm) Document(string path) =>
        (EmParser.Parse(Read(path + ".em.yaml")), XmParser.Parse(Read(path + ".xm.yaml")));

    /// <summary>Every surface that composes HoldOrder excludes the one persona who may send it.</summary>
    private static XmSpec Stranded => Toy.Mutated(
        ("    during: [open]\n    for: [Ägare]", "    during: [open]\n    for: [Gäst]"),
        ("    during: [paid]\n    for: [Ägare]", "    during: [paid]\n    for: [Gäst]"),
        ("  Arbetslista:\n    for: [Ägare]", "  Arbetslista:\n    for: [Gäst]"));

    [Theory]
    [MemberData(nameof(Pairs))]
    public void The_resolver_never_grants_and_never_removes(string pair)
    {
        var (em, xm) = Pair(pair);

        XmConformance.Violations(em, xm).Should().BeEmpty();
    }

    /// <summary>The first half, restated here from the Event Model's initiators alone.</summary>
    [Theory]
    [MemberData(nameof(Pairs))]
    public void A_rendered_command_has_an_actor_initiator_whose_role_the_persona_holds(string pair)
    {
        var (em, xm) = Pair(pair);
        var rendered = 0;
        foreach (var persona in XmResolver.Personas(em, xm))
            foreach (var position in XmResolver.Positions(em))
                foreach (var command in Rendered(em, xm, persona, position))
                {
                    rendered++;
                    ActorRoles(em, command).Should().Contain(
                        role => persona.Roles.Select(EmNames.NormalizeRole).Contains(role),
                        $"'{command}' is rendered to '{persona.Name}' at {position}");
                }

        // An observer-only or command-less document would make the property vacuous.
        rendered.Should().BeGreaterThan(0);
    }

    /// <summary>The second half, restated: wherever a persona stands she is rendered every
    /// command she may send, on a surface that composes it for her or as a bare form, unless
    /// a surface that applies to her composes it (then that surface is where she has it).</summary>
    [Theory]
    [MemberData(nameof(Pairs))]
    public void A_persona_who_holds_a_commands_role_is_never_left_without_it(string pair)
    {
        var (em, xm) = Pair(pair);
        var owed = 0;
        foreach (var persona in XmResolver.Personas(em, xm))
        {
            var roles = persona.Roles.Select(EmNames.NormalizeRole).ToList();
            foreach (var command in Commands(em).Where(c => ActorRoles(em, c).Any(roles.Contains)))
            {
                var hers = xm.Surfaces.Where(s => (s.For.Count == 0 || s.For.Contains(persona.Name))
                                                  && s.Compose.Any(i => i.Command?.Name == command)).ToList();
                foreach (var position in XmResolver.Positions(em))
                {
                    owed++;
                    var resolved = XmResolver.Resolve(em, xm, new XmSituation(persona, position));
                    // Wherever a surface that composes it is shown to her, it is rendered to her.
                    resolved.Surfaces.Where(s => hers.Any(h => h.Name == s.Name))
                        .SelectMany(s => s.Commands).Where(c => c.Command == command)
                        .Should().OnlyContain(c => c.Rendered);
                    // Where none composes it for her, she has its bare form: in every position.
                    if (hers.Count == 0)
                        Rendered(em, xm, persona, position).Should().Contain(
                            command, $"'{persona.Name}' may send it and no surface that applies to her composes it ({position})");
                }
            }
        }

        owed.Should().BeGreaterThan(0);
    }

    [Fact]
    public void A_for_cannot_take_a_command_from_a_persona_who_holds_its_role()
    {
        // Under the weaker reading ("a command composed on no surface keeps its bare form")
        // HoldOrder would now be rendered to nobody: the owner is excluded from every surface
        // that composes it. She keeps its bare form in every position, and the linter says
        // what the author probably did not mean.
        var owner = Toy.Persona("Ägare", Stranded);
        foreach (var position in XmResolver.Positions(Toy.Em))
            Toy.Resolve(owner, position, xm: Stranded).Surface("✍️ Hold").Should().Match<XmResolvedSurface>(
                s => s.Kind == XmSurfaceKind.BareForm && s.Commands.Single().Command == "HoldOrder" && s.Commands.Single().Rendered);

        Toy.Lint(Stranded).Of("xm-command-composed-elsewhere").Should().ContainSingle().Which.Should().Be(new XmFinding(
            "xm-command-composed-elsewhere", XmSeverity.Warning,
            "persona 'Ägare' may send 'HoldOrder' by the Event Model, and every surface that composes it (Hantering, Packning, Arbetslista) excludes her by `for`: she is left its bare form"));
        Toy.Lint().Of("xm-command-composed-elsewhere").Should().BeEmpty();
    }

    [Fact]
    public void The_properties_range_over_every_viewer_and_every_position()
    {
        // 3 personas and the viewer without one, by `absent`, four phases of an order and a
        // stock record that is present: 24 situations.
        (XmResolver.Personas(Toy.Em, Toy.Xm).Count + 1).Should().Be(4);
        XmResolver.Positions(Toy.Em).Should().HaveCount(6);
        var (em, xm) = Document("rfcs/0001-evidence/lob-ap");
        ((XmResolver.Personas(em, xm).Count + 1) * XmResolver.Positions(em).Count).Should().Be(55);
    }

    private static IReadOnlyList<string> Commands(EmSpec em) =>
        [.. em.Chains.Select(c => c.Commands.FirstOrDefault()?.Name).OfType<string>().Distinct()];

    /// <summary>The roles of the actors of the slices a command heads, from the initiators alone.</summary>
    private static IReadOnlyList<string> ActorRoles(EmSpec em, string command) =>
        [.. em.Chains.Where(c => c.Commands.FirstOrDefault()?.Name == command)
            .SelectMany(c => em.Initiators.Where(i => i.Slice == c.Slice && !i.IsAutomation && !i.IsTranslator))
            .Select(i => i.NormalizedRole)];

    private static IReadOnlyList<string> Rendered(EmSpec em, XmSpec xm, XmPersona persona, XmPosition position) =>
        [.. XmResolver.Resolve(em, xm, new XmSituation(persona, position)).Surfaces
            .SelectMany(s => s.Commands).Where(c => c.Rendered).Select(c => c.Command)];
}
