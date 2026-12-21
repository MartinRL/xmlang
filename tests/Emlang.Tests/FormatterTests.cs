using AwesomeAssertions;
using Emlang.Linting;
using Xunit;

namespace Emlang.Tests;

/// <summary>
/// EmFormatter: alias normalization goldens (the dialect's kinds included), translator
/// key round-trip, section presence round-trip, key-style default, the lifecycle keys, the
/// root `types:` section, `derived:` and `invariants:`, and values that read back as written.
/// </summary>
public class FormatterTests
{
    [Fact]
    public void Short_aliases_normalize_to_long_keys()
    {
        var doc = EmAst.Parse(
            """
            slices:
              s:
                - a: Foo
                - c: Bar
                - e: Baz
                - x: Err
                - v: MyView
                - s: MyState
                - auto: Bot
            """);

        EmFormatter.Format(doc).Should().Be(
            "slices:\n" +
            "  s:\n" +
            "    - actor: Foo\n" +
            "    - command: Bar\n" +
            "    - event: Baz\n" +
            "    - rejection: Err\n" +
            "    - view: MyView\n" +
            "    - state: MyState\n" +
            "    - automation: Bot\n");
    }

    [Fact]
    public void Medium_aliases_normalize_to_long_keys()
    {
        var doc = EmAst.Parse(
            """
            slices:
              s:
                - cmd: Bar
                - evt: Baz
                - rej: Qux
                - st: Quux
            """);

        EmFormatter.Format(doc).Should().Be(
            "slices:\n" +
            "  s:\n" +
            "    - command: Bar\n" +
            "    - event: Baz\n" +
            "    - rejection: Qux\n" +
            "    - state: Quux\n");
    }

    [Fact]
    public void Long_keys_normalize_to_short_style()
    {
        var doc = EmAst.Parse(
            """
            slices:
              s:
                - actor: Foo
                - command: Bar
                - event: Baz
                - rejection: Err
                - view: MyView
                - state: MyState
                - automation: Bot
            """);

        EmFormatter.Format(doc, "short").Should().Be(
            "slices:\n" +
            "  s:\n" +
            "    - a: Foo\n" +
            "    - c: Bar\n" +
            "    - e: Baz\n" +
            "    - x: Err\n" +
            "    - v: MyView\n" +
            "    - s: MyState\n" +
            "    - auto: Bot\n");
    }

    /// <summary>Translator is a first-class initiator: t: ↔ translator:, never rewritten.</summary>
    [Fact]
    public void Translator_keys_round_trip()
    {
        var doc = EmAst.Parse(
            """
            slices:
              s:
                - t: 📨 Payment gateway /Webhook
                - translator: 📨 Bank / Statement import
            """);

        EmFormatter.Format(doc).Should().Be(
            "slices:\n" +
            "  s:\n" +
            "    - translator: 📨 Payment gateway/Webhook\n" +
            "    - translator: 📨 Bank/Statement import\n");
    }

    [Fact]
    public void Extended_form_keeps_only_present_test_sections_and_the_props_as_written()
    {
        var doc = EmAst.Parse(
            """
            slices:
              Payment:
                steps:
                  - c: ProcessPayment
                    props:
                      b: two
                      a: one
                tests:
                  happy-path:
                    when:
                      - c: ProcessPayment
            """);

        EmFormatter.Format(doc).Should().Be(
            "slices:\n" +
            "  Payment:\n" +
            "    steps:\n" +
            "      - command: ProcessPayment\n" +
            "        props:\n" +
            "          b: two\n" +
            "          a: one\n" +
            "    tests:\n" +
            "      happy-path:\n" +
            "        when:\n" +
            "          - command: ProcessPayment\n");
    }

