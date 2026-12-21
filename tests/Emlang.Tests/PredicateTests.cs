using System.Runtime.CompilerServices;
using AwesomeAssertions;
using Emlang.Predicates;
using Xunit;

namespace Emlang.Tests;

/// <summary>
/// The predicate language (emlang-dialect.md, "The predicate language"): the parser, the
/// printer, the type checker and what the language refuses. The scope of the checker tests is
/// the state of <c>fixtures/corpus-blindbudet.em.yaml</c>.
/// </summary>
public class PredicateTests
{
    private static readonly PredicateScope Game = EmParser.Parse(Fixture("corpus-blindbudet.em.yaml")).ScopeOf("Game");

    private static string Fixture(string name, [CallerFilePath] string source = "") =>
        File.ReadAllText(Path.Combine(Path.GetDirectoryName(source)!, "fixtures", name));

    private static Predicate Parse(string text)
    {
        var predicate = PredicateParser.Parse(text, out var issue);
        issue.Should().BeNull();
        return predicate!;
    }

    private static PredicateIssue Stopped(string text)
    {
        PredicateParser.Parse(text, out var issue).Should().BeNull();
        return issue!;
    }

    private static (Predicate Typed, IReadOnlyList<PredicateIssue> Issues) Check(string text)
    {
        var typed = PredicateChecker.Check(Parse(text), Game, out var issues);
        return (typed, issues);
    }

    // --- the parser and the printer ---------------------------------------------------------

    [Theory]
    [InlineData("l.resolved")]
    [InlineData("not l.resolved")]
    [InlineData("a and b or c")]
    [InlineData("a or b and c")]
    [InlineData("(a or b) and c")]
    [InlineData("a implies b implies c")]
    [InlineData("(a implies b) implies c")]
    [InlineData("a and b implies c or d")]
    [InlineData("not (a and b)")]
    [InlineData("all x in xs, x.ok")]
    [InlineData("any (k, v) in m where v > 0, k == id")]
    [InlineData("all (_, v) in m, v >= 0")]
    [InlineData("all l at i in lots where i < current, l.resolved")]
    [InlineData("(all x in xs, x.ok) and ready")]
    [InlineData("ready and all x in xs, x.ok or x.skipped")]
    [InlineData("all x in xs, all y in ys, x == y")]
    [InlineData("all x in xs where (any y in ys, y == x), x.ok")]
    [InlineData("ready implies all x in xs, x.ok")]
    [InlineData("(all x in xs, x.ok) implies ready")]
    [InlineData("not (all x in xs, x.ok) and ready")]
    [InlineData("count(xs) == 1")]
    [InlineData("count(x in xs where x.ok and x.seen) > 0")]
    [InlineData("x in xs")]
    [InlineData("x not in xs")]
    [InlineData("t is set")]
    [InlineData("t is none")]
    [InlineData("xs is empty")]
    [InlineData("total(p.id) >= total(q.id)")]
    [InlineData("replays(i, p)")]
    [InlineData("name == \"Åsa\"")]
    [InlineData("v == -10 or v == 0")]
    [InlineData("price == 0.5")]
    [InlineData("(a == b) == true")]
    [InlineData("x.y.z != w")]
    public void A_predicate_is_written_back_as_it_was_read(string text) =>
        Parse(text).ToString().Should().Be(text);

    [Fact]
    public void A_chain_of_comparisons_is_the_conjunction_of_its_links()
    {
        var chain = Parse("0 <= currentLotIndex < count(lots)");

        chain.ToString().Should().Be("0 <= currentLotIndex and currentLotIndex < count(lots)");
        chain.Should().BeOfType<AndPredicate>().Which.Right.Should().BeOfType<ComparePredicate>()
            .Which.Operator.Should().Be(Comparison.Less);
    }

