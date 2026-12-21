using System.Runtime.CompilerServices;
using AwesomeAssertions;
using Emlang;
using Emlang.Linting;
using Xunit;

namespace Xmlang.Tests;

/// <summary>Who acts in a step of a played game: the host (who also plays), the one other
/// player, or nobody in particular (an automation).</summary>
internal enum By
{
    Host,
    Player,
    Nobody,
}

/// <summary>One step of a played game: what has happened once it is taken, the slice whose
/// event it appends (its name without the decoration), who acted, and the surface each of the
/// three viewers is then on. `→ slice` for the viewer without a persona: she is routed to the
/// form of that slice.</summary>
internal sealed record Step(string What, string Slice, By Who, string Stranger, string Host, string Player);

/// <summary>
/// One game of `fixtures/games-decided`: the Event Model and the Experience Model of a testbed
/// game (kvissig.se, as they were on 2026-12-21) with the two decisions its owner took that day
/// applied, and a game of two rounds played on them by a host who also plays and one player.
///
/// Decision 1, the host sends "next" and "end": in each Event Model the two slices lost their
/// automation (`auto: ⚙️ System / ...`) and got an actor initiator, `a: 🧑‍🏫 host /Round scores`,
/// and their two events got the actor prop rule 8 of the decider dialect then demands
/// (`hostPlayerId`). Decision 2, the round results are for everyone: in each Experience Model
/// `RundresultatSpelare` lost its `for: [Spelare]`. Nothing else differs from the application's
/// documents but two comments.
/// </summary>
internal sealed class DecidedGame
{
    private static string Read(string file, [CallerFilePath] string source = "") =>
        File.ReadAllText(Path.Combine(Path.GetDirectoryName(source)!, "fixtures", "games-decided", file)).ReplaceLineEndings("\n");

    public DecidedGame(string name, string next, string end, params Step[] steps)
    {
        Name = name;
        EmText = Read(name + ".em.yaml");
        Em = EmParser.Parse(EmText);
        Xm = XmParser.Parse(Read(name + ".xm.yaml"));
        Steps = steps;
        Next = Slice(next);
        End = Slice(end);
    }

    public string Name { get; }

    public string EmText { get; }

    public EmSpec Em { get; }

    public XmSpec Xm { get; }

    public IReadOnlyList<Step> Steps { get; }

    /// <summary>The slice of "next", and of "end".</summary>
    public string Next { get; }

    public string End { get; }

    public XmPersona Host => Xm.Personas.Single(p => p.Name == "Värd");

    public XmPersona Player => Xm.Personas.Single(p => p.Name == "Spelare");

    /// <summary>The slice whose name is <paramref name="undecorated"/> after its emoji.</summary>
    public string Slice(string undecorated) =>
        Em.Slices.Single(s => s.EndsWith(" " + undecorated, StringComparison.Ordinal));

    public string CommandOf(string slice) => Em.Chains.Single(c => c.Slice == slice).Commands.First().Name;

    /// <summary>The number of the moment at which <paramref name="what"/> has just happened.</summary>
    public int Moment(string what) =>
        Steps.Select((step, index) => (step, index)).Single(s => s.step.What == what).index + 1;

    /// <summary>The history after the first <paramref name="moment"/> steps, as the viewer who
    /// acts as <paramref name="self"/> has it (null: she acted in nothing).</summary>
    public IReadOnlyList<XmHistoryEvent> History(int moment, By? self) =>
        [.. Steps.Take(moment).Select(step => new XmHistoryEvent(Slice(step.Slice), step.Who == self))];

    /// <summary>Where the game is after the first <paramref name="moment"/> steps: the phase
    /// the last event with an `enters:` led to, read off the Event Model.</summary>
    public XmPosition Position(int moment) =>
        new XmPosition.In("Game", Steps.Take(moment).Select(step => Em.EntersOf(CommandOf(Slice(step.Slice)))).Last(entered => entered is [_]) ![0]);

