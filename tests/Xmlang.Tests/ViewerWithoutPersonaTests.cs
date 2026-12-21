using System.Runtime.CompilerServices;
using AwesomeAssertions;
using Emlang;
using Xunit;

namespace Xmlang.Tests;

/// <summary>The made-up quiz of `fixtures/waiting.em.yaml` and `fixtures/waiting.xm.yaml`: a
/// round everybody answers, a waiting surface that says "you" and declares no `for:` (the
/// fault the three testbed games had), a reveal nobody in particular causes.</summary>
internal static class Quiz
{
    private static string Read(string path, [CallerFilePath] string source = "") =>
        File.ReadAllText(Path.Combine(Path.GetDirectoryName(source)!, path)).ReplaceLineEndings("\n");

    public static readonly string XmText = Read("fixtures/waiting.xm.yaml");
    public static readonly EmSpec Em = EmParser.Parse(Read("fixtures/waiting.em.yaml"));
    public static readonly XmSpec Xm = XmParser.Parse(XmText);

    public const string TheFault = "  Waiting:                     # no `for:`, and it says \"you\": the fault\n    during: [started]\n";
    public const string TheRemedy = "  Waiting:\n    during: [started]\n    for: [Host, Player]\n";

    /// <summary>The same Experience Model with the waiting surface given to the two personas.</summary>
    public static readonly XmSpec Remedied = Mutated((TheFault, TheRemedy));

    public static XmPersona Host => Xm.Personas.Single(p => p.Name == "Host");
    public static XmPersona Player => Xm.Personas.Single(p => p.Name == "Player");

    public static XmPosition Absent => new XmPosition.Absent();
    public static XmPosition Lobby => new XmPosition.In("Quiz", "lobby");
    public static XmPosition Started => new XmPosition.In("Quiz", "started");
    public static XmPosition Ended => new XmPosition.In("Quiz", "ended");

    public static XmSpec Mutated(params (string Old, string New)[] edits)
    {
        var text = XmText;
        foreach (var (old, replacement) in edits)
        {
            var first = text.IndexOf(old, StringComparison.Ordinal);
            if (first < 0 || text.IndexOf(old, first + 1, StringComparison.Ordinal) >= 0)
                throw new InvalidOperationException($"the quiz Experience Model does not hold exactly one '{old}'");
            text = text.Replace(old, replacement);
        }

        return XmParser.Parse(text);
    }

    /// <summary>What a viewer is resolved to once <paramref name="history"/> has happened: the
    /// last advancing slice is derived from the history, as an application derives it.</summary>
    public static XmResolved After(XmPersona? viewer, XmPosition position, XmSpec? xm = null, params XmHistoryEvent[] history) =>
        XmResolver.Resolve(Em, xm ?? Xm, new XmSituation(viewer, position, XmResolver.LastAdvancing(Em, xm ?? Xm, viewer, position, history)));
}

/// <summary>
/// The viewer for whom the transformer has no persona (xmlang-spec.md, "Unidentified viewer"),
/// after the application met her for real (kvissig.se, results K6 section 9 and K8 section 6):
/// she holds no role, so every event advances her, as it advances an observer (for some hours
/// she was advanced only by what nobody in particular causes; rfcs/0001-evidence/X3 says why
/// that was withdrawn); a surface that says "you" and declares no `for:` is hers too, and is
/// reported, which is the guard; a bare form at an instance in view is answered by the
/// lifecycle and not "per instance"; and the form she is routed to is handed over as the
/// surface and the command, not as a name to look up.
/// </summary>
public class ViewerWithoutPersonaTests
{
    private static readonly XmHistoryEvent Opened = new("✍️ Open Quiz", false);
    private static readonly XmHistoryEvent Joined = new("✍️ Join Quiz", false);
    private static readonly XmHistoryEvent Begun = new("✍️ Start Quiz", false);
    private static readonly XmHistoryEvent SomebodyAnswered = new("✍️ Answer", false);
    private static readonly XmHistoryEvent SheAnswered = new("✍️ Answer", true);
    private static readonly XmHistoryEvent Revealed = new("✍️ Reveal", false);

