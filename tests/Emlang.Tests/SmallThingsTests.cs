using AwesomeAssertions;
using Emlang.Linting;
using Emlang.Predicates;
using Xunit;

namespace Emlang.Tests;

/// <summary>
/// The small things the builders of an application left in their "library notes" (kvissig.se,
/// results K7 section 12, K9 sections 3 and 9): the text of a predicate on one line; two
/// names that would be one generated member; an enum case as the default of a record field;
/// a default on the `phase` prop; a derived prop that names its parameters.
/// </summary>
public class SmallThingsTests
{
    private static string Yaml(string text) => text.ReplaceLineEndings("\n");

    private static IReadOnlyList<LintIssue> Lint(string yaml) => Linter.Lint(EmAst.Parse(yaml));

    /// <summary>One decision model with what each test changes: a record, a state prop with a
    /// default, a derived prop, two invariants.</summary>
    private static readonly string Model = Yaml("""
        types:
          Phase: lobby | started
          Player: { playerId: Guid, name: string }
        slices:
          Decision Model:
            steps:
              - s: Game
                props:
                  gameId: Guid
                  phase: Phase
                  players: Player[]
                  round: int = -1
                derived:
                  totalScore: Guid -> int
                invariants:
                  a total is never negative:
                    holds: all p in players, totalScore(p.playerId) >= 0
                  the round is counted from minus one:
                    holds: round >= -1
        """);

    /// <summary><see cref="Model"/> with one fragment replaced; fails when the fragment is not there.</summary>
    private static string Changed(string old, string @new)
    {
        Model.Should().Contain(old);
        return Model.Replace(old, @new);
    }

    private const string Total = "            holds: all p in players, totalScore(p.playerId) >= 0\n";
    private const string Signature = "          totalScore: Guid -> int\n";

    [Fact]
    public void The_document_lints_clean() => Lint(Model).Should().BeEmpty();

    // --- the text of a predicate (K7, 12.6) ---------------------------------------------------------

    [Theory]
    [InlineData("a and b", "a and b")]
    [InlineData("  a   and\n      b  ", "a and b")]
    [InlineData("all p in players,\n\t  p.name == \"a  b\"", "all p in players, p.name == \"a  b\"")]
    [InlineData("p.name == \"say \\\"hi  there\\\"\"   or   q", "p.name == \"say \\\"hi  there\\\"\" or q")]
    [InlineData("", "")]
    public void On_one_line_every_run_of_white_space_outside_a_quoted_string_is_one_space(string written, string line) =>
        PredicateText.OneLine(written).Should().Be(line);

    [Fact]
    public void The_text_of_a_holds_is_on_one_line_whatever_YAML_made_of_it()
    {
        // A block scalar keeps its line ends and its indentation; a folded plain scalar would
        // keep neither. Either way the model holds the sentence its author wrote.
        var written = Changed(Total,
            "            holds: |\n              all p in players,\n                  totalScore(p.playerId)   >=   0\n                  or p.name == \"a  b\"\n");

        Lint(written).Should().BeEmpty();
        var holds = EmParser.Parse(written).Model("Game")!.Invariants[0].Holds.Single();
        holds.Text.Should().Be("all p in players, totalScore(p.playerId) >= 0 or p.name == \"a  b\"");
        // The offsets of the tree are offsets into that text.
        holds.Predicate.Should().BeOfType<QuantifiedPredicate>().Which.Body.Offset.Should().Be(holds.Text.IndexOf("totalScore", StringComparison.Ordinal));

        // And where a predicate is refused, the message shows the place in that line.
        var refused = Changed(Total, "            holds: |\n              all p in players,\n                  totalScore(p.playerId)   =   0\n");
        Lint(refused).Where(i => i.Rule == "em-invariant-malformed").Should().ContainSingle().Which.Message.Should().Be(
            "invariant \"a total is never negative\" of 'Game': `=` is not a comparison: equality is written `==` (at `= 0`)");
    }

    // --- names that would be one generated member (K7, 12.6) -------------------------------------------