    /// <summary>What a viewer is resolved to at a moment: the last advancing slice is derived
    /// from the history, as an application derives it.</summary>
    public XmResolved After(int moment, XmPersona? viewer, By? self) =>
        XmResolver.Resolve(Em, Xm, new XmSituation(viewer, Position(moment),
            XmResolver.LastAdvancing(Em, Xm, viewer, Position(moment), History(moment, self))));
}

/// <summary>
/// The three testbed games with the two decisions of 2026-12-21 applied, and what every viewer
/// is resolved to at every moment of a game of two rounds: 39 moments. The table of the viewer
/// without a persona is the owner's target, and it chose the selection rule: "an event advances
/// every viewer but a peer" reaches it at all 39; the rule of some hours of that day, "a
/// viewer without a persona is advanced only by what nobody in particular causes", missed 9 of
/// them, because the one who opens the next round is now a person
/// (rfcs/0001-evidence/X3-selection-for-nobody.md).
/// </summary>
public class DecidedGamesTests
{
    private static readonly DecidedGame Blindbudet = new("blindbudet", next: "Next Lot", end: "End Auction",
        new("a lobby", "Open Auction", By.Host, "→ Join Auction", "LobbyVärd", "LobbySpelare"),
        new("a player has joined the lobby", "Join Auction", By.Player, "→ Join Auction", "LobbyVärd", "LobbySpelare"),
        new("the host has started: round 1 is open", "Start Auction", By.Host, "Budgivning", "Budgivning", "Budgivning"),
        new("round 1: the player has bid", "Place Bid", By.Player, "Budgivning", "Budgivning", "Väntan"),
        new("round 1: the host has bid too", "Place Bid", By.Host, "Budgivning", "Väntan", "Väntan"),
        new("round 1 is scored", "Reveal Lot", By.Nobody, "RundresultatSpelare", "RundresultatVärd", "RundresultatSpelare"),
        new("the host has pressed next: round 2 is open", "Next Lot", By.Host, "Budgivning", "Budgivning", "Budgivning"),
        new("round 2: the host has bid", "Place Bid", By.Host, "Budgivning", "Väntan", "Budgivning"),
        new("round 2: the player has bid too", "Place Bid", By.Player, "Budgivning", "Väntan", "Väntan"),
        new("round 2 is scored", "Reveal Lot", By.Nobody, "RundresultatSpelare", "RundresultatVärd", "RundresultatSpelare"),
        new("the host has pressed end", "End Auction", By.Host, "Slutställning", "Slutställning", "Slutställning"));

    private static readonly DecidedGame TänkTillTusen = new("tank-till-tusen", next: "Ask Next Puzzle", end: "End Game",
        new("a lobby", "Open Lobby", By.Host, "→ Join Game", "LobbyVärd", "LobbySpelare"),
        new("a player has joined the lobby", "Join Game", By.Player, "→ Join Game", "LobbyVärd", "LobbySpelare"),
        new("the host has started: round 1 is open", "Start Game", By.Host, "Pussel", "Pussel", "Pussel"),
        new("round 1: the player has answered", "Submit Solution", By.Player, "Pussel", "Pussel", "Väntan"),
        new("round 1: the host has answered too", "Submit Solution", By.Host, "Pussel", "Väntan", "Väntan"),
        new("round 1 is scored", "Score Round", By.Nobody, "RundresultatSpelare", "RundresultatVärd", "RundresultatSpelare"),
        new("the host has pressed next: round 2 is open", "Ask Next Puzzle", By.Host, "Pussel", "Pussel", "Pussel"),
        new("round 2: the host has answered", "Submit Solution", By.Host, "Pussel", "Väntan", "Pussel"),
        new("round 2: the player has answered too", "Submit Solution", By.Player, "Pussel", "Väntan", "Väntan"),
        new("round 2 is scored", "Score Round", By.Nobody, "RundresultatSpelare", "RundresultatVärd", "RundresultatSpelare"),
        new("the host has pressed end", "End Game", By.Host, "Slutställning", "Slutställning", "Slutställning"));

