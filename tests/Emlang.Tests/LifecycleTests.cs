using System.Runtime.CompilerServices;
using AwesomeAssertions;
using Emlang.Linting;
using Xunit;

namespace Emlang.Tests;

/// <summary>
/// The declared lifecycle (emlang-dialect.md, "The lifecycle"): the four keys in the parser,
/// and the nine lint rules, each with a document that passes and one that fails. The passing
/// document of most rules is <see cref="LintingTests.Clean"/>; the failing one is that document
/// with one thing changed.
/// </summary>
public class LifecycleTests
{
    private static string Yaml(string text) => text.ReplaceLineEndings("\n");

    private static IReadOnlyList<LintIssue> Lint(string yaml) => Linter.Lint(EmAst.Parse(yaml));

    private static IReadOnlyList<string> Rules(string yaml) => [.. Lint(yaml).Select(i => i.Rule)];

    private static string Fixture(string name, [CallerFilePath] string source = "") =>
        Yaml(File.ReadAllText(Path.Combine(Path.GetDirectoryName(source)!, "fixtures", name)));

    /// <summary><see cref="LintingTests.Clean"/> with one fragment replaced; fails when the fragment is not there.</summary>
    private static string Changed(string old, string @new)
    {
        LintingTests.Clean.Should().Contain(old);
        return LintingTests.Clean.Replace(old, @new);
    }

    /// <summary>A model without a `phase` prop: its positions are absent and present, and a
    /// command that says nothing is taken in present.</summary>
    private static readonly string Supplier = Yaml("""
        slices:
          Create supplier:
            steps:
              - c: CreateSupplier
                during: absent
                otherwise: SupplierAlreadyExists
              - e: Supplier / SupplierCreated
                props: { supplierId: Guid }
            tests:
              a supplier is created:
                given:
                  - s: Supplier
                when:
                  - c: CreateSupplier
                then:
                  - e: Supplier / SupplierCreated
          Rename supplier:
            steps:
              - c: RenameSupplier
              - e: Supplier / SupplierRenamed
                props: { supplierId: Guid }
            tests:
              a supplier is renamed:
                given:
                  - s: Supplier
                    props: { supplierId: s1 }
                when:
                  - c: RenameSupplier
                then:
                  - e: Supplier / SupplierRenamed
              an unknown supplier cannot be renamed:
                given:
                  - s: Supplier
                when:
                  - c: RenameSupplier
                then:
                  - x: SupplierNotFound
          Decision Model:
            steps:
              - s: Supplier
                absent: SupplierNotFound
                props: { supplierId: Guid }
            tests:
              a renamed supplier:
                given:
                  - e: Supplier / SupplierCreated
                  - e: Supplier / SupplierRenamed
                then:
                  - s: Supplier
                    props: { supplierId: s1 }
        """);

    /// <summary>One command writes two events, the first of which enters a terminal phase.</summary>
    private static readonly string Order = Yaml("""
        slices:
          Place order:
            steps:
              - c: PlaceOrder
                during: absent
                otherwise: OrderAlreadyPlaced
              - e: Order / OrderPlaced
                props: { orderId: Guid }
                enters: open
            tests:
              an order is placed:
                given:
                  - s: Order
                when:
                  - c: PlaceOrder
                then:
                  - e: Order / OrderPlaced
          Cancel order:
            steps:
              - c: CancelOrder
                during: open
                otherwise: OrderNotOpen
              - e: Order / OrderCancelled
                props: { orderId: Guid }
                enters: cancelled
              - e: Ledger / RefundIssued
                props: { orderId: Guid }
            tests:
              an open order is cancelled and refunded:
                given:
                  - s: Order
                    props: { phase: open }
                when:
                  - c: CancelOrder
                then:
                  - e: Order / OrderCancelled
                  - e: Ledger / RefundIssued
          Decision Model:
            steps:
              - s: Order
                absent: OrderNotFound
                props: { orderId: Guid, phase: OrderPhase }
            tests:
              a placed order is open:
                given:
                  - e: Order / OrderPlaced
                then:
                  - s: Order
                    props: { phase: open }
              a cancelled order is refunded:
                given:
                  - e: Order / OrderPlaced
                  - e: Order / OrderCancelled
                  - e: Ledger / RefundIssued
                then:
                  - s: Order
                    props: { phase: cancelled }
        types:
          OrderPhase: open | cancelled
        """);