    [Fact]
    public void A_name_is_its_letters_and_digits_whatever_its_case()
    {
        EmNames.NameKey("The deck is full.").Should().Be("thedeckisfull");
        EmNames.NameKey("the  deck: is FULL").Should().Be(EmNames.NameKey("The deck is full."));
        EmNames.NameKey("totalScore").Should().Be(EmNames.NameKey("TotalScore"));
        EmNames.NameKey("round 2").Should().NotBe(EmNames.NameKey("round 3"));
    }

    [Fact]
    public void Two_sentences_that_would_be_one_generated_member_are_an_error()
    {
        var twice = Model + "\n          A total is  never negative!:\n            holds: round >= -1\n";

        Lint(twice).Should().ContainSingle().Which.Should().BeEquivalentTo(new
        {
            Rule = "em-invariant-malformed",
            Severity = LintSeverity.Error,
            Line = 20,
            Message = "invariant \"A total is  never negative!\" of 'Game' and \"a total is never negative\" (line 16) are one name: a sentence is named by its letters and digits, these two differ only in case, spacing or punctuation, and a generator would give both one member name",
        });
    }

    [Fact]
    public void Two_derived_props_and_a_derived_prop_and_a_prop_that_differ_only_in_case_are_an_error()
    {
        Lint(Changed(Signature, Signature + "          TotalScore: Guid -> int\n")).Select(i => (i.Rule, i.Message)).Should().Contain(
            ("em-invariant-malformed", "derived prop 'TotalScore' of 'Game' and the derived prop 'totalScore' differ only in case: a generator would give both one member name"));

        Lint(Changed(Signature, Signature + "          GameId: Guid\n")).Select(i => (i.Rule, i.Message)).Should().Contain(
            ("em-invariant-malformed", "derived prop 'GameId' of 'Game' and the prop 'gameId' differ only in case: a generator would give both one member name"));
    }

    // --- an enum case as the default of a record field (K9, finding 2) ------------------------------

    private const string OneLineRecord = "  Player: { playerId: Guid, name: string }\n";

    [Theory]
    // The enum declared after the record, and before it: the library threw for both.
    [InlineData("  Player:\n    playerId: Guid\n    name: string\n    colour: Colour = red\n  Colour: red | blue\n")]
    [InlineData("  Colour: red | blue\n  Player:\n    playerId: Guid\n    name: string\n    colour: Colour = red\n")]
    public void A_record_field_may_default_to_a_case_of_an_enum(string types)
    {
        var text = Changed(OneLineRecord, types);

        Lint(text).Should().BeEmpty();
        var colour = EmParser.Parse(text).Types.Record("Player")!.Find("colour")!;
        colour.Type.Should().Be(new EmEnumType("Colour"));
        colour.Default.Should().Be(new EmEnumLiteral("red"));
    }

    [Fact]
    public void A_case_the_enum_has_not_is_a_finding_there_and_never_an_exception()
    {
        var text = Changed(OneLineRecord, "  Player:\n    playerId: Guid\n    name: string\n    colour: Colour = green\n  Colour: red | blue\n");

        var lint = FluentActions.Invoking(() => Lint(text)).Should().NotThrow().Subject;
        lint.Should().ContainSingle().Which.Should().BeEquivalentTo(new
        {
            Rule = "em-type-default",
            Severity = LintSeverity.Error,
            Line = 6,
            Message = "field 'colour' of record 'Player': the default `green` is not a value of `Colour`: 'green' is no case of Colour (red, blue)",
        });
        // The model is built all the same: the field is there, with what was written.
        EmParser.Parse(text).Types.Record("Player")!.Find("colour")!.Default.Should().Be(new EmEnumLiteral("green"));
    }

    [Fact]
    public void The_document_that_first_showed_the_crash_lints()
    {
        // K9's reproduction: an enum, a record with a block-style field defaulting to a case,
        // and one view that holds a list of the record.
        var text = Yaml("""
            types:
              Colour: red | blue
              R:
                a: string
                b: Colour = red
            slices:
              Rows:
                - v: Rows
                  props:
                    rs: R[]
            """);

        Lint(text).Select(i => i.Rule).Should().Equal("em-view-prop-untraced");
    }

    // --- a default on the phase prop (K9, finding 3) -------------------------------------------------