    [Fact]
    public void A_quantifiers_body_runs_to_the_end_of_the_predicate_or_of_its_parenthesis()
    {
        Parse("a and all x in xs, p or q").Should().BeOfType<AndPredicate>()
            .Which.Right.Should().BeOfType<QuantifiedPredicate>().Which.Body.Should().BeOfType<OrPredicate>();
        Parse("(all x in xs, p) or q").Should().BeOfType<OrPredicate>()
            .Which.Left.Should().BeOfType<QuantifiedPredicate>().Which.Body.Should().BeOfType<TermPredicate>();
    }

    [Fact]
    public void Implies_binds_loosest_and_to_the_right_and_not_binds_one_comparison()
    {
        var implies = Parse("a and b implies c implies d").Should().BeOfType<ImpliesPredicate>().Subject;
        implies.Premise.Should().BeOfType<AndPredicate>();
        implies.Conclusion.Should().BeOfType<ImpliesPredicate>();

        Parse("not a == b and c").Should().BeOfType<AndPredicate>()
            .Which.Left.Should().BeOfType<NotPredicate>().Which.Operand.Should().BeOfType<ComparePredicate>();
    }

    [Fact]
    public void The_binders_are_an_element_with_an_optional_position_and_a_map_entry()
    {
        ((QuantifiedPredicate)Parse("all l at i in lots, l.resolved")).Binder.Should().Be(new ElementBinder("l", "i"));
        ((QuantifiedPredicate)Parse("any (k, _) in bids, k == id")).Binder.Should().Be(new EntryBinder("k", null));
        ((QuantifiedPredicate)Parse("any (k, _) in bids, k == id")).Quantifier.Should().Be(Quantifier.Any);
    }

    [Fact]
    public void A_parenthesized_predicate_standing_alone_is_that_predicate() =>
        Parse("(p.id in winners) implies (all q in players, q.ok)").Should().BeOfType<ImpliesPredicate>()
            .Which.Premise.Should().BeOfType<MemberPredicate>();

    // --- what is not in the grammar ------------------------------------------------------------

    [Theory]
    [InlineData("all x in xs x.ok", "a comma is expected before the body of the quantifier (`all x in xs, ...`), not `x`")]
    [InlineData("a && b", "`&&` is written `and`")]
    [InlineData("a || b", "`||` is written `or`")]
    [InlineData("!a", "`!` is written `not`")]
    [InlineData("a = b", "`=` is not a comparison: equality is written `==`")]
    [InlineData("a => b", "`=>` is written `implies`")]
    [InlineData("a -> b", "`->` is written `implies`")]
    [InlineData("a <> b", "`<>` is written `!=`")]
    [InlineData("forall x in xs, x.ok", "`forall` is written `all`: the quantifiers are `all` and `any`")]
    [InlineData("exists x in xs, x.ok", "`exists` is written `any`: the quantifiers are `all` and `any`")]
    [InlineData("if a then b", "`if ... then ...` is written `... implies ...`")]
    [InlineData("x is not none", "`is not ...` is not in the grammar: `is set` is the opposite of `is none`, and `not (t is empty)` of `is empty`")]
    [InlineData("x is big", "`is` is followed by `set`, `none` or `empty`, not `big`; equality is written `==`")]
    [InlineData("all x in xs where all y in ys, y.ok, x.ok", "a quantifier inside a `where` is written in parentheses: its body would run past the comma that ends the `where`")]
    [InlineData("a b", "`b` follows a complete predicate; `and`, `or` or `implies` is expected between two")]
    [InlineData("a, b", "a comma stands only between a quantifier and its body, between the two names of a map binder and between arguments; nothing here takes one")]
    [InlineData("(a", "`)` is expected to close the parenthesis, not the end of the predicate")]
    [InlineData("a)", "`)` closes nothing")]
    [InlineData("'x' == y", "a string is written in double quotes")]
    [InlineData("\"abc == y", "a quoted string is not closed")]
    [InlineData("all in xs, p", "`in` is a reserved word and cannot be the bound name of a quantifier")]
    [InlineData("all _ in xs, p", "`_` ignores the key or the value of a map entry; an element is given a name")]
    [InlineData("all (k v) in m, p", "a map binder is `(key, value)`; `v` stands where the comma is expected")]
    [InlineData("all x of xs, p", "`in` and the collection are expected after the binder of `all`, not `of`")]
    [InlineData("x ==", "a term is expected (a name, a literal, `count(...)` or a parenthesis), not the end of the predicate")]
    [InlineData("count xs > 0", "`count` is followed by `(`: `count(t)` or `count(x in t where ...)`")]
    [InlineData("count(x in xs) > 0", "`count(x in t where ...)` needs its `where`; without a condition it is `count(t)`. Found `)`")]
    [InlineData("x.f(y)", "a call stands at the head of a path only: `f(x).field`, never `x.f(...)`; a derived prop is a function of the state")]
    [InlineData("a and or b", "`or` is a reserved word and stands where a term is expected")]
    [InlineData("all x in xs: x.ok", "`:` is not in the predicate language: the body of a quantifier follows a comma (`all x in xs, ...`), because a colon and a space end a plain YAML scalar")]
    public void What_is_not_in_the_grammar_is_told_how_it_is_written(string text, string message)
    {
        var issue = Stopped(text);

        issue.Kind.Should().Be(PredicateIssueKind.Malformed);
        issue.Message.Should().Be(message);
    }