    /// <summary>Two phases that lead to each other and nowhere else.</summary>
    private static readonly string Shop = Yaml("""
        slices:
          Open shop:
            steps:
              - c: OpenShop
                during: [absent, closed]
                otherwise: ShopAlreadyOpen
              - e: Shop / ShopOpened
                props: { shopId: Guid }
                enters: open
            tests:
              a shop opens for the first time:
                given:
                  - s: Shop
                when:
                  - c: OpenShop
                then:
                  - e: Shop / ShopOpened
              a closed shop opens again:
                given:
                  - s: Shop
                    props: { phase: closed }
                when:
                  - c: OpenShop
                then:
                  - e: Shop / ShopOpened
          Close shop:
            steps:
              - c: CloseShop
                during: open
                otherwise: ShopNotOpen
              - e: Shop / ShopClosed
                props: { shopId: Guid }
                enters: closed
            tests:
              an open shop closes:
                given:
                  - s: Shop
                    props: { phase: open }
                when:
                  - c: CloseShop
                then:
                  - e: Shop / ShopClosed
          Decision Model:
            steps:
              - s: Shop
                absent: ShopNotFound
                props: { shopId: Guid, phase: ShopPhase }
            tests:
              an opened shop:
                given:
                  - e: Shop / ShopOpened
                then:
                  - s: Shop
                    props: { phase: open }
              a closed shop:
                given:
                  - e: Shop / ShopOpened
                  - e: Shop / ShopClosed
                then:
                  - s: Shop
                    props: { phase: closed }
        types:
          ShopPhase: open | closed
        """);

    /// <summary>Three phases, and two commands whose refusal differs by position: too early is not too late.</summary>
    private static readonly string Auction = Yaml("""
        slices:
          Open auction:
            steps:
              - c: OpenAuction
                during: absent
                otherwise: AuctionAlreadyExists
              - e: Game / AuctionOpened
                props: { gameId: Guid }
                enters: lobby
            tests:
              an auction is opened:
                given:
                  - s: Game
                when:
                  - c: OpenAuction
                then:
                  - e: Game / AuctionOpened
          Start auction:
            steps:
              - c: StartAuction
                during: lobby
                otherwise: AuctionAlreadyStarted
              - e: Game / AuctionStarted
                props: { gameId: Guid }
                enters: started
            tests:
              an auction starts:
                given:
                  - s: Game
                    props: { phase: lobby }
                when:
                  - c: StartAuction
                then:
                  - e: Game / AuctionStarted
          Place bid:
            steps:
              - c: PlaceBid
                during: started
                otherwise: { lobby: AuctionNotStarted, ended: AuctionAlreadyEnded }
              - e: Game / BidPlaced
                props: { gameId: Guid }
            tests:
              a bid is placed:
                given:
                  - s: Game
                    props: { phase: started }
                when:
                  - c: PlaceBid
                then:
                  - e: Game / BidPlaced
              a bid before the start is too early:
                given:
                  - s: Game
                    props: { phase: lobby }
                when:
                  - c: PlaceBid
                then:
                  - x: AuctionNotStarted
              a bid after the end is too late:
                given:
                  - s: Game
                    props: { phase: ended }
                when:
                  - c: PlaceBid
                then:
                  - x: AuctionAlreadyEnded
          End auction:
            steps:
              - c: EndAuction
                during: started
                otherwise: { lobby: AuctionNotStarted, ended: AuctionAlreadyEnded }
              - e: Game / AuctionEnded
                props: { gameId: Guid }
                enters: ended
            tests:
              an auction ends:
                given:
                  - s: Game
                    props: { phase: started }
                when:
                  - c: EndAuction
                then:
                  - e: Game / AuctionEnded
          Decision Model:
            steps:
              - s: Game
                absent: AuctionNotFound
                props: { gameId: Guid, phase: AuctionPhase }
            tests:
              an opened auction waits in the lobby:
                given:
                  - e: Game / AuctionOpened
                then:
                  - s: Game
                    props: { phase: lobby }
              a started auction takes bids:
                given:
                  - e: Game / AuctionOpened
                  - e: Game / AuctionStarted
                  - e: Game / BidPlaced
                then:
                  - s: Game
                    props: { phase: started }
              an ended auction rests:
                given:
                  - e: Game / AuctionOpened
                  - e: Game / AuctionStarted
                  - e: Game / AuctionEnded
                then:
                  - s: Game
                    props: { phase: ended }
        types:
          AuctionPhase: lobby | started | ended
        """);

    private const string BidOtherwise =
        "otherwise: { lobby: AuctionNotStarted, ended: AuctionAlreadyEnded }\n      - e: Game / BidPlaced";

    /// <summary><see cref="Auction"/> with another `otherwise:` on PlaceBid.</summary>
    private static string BidAnswers(string otherwise)
    {
        Auction.Should().Contain(BidOtherwise);
        return Auction.Replace(BidOtherwise, $"otherwise: {otherwise}\n      - e: Game / BidPlaced");
    }

    // --- the parser -----------------------------------------------------------------------

    [Fact]
    public void Otherwise_written_as_a_mapping_is_read_position_by_position()
    {
        var entry = EmAst.Parse("slices:\n  S:\n    - c: PlaceBid\n      otherwise: { lobby: NotStarted, ended: AlreadyEnded }\n")
            .SubDocs[0].Slices[0].Elements[0].Lifecycle.Single();

        entry.Key.Should().Be(EmLifecycleKey.Otherwise);
        entry.IsWellFormed.Should().BeTrue();
        entry.ByPosition.Should().Equal(
            new KeyValuePair<string, string>("lobby", "NotStarted"), new KeyValuePair<string, string>("ended", "AlreadyEnded"));
        entry.Names.Should().Equal("NotStarted", "AlreadyEnded");
    }