    // --- what advances her: one rule for every viewer -----------------------------------------------

    [Fact]
    public void Every_event_advances_her_because_she_holds_no_role()
    {
        // An event advances every viewer but a peer: one who holds a role of the slice's actors
        // and was not its actor. She holds no role, so she is nobody's peer: the host's start
        // and a player's answer advance her, and so does what an automation sends.
        XmResolver.Advances(Quiz.Em, null, "✍️ Start Quiz", viewerIsActor: false).Should().BeTrue();
        XmResolver.Advances(Quiz.Em, null, "✍️ Answer", viewerIsActor: false).Should().BeTrue();
        XmResolver.Advances(Quiz.Em, null, "✍️ Reveal", viewerIsActor: false).Should().BeTrue();
        XmResolver.Advances(Quiz.Em, null, "✍️ End", viewerIsActor: false).Should().BeTrue();
        // No clause of the rule is hers alone: she is advanced exactly as an observer is, a
        // persona who holds no role.
        foreach (var slice in Toy.Em.Slices)
            XmResolver.Advances(Toy.Em, null, slice, viewerIsActor: false)
                .Should().Be(XmResolver.Advances(Toy.Em, Toy.Gäst, slice, viewerIsActor: false), "{0}", slice).And.BeTrue();

        // A viewer who holds a role: another role's act moves her (a player is moved by the
        // host's start), a peer's does not (a player, and a host who also plays, by another
        // player's answer), and her own does.
        XmResolver.Advances(Quiz.Em, Quiz.Player, "✍️ Start Quiz", viewerIsActor: false).Should().BeTrue();
        XmResolver.Advances(Quiz.Em, Quiz.Player, "✍️ Answer", viewerIsActor: false).Should().BeFalse();
        XmResolver.Advances(Quiz.Em, Quiz.Host, "✍️ Answer", viewerIsActor: false).Should().BeFalse();
        XmResolver.Advances(Quiz.Em, Quiz.Player, "✍️ Answer", viewerIsActor: true).Should().BeTrue();
        XmResolver.Advances(Toy.Em, Toy.Gäst, "✍️ Pay", viewerIsActor: false).Should().BeTrue();
    }

    [Fact]
    public void On_the_faulted_document_a_players_answer_lands_her_on_the_waiting_surface_and_the_finding_is_the_guard()
    {
        // The document has the fault: `Waiting` composes the terminal view of the answer's
        // slice, says "you", and is for nobody in particular, so it is in her cell.
        Quiz.After(null, Quiz.Started, null, Opened, Joined, Begun, SomebodyAnswered)
            .Surfaces.Select(s => s.Name).Should().Contain("Waiting");

        // The round is open: the card, the answer withheld (it carries an identity she has not).
        var open = Quiz.After(null, Quiz.Started, null, Opened, Joined, Begun);
        open.Current!.Name.Should().Be("Card");
        open.Current.Commands.Single().Rendered.Should().BeFalse();

        // Somebody answers, and she is on the surface whose label is "Your answer is in". The
        // rule is right and the document is wrong: a surface for nobody in particular is hers,
        // and an event that ends in its view takes her there. No clause of the selection rule
        // keeps her off it. One did for some hours ("a person's act does not advance her"),
        // and it also kept her on the last round's results when a person, the host, opened
        // the next round (DecidedGamesTests).
        XmResolver.LastAdvancing(Quiz.Em, Quiz.Xm, null, Quiz.Started, [Opened, Joined, Begun, SomebodyAnswered]).Should().Be("✍️ Answer");
        Quiz.After(null, Quiz.Started, null, Opened, Joined, Begun, SomebodyAnswered).Current!.Name.Should().Be("Waiting");
        Quiz.After(null, Quiz.Started, null, Opened, Joined, Begun, SomebodyAnswered, SomebodyAnswered).Current!.Name.Should().Be("Waiting");
        // The guard is the finding: the linter reports exactly this surface.
        XmLinter.Lint(Quiz.Xm, Quiz.Em).Of("xm-self-without-for").Should().ContainSingle()
            .Which.Message.Should().StartWith("surface 'Waiting' composes 'Answers in' with self");

        // The reveal moves her on, as it moves everyone.
        XmResolver.LastAdvancing(Quiz.Em, Quiz.Xm, null, Quiz.Started, [Opened, Joined, Begun, SomebodyAnswered, Revealed]).Should().Be("✍️ Reveal");
        Quiz.After(null, Quiz.Started, null, Opened, Joined, Begun, SomebodyAnswered, Revealed).Current!.Name.Should().Be("Outcome");
    }