    [Fact]
    public void The_phase_prop_of_a_state_element_takes_no_default()
    {
        Lint(Changed("          phase: Phase\n", "          phase: Phase = started\n")).Should().ContainSingle().Which.Should().BeEquivalentTo(new
        {
            Rule = "em-type-default",
            Severity = LintSeverity.Error,
            Line = 10,
            Message = "prop 'phase' of state 'Game' has the default `started`: while the model is absent its `phase` has no value (the position is `absent`, which is no case of `Phase`), and the phase a history starts in is the `enters:` of its first event. Delete the default",
        });
        // Any other state prop may start somewhere else than at its zero value: `round: int = -1`.
        EmParser.Parse(Model).FindState("Game")!.Fields.Single(f => f.Name == "round").Default.Should().Be(new EmNumberLiteral(-1, true));
    }

    [Theory]
    [MemberData(nameof(SliceIsTheTypeOfTheBodyTests.Documents), MemberType = typeof(SliceIsTheTypeOfTheBodyTests))]
    public void No_document_of_the_repository_writes_a_default_on_a_phase_prop(string document)
    {
        var root = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", ".."));
        var em = EmParser.Parse(File.ReadAllText(Path.Combine(root, document)));

        em.Elements.Where(e => e.Kind == 's').SelectMany(e => e.Fields).Where(f => f.Name == "phase" && f.Default is not null).Should().BeEmpty();
    }

    // --- a derived prop that names its parameters (K9, 9.3) ----------------------------------------

    [Fact]
    public void A_derived_prop_may_name_its_parameters_each_after_its_type()
    {
        var named = Changed(Signature, "          totalScore: Guid playerId -> int\n");

        // The predicate still passes its argument by position: `totalScore(p.playerId)`.
        Lint(named).Should().BeEmpty();
        var signature = EmParser.Parse(named).Model("Game")!.Derived.Single().Signature!;
        signature.Names.Should().Equal("playerId");
        signature.Parameters.Should().Equal(new EmScalarType(EmScalar.Guid));
        signature.Result.Should().Be(new EmScalarType(EmScalar.Int));
        signature.ToString().Should().Be("Guid playerId -> int");

        // Without names it is what it was.
        var unnamed = EmParser.Parse(Model).Model("Game")!.Derived.Single().Signature!;
        unnamed.Names.Should().BeNull();
        unnamed.ToString().Should().Be("Guid -> int");
    }

    [Fact]
    public void A_name_stands_after_whatever_the_type_is()
    {
        var signature = EmTypeSyntax.ParseSignature("int (0..) roundIndex, Guid[] playerIds, Phase? was -> bool",
            name => name == "Phase" ? new EmEnumType(name) : new EmUnknownType(name), out var error)!;

        error.Should().BeNull();
        signature.Names.Should().Equal("roundIndex", "playerIds", "was");
        signature.Parameters.Select(p => p.ToString()).Should().Equal("int (0..)", "Guid[]", "Phase?");
        signature.ToString().Should().Be("int (0..) roundIndex, Guid[] playerIds, Phase? was -> bool");
    }

    [Theory]
    [InlineData("Guid playerId, int -> int",
        "derived prop 'totalScore' of 'Game': 1 of its 2 parameters are named: name every parameter (`T1 name1, ..., Tn nameN -> T`) or none (`T1, ..., Tn -> T`)")]
    [InlineData("Guid id, int id -> int", "derived prop 'totalScore' of 'Game': two parameters are named `id`")]
    [InlineData("Guid count -> int", "derived prop 'totalScore' of 'Game': `count` is a reserved word and cannot name a parameter")]
    [InlineData("int total",
        "derived prop 'totalScore' of 'Game': `total` follows the type and no `->` follows it: a derived prop without parameters is its type alone, and one with parameters is `T1 name1, ..., Tn nameN -> T`")]
    public void A_signature_names_all_of_its_parameters_or_none(string signature, string message) =>
        Lint(Changed(Signature, $"          totalScore: {signature}\n")).Where(i => i.Rule == "em-invariant-malformed").Select(i => i.Message)
            .Should().Equal(message);
}