    [Fact]
    public void The_four_keys_are_read_beside_props_with_their_position()
    {
        var steps = EmAst.Parse(LintingTests.Clean).SubDocs[0].Slices;
        var openLobby = steps[0].Elements.Single(e => e.Name == "OpenLobby");
        var lobbyOpened = steps[0].Elements.Single(e => e.Name == "LobbyOpened");
        var game = steps[2].Elements.Single(e => e.Name == "Game");

        openLobby.Lifecycle.Select(e => (e.Key, e.Names.Single(), e.IsList, e.BeforeProps, e.Line)).Should().Equal(
            (EmLifecycleKey.During, "absent", false, false, 7),
            (EmLifecycleKey.Otherwise, "LobbyAlreadyOpen", false, false, 8));
        lobbyOpened.Lifecycle.Single().Should().BeEquivalentTo(
            new EmLifecycleEntry(EmLifecycleKey.Enters, ["lobby"], false, true, false, 12, 9));
        game.Lifecycle.Single().Should().BeEquivalentTo(
            new EmLifecycleEntry(EmLifecycleKey.Absent, ["GameNotFound"], false, true, true, 84, 9));
    }

    [Fact]
    public void A_list_of_positions_is_read_as_a_list() =>
        EmAst.Parse("slices:\n  S:\n    - c: Hold\n      during: [submitted, approved]\n")
            .SubDocs[0].Slices[0].Elements[0].Lifecycle.Single().Should().BeEquivalentTo(
                new EmLifecycleEntry(EmLifecycleKey.During, ["submitted", "approved"], true, true, false, 4, 7));

    [Fact]
    public void Any_other_key_beside_props_is_still_a_parse_error()
    {
        var parse = () => EmAst.Parse("slices:\n  S:\n    - c: Hold\n      whenever: submitted\n");
        parse.Should().Throw<FormatException>().WithMessage("*unknown key \"whenever\" at line 4*");
    }

    [Fact]
    public void The_declared_lifecycles_are_available_as_data()
    {
        var lifecycle = EmLifecycles.Of(EmAst.Parse(LintingTests.Clean).SubDocs[0]).Single();

        lifecycle.Model.Should().Be("Game");
        lifecycle.Positions.Should().Equal("absent", "lobby", "started");
        lifecycle.Absent.Should().Be("GameNotFound");
        lifecycle.Commands.Should().BeEquivalentTo(new[]
        {
            new EmCommandLifecycle("OpenLobby", ["absent"], "LobbyAlreadyOpen"),
            new EmCommandLifecycle("StartGame", ["lobby"], "GameAlreadyStarted"),
        });
        lifecycle.Events.Should().BeEquivalentTo(new[]
        {
            new EmEventLifecycle("LobbyOpened", ["lobby"]),
            new EmEventLifecycle("GameStarted", ["started"]),
        });
        lifecycle.Answer("StartGame", "absent").Should().Be(new EmAnswer.Refused("GameNotFound"));
        lifecycle.Answer("StartGame", "started").Should().Be(new EmAnswer.Refused("GameAlreadyStarted"));
        lifecycle.Answer("StartGame", "lobby").Should().Be(new EmAnswer.Taken());
    }

    // --- documents that pass ----------------------------------------------------------------

    [Fact]
    public void A_model_without_phases_has_the_positions_absent_and_present_and_during_defaults_to_present()
    {
        Lint(Supplier).Should().BeEmpty();
        EmLifecycles.Of(EmAst.Parse(Supplier).SubDocs[0]).Single().Commands.Should().BeEquivalentTo(new[]
        {
            new EmCommandLifecycle("CreateSupplier", ["absent"], "SupplierAlreadyExists"),
            new EmCommandLifecycle("RenameSupplier", ["present"], null),
        });
    }

    [Fact]
    public void One_commands_events_are_one_step_of_a_history() =>
        // OrderCancelled enters a phase in which CancelOrder is not taken; RefundIssued, written
        // in the same step, is not held against that.
        Lint(Order).Should().BeEmpty();

    [Fact]
    public void A_run_of_one_event_type_may_be_longer_than_the_scenario_shows() =>
        Lint(Order.Replace(
            "          - e: Order / OrderCancelled\n          - e: Ledger / RefundIssued\n        then:\n          - s: Order",
            "          - e: Order / OrderCancelled\n          - e: Ledger / RefundIssued\n          - e: Ledger / RefundIssued\n        then:\n          - s: Order"))
            .Should().BeEmpty();

    // --- em-lifecycle-missing --------------------------------------------------------------

    [Fact]
    public void A_command_of_a_model_with_phases_needs_during()
    {
        var issue = Lint(Changed("        during: lobby\n        otherwise: GameAlreadyStarted\n", "")).Should().ContainSingle().Subject;

        issue.Should().Be(new LintIssue(
            "em-lifecycle-missing",
            "command 'StartGame' of 'Game' has no `during:`; every command of a model with phases says in which positions it is taken",
            51, 9, LintSeverity.Error));
    }

    [Fact]
    public void Otherwise_is_needed_unless_during_lists_every_position_but_absent()
    {
        var issue = Lint(Changed("        otherwise: GameAlreadyStarted\n", "")).Should().ContainSingle().Subject;

        issue.Rule.Should().Be("em-lifecycle-missing");
        issue.Message.Should().Be("command 'StartGame' is not taken in started and has no `otherwise:` rejection to answer there");
    }

