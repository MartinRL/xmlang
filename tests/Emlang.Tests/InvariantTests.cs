using AwesomeAssertions;
using Emlang.Linting;
using Emlang.Predicates;
using Xunit;

namespace Emlang.Tests;

/// <summary>
/// Invariants (emlang-dialect.md, "Invariants"): `invariants:` and `derived:` on the state
/// element, and the rules that keep an invariant honest, each with a document that passes and
/// one that fails. The passing document is <see cref="Auction"/>; a failing one is that
/// document with one thing changed.
/// </summary>
public class InvariantTests
{
    private static string Yaml(string text) => text.ReplaceLineEndings("\n");

    private static IReadOnlyList<LintIssue> Lint(string yaml) => Linter.Lint(EmAst.Parse(yaml));

    /// <summary>A decision model with three invariants: one over maps and lists, one that
    /// holds in one phase only, one that stands on a derived prop.</summary>
    private static readonly string Auction = Yaml("""
        types:
          AuctionPhase: lobby | started | ended
          Player: { playerId: Guid, name: string, isHost: bool }
          LotRound:
            bids: map<Guid, decimal (0..)> = {}
            trueWorth: decimal? = none
            resolved: bool = false
        slices:
          Decision Model:
            steps:
              - s: Game
                props:
                  gameId: Guid
                  phase: AuctionPhase
                  players: Player[]
                  currentLotIndex: int = -1
                  lots: LotRound[]
                derived:
                  totalScore: Guid -> int
                invariants:
                  every bidder is a player:
                    holds: all l in lots, all (p, _) in l.bids, any q in players, q.playerId == p
                  the current lot is in the deck:
                    during: started
                    holds: 0 <= currentLotIndex < count(lots)
                  a total is never negative:
                    holds: all p in players, totalScore(p.playerId) >= 0
        """);

    /// <summary><see cref="Auction"/> with one fragment replaced; fails when the fragment is not there.</summary>
    private static string Changed(string old, string @new)
    {
        Auction.Should().Contain(old);
        return Auction.Replace(old, @new);
    }

    private const string InDeck = "            holds: 0 <= currentLotIndex < count(lots)\n";

    // --- a document that passes ---------------------------------------------------------------

    [Fact]
    public void A_model_with_typed_props_derived_props_and_invariants_lints_clean() =>
        Lint(Auction).Should().BeEmpty();

    [Fact]
    public void The_invariants_of_a_model_are_data()
    {
        var em = EmParser.Parse(Auction);
        var game = em.Model("Game")!;

        game.PhaseEnum.Should().Be("AuctionPhase");
        game.Derived.Should().ContainSingle().Which.Should().BeEquivalentTo(
            new { Name = "totalScore", Line = 19, Column = 11 });
        game.Derived[0].Signature!.ToString().Should().Be("Guid -> int");

        game.Invariants.Select(i => (i.Sentence, During: i.During is null ? null : string.Join(",", i.During), i.Line)).Should().Equal(
            ("every bidder is a player", null, 21),
            ("the current lot is in the deck", "started", 23),
            ("a total is never negative", null, 26));
        var inDeck = game.Invariants[1];
        inDeck.Holds.Should().ContainSingle().Which.Text.Should().Be("0 <= currentLotIndex < count(lots)");
        inDeck.Holds[0].Line.Should().Be(25);
        inDeck.Holds[0].Predicate.Should().BeOfType<AndPredicate>();
        // The props an invariant reads are not declared: they are the free names of its predicate.
        inDeck.Reads().Should().Equal("currentLotIndex", "lots");
        inDeck.ReadsDerived().Should().BeEmpty();
        game.Invariants[2].Reads().Should().Equal("players");
        game.Invariants[2].ReadsDerived().Should().Equal("totalScore");

        // Without `during:` an invariant holds in every position but absent.
        var lifecycle = em.Lifecycle("Game")!;
        game.Invariants[0].PositionsIn(lifecycle).Should().Equal("lobby", "started", "ended");
        inDeck.PositionsIn(lifecycle).Should().Equal("started");
    }

    [Fact]
    public void Holds_is_one_predicate_or_a_list_whose_members_are_reported_one_by_one()
    {
        var em = EmParser.Parse(Changed(InDeck, "            holds:\n              - 0 <= currentLotIndex\n              - currentLotIndex < count(lots)\n"));

        em.Model("Game")!.Invariants[1].Holds.Select(h => (h.Text, h.Line)).Should().Equal(
            ("0 <= currentLotIndex", 26), ("currentLotIndex < count(lots)", 27));
    }

    [Fact]
    public void A_predicate_may_run_over_several_lines_of_a_plain_scalar() =>
        Lint(Changed(
            "            holds: all l in lots, all (p, _) in l.bids, any q in players, q.playerId == p\n",
            "            holds: all l in lots, all (p, _) in l.bids,\n              any q in players, q.playerId == p\n"))
            .Should().BeEmpty();