    [Fact]
    public void An_issue_says_where_in_the_text_it_is()
    {
        Stopped("a && b").Offset.Should().Be(2);
        Stopped("all x in xs x.ok").Offset.Should().Be(12);
    }

    // --- what the language refuses, with the reason --------------------------------------------

    [Theory]
    [InlineData("lots[currentLotIndex].resolved", "`lots[...]`: " + PredicateParser.IndexingRefused)]
    [InlineData("all l in lots, l.profits[p] == 0", "`profits[...]`: " + PredicateParser.IndexingRefused)]
    [InlineData("a + b == c", "`+`: " + PredicateParser.ArithmeticRefused)]
    [InlineData("a * 2 > b", "`*`: " + PredicateParser.ArithmeticRefused)]
    [InlineData("x - 1 == y", "`-`: " + PredicateParser.ArithmeticRefused)]
    [InlineData("x -1 == y", "`-`: " + PredicateParser.ArithmeticRefused)]
    [InlineData("x / y > 0", "`/`: " + PredicateParser.ArithmeticRefused)]
    [InlineData("x == null", PredicateParser.NullRefused)]
    [InlineData("x is null", PredicateParser.NullRefused)]
    [InlineData("let t = count(xs)", PredicateParser.LetRefused)]
    public void The_parser_refuses_indexing_arithmetic_null_and_let_with_the_reason(string text, string message)
    {
        var issue = Stopped(text);

        issue.Kind.Should().Be(PredicateIssueKind.Refused);
        issue.Message.Should().Be(message);
    }

    [Theory]
    [InlineData("sum(lots) > 0", "`sum(...)`: " + PredicateChecker.AggregateRefused)]
    [InlineData("all p in players, max(p.playerId) >= 0", "`max(...)`: " + PredicateChecker.AggregateRefused)]
    [InlineData("all l in lots, l.trueWorth == l.lot.trueWorth",
        "`l.trueWorth == l.lot.trueWorth`: `l.trueWorth` is an optional (`decimal?`); " + PredicateChecker.OptionalRefused)]
    [InlineData("currentLotIndex < now", "`now`: " + PredicateChecker.ContextRefused)]
    [InlineData("phase == previous", "`previous`: " + PredicateChecker.PastRefused)]
    [InlineData("before.players is empty", "`before` " + PredicateChecker.LawRootRefused)]
    [InlineData("count(after.players) == count(players)", "`after` " + PredicateChecker.LawRootRefused)]
    public void The_checker_refuses_aggregates_the_past_the_context_and_an_optional_compared_with_a_value(string text, string message)
    {
        var issue = Check(text).Issues.Should().ContainSingle().Subject;

        issue.Kind.Should().Be(PredicateIssueKind.Refused);
        issue.Message.Should().Be(message);
    }