    [Fact]
    public void A_state_needs_absent_when_a_command_is_not_taken_in_absent()
    {
        var issue = Lint(Changed("        absent: GameNotFound\n", "")).Should().ContainSingle().Subject;

        issue.Rule.Should().Be("em-lifecycle-missing");
        issue.Message.Should().Be("state 'Game' has no `absent:` rejection, and 1 of its commands is not taken in absent (StartGame)");
    }

    [Fact]
    public void The_first_event_of_a_model_with_phases_says_which_phase_it_enters()
    {
        var issue = Lint(Changed("        enters: lobby\n", "")).Should().ContainSingle().Subject;

        issue.Rule.Should().Be("em-lifecycle-missing");
        issue.Message.Should().Be("command 'OpenLobby' is taken in absent and none of its events declares `enters:`; the phase 'Game' starts in is not declared");
    }

    // --- em-lifecycle-unknown --------------------------------------------------------------

    [Theory]
    [InlineData("during: lobby", "during: lounge",
        "`during:` of command 'StartGame' names 'lounge', which is not a position of 'Game' (absent, lobby, started)")]
    [InlineData("enters: started", "enters: finished",
        "`enters:` of event 'GameStarted' names 'finished', which is not a phase of 'Game' (lobby, started)")]
    [InlineData("enters: lobby", "enters: absent",
        "`enters:` of event 'LobbyOpened' names 'absent', which is not a phase of 'Game' (lobby, started)")]
    [InlineData("absent: GameNotFound", "absent: [GameNotFound, GameGone]",
        "`absent:` of state 'Game' is not a single rejection name")]
    [InlineData("otherwise: GameAlreadyStarted", "otherwise: [GameAlreadyStarted]",
        "`otherwise:` of command 'StartGame' is neither one rejection name nor a mapping from position to rejection name")]
    [InlineData("during: lobby", "during: { phase: lobby }",
        "`during:` of command 'StartGame' is not a position or a list of positions")]
    [InlineData("        during: lobby\n", "        during: lobby\n        enters: started\n",
        "`enters:` belongs on an event; it is written on command 'StartGame'")]
    [InlineData("          - c: StartGame\n        then:\n          - e: Game / GameStarted\n",
        "          - c: StartGame\n            during: lobby\n        then:\n          - e: Game / GameStarted\n",
        "`during:` is written on command 'StartGame' inside test \"game starts from the lobby\"; lifecycle keys belong in steps, never in a test")]
    public void A_lifecycle_key_that_cannot_be_read_as_the_dialect_means_it(string old, string @new, string message)
    {
        var issue = Lint(Changed(old, @new)).Should().ContainSingle().Subject;

        issue.Rule.Should().Be("em-lifecycle-unknown");
        issue.Severity.Should().Be(LintSeverity.Error);
        issue.Message.Should().Be(message);
    }

    private const string PhaseUnreadable =
        "state 'Game' has a `phase` prop that is not typed as an enum of `types:` (`phase: <Enum>`, with `<Enum>: a | b | c` in the root `types:` section); its positions cannot be read";

    [Fact]
    public void A_reserved_position_name_is_no_phase_value() =>
        Lint("types:\n  GamePhase: absent | open\nslices:\n  Decision Model:\n    - s: Game\n      props: { phase: GamePhase }\n")
            .Select(i => (i.Rule, i.Message)).Should().Equal(("em-lifecycle-unknown",
                "phase value 'absent' of 'Game' is a reserved position name; `absent` and `present` cannot be phase values"));

    [Fact]
    public void A_phase_prop_that_is_no_enum_leaves_the_positions_unreadable() =>
        Lint("slices:\n  Decision Model:\n    - s: Game\n      props: { phase: string }\n")
            .Select(i => (i.Rule, i.Message)).Should().Equal(("em-lifecycle-unknown", PhaseUnreadable));

    [Fact]
    public void A_phase_enum_that_types_does_not_declare_leaves_the_positions_unreadable() =>
        Lint("slices:\n  Decision Model:\n    - s: Game\n      props: { phase: GamePhase }\n")
            .Select(i => (i.Rule, i.Message)).Should().Equal(
                ("em-type-unknown", "prop 'phase' of state 'Game' names the type 'GamePhase', which `types:` does not declare"),
                ("em-lifecycle-unknown", PhaseUnreadable));

    [Fact]
    public void The_inline_enum_note_of_step_one_is_no_type_and_says_where_the_enum_goes() =>
        Lint("slices:\n  Decision Model:\n    - s: Game\n      props: { phase: GamePhase (lobby|started) }\n")
            .Select(i => (i.Rule, i.Message)).Should().Equal(
                ("em-type-malformed",
                    "prop 'phase' of state 'Game': `GamePhase (lobby|started)` declares an enum inline: declare it once in the root `types:` section (`GamePhase: lobby | started`) and name it here (`GamePhase`)"),
                ("em-lifecycle-unknown", PhaseUnreadable));