    // Two stages a round: the direction, revealed by an automation, then the difference. A
    // player who sizes the difference does not move the viewer without a persona: its slice
    // ends in the waiting view, and the waiting surface is for the two who can have answered.
    private static readonly DecidedGame MerEllerMindre = new("mer-eller-mindre", next: "Ask Next Question", end: "End Game",
        new("a lobby", "Open Lobby", By.Host, "→ Join Game", "LobbyVärd", "LobbySpelare"),
        new("a player has joined the lobby", "Join Game", By.Player, "→ Join Game", "LobbyVärd", "LobbySpelare"),
        new("the host has started: round 1 is open", "Start Game", By.Host, "Riktningsfråga", "Riktningsfråga", "Riktningsfråga"),
        new("round 1: the player has guessed the direction", "Submit Direction", By.Player, "Riktningsfråga", "Riktningsfråga", "Väntan"),
        new("round 1: the host has guessed it too", "Submit Direction", By.Host, "Riktningsfråga", "Väntan", "Väntan"),
        new("round 1: the direction is revealed", "Reveal Direction", By.Nobody, "Riktningsavslöjande", "Riktningsavslöjande", "Riktningsavslöjande"),
        new("round 1: the player has sized the difference", "Submit Difference", By.Player, "Riktningsavslöjande", "Riktningsavslöjande", "Väntan"),
        new("round 1: the host has sized it too", "Submit Difference", By.Host, "Riktningsavslöjande", "Väntan", "Väntan"),
        new("round 1 is scored", "Score Difference", By.Nobody, "RundresultatSpelare", "RundresultatVärd", "RundresultatSpelare"),
        new("the host has pressed next: round 2 is open", "Ask Next Question", By.Host, "Riktningsfråga", "Riktningsfråga", "Riktningsfråga"),
        new("round 2: the host has guessed the direction", "Submit Direction", By.Host, "Riktningsfråga", "Väntan", "Riktningsfråga"),
        new("round 2: the player has guessed it too", "Submit Direction", By.Player, "Riktningsfråga", "Väntan", "Väntan"),
        new("round 2: the direction is revealed", "Reveal Direction", By.Nobody, "Riktningsavslöjande", "Riktningsavslöjande", "Riktningsavslöjande"),
        new("round 2: the host has sized the difference", "Submit Difference", By.Host, "Riktningsavslöjande", "Väntan", "Riktningsavslöjande"),
        new("round 2: the player has sized it too", "Submit Difference", By.Player, "Riktningsavslöjande", "Väntan", "Väntan"),
        new("round 2 is scored", "Score Difference", By.Nobody, "RundresultatSpelare", "RundresultatVärd", "RundresultatSpelare"),
        new("the host has pressed end", "End Game", By.Host, "Slutställning", "Slutställning", "Slutställning"));

    private static readonly IReadOnlyDictionary<string, DecidedGame> Games =
        new[] { Blindbudet, TänkTillTusen, MerEllerMindre }.ToDictionary(game => game.Name);

    public static TheoryData<string> TheGames()
    {
        var data = new TheoryData<string>();
        foreach (var game in Games.Keys)
            data.Add(game);
        return data;
    }

    public static TheoryData<string, int, string> Moments()
    {
        var data = new TheoryData<string, int, string>();
        foreach (var game in Games.Values)
            for (var moment = 1; moment <= game.Steps.Count; moment++)
                data.Add(game.Name, moment, game.Steps[moment - 1].What);
        return data;
    }

    // --- the documents ------------------------------------------------------------------------------