    // --- typing -------------------------------------------------------------------------------

    [Fact]
    public void A_checked_tree_has_every_term_typed_and_every_name_resolved()
    {
        var (typed, issues) = Check("all l in lots, all (p, _) in l.bids, any q in players, q.playerId == p");

        issues.Should().BeEmpty();
        var lots = typed.Should().BeOfType<QuantifiedPredicate>().Subject;
        lots.Over.Should().Be(CollectionKind.List);
        lots.In.Should().BeOfType<NameTerm>().Which.Kind.Should().Be(NameKind.Prop);
        lots.In.Type!.ToString().Should().Be("LotRound[]");

        var bids = lots.Body.Should().BeOfType<QuantifiedPredicate>().Subject;
        bids.Over.Should().Be(CollectionKind.Map);
        bids.Binder.Should().Be(new EntryBinder("p", null));
        bids.In.Should().BeOfType<FieldTerm>().Which.Of.Should().BeOfType<NameTerm>().Which.Kind.Should().Be(NameKind.Variable);
        bids.In.Type!.ToString().Should().Be("map<Guid, decimal (0..)>");

        var players = bids.Body.Should().BeOfType<QuantifiedPredicate>().Subject;
        players.Quantifier.Should().Be(Quantifier.Any);
        var equal = players.Body.Should().BeOfType<ComparePredicate>().Subject;
        equal.Left.Type.Should().Be(new EmScalarType(EmScalar.Guid));
        equal.Right.Should().BeOfType<NameTerm>().Which.Kind.Should().Be(NameKind.Variable);
        equal.Right.Type.Should().Be(new EmScalarType(EmScalar.Guid));
    }

    [Theory]
    [InlineData("phase == started")]
    [InlineData("started == phase")]
    [InlineData("phase != ended")]
    public void An_enum_case_is_typed_by_the_other_side_of_its_comparison(string text)
    {
        var (typed, issues) = Check(text);

        issues.Should().BeEmpty();
        var compare = (ComparePredicate)typed;
        new[] { compare.Left, compare.Right }.OfType<EnumCaseTerm>().Should().ContainSingle()
            .Which.Should().BeEquivalentTo(new { Enum = "AuctionPhase", Type = new EmEnumType("AuctionPhase") });
    }

    [Fact]
    public void A_quantifier_over_an_optional_ranges_over_none_or_one()
    {
        var (typed, issues) = Check("all l in lots, all price in l.pricePaid, price <= l.lot.trueWorth");

        issues.Should().BeEmpty();
        var optional = ((QuantifiedPredicate)typed).Body.Should().BeOfType<QuantifiedPredicate>().Subject;
        optional.Over.Should().Be(CollectionKind.Optional);
        ((ComparePredicate)optional.Body).Left.Type.Should().Be(new EmScalarType(EmScalar.Decimal));
    }

    [Fact]
    public void Numbers_are_mixed_freely_and_a_range_is_no_part_of_a_type()
    {
        Check("all l in lots, all (_, v) in l.profits, 0 <= v <= 100").Issues.Should().BeEmpty();
        Check("all l in lots, all (_, b) in l.bids, b > currentLotIndex").Issues.Should().BeEmpty();
        Check("all l in lots, all (_, b) in l.bids, b >= 0.5").Issues.Should().BeEmpty();
    }

    [Fact]
    public void The_props_and_the_derived_props_a_predicate_reads_are_its_free_names()
    {
        var typed = Check("all p in players, (p.playerId in winnerIds) implies (all q in players, totalScore(p.playerId) >= totalScore(q.playerId))").Typed;

        PredicateWalk.Props(typed).Should().Equal("players", "winnerIds");
        PredicateWalk.Derived(typed).Should().Equal("totalScore");
    }