    [Fact]
    public void An_event_declared_twice_enters_the_same_phase_both_times() =>
        Lint("""
            slices:
              A:
                - c: Approve
                - e: Invoice / Approved
                  enters: approved
              B:
                - c: ApproveAll
                - e: Invoice / Approved
                  enters: paid
            """).Select(i => (i.Rule, i.Message)).Should().Equal(
            ("em-lifecycle-unknown", "`enters:` of event 'Approved' is written twice with different values: approved at line 5, paid here"),
            ("em-lifecycle-model", "event 'Approved' declares `enters:` and follows no command that has a decision model; nothing says which model's phase it enters"));

    // --- otherwise as a mapping from position to rejection ---------------------------------

    [Fact]
    public void Otherwise_may_answer_position_by_position()
    {
        Lint(Auction).Should().BeEmpty();

        var game = EmLifecycles.Of(EmAst.Parse(Auction).SubDocs[0]).Single();
        game.Find("PlaceBid").Should().BeEquivalentTo(new EmCommandLifecycle(
            "PlaceBid", ["started"], null,
            new Dictionary<string, string> { ["lobby"] = "AuctionNotStarted", ["ended"] = "AuctionAlreadyEnded" }));
        game.Answer("PlaceBid", "absent").Should().Be(new EmAnswer.Refused("AuctionNotFound"));
        game.Answer("PlaceBid", "lobby").Should().Be(new EmAnswer.Refused("AuctionNotStarted"));
        game.Answer("PlaceBid", "started").Should().Be(new EmAnswer.Taken(), "the command is taken there");
        game.Answer("PlaceBid", "ended").Should().Be(new EmAnswer.Refused("AuctionAlreadyEnded"));
    }

    [Theory]
    [InlineData("{ lobby: AuctionNotStarted }", "em-lifecycle-missing",
        "command 'PlaceBid' is not taken in ended, and its `otherwise:` names no rejection for it")]
    [InlineData("{ lobby: AuctionNotStarted, started: AuctionBusy, ended: AuctionAlreadyEnded }", "em-lifecycle-unknown",
        "`otherwise:` of command 'PlaceBid' names a rejection for 'started', a position in which the command is taken")]
    [InlineData("{ absent: AuctionGone, lobby: AuctionNotStarted, ended: AuctionAlreadyEnded }", "em-lifecycle-unknown",
        "`otherwise:` of command 'PlaceBid' has the key 'absent', which is not a position of 'Game' other than absent (lobby, started, ended)")]
    [InlineData("{ lobby: [AuctionNotStarted], ended: AuctionAlreadyEnded }", "em-lifecycle-unknown",
        "`otherwise:` of command 'PlaceBid' is neither one rejection name nor a mapping from position to rejection name")]
    [InlineData("[AuctionNotStarted]", "em-lifecycle-unknown",
        "`otherwise:` of command 'PlaceBid' is neither one rejection name nor a mapping from position to rejection name")]
    public void A_mapping_names_one_rejection_for_every_refused_position_and_for_no_other(string otherwise, string rule, string message)
    {
        var issue = Lint(BidAnswers(otherwise)).Should().ContainSingle().Subject;

        issue.Rule.Should().Be(rule);
        issue.Severity.Should().Be(LintSeverity.Error);
        issue.Message.Should().Be(message);
    }

    [Fact]
    public void A_key_that_is_no_position_leaves_its_position_unanswered() =>
        Lint(BidAnswers("{ lobby: AuctionNotStarted, finished: AuctionAlreadyEnded }"))
            .Select(i => (i.Rule, i.Message)).Should().Equal(
                ("em-lifecycle-unknown",
                    "`otherwise:` of command 'PlaceBid' has the key 'finished', which is not a position of 'Game' other than absent (lobby, started, ended)"),
                ("em-lifecycle-missing",
                    "command 'PlaceBid' is not taken in ended, and its `otherwise:` names no rejection for it"));

    [Fact]
    public void A_scenario_in_a_refused_position_expects_the_rejection_of_that_position()
    {
        var issue = Lint(Auction.Replace("          - x: AuctionAlreadyEnded", "          - x: AuctionNotStarted"))
            .Should().ContainSingle().Subject;

        issue.Rule.Should().Be("em-scenario-contradicts-lifecycle");
        issue.Message.Should().Be(
            "test \"a bid after the end is too late\": 'PlaceBid' is not taken in 'ended', where the lifecycle answers 'AuctionAlreadyEnded'; the test expects 'AuctionNotStarted'");
    }

    [Fact]
    public void Every_rejection_of_a_mapping_is_a_lifecycle_rejection_of_the_command()
    {
        var issue = Lint(Auction.Replace(
            "      a bid after the end is too late:\n        given:\n          - s: Game\n            props: { phase: ended }",
            "      a bid after the end is too late:\n        given:\n          - s: Game\n            props: { phase: started }"))
            .Should().ContainSingle().Subject;

        issue.Rule.Should().Be("em-scenario-contradicts-lifecycle");
        issue.Message.Should().Be(
            "test \"a bid after the end is too late\": 'PlaceBid' is taken in 'started', and the test expects 'AuctionAlreadyEnded', the rejection the lifecycle answers with where the command is not taken");
    }