    [Fact]
    public void A_model_without_phases_holds_its_invariants_in_present()
    {
        var text = Yaml("""
            slices:
              Decision Model:
                - s: Supplier
                  props:
                    supplierId: Guid
                    openInvoiceCount: int (0..)
                    version: int (0..)
                  invariants:
                    a supplier that exists has been written at least once:
                      during: present
                      holds: version >= 1
            """);

        Lint(text).Should().BeEmpty();
        var em = EmParser.Parse(text);
        em.Model("Supplier")!.PhaseEnum.Should().BeNull();
        em.Model("Supplier")!.Invariants.Single().PositionsIn(em.Lifecycle("Supplier")!).Should().Equal("present");
        Lint(text.Replace("during: present", "during: open")).Select(i => (i.Rule, i.Message)).Should().Equal(
            ("em-lifecycle-unknown",
                "`during:` of invariant \"a supplier that exists has been written at least once\" of 'Supplier' names 'open', which is not a position of 'Supplier' other than absent (present)"));
    }

    // --- em-invariant-malformed ---------------------------------------------------------------

    [Fact]
    public void A_holds_that_does_not_parse_is_malformed_where_it_stands()
    {
        var issue = Lint(Changed(InDeck, "            holds: 0 <= currentLotIndex && currentLotIndex < count(lots)\n"))
            .Should().ContainSingle().Subject;

        issue.Should().Be(new LintIssue(
            "em-invariant-malformed",
            "invariant \"the current lot is in the deck\" of 'Game': `&&` is written `and` (at `&& currentLotIndex < count(l...`)",
            25, 20, LintSeverity.Error));
    }

    [Theory]
    [InlineData("            during: started\n            holds: 0 <= currentLotIndex < count(lots)\n", "            during: started\n",
        "invariant \"the current lot is in the deck\" of 'Game' has no `holds:`")]
    [InlineData("          the current lot is in the deck:\n            during: started\n            holds: 0 <= currentLotIndex < count(lots)\n",
        "          the current lot is in the deck: 0 <= currentLotIndex < count(lots)\n",
        "invariant \"the current lot is in the deck\" of 'Game' has no `holds:`: an invariant is a sentence with `holds:` (one predicate, or a list of predicates) and an optional `during:`")]
    [InlineData("            during: started\n", "            when: started\n",
        "invariant \"the current lot is in the deck\" of 'Game' has the key `when:`; an invariant has `holds:` and an optional `during:`")]
    [InlineData(InDeck, "            holds:\n              - { all: lots }\n",
        "invariant \"the current lot is in the deck\" of 'Game': an item of `holds:` is one predicate")]
    [InlineData(InDeck, "            holds: { all: lots }\n",
        "invariant \"the current lot is in the deck\" of 'Game': `holds:` is one predicate, or a list of predicates")]
    [InlineData("          totalScore: Guid -> int\n", "          totalScore: Guid, int\n",
        "derived prop 'totalScore' of 'Game': expected `->` and the result type at '': a derived prop is `T`, or `T1, ..., Tn -> T`")]
    [InlineData("          totalScore: Guid -> int\n", "          totalScore: Guid -> int\n          players: int\n",
        "derived prop 'players' of 'Game' has the name of a prop of 'Game': a predicate could not tell them apart")]
    [InlineData("          totalScore: Guid -> int\n", "          totalScore: Guid -> int\n          count: int\n",
        "derived prop 'count' of 'Game': 'count' is not a name a predicate can read")]
    public void An_invariant_is_a_sentence_with_holds_and_a_derived_prop_is_a_name_with_a_type(string old, string @new, string message) =>
        Lint(Changed(old, @new)).Where(i => i.Rule == "em-invariant-malformed").Select(i => i.Message).Should().Contain(message);

    [Fact]
    public void Invariants_and_derived_belong_on_a_state_element_in_steps()
    {
        var issues = Lint(Yaml("""
            slices:
              Start:
                steps:
                  - c: Start
                    invariants:
                      it starts:
                        holds: started
                  - e: Game / Started
                    props: { gameId: Guid }
                    derived:
                      total: int
                tests:
                  a started game:
                    given:
                      - e: Game / Started
                    then:
                      - s: Game
                        props: { gameId: g1 }
                        invariants:
                          it is a game:
                            holds: gameId == gameId
              Decision Model:
                - s: Game
                  props: { gameId: Guid }
            """)).Where(i => i.Rule == "em-invariant-malformed").Select(i => (i.Line, i.Message));

        issues.Should().Equal(
            (5, "`invariants:` belongs on a state element in `steps`; it is written on command 'Start'"),
            (10, "`derived:` belongs on a state element in `steps`; it is written on event 'Started'"),
            (19, "`invariants:` is written on state 'Game' inside test \"a started game\"; it belongs on a state element in `steps`, never in a test"));
    }

    [Fact]
    public void A_name_is_declared_once_also_when_the_state_is_written_in_two_slices()
    {
        var twice = Auction + "\n" + Yaml("""
              Another slice:
                steps:
                  - s: Game
                    derived:
                      totalScore: Guid -> int
                    invariants:
                      every bidder is a player:
                        holds: lots is empty
            """);

        Lint(twice).Select(i => (i.Rule, i.Message)).Should().Equal(
            ("em-invariant-malformed", "derived prop 'totalScore' of 'Game' is declared twice"),
            ("em-invariant-malformed", "invariant \"every bidder is a player\" of 'Game' is declared twice"));
    }