    [Fact]
    public void With_the_waiting_surface_given_to_the_two_personas_she_keeps_the_card()
    {
        // The remedy is the document's: `for: [Host, Player]`, and the finding is gone.
        XmLinter.Lint(Quiz.Remedied, Quiz.Em).Of("xm-self-without-for").Should().BeEmpty();

        // The answer still advances her, and ends in a view no surface of her cell composes:
        // it does not qualify, and the last event that does is the host's start.
        XmResolver.LastAdvancing(Quiz.Em, Quiz.Remedied, null, Quiz.Started, [Opened, Joined, Begun, SomebodyAnswered]).Should().Be("✍️ Start Quiz");
        Quiz.After(null, Quiz.Started, Quiz.Remedied, Opened, Joined, Begun, SomebodyAnswered).Current!.Name.Should().Be("Card");
        Quiz.After(null, Quiz.Started, Quiz.Remedied, Opened, Joined, Begun, SomebodyAnswered, SomebodyAnswered).Current!.Name.Should().Be("Card");
        Quiz.After(null, Quiz.Started, Quiz.Remedied, Opened, Joined, Begun, SomebodyAnswered, Revealed).Current!.Name.Should().Be("Outcome");

        // The two it is for are where they were: the player who answered waits, the one who
        // has not keeps the card.
        Quiz.After(Quiz.Player, Quiz.Started, Quiz.Remedied, Opened, Joined, Begun, SheAnswered).Current!.Name.Should().Be("Waiting");
        Quiz.After(Quiz.Player, Quiz.Started, Quiz.Remedied, Opened, Joined, Begun, SomebodyAnswered).Current!.Name.Should().Be("Card");
        Quiz.After(Quiz.Host, Quiz.Started, Quiz.Remedied, Opened, Joined, Begun, SheAnswered).Current!.Name.Should().Be("Waiting");
    }

    [Fact]
    public void The_personas_are_resolved_as_before()
    {
        // The player who answered waits; the player who has not, and the host who also plays
        // and has not, keep the card; the reveal moves all of them.
        Quiz.After(Quiz.Player, Quiz.Started, null, Opened, Joined, Begun, SheAnswered).Current!.Name.Should().Be("Waiting");
        Quiz.After(Quiz.Player, Quiz.Started, null, Opened, Joined, Begun, SomebodyAnswered).Current!.Name.Should().Be("Card");
        Quiz.After(Quiz.Host, Quiz.Started, null, Opened, Joined, Begun, SomebodyAnswered).Current!.Name.Should().Be("Card");
        Quiz.After(Quiz.Host, Quiz.Started, null, Opened, Joined, Begun, SheAnswered).Current!.Name.Should().Be("Waiting");
        Quiz.After(Quiz.Player, Quiz.Started, null, Opened, Joined, Begun, SheAnswered, Revealed).Current!.Name.Should().Be("Outcome");
        // A player is moved to the card by the host's start: another role's act.
        XmResolver.LastAdvancing(Quiz.Em, Quiz.Xm, Quiz.Player, Quiz.Started, [Opened, Joined, Begun]).Should().Be("✍️ Start Quiz");
    }