    // --- em-lifecycle-model ----------------------------------------------------------------

    [Fact]
    public void The_decision_tests_of_one_command_give_one_state()
    {
        var issue = Lint(Changed(
            "          - s: Game\n        when:\n          - c: StartGame\n        then:\n          - x: GameNotFound",
            "          - s: Match\n        when:\n          - c: StartGame\n        then:\n          - x: GameNotFound"))
            .Should().ContainSingle().Subject;

        issue.Rule.Should().Be("em-lifecycle-model");
        issue.Message.Should().Be("the decision tests of command 'StartGame' give different states (Game, Match); a command is of exactly one decision model");
    }

    [Fact]
    public void A_command_with_a_lifecycle_key_needs_a_decision_test_to_say_which_model_it_is_of() =>
        Lint("slices:\n  S:\n    - c: Go\n      during: absent\n    - e: Game / Went\n")
            .Select(i => (i.Rule, i.Message)).Should().Equal(
                ("em-lifecycle-model", "command 'Go' carries a lifecycle key and has no decision test that gives a state; nothing says which decision model it is of"));

    // --- em-scenario-contradicts-lifecycle and em-during-uncovered -------------------------

    [Fact]
    public void A_success_scenario_outside_during_contradicts_the_lifecycle()
    {
        var issues = Lint(Changed(
            "            props: { phase: lobby }\n        when:\n          - c: StartGame\n        then:\n          - e: Game / GameStarted",
            "            props: { phase: started }\n        when:\n          - c: StartGame\n        then:\n          - e: Game / GameStarted"));

        // The one success scenario moved out of the lobby, so the lobby is uncovered as well.
        issues.Select(i => (i.Rule, i.Message)).Should().Equal(
            ("em-scenario-contradicts-lifecycle",
                "test \"game starts from the lobby\": 'StartGame' succeeds in 'started', a position outside its `during:` (lobby)"),
            ("em-during-uncovered", "command 'StartGame' is taken in 'lobby' and no success scenario shows it there"));
    }

    [Fact]
    public void A_scenario_in_a_refused_position_expects_exactly_the_declared_rejection()
    {
        var issue = Lint(Changed("          - x: GameAlreadyStarted", "          - x: GameNotFound")).Should().ContainSingle().Subject;

        issue.Rule.Should().Be("em-scenario-contradicts-lifecycle");
        issue.Message.Should().Be(
            "test \"cannot start twice\": 'StartGame' is not taken in 'started', where the lifecycle answers 'GameAlreadyStarted'; the test expects 'GameNotFound'");
    }

    [Fact]
    public void A_scenario_in_a_taken_position_never_expects_the_lifecycle_rejection()
    {
        var issue = Lint(Changed(
            "      cannot start twice:\n        given:\n          - s: Game\n            props: { phase: started }",
            "      cannot start twice:\n        given:\n          - s: Game\n            props: { phase: lobby }"))
            .Should().ContainSingle().Subject;

        issue.Rule.Should().Be("em-scenario-contradicts-lifecycle");
        issue.Message.Should().Be(
            "test \"cannot start twice\": 'StartGame' is taken in 'lobby', and the test expects 'GameAlreadyStarted', the rejection the lifecycle answers with where the command is not taken");
    }

    [Fact]
    public void Every_position_in_during_needs_a_success_scenario()
    {
        var issue = Lint(Changed(
            "      game starts from the lobby:\n        given:\n          - s: Game\n            props: { phase: lobby }\n"
            + "        when:\n          - c: StartGame\n        then:\n          - e: Game / GameStarted\n", ""))
            .Should().ContainSingle().Subject;

        issue.Should().Be(new LintIssue(
            "em-during-uncovered", "command 'StartGame' is taken in 'lobby' and no success scenario shows it there",
            51, 9, LintSeverity.Error));
    }

    [Fact]
    public void A_refused_position_needs_no_scenario() =>
        // The retired em-phase-transition-uncovered asked for one scenario per command and phase.
        Lint(Changed(
            "      cannot start twice:\n        given:\n          - s: Game\n            props: { phase: started }\n"
            + "        when:\n          - c: StartGame\n        then:\n          - x: GameAlreadyStarted\n", ""))
            .Should().BeEmpty();

    // --- the fold rules ------------------------------------------------------------------

    [Fact]
    public void A_fold_that_pins_another_phase_than_its_events_enter_contradicts_the_lifecycle()
    {
        var issues = Lint(Changed(
            "          - e: Game / GameStarted\n        then:\n          - s: Game\n            props: { phase: started }",
            "          - e: Game / GameStarted\n        then:\n          - s: Game\n            props: { phase: lobby }"));

        issues.Single(i => i.Rule == "em-fold-contradicts-lifecycle").Message.Should().Be(
            "fold test \"a started game\" pins 'Game' in phase 'lobby', and its events lead to 'started': the last of them to enter a phase is 'GameStarted'");
    }