    [Theory]
    [InlineData("lotz is empty", "'lotz' is no prop of 'Game', no derived prop and no bound name")]
    [InlineData("all l in lots, l.resolvd", "record 'LotRound' has no field 'resolvd' (lot, bids, trueWorth, winnerIds, pricePaid, profits, resolved)")]
    [InlineData("currentLotIndex", "`currentLotIndex` is `int`; a term that stands as a predicate is a `bool`")]
    [InlineData("gameId == packId", "`gameId == packId` compares `Guid` with `string`: both sides of a comparison are of one type")]
    [InlineData("gameId < joinCode", "`gameId < joinCode` orders `Guid` values: the four orders are for numbers, `DateTimeOffset` and `DateOnly`")]
    [InlineData("players == players", "`players == players` compares `Player[]` values: `==` and `!=` compare scalars and enum cases; say what must hold of the fields or of the elements")]
    [InlineData("phase == finished", "'finished' is no case of AuctionPhase (lobby, started, ended), and no prop, derived prop or bound name")]
    [InlineData("started", "'started' is a case of AuctionPhase and stands where nothing types it: an enum case is typed by the other side of its comparison (`phase == started`) or by the collection of its `in`")]
    [InlineData("all p in players, all p in players, p.isHost", "'p' is bound twice: an inner binder takes another name")]
    [InlineData("all players in lots, players.resolved", "the bound name 'players' hides the prop of the same name: a binder takes a name of its own")]
    [InlineData("all (k, v) in players, v.isHost", "`(k, v)` enters a map; `players` is `Player[]` and binds one name: `all x in players, ...`")]
    [InlineData("all l in lots, all b in l.bids, b > 0", "`l.bids` is a map (`map<Guid, decimal (0..)>`) and is entered with a key and a value: `all (k, v) in l.bids, ...`")]
    [InlineData("all l in lots, all w at i in l.trueWorth, w > 0", "`at` binds the position in a list; `l.trueWorth` is an optional (`decimal?`)")]
    [InlineData("all x in currentLotIndex, x > 0", "a quantifier ranges over a list, an optional or a map; `currentLotIndex` is `int`")]
    [InlineData("hostPlayerId in gameId", "`in` asks a list for an element or a map for a key; `gameId` is `Guid`")]
    [InlineData("packId in winnerIds", "`packId` is `string`, and the elements of `winnerIds` are `Guid`")]
    [InlineData("all l in lots, packId in l.bids", "`packId` is `string`, and the keys of `l.bids` are `Guid`")]
    [InlineData("all l in lots, hostPlayerId in l.trueWorth", "`in` asks a list for an element or a map for a key; `l.trueWorth` is an optional (`decimal?`): enter it with a quantifier (`any v in l.trueWorth, v == ...`)")]
    [InlineData("players is set", "`is set` asks an optional; `players` is `Player[]` and is asked `is empty`")]
    [InlineData("gameId is none", "`is none` asks an optional; `gameId` is `Guid`, which always has a value")]
    [InlineData("all l in lots, l.trueWorth is empty", "`is empty` asks a list or a map; `l.trueWorth` is an optional (`decimal?`) and is asked `is none`")]
    [InlineData("count(gameId) == 1", "`count` counts the elements of a list or the entries of a map; `gameId` is `Guid`")]
    [InlineData("count(l in gameId where l.resolved) == 1", "`count(x in t where ...)` counts the elements of a list; `gameId` is `Guid`")]
    [InlineData("totalScore >= 0", "derived prop 'totalScore' takes 1 argument (`Guid -> int`) and is written `totalScore(...)`")]
    [InlineData("totalScore(gameId, joinCode) >= 0", "derived prop 'totalScore' takes 1 argument (`Guid -> int`), and 2 are given")]
    [InlineData("totalScore(packId) >= 0", "argument 1 of 'totalScore' is `string`, and `Guid` is declared (`Guid -> int`)")]
    [InlineData("score(gameId) >= 0", "'score' is no derived prop of 'Game': the only functions a predicate may call are the ones declared under `derived:`")]
    [InlineData("players(gameId)", "'players' is not a function: only a derived prop takes arguments")]
    [InlineData("all l in lots, l.lot.trueWorth.amount > 0", "`l.lot.trueWorth` is `decimal`, not a record: it has no field 'amount'")]
    [InlineData("players.name == \"x\"", "`players` is `Player[]` and has no field 'name': enter it with a quantifier, or count it")]
    [InlineData("all l in lots, l.trueWorth.amount > 0", "`l.trueWorth` is an optional (`decimal?`) and has no field to read: there is no null. Enter it with a quantifier (`all v in l.trueWorth, v.amount ...`) or ask it `is set`")]
    public void What_does_not_type_is_told_why(string text, string message)
    {
        var issue = Check(text).Issues.Should().ContainSingle().Subject;

        issue.Kind.Should().Be(PredicateIssueKind.Type);
        issue.Message.Should().Be(message);
    }