    [Theory]
    [MemberData(nameof(TheGames))]
    public void The_decided_documents_lint(string game)
    {
        var played = Games[game];

        // `em lint` with the application's rule set (it ignores one rule): OK.
        Linter.Lint(EmAst.Parse(played.EmText), ["em-view-prop-untraced"]).Should().BeEmpty();

        // `xm lint`: no error and, now that the host may send what her surface composes, no
        // warning (each document had two `xm-command-trigger-mismatch`).
        var findings = XmLinter.Lint(played.Xm, played.Em);
        findings.Where(f => f.Severity != XmSeverity.Info).Should().BeEmpty();

        // The round results compose a view with `self:` and are for everyone now, so the
        // finding that guards a viewer without a persona reports them too. It is harmless
        // there (the view marks a row she need not have), and it is the same finding that is
        // the guard on a waiting surface: the rule cannot tell the two apart, a reader can.
        findings.Of("xm-self-without-for").Select(f => f.Message.Split('\'')[1]).Should().Equal(
            game == "mer-eller-mindre" ? new[] { "Riktningsavslöjande", "RundresultatSpelare" } : new[] { "RundresultatSpelare" });
        // The waiting surface is for the two personas, and that is why a player's answer does
        // not land her on it (ViewerWithoutPersonaTests holds what happens without the `for:`).
        played.Xm.Surfaces.Single(s => s.Name == "Väntan").For.Should().Equal("Värd", "Spelare");
    }

    // --- the viewer without a persona: the owner's table ---------------------------------------------

    [Theory]
    [MemberData(nameof(Moments))]
    public void A_viewer_without_a_persona_is_on_the_surface_the_owner_wants(string game, int moment, string what)
    {
        var played = Games[game];
        var wanted = played.Steps[moment - 1].Stranger;

        var resolved = played.After(moment, null, null);

        if (wanted.StartsWith("→ ", StringComparison.Ordinal))
        {
            // A lobby: she is routed to the bare form of the join, before any selection.
            resolved.Current!.Name.Should().Be(played.Slice(wanted[2..]), what);
            resolved.Current.Kind.Should().Be(XmSurfaceKind.BareForm);
            resolved.Routed.Should().BeSameAs(resolved.Current.Commands.Single());
            resolved.Routed!.Enablement.Should().BeOfType<XmEnablement.Taken>();
            return;
        }

        resolved.Current!.Name.Should().Be(wanted, what);
        // She watches: she is routed nowhere, and the surface she is on renders her no command.
        resolved.Routed.Should().BeNull();
        resolved.Current.Commands.Where(c => c.Rendered).Should().BeEmpty();
    }

    [Theory]
    [MemberData(nameof(TheGames))]
    public void When_the_host_goes_on_she_is_taken_to_the_new_round(string game)
    {
        // The moment that chose the rule. "Next" is a person's act now. Under "a viewer
        // without a persona is advanced only by what nobody in particular causes" it did not
        // advance her, the last event that had was the scoring, and she read the previous
        // round's results while the table played the next round, until that round was scored
        // (in Mer eller Mindre: until its direction was revealed).
        var played = Games[game];
        var next = played.Moment("the host has pressed next: round 2 is open");

        XmResolver.Advances(played.Em, null, played.Next, viewerIsActor: false).Should().BeTrue();
        XmResolver.LastAdvancing(played.Em, played.Xm, null, played.Position(next), played.History(next, null)).Should().Be(played.Next);
        played.After(next - 1, null, null).Current!.Name.Should().Be("RundresultatSpelare");
        played.After(next, null, null).Current!.Name.Should().Be(played.Steps[next - 1].Stranger).And.NotBe("RundresultatSpelare");
    }

    // --- the two decisions, and the two personas -----------------------------------------------------

    [Theory]
    [MemberData(nameof(Moments))]
    public void The_host_and_the_player_are_on_the_surface_they_were_on_before_the_decisions(string game, int moment, string what)
    {
        // Measured against the application's documents as they were (X3): the same surface at
        // every one of the 39 moments, for both. What the decisions changed for them is which
        // commands the host is rendered, and how "next" advances her (the two tests below).
        var played = Games[game];
        var step = played.Steps[moment - 1];

        played.After(moment, played.Host, By.Host).Current!.Name.Should().Be(step.Host, what);
        played.After(moment, played.Player, By.Player).Current!.Name.Should().Be(step.Player, what);
    }