    [Fact]
    public void A_fold_whose_events_no_history_can_write_in_that_order_is_unproducible()
    {
        var issues = Lint(Changed(
            "          - e: Game / LobbyOpened\n          - e: Game / GameStarted\n",
            "          - e: Game / GameStarted\n          - e: Game / LobbyOpened\n"));

        issues.Select(i => (i.Rule, i.Message)).Should().Equal(
            ("em-fold-contradicts-lifecycle",
                "fold test \"a started game\" pins 'Game' in phase 'started', and its events lead to 'lobby': the last of them to enter a phase is 'LobbyOpened'"),
            ("em-fold-unproducible",
                "fold test \"a started game\" cannot be produced: at event 1 of 2, 'GameStarted' is written by 'StartGame', which is not taken in 'absent' (during: lobby)"));
    }

    [Fact]
    public void An_event_torn_out_of_its_commands_step_is_unproducible() =>
        Lint(Order.Replace(
            "          - e: Order / OrderPlaced\n          - e: Order / OrderCancelled\n          - e: Ledger / RefundIssued\n",
            "          - e: Order / OrderPlaced\n          - e: Ledger / RefundIssued\n"))
            .Single(i => i.Rule == "em-fold-unproducible").Message.Should().Be(
                "fold test \"a cancelled order is refunded\" cannot be produced: at event 2 of 2, 'CancelOrder' is taken in 'open', and none of its success scenarios writes 'RefundIssued' and the events after it as one step");

    [Fact]
    public void An_event_no_command_writes_is_unproducible() =>
        Lint(Order.Replace(
            "          - e: Order / OrderPlaced\n        then:\n          - s: Order\n            props: { phase: open }",
            "          - e: Order / OrderPlaced\n          - e: Order / OrderShipped\n        then:\n          - s: Order\n            props: { phase: open }"))
            .Single(i => i.Rule == "em-fold-unproducible").Message.Should().Be(
                "fold test \"a placed order is open\" cannot be produced: at event 2 of 2, 'OrderShipped' is written by no command");

    // --- em-phase-unreachable and em-phase-no-way-out ---------------------------------------

    [Fact]
    public void A_phase_no_event_enters_is_unreachable()
    {
        var issues = Lint(Changed("        enters: started\n", ""));

        // Nothing enters `started` any more: the lobby has no way out, and the fold that pins
        // `started` now contradicts what its events enter.
        issues.Select(i => (i.Rule, i.Severity)).Should().Equal(
            ("em-phase-unreachable", LintSeverity.Error),
            ("em-phase-no-way-out", LintSeverity.Warning),
            ("em-fold-contradicts-lifecycle", LintSeverity.Error));
        issues[0].Message.Should().Be(
            "phase 'started' of 'Game' is reached by no walk from absent: no command taken in a position that is reached writes an event that enters it");
    }

    [Fact]
    public void Phases_that_only_lead_to_each_other_have_no_way_out() =>
        Lint(Shop).Select(i => (i.Rule, i.Severity, i.Message)).Should().Equal(
            ("em-phase-no-way-out", LintSeverity.Warning,
                "phase 'open' of 'Shop' has no way out: a command is taken there, and no terminal phase (one where no command is taken) can be reached from it"),
            ("em-phase-no-way-out", LintSeverity.Warning,
                "phase 'closed' of 'Shop' has no way out: a command is taken there, and no terminal phase (one where no command is taken) can be reached from it"));

    // --- em matrix ---------------------------------------------------------------------------

    [Fact]
    public void The_matrix_names_what_answers_in_every_cell() =>
        EmMatrix.Render(EmAst.Parse(LintingTests.Clean)).Should().Be(
            "Game\n" +
            "  command   | absent           | lobby                | started\n" +
            "  ----------+------------------+----------------------+-----------------------\n" +
            "  OpenLobby | taken (1)        | LobbyAlreadyOpen (1) | LobbyAlreadyOpen (1)\n" +
            "  StartGame | GameNotFound (1) | taken (1)            | GameAlreadyStarted (1)\n" +
            "  2 commands x 3 positions = 6 cells: 2 taken, 4 refused, 0 not declared; 6 have a scenario, 0 have none\n" +
            "\n" +
            "taken (n)  the command is taken there; n success scenarios show it\n" +
            "Name       the rejection that answers there, by declaration\n" +
            "Name (n)   the same, and n scenarios show that refusal\n" +
            "?          not declared; what follows it is only what scenarios show\n");

    [Fact]
    public void A_refused_cell_without_a_scenario_is_still_answered() =>
        // One scenario fewer, and the matrix is as complete as before.
        EmMatrix.Render(EmAst.Parse(Changed(
            "      cannot start twice:\n        given:\n          - s: Game\n            props: { phase: started }\n"
            + "        when:\n          - c: StartGame\n        then:\n          - x: GameAlreadyStarted\n", "")))
            .Should().Contain("  StartGame | GameNotFound (1) | taken (1)            | GameAlreadyStarted\n")
            .And.Contain("6 cells: 2 taken, 4 refused, 0 not declared; 5 have a scenario, 1 have none\n");