    [Fact]
    public void A_prop_whose_type_could_not_be_read_is_reported_once_and_where_it_is_declared()
    {
        // `phase` is declared and its annotation is not in the grammar: the type rule says so
        // at the prop, and a predicate that reads it is not blamed for it a second time.
        var scope = new PredicateScope(
            EmTypes.None,
            new Dictionary<string, EmType?> { ["phase"] = null, ["count"] = new EmScalarType(EmScalar.Int) },
            new Dictionary<string, EmSignature?> { ["total"] = null });

        PredicateChecker.Check(Parse("phase == started and total(phase) >= 0 and phase.x is set"), scope, out var issues);

        issues.Should().BeEmpty();
    }

    // --- the four-root hook: a decision law is the same tree with named roots ------------------

    [Fact]
    public void A_predicate_over_before_command_events_and_after_is_checked_by_the_same_checker()
    {
        var types = new EmTypes(
            [],
            [
                new EmRecord("Invoice", [Field("totalAmount", new EmScalarType(EmScalar.Decimal)), Field("version", new EmScalarType(EmScalar.Int))], 0, 0),
                new EmRecord("VoidInvoice", [Field("expectedVersion", new EmScalarType(EmScalar.Int))], 0, 0),
                new EmRecord("LiabilityReversed", [Field("amount", new EmScalarType(EmScalar.Decimal))], 0, 0),
                new EmRecord("Events", [Field("LiabilityReversed", new EmListType(new EmRecordType("LiabilityReversed")))], 0, 0),
            ]);
        var law = new PredicateScope(
            types,
            new Dictionary<string, EmType?>(),
            new Dictionary<string, EmSignature?>(),
            new Dictionary<string, EmType?>
            {
                ["before"] = new EmRecordType("Invoice"),
                ["command"] = new EmRecordType("VoidInvoice"),
                ["events"] = new EmRecordType("Events"),
                ["after"] = new EmRecordType("Invoice"),
            });

        var typed = PredicateChecker.Check(
            Parse("count(events.LiabilityReversed) == 1 and (all e in events.LiabilityReversed, e.amount == before.totalAmount and e.amount > 0) and command.expectedVersion == before.version"),
            law, out var issues);

        issues.Should().BeEmpty();
        PredicateWalk.Terms(typed).OfType<NameTerm>().Where(n => n.Kind == NameKind.Root).Select(n => n.Name).Distinct()
            .Should().Equal("events", "before", "command");
        // The same words are refused where no law gives them: an invariant reads one state.
        PredicateChecker.Check(Parse("before.version == 1"), Game, out var refused);
        refused.Should().ContainSingle().Which.Kind.Should().Be(PredicateIssueKind.Refused);
    }

    private static EmField Field(string name, EmType type) => new(name, type.ToString()) { Type = type };
}