    [Theory]
    [MemberData(nameof(TheGames))]
    public void Next_and_end_are_the_hosts_to_send(string game)
    {
        var played = Games[game];
        var scored = played.Moment("round 1 is scored");

        foreach (var slice in new[] { played.Next, played.End })
        {
            var command = played.CommandOf(slice);

            // Decision 1: one initiator, a person, the host.
            var initiators = played.Em.Initiators.Where(i => i.Slice == slice).ToList();
            initiators.Should().ContainSingle();
            initiators[0].IsActor().Should().BeTrue();
            initiators[0].NormalizedRole.Should().Be("host");

            // So she is rendered it on her round results, where the lifecycle takes it ...
            var results = played.After(scored, played.Host, By.Host);
            results.Current!.Name.Should().Be("RundresultatVärd");
            results.Current.Command(command).Should().Match<XmResolvedCommand>(c => c.Rendered && c.Enablement is XmEnablement.Taken);
            // ... and nobody else has it, on a surface or as a bare form: a player holds no
            // host role, and for a viewer without a persona the `for: [Värd]` scopes it.
            played.After(scored, played.Player, By.Player).Surfaces.SelectMany(s => s.Commands).Should().NotContain(c => c.Command == command);
            played.After(scored, null, null).Surfaces.SelectMany(s => s.Commands).Should().NotContain(c => c.Command == command);

            // It is her role's act, so an event of it advances her as its actor and not as a
            // peer: the history must say that she sent it (there is one host, so she did). A
            // player is advanced by it as by any act of another role, and a viewer without a
            // persona as by every event.
            XmResolver.Advances(played.Em, played.Host, slice, viewerIsActor: true).Should().BeTrue();
            XmResolver.Advances(played.Em, played.Host, slice, viewerIsActor: false).Should().BeFalse();
            XmResolver.Advances(played.Em, played.Player, slice, viewerIsActor: false).Should().BeTrue();
            XmResolver.Advances(played.Em, null, slice, viewerIsActor: false).Should().BeTrue();
        }
    }

    [Theory]
    [MemberData(nameof(TheGames))]
    public void The_round_results_are_for_everyone(string game)
    {
        var played = Games[game];
        var scored = played.Moment("round 1 is scored");

        // Decision 2: the surface declares no `for:`.
        played.Xm.Surfaces.Single(s => s.Name == "RundresultatSpelare").For.Should().BeEmpty();

        // Somebody who is no member of the game reads the results, and is offered nothing.
        var stranger = played.After(scored, null, null);
        stranger.Current!.Name.Should().Be("RundresultatSpelare");
        stranger.Current.Views.Select(v => v.View).Should().Equal("Round scores");
        stranger.Current.Commands.Should().BeEmpty();

        // The host's cell holds both round-results surfaces now. She is on her own: it
        // renders her a command that is taken there, and it comes first in the document.
        var host = played.After(scored, played.Host, By.Host);
        host.Surfaces.Select(s => s.Name).Should().Contain(new[] { "RundresultatVärd", "RundresultatSpelare" });
        host.Current!.Name.Should().Be("RundresultatVärd");
    }

    [Theory]
    [MemberData(nameof(TheGames))]
    public void The_todo_list_of_the_two_processors_that_are_gone_is_owed_to_everybody(string game)
    {
        // What decision 1 leaves behind, pinned so that it is seen. The two processors read a
        // todo list (`Todo / Auction progress`, `Todo / Game progress`). An automation's input
        // is owed to nobody; with the automations gone the list is a view no surface composes
        // and no automation reads, and the Defaults owe it: three default surfaces (its view
        // slice and the two slices that still begin with it), for every viewer, in every
        // position. No lint rule speaks. The remedy is the documents': delete the todo list
        // (its view slice, and the two steps before each of the two initiators), and this
        // test with it.
        var played = Games[game];

        foreach (var viewer in new[] { played.Host, played.Player, null })
        {
            var owed = XmResolver.Resolve(played.Em, played.Xm, new XmSituation(viewer, new XmPosition.Absent()))
                .Surfaces.Where(s => s.Kind == XmSurfaceKind.Default).ToList();

            owed.Should().HaveCount(3);
            owed.Should().OnlyContain(s => s.Commands.Count == 0 && s.Views.Count == 1 && s.Views[0].View.StartsWith("Todo / "));
            owed.Select(s => s.Name).Should().Contain(new[] { played.Next, played.End });
        }
    }
}