    // --- em-invariant-type --------------------------------------------------------------------

    [Fact]
    public void A_predicate_is_checked_against_the_typed_props_of_its_state()
    {
        var issues = Lint(Changed(InDeck, "            holds: 0 <= currentLotIndx < count(lots) and lots.resolved\n"));

        issues.Select(i => (i.Rule, i.Message, i.Line)).Should().Equal(
            ("em-invariant-type",
                "invariant \"the current lot is in the deck\" of 'Game': 'currentLotIndx' is no prop of 'Game', no derived prop and no bound name", 25),
            ("em-invariant-type",
                "invariant \"the current lot is in the deck\" of 'Game': `lots` is `LotRound[]` and has no field 'resolved': enter it with a quantifier, or count it", 25));
    }

    [Fact]
    public void A_derived_prop_is_called_with_the_arguments_it_declares() =>
        Lint(Changed("totalScore(p.playerId) >= 0", "totalScore(p.name) >= 0")).Select(i => (i.Rule, i.Message)).Should().Equal(
            ("em-invariant-type",
                "invariant \"a total is never negative\" of 'Game': argument 1 of 'totalScore' is `string`, and `Guid` is declared (`Guid -> int`)"));

    // --- em-invariant-refused -----------------------------------------------------------------

    [Theory]
    [InlineData("lots[currentLotIndex].resolved",
        "`lots[...]`: " + PredicateParser.IndexingRefused + " (at `[currentLotIndex].resolved`)")]
    [InlineData("currentLotIndex + 1 <= count(lots)",
        "`+`: " + PredicateParser.ArithmeticRefused + " (at `+ 1 <= count(lots)`)")]
    [InlineData("sum(lots) >= 0", "`sum(...)`: " + PredicateChecker.AggregateRefused)]
    [InlineData("all l in lots, l.trueWorth == 0",
        "`l.trueWorth == 0`: `l.trueWorth` is an optional (`decimal?`); " + PredicateChecker.OptionalRefused)]
    [InlineData("count(before.lots) <= count(lots)", "`before` " + PredicateChecker.LawRootRefused)]
    [InlineData("currentLotIndex < now", "`now`: " + PredicateChecker.ContextRefused)]
    public void What_the_language_refuses_is_refused_with_the_reason(string predicate, string reason)
    {
        var issue = Lint(Changed(InDeck, $"            holds: {predicate}\n")).Should().ContainSingle().Subject;

        issue.Rule.Should().Be("em-invariant-refused");
        issue.Severity.Should().Be(LintSeverity.Error);
        issue.Message.Should().Be($"invariant \"the current lot is in the deck\" of 'Game': {reason}");
    }

    // --- em-lifecycle-unknown, extended -------------------------------------------------------

    [Theory]
    [InlineData("during: absent",
        "`during:` of invariant \"the current lot is in the deck\" of 'Game' names 'absent': an invariant is never checked while the model is absent")]
    [InlineData("during: [started, finished]",
        "`during:` of invariant \"the current lot is in the deck\" of 'Game' names 'finished', which is not a position of 'Game' other than absent (lobby, started, ended)")]
    [InlineData("during: { phase: started }",
        "`during:` of invariant \"the current lot is in the deck\" of 'Game' is not a position or a list of positions")]
    public void During_on_an_invariant_names_positions_of_its_model_and_never_absent(string during, string message) =>
        Lint(Changed("            during: started\n", $"            {during}\n")).Select(i => (i.Rule, i.Message)).Should().Equal(
            ("em-lifecycle-unknown", message));

    // --- em-invariant-only-phase and em-derived-unused ---------------------------------------

    [Theory]
    [InlineData("phase == started or phase == ended",
        "invariant \"the current lot is in the deck\" of 'Game' reads no prop but `phase`: it is a statement about the lifecycle and belongs in `during:` and `enters:`")]
    [InlineData("1 <= 2",
        "invariant \"the current lot is in the deck\" of 'Game' reads no prop: it says nothing about the state")]
    public void An_invariant_that_reads_no_prop_but_phase_is_a_statement_about_the_lifecycle(string predicate, string message)
    {
        var issue = Lint(Changed(InDeck, $"            holds: {predicate}\n")).Should().ContainSingle().Subject;

        issue.Should().Be(new LintIssue("em-invariant-only-phase", message, 23, 11, LintSeverity.Warning));
    }

    [Fact]
    public void A_derived_prop_no_predicate_reads_is_unused()
    {
        var issue = Lint(Changed("totalScore(p.playerId) >= 0", "p.name != \"\"")).Should().ContainSingle().Subject;

        issue.Should().Be(new LintIssue(
            "em-derived-unused",
            "derived prop 'totalScore' of 'Game' is read by no invariant: the declaration exists for the predicates",
            19, 11, LintSeverity.Warning));
    }
}