    [Fact]
    public void The_matrix_marks_what_a_document_does_not_declare() =>
        // No `during:` on StartGame: its row shows only what its scenarios show.
        EmMatrix.Render(EmAst.Parse(Changed("        during: lobby\n        otherwise: GameAlreadyStarted\n", "")))
            .Should().Contain("  StartGame | ? GameNotFound (1) | ? taken (1)          | ? GameAlreadyStarted (1)\n")
            .And.Contain("6 cells: 1 taken, 2 refused, 3 not declared;");

    [Fact]
    public void The_matrix_answers_position_by_position_where_otherwise_is_a_mapping()
    {
        var rows = EmMatrix.Render(EmAst.Parse(Auction)).Split('\n')
            .Select(row => System.Text.RegularExpressions.Regex.Replace(row.Trim(), " +", " ")).ToList();

        rows.Should().Contain("PlaceBid | AuctionNotFound | AuctionNotStarted (1) | taken (1) | AuctionAlreadyEnded (1)")
            .And.Contain("EndAuction | AuctionNotFound | AuctionNotStarted | taken (1) | AuctionAlreadyEnded")
            .And.Contain("StartAuction | AuctionNotFound | taken (1) | AuctionAlreadyStarted | AuctionAlreadyStarted");
    }

    [Fact]
    public void A_document_without_a_decision_model_has_no_matrix() =>
        EmMatrix.Render(EmAst.Parse("slices:\n  S:\n    - v: Catalog\n")).Should().Be("no decision model\n");

    // --- the two counterexamples of the Lean spike (s1-em-check, 2026-12-19) -----------------

    /// <summary>The ring linted clean on 2026-12-19: every rule held hop by hop, and no history
    /// could begin. It has no `phase` prop, so its positions are absent and present.</summary>
    [Fact]
    public void The_ring_is_refused()
    {
        Lint(Fixture("ring.em.yaml")).Select(i => (i.Rule, i.Line, i.Message)).Should().Equal(
            ("em-lifecycle-missing", 36,
                "state 'Game' has no `absent:` rejection, and 1 of its commands is not taken in absent (SubmitGuess)"),
            ("em-phase-unreachable", 36,
                "'Game' never leaves absent: no command that writes an event is taken there, so no history of it can begin"),
            ("em-fold-unproducible", 42,
                "fold test \"a guess gives a game\" cannot be produced: at event 1 of 1, 'GuessSubmitted' is written by 'SubmitGuess', which is not taken in 'absent' (during: present)"));
    }

    [Fact]
    public void No_declaration_rescues_the_ring_without_a_scenario_that_starts_a_history() =>
        Lint(Fixture("ring.em.yaml").Replace(
            "      - c: SubmitGuess\n        props:\n          gameId: Guid\n          playerId: Guid\n",
            "      - c: SubmitGuess\n        props:\n          gameId: Guid\n          playerId: Guid\n        during: [absent, present]\n"))
            .Select(i => (i.Rule, i.Message)).Should().Equal(
                ("em-during-uncovered", "command 'SubmitGuess' is taken in 'absent' and no success scenario shows it there"));

    /// <summary>Backwards linted clean on 2026-12-19 too: one fold test lists the guess before the opening.</summary>
    [Fact]
    public void Backwards_is_refused()
    {
        Lint(Fixture("backwards.em.yaml")).Select(i => (i.Rule, i.Line, i.Message)).Should().Equal(
            ("em-lifecycle-missing", 52,
                "state 'Game' has no `absent:` rejection, and 2 of its commands are not taken in absent (OpenGame, SubmitGuess)"),
            ("em-scenario-contradicts-lifecycle", 19,
                "test \"a game is opened\": 'OpenGame' succeeds in 'absent', a position outside its `during:` (present)"),
            ("em-during-uncovered", 9,
                "command 'OpenGame' is taken in 'present' and no success scenario shows it there"),
            ("em-phase-unreachable", 52,
                "'Game' never leaves absent: no command that writes an event is taken there, so no history of it can begin"),
            ("em-fold-unproducible", 58,
                "fold test \"an opened game is a game\" cannot be produced: at event 1 of 1, 'GameOpened' is written by 'OpenGame', which is not taken in 'absent' (during: present)"),
            ("em-fold-unproducible", 65,
                "fold test \"a guess before the opening\" cannot be produced: at event 1 of 2, 'GuessSubmitted' is written by 'SubmitGuess', which is not taken in 'absent' (during: present)"));
    }

    [Fact]
    public void With_its_lifecycle_declared_backwards_keeps_exactly_the_fold_no_history_can_produce() =>
        Lint(Fixture("backwards.em.yaml")
            .Replace("      - c: OpenGame\n        props:\n          hostName: string\n",
                     "      - c: OpenGame\n        props:\n          hostName: string\n        during: absent\n        otherwise: GameAlreadyOpen\n")
            .Replace("      - s: Game\n        props:\n          gameId: Guid\n",
                     "      - s: Game\n        absent: GameNotFound\n        props:\n          gameId: Guid\n"))
            .Select(i => (i.Rule, i.Message)).Should().Equal(
                ("em-fold-unproducible",
                    "fold test \"a guess before the opening\" cannot be produced: at event 1 of 2, 'GuessSubmitted' is written by 'SubmitGuess', which is not taken in 'absent' (during: present)"));
}