    [Fact]
    public void Props_keep_the_order_they_were_written_in_everywhere()
    {
        // A generator emits a positional record from the props of an element, in spec order:
        // `PlaceBid(gameId, playerId, lotIndex, amount)`. A formatter that sorted them (the Go
        // reference did) would reorder constructor parameters. Steps and tests alike.
        const string written =
            "slices:\n" +
            "  Place Bid:\n" +
            "    steps:\n" +
            "      - c: PlaceBid\n" +
            "        props:\n" +
            "          gameId: Guid\n" +
            "          playerId: Guid\n" +
            "          lotIndex: int\n" +
            "          amount: decimal\n" +
            "        during: started\n" +
            "      - e: Game/BidPlaced\n" +
            "        props:\n" +
            "          playerId: Guid\n" +
            "          amount: decimal\n" +
            "    tests:\n" +
            "      a bid is placed:\n" +
            "        given:\n" +
            "          - s: Game\n" +
            "            props:\n" +
            "              phase: started\n" +
            "              gameId: g\n" +
            "        when:\n" +
            "          - c: PlaceBid\n" +
            "            props:\n" +
            "              playerId: p\n" +
            "              amount: 5\n" +
            "              gameId: g\n" +
            "        then:\n" +
            "          - e: Game/BidPlaced\n" +
            "            props:\n" +
            "              playerId: p\n" +
            "              amount: 5\n";

        EmFormatter.Format(EmAst.Parse(written), "short").Should().Be(written);
        Emlang.EmParser.Parse(EmFormatter.Format(EmAst.Parse(written), "short")).FindCommand("PlaceBid")!.Fields.Select(f => f.Name)
            .Should().Equal("gameId", "playerId", "lotIndex", "amount");
    }

    [Fact]
    public void Lifecycle_keys_are_kept_on_their_side_of_props()
    {
        var doc = EmAst.Parse(
            """
            slices:
              s:
                - c: Hold
                  props: { invoiceId: Guid }
                  during: [submitted, approved]
                  otherwise: NotHoldable
                - c: Draft
                  during: absent
                - e: Invoice / Held
                  enters: onHold
                - s: Invoice
                  absent: InvoiceNotFound
                  props: { phase: Phase }
            """);

        var formatted = EmFormatter.Format(doc, "short");

        formatted.Should().Be(
            "slices:\n" +
            "  s:\n" +
            "    - c: Hold\n" +
            "      props:\n" +
            "        invoiceId: Guid\n" +
            "      during: [submitted, approved]\n" +
            "      otherwise: NotHoldable\n" +
            "    - c: Draft\n" +
            "      during: absent\n" +
            "    - e: Invoice/Held\n" +
            "      enters: onHold\n" +
            "    - s: Invoice\n" +
            "      absent: InvoiceNotFound\n" +
            "      props:\n" +
            "        phase: Phase\n");
        EmFormatter.Format(EmAst.Parse(formatted), "short").Should().Be(formatted);
    }

    [Fact]
    public void Otherwise_written_as_a_mapping_stays_a_mapping()
    {
        var doc = EmAst.Parse(
            """
            slices:
              s:
                - c: PlaceBid
                  during: started
                  otherwise:
                    lobby: AuctionNotStarted
                    ended: AuctionAlreadyEnded
            """);

        var formatted = EmFormatter.Format(doc, "short");

        formatted.Should().Be(
            "slices:\n" +
            "  s:\n" +
            "    - c: PlaceBid\n" +
            "      during: started\n" +
            "      otherwise: { lobby: AuctionNotStarted, ended: AuctionAlreadyEnded }\n");
        EmFormatter.Format(EmAst.Parse(formatted), "short").Should().Be(formatted);
    }

    [Fact]
    public void Swimlane_is_rejoined_without_spaces()
    {
        var doc = EmAst.Parse(
            """
            slices:
              s:
                - e: Game / LobbyOpened
            """);

        EmFormatter.Format(doc).Should().Contain("- event: Game/LobbyOpened\n");
    }

    [Fact]
    public void Multi_document_specs_keep_the_separator()
    {
        var doc = EmAst.Parse(
            """
            slices:
              a:
                - a: Foo
            ---
            slices:
              b:
                - c: Bar
            """);

        EmFormatter.Format(doc).Should().Be(
            "slices:\n" +
            "  a:\n" +
            "    - actor: Foo\n" +
            "---\n" +
            "slices:\n" +
            "  b:\n" +
            "    - command: Bar\n");
    }