    [Fact]
    public void The_overview_names_the_surface_each_slice_moves_her_to()
    {
        // On the faulted document the line of the answer names the waiting surface: the
        // overview shows the fault to whoever reads it.
        XmReport.Text(Quiz.Em, Quiz.Xm, XmReport.Unidentified).Should().Contain("""
              Quiz.started: on Card
                after ✍️ Start Quiz (another role's: it moves her): Card
                after ✍️ Answer (another role's: it moves her): Waiting
                after ✍️ Reveal (no actor: it moves everyone): Outcome
            """.ReplaceLineEndings("\n"));
        // With the remedy no surface of her cell composes the answer's view: the line is gone.
        XmReport.Text(Quiz.Em, Quiz.Remedied, XmReport.Unidentified).Should().Contain("""
              Quiz.started: on Card
                after ✍️ Start Quiz (another role's: it moves her): Card
                after ✍️ Reveal (no actor: it moves everyone): Outcome
            """.ReplaceLineEndings("\n"));
        // For a persona the lines are what they were.
        XmReport.Text(Quiz.Em, Quiz.Xm, "Player").Should().Contain("""
                after ✍️ Start Quiz (another role's: it moves her): Card
                after ✍️ Answer (her role's: it moves her when she sends it, not when a peer does): Waiting
                after ✍️ Reveal (no actor: it moves everyone): Outcome
            """.ReplaceLineEndings("\n"));
    }

    // --- change 2: the fault itself, as a finding ----------------------------------------------------

    [Fact]
    public void A_surface_that_composes_a_view_with_self_and_declares_no_for_is_an_info()
    {
        var lint = XmLinter.Lint(Quiz.Xm, Quiz.Em);

        lint.Of("xm-self-without-for").Should().Equal(new XmFinding("xm-self-without-for", XmSeverity.Info,
            "surface 'Waiting' composes 'Answers in' with self 'submittedPlayerIds' and declares no `for:`: it tells the viewer something about herself, and it is also shown to a viewer without a persona, who has no entry of her own"));
        // `Lobby` and `LobbyPlayer` compose a view with `self:` too, and say for whom: silent.
        lint.Where(f => f.Severity != XmSeverity.Info).Should().BeEmpty();

        // With the remedy the finding is gone, and so is the surface from her cell.
        XmLinter.Lint(Quiz.Remedied, Quiz.Em).Of("xm-self-without-for").Should().BeEmpty();
        XmResolver.Resolve(Quiz.Em, Quiz.Remedied, new XmSituation(null, Quiz.Started)).Surfaces.Select(s => s.Name)
            .Should().NotContain("Waiting");
        // A document without `self:` has nothing to report.
        Toy.Lint().Of("xm-self-without-for").Should().BeEmpty();
    }

    [Fact]
    public void Every_view_with_self_on_such_a_surface_is_one_finding()
    {
        var two = Quiz.Mutated(("      - v: Round result\n", "      - v: Round result\n      - v: Answers in\n        self: submittedPlayerIds\n      - v: Roster\n        self: playerIds\n"));

        XmLinter.Lint(two, Quiz.Em).Of("xm-self-without-for").Select(f => f.Message.Split('\'')[1] + "/" + f.Message.Split('\'')[3])
            .Should().Equal("Waiting/Answers in", "Outcome/Answers in", "Outcome/Roster");
    }

    // --- change 3: a bare form at a known position ---------------------------------------------------

    private static XmResolvedCommand Join(XmPersona? viewer, XmPosition position) =>
        XmResolver.Resolve(Quiz.Em, Quiz.Xm, new XmSituation(viewer, position)).Surface("✍️ Join Quiz").Command("JoinQuiz");

    private static string Said(XmEnablement enablement) => enablement switch
    {
        XmEnablement.Taken taken => $"taken [{string.Join(", ", taken.StateGuards)}]",
        XmEnablement.Refused refused => $"refused {refused.Rejection}",
        _ => "per instance",
    };

    [Fact]
    public void A_bare_form_at_an_instance_in_view_is_answered_by_the_lifecycle_and_not_per_instance()
    {
        // No surface composes the join: it is a bare form, hers and the two personas'.
        // With no instance in view the join addresses a quiz the form does not fix.
        Said(Join(null, Quiz.Absent).Enablement).Should().Be("per instance");
        // With a quiz in view the position is known: taken in a lobby, and refused afterwards
        // with the rejection `otherwise:` declares for that position.
        Said(Join(null, Quiz.Lobby).Enablement).Should().Be("taken []");
        Said(Join(null, Quiz.Started).Enablement).Should().Be("refused QuizAlreadyStarted");
        Said(Join(null, Quiz.Ended).Enablement).Should().Be("refused QuizAlreadyEnded");
        Said(Join(Quiz.Host, Quiz.Started).Enablement).Should().Be("refused QuizAlreadyStarted");

        // It is the answer `XmResolver.Enablement` gives for that instance: an application that
        // kept a second table of those answers beside the resolved surfaces can delete it.
        foreach (var viewer in new[] { null, Quiz.Host, Quiz.Player })
            foreach (var position in XmResolver.Positions(Quiz.Em).OfType<XmPosition.In>())
                foreach (var surface in XmResolver.Resolve(Quiz.Em, Quiz.Xm, new XmSituation(viewer, position)).Surfaces.Where(s => !s.Bound))
                    foreach (var command in surface.Commands.Where(c => Quiz.Em.During(c.Command)?.Contains("absent") == false))
                        Said(command.Enablement).Should().Be(Said(XmResolver.Enablement(Quiz.Em, command.Command, position)),
                            "{0} on {1} at {2}", command.Command, surface.Name, position);
    }

    [Fact]
    public void A_command_that_needs_no_instance_is_taken_whatever_is_in_view()
    {
        // Opening a quiz creates one: on the catalog it is taken with a started quiz in view
        // too, and is not answered "a quiz is already open" for the quiz she happens to look at.
        foreach (var position in XmResolver.Positions(Quiz.Em))
            Said(XmResolver.Resolve(Quiz.Em, Quiz.Xm, new XmSituation(null, position)).Surface("Catalog").Command("OpenQuiz").Enablement)
                .Should().Be("taken []");
    }

    [Fact]
    public void Per_instance_is_kept_where_the_position_is_not_of_the_commands_model()
    {
        // The toy's worklist composes HoldOrder and carries no `during`. With no instance in
        // view, and with a stock record in view (another decision model), the command
        // addresses an order the surface does not fix: a row of the worklist.
        Said(Toy.Resolve(Toy.Ägare, Toy.Absent).Surface("Arbetslista").Command("HoldOrder").Enablement).Should().Be("per instance");
        Said(Toy.Resolve(Toy.Ägare, Toy.Stock).Surface("Arbetslista").Command("HoldOrder").Enablement).Should().Be("per instance");
        // With an order in view it is that order the command addresses.
        Said(Toy.Resolve(Toy.Ägare, Toy.Order("open")).Surface("Arbetslista").Command("HoldOrder").Enablement).Should().Be("taken []");
        Said(Toy.Resolve(Toy.Ägare, Toy.Order("held")).Surface("Arbetslista").Command("HoldOrder").Enablement).Should().Be("refused OrderNotHoldable");
    }

    [Fact]
    public void The_overview_prints_a_surface_without_during_again_where_an_instance_in_view_changes_it()
    {
        var overview = XmReport.Text(Quiz.Em, Quiz.Xm, "Player");

        // Once, as it is with no instance in view ...
        overview.Should().Contain("  in every position\n").And.Contain("    ✍️ Join Quiz (bare form)\n      c JoinQuiz: primary; rendered; per instance; to LobbyPlayer\n");
        // ... and again at each position of the quiz, where the lifecycle answers.
        overview.Should().Contain("    ✍️ Join Quiz (bare form)\n      c JoinQuiz: primary; rendered; taken; to LobbyPlayer\n")
            .And.Contain("    ✍️ Join Quiz (bare form)\n      c JoinQuiz: primary; rendered; refused: QuizAlreadyStarted; to LobbyPlayer\n")
            .And.Contain("    ✍️ Join Quiz (bare form)\n      c JoinQuiz: primary; rendered; refused: QuizAlreadyEnded; to LobbyPlayer\n");
        // The catalog resolves alike everywhere and is printed once.
        overview.Split("    Catalog (written)\n").Should().HaveCount(2);
    }

    // --- change 4: routed to the thing itself ---------------------------------------------------------