    [Fact]
    public void The_types_section_comes_first_with_its_entries_and_fields_in_document_order()
    {
        var doc = EmAst.Parse(
            """
            slices:
              s:
                - v: Roster
                  props:
                    players: Player[]
                    phase: Phase
            types:
              Phase: b|a
              Player: { playerId: Guid, name: string, scores: "map<Guid, int (0..100)> = {}" }
            """);

        var formatted = EmFormatter.Format(doc, "short");

        // Neither props nor the fields of a record are sorted: their order is part of the declaration.
        formatted.Should().Be(
            "types:\n" +
            "  Phase: b | a\n" +
            "  Player:\n" +
            "    playerId: Guid\n" +
            "    name: string\n" +
            "    scores: map<Guid, int (0..100)> = {}\n" +
            "slices:\n" +
            "  s:\n" +
            "    - v: Roster\n" +
            "      props:\n" +
            "        players: Player[]\n" +
            "        phase: Phase\n");
        EmFormatter.Format(EmAst.Parse(formatted), "short").Should().Be(formatted);
    }

    [Fact]
    public void Derived_and_invariants_follow_props_in_document_order()
    {
        var doc = EmAst.Parse(
            """
            slices:
              Decision Model:
                - s: Game
                  invariants:
                    the current lot is in the deck:
                      holds: 0 <= currentLotIndex < count(lots)
                      during: [started, ended]
                    every bidder is a player:
                      holds:
                        - all l in lots, all (p, _) in l.bids,
                          any q in players, q.playerId == p
                        - count(players) > 0
                  derived: { totalScore: Guid -> int }
                  absent: GameNotFound
                  props: { gameId: Guid }
            """);

        var formatted = EmFormatter.Format(doc, "short");

        formatted.Should().Be(
            "slices:\n" +
            "  Decision Model:\n" +
            "    - s: Game\n" +
            "      absent: GameNotFound\n" +
            "      props:\n" +
            "        gameId: Guid\n" +
            "      derived:\n" +
            "        totalScore: Guid -> int\n" +
            "      invariants:\n" +
            "        the current lot is in the deck:\n" +
            "          holds: 0 <= currentLotIndex < count(lots)\n" +
            "          during: [started, ended]\n" +
            "        every bidder is a player:\n" +
            "          holds:\n" +
            "            - all l in lots, all (p, _) in l.bids, any q in players, q.playerId == p\n" +
            "            - count(players) > 0\n");
        EmFormatter.Format(EmAst.Parse(formatted), "short").Should().Be(formatted);
    }

    [Fact]
    public void A_value_is_written_as_yaml_that_reads_back_as_the_same_value()
    {
        var doc = EmAst.Parse(
            """
            slices:
              s:
                steps:
                  - e: Game / Opened
                tests:
                  t:
                    given:
                      - e: Game / Opened
                        props:
                          lines: [line1, line2]
                          nothing: null
                          blank: ""
                          quoted: "5"
                          row: { id: a, tags: [x, y] }
                          text: Acme AB
            """);

        var formatted = EmFormatter.Format(doc, "short");

        // The Go reference wrote `[line1 line2]`, `<nil>` and nothing at all for the empty
        // string: three values that read back as other values, and that a typed prop now refuses.
        formatted.Should().Contain("              blank: \"\"\n")
            .And.Contain("              lines: [line1, line2]\n")
            .And.Contain("              nothing: null\n")
            .And.Contain("              quoted: \"5\"\n")
            .And.Contain("              row: { id: a, tags: [x, y] }\n")
            .And.Contain("              text: Acme AB\n");
        var again = EmAst.Parse(formatted).SubDocs[0].Slices[0].Tests[0].Given[0].Props;
        again.Single(p => p.Key == "lines").Value.Should().BeOfType<EmListValue>().Which.Items.Should().HaveCount(2);
        again.Single(p => p.Key == "nothing").Value.Should().BeOfType<EmScalarValue>().Which.IsNull.Should().BeTrue();
        again.Single(p => p.Key == "quoted").Value.Should().BeOfType<EmScalarValue>().Which.IsQuoted.Should().BeTrue();
        again.Single(p => p.Key == "row").Value.Should().BeOfType<EmMapValue>().Which.Entries.Should().HaveCount(2);
        EmFormatter.Format(EmAst.Parse(formatted), "short").Should().Be(formatted);
    }
}