    [Fact]
    public void The_form_she_is_routed_to_is_handed_over_as_the_surface_and_the_command()
    {
        var lobby = XmResolver.Resolve(Quiz.Em, Quiz.Xm, new XmSituation(null, Quiz.Lobby));

        // The surface itself, one of the surfaces she has; no lookup by name, no kind to check.
        lobby.Current.Should().NotBeNull();
        lobby.Surfaces.Should().Contain(s => ReferenceEquals(s, lobby.Current));
        lobby.Current!.Should().Match<XmResolvedSurface>(s => s.Name == "✍️ Join Quiz" && s.Kind == XmSurfaceKind.BareForm && !s.Bound);
        // And the command she is routed there to send, with what the lifecycle says of it here.
        lobby.Routed.Should().BeSameAs(lobby.Current.Commands.Single());
        lobby.Routed!.Should().Match<XmResolvedCommand>(c => c.Command == "JoinQuiz" && c.Rendered && c.Enablement is XmEnablement.Taken);

        // Once the quiz has started no command she can send is taken: she is not routed, the
        // selection default picks her surface, and the join form she still has is refused.
        var started = XmResolver.Resolve(Quiz.Em, Quiz.Xm, new XmSituation(null, Quiz.Started));
        started.Routed.Should().BeNull();
        started.Current!.Name.Should().Be("Card");
        started.Surfaces.Should().Contain(s => ReferenceEquals(s, started.Current));

        // A persona is never routed, though she has the same form among her surfaces.
        var host = XmResolver.Resolve(Quiz.Em, Quiz.Xm, new XmSituation(Quiz.Host, Quiz.Lobby));
        host.Routed.Should().BeNull();
        host.Current!.Name.Should().Be("Lobby");
        host.Surfaces.Should().Contain(s => s.Name == "✍️ Join Quiz" && s.Kind == XmSurfaceKind.BareForm);

        // With no instance in view nobody is anywhere yet: see `XmResolver.Entry`.
        var nowhere = XmResolver.Resolve(Quiz.Em, Quiz.Xm, new XmSituation(null, Quiz.Absent));
        nowhere.Current.Should().BeNull();
        nowhere.Routed.Should().BeNull();
    }

    [Fact]
    public void The_form_she_is_routed_to_need_not_be_a_bare_form()
    {
        // With the roster composed nowhere, the slice of the join still owes its view: its
        // default surface holds the view AND the form. An application that found the routed
        // surface by name and asked for `Kind == BareForm` would have missed it.
        var unlisted = XmParser.Parse(Quiz.XmText.Replace("- v: Roster\n        self: playerIds\n", "- v: Standings\n").Replace("- v: Roster\n", "- v: Standings\n"));

        var lobby = XmResolver.Resolve(Quiz.Em, unlisted, new XmSituation(null, Quiz.Lobby));

        lobby.Current!.Should().Match<XmResolvedSurface>(s => s.Name == "✍️ Join Quiz" && s.Kind == XmSurfaceKind.Default);
        lobby.Current.Views.Select(v => v.View).Should().Equal("Roster");
        lobby.Routed!.Command.Should().Be("JoinQuiz");
    }

    [Fact]
    public void The_report_says_where_she_is_routed_and_to_send_what()
    {
        XmReport.Text(Quiz.Em, Quiz.Xm, XmReport.Unidentified).Should().Contain("  Quiz.lobby: on ✍️ Join Quiz, routed there to send JoinQuiz\n");
        XmReport.Text(Quiz.Em, Quiz.Xm, XmReport.Unidentified, Quiz.Lobby).Should().Contain("  Quiz.lobby: on ✍️ Join Quiz, routed there to send JoinQuiz\n");
        XmReport.Json(Quiz.Em, Quiz.Xm, XmReport.Unidentified, Quiz.Lobby).Should().Contain("\"current\": \"✍️ Join Quiz\",\n          \"routed\": \"JoinQuiz\",");
        XmReport.Json(Quiz.Em, Quiz.Xm, "Host", Quiz.Lobby).Should().Contain("\"current\": \"Lobby\",\n          \"routed\": null,");
    }
}
