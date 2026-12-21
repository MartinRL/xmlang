using AwesomeAssertions;
using Emlang.Linting;
using Xunit;

namespace Emlang.Tests;

/// <summary>
/// Typed props (emlang-dialect.md, "Types"): the closed grammar in the parser, the root
/// `types:` section, defaults and ranges, and the seven lint rules, each with the message a
/// reader gets. The grammar is closed on purpose: what step 1 wrote as free text after a type
/// is refused, and the refusal says where the thing goes instead.
/// </summary>
public class TypesTests
{
    private static string Yaml(string text) => text.ReplaceLineEndings("\n");

    private static IReadOnlyList<LintIssue> Lint(string yaml) => Linter.Lint(EmAst.Parse(Yaml(yaml)));

    private static IReadOnlyList<(string Rule, string Message)> Findings(string yaml, string prefix = "em-t") =>
        [.. Lint(yaml).Where(i => i.Rule.StartsWith(prefix, StringComparison.Ordinal)).Select(i => (i.Rule, i.Message))];

    /// <summary>What a Name means in the grammar tests: two enums, two records, the rest unknown.</summary>
    private static EmType Resolve(string name) => name switch
    {
        "Direction" or "AuctionPhase" => new EmEnumType(name),
        "Player" or "Lot" => new EmRecordType(name),
        _ => new EmUnknownType(name),
    };

    // --- the grammar -----------------------------------------------------------------------

    [Theory]
    [InlineData("Guid", "Guid", null)]
    [InlineData("int (4..21)", "int (4..21)", null)]
    [InlineData("decimal (0..)", "decimal (0..)", null)]
    [InlineData("int (..100)", "int (..100)", null)]
    [InlineData("decimal (-0.5..0.5)", "decimal (-0.5..0.5)", null)]
    [InlineData("int(0..9)", "int (0..9)", null)]
    [InlineData("string?", "string?", null)]
    [InlineData("Guid[]", "Guid[]", null)]
    [InlineData("byte (0..100)?", "byte (0..100)?", null)]
    [InlineData("Player[]", "Player[]", null)]
    [InlineData("Direction?", "Direction?", null)]
    [InlineData("map<Guid, decimal (0..)> = {}", "map<Guid, decimal (0..)>", "{}")]
    [InlineData("map<Direction,int>", "map<Direction, int>", null)]
    [InlineData("int = -1", "int", "-1")]
    [InlineData("decimal? = none", "decimal?", "none")]
    [InlineData("Guid[] = []", "Guid[]", "[]")]
    [InlineData("bool = false", "bool", "false")]
    [InlineData("string = \"\"", "string", "\"\"")]
    [InlineData("Direction = mer", "Direction", "mer")]
    [InlineData("  DateTimeOffset  ", "DateTimeOffset", null)]
    public void A_prop_is_one_annotation_in_the_grammar(string text, string type, string? @default)
    {
        var annotation = EmTypeSyntax.ParseProp(text, Resolve, out var error);

        error.Should().BeNull();
        annotation!.Type.ToString().Should().Be(type);
        annotation.Default?.ToString().Should().Be(@default);
        annotation.IsParam.Should().BeFalse();
    }

    [Fact]
    public void A_type_is_data()
    {
        EmTypeSyntax.ParseProp("int (4..21)?", Resolve, out _)!.Type.Should().Be(
            new EmOptionalType(new EmScalarType(EmScalar.Int, new EmRange(4, 21))));
        EmTypeSyntax.ParseProp("map<Guid, Player>", Resolve, out _)!.Type.Should().Be(
            new EmMapType(new EmScalarType(EmScalar.Guid), new EmRecordType("Player")));
        EmTypeSyntax.ParseProp("Direction[]", Resolve, out _)!.Type.Should().Be(new EmListType(new EmEnumType("Direction")));
        EmTypeSyntax.ParseProp("Score", Resolve, out _)!.Type.Should().Be(new EmUnknownType("Score"));
        EmTypeSyntax.ParseProp("decimal = 0.24", Resolve, out _)!.Default.Should().Be(new EmNumberLiteral(0.24m, false));
    }

    [Fact]
    public void The_param_note_is_the_one_suffix_the_grammar_allows()
    {
        var annotation = EmTypeSyntax.ParseProp("int (1..9) (@param)", Resolve, out var error);

        error.Should().BeNull();
        annotation!.IsParam.Should().BeTrue();
        annotation.Type.ToString().Should().Be("int (1..9)");
    }

    [Theory]
    [InlineData("GamePhase (lobby|started)",
        "`GamePhase (lobby|started)` declares an enum inline: declare it once in the root `types:` section (`GamePhase: lobby | started`) and name it here (`GamePhase`)")]
    [InlineData("byte (0-100)", "`(0-100)` is not a range: a range is written with two dots, `(0..100)`")]
    [InlineData("IReadOnlyList<LotRound>", "`IReadOnlyList<...>` is a C# type: a list is written `T[]`")]
    [InlineData("IReadOnlyDictionary<Guid, int>", "`IReadOnlyDictionary<...>` is a C# type: a map is written `map<K, T>`")]
    [InlineData("Guid[][]", "`[]` adds a second shape: a type has one shape, one level deep (`T`, `T?`, `T[]`, `map<K, T>`); a list of lists or an optional list is written by naming a record")]
    [InlineData("Guid[]?", "`?` adds a second shape: a type has one shape, one level deep (`T`, `T?`, `T[]`, `map<K, T>`); a list of lists or an optional list is written by naming a record")]
    [InlineData("int? (0..9)", "the range `(0..9)` stands after the shape: a range belongs to the scalar, as in `int (0..100)?`")]
    [InlineData("integer", "`integer` is not a scalar (bool, int, byte, decimal, string, Guid, DateTimeOffset, DateOnly) and not a PascalCase name declared in `types:`")]
    [InlineData("string the name the player typed", "`the name the player typed` follows the type: a type is followed by no free text, prose goes in a YAML comment")]
    [InlineData("int (lot index)", "`(lot index)` is not a range `(lo..hi)`: a type is followed by no free text, prose goes in a YAML comment")]
    [InlineData("map<Player, int>", "`Player` is a record and cannot be the key of a map: a key is `Guid`, `string`, `int` or an enum")]
    [InlineData("map<decimal, int>", "`decimal` cannot be the key of a map: a key is `Guid`, `string`, `int` or an enum")]
    [InlineData("map<Guid, int", "expected `>` to close the map at '': a map holds a scalar, an enum or a record, one level deep")]
    [InlineData("map<Guid, int[]>", "expected `>` to close the map at '[]>': a map holds a scalar, an enum or a record, one level deep")]
    [InlineData("int =", "a default is expected after `=`: a number, `true`, `false`, a quoted string, an enum case, `none`, `[]` or `{}`")]
    [InlineData("Guid? = null", "`null` is not a default: the empty optional is written `none`")]
    [InlineData("", "a type is expected and nothing is written")]
    [InlineData("int (@param) (1..9)", "`(@param)` is the last note of a view prop; nothing follows it")]
    public void What_is_not_in_the_grammar_is_refused_and_told_where_it_goes(string text, string message)
    {
        EmTypeSyntax.ParseProp(text, Resolve, out var error).Should().BeNull();

        error.Should().Be(message);
    }

    [Theory]
    [InlineData("int", "", "int")]
    [InlineData("Guid -> int", "Guid", "int")]
    [InlineData("int, Guid -> bool", "int, Guid", "bool")]
    [InlineData("map<Guid, int>, Direction? -> Player[]", "map<Guid, int>, Direction?", "Player[]")]
    public void A_derived_prop_is_a_type_or_parameter_types_and_a_result(string text, string parameters, string result)
    {
        var signature = EmTypeSyntax.ParseSignature(text, Resolve, out var error);

        error.Should().BeNull();
        string.Join(", ", signature!.Parameters).Should().Be(parameters);
        signature.Result.ToString().Should().Be(result);
        signature.ToString().Should().Be(text);
    }

    [Fact]
    public void A_signature_that_is_neither_is_refused() =>
        EmTypeSyntax.ParseSignature("Guid, int", Resolve, out var error).Should().BeNull();

    // --- a document that passes --------------------------------------------------------------

    /// <summary>Every shape of the grammar, the `types:` section, defaults and ranges; the
    /// tests give values of every kind.</summary>
    private const string Typed = """
        types:
          Direction: mer | mindre
          Player: { playerId: Guid, name: string, isHost: bool }
          Round:
            card: Card
            guesses: map<Guid, Direction> = {}
            scores: map<Guid, int (-10..100)> = {}
            answer: Direction? = none
            scored: bool = false
          Card: { text: string, valueA: decimal, valueB: decimal }
        slices:
          Guess:
            steps:
              - c: SubmitGuess
                props:
                  gameId: Guid
                  playerId: Guid
                  direction: Direction
                  difference: int (0..100)
              - e: Game / GuessSubmitted
                props:
                  gameId: Guid
                  playerId: Guid
                  direction: Direction
                  difference: int (0..100)
                  submittedAt: DateTimeOffset
          Roster:
            steps:
              - v: Roster
                props:
                  players: Player[]
                  day: DateOnly
                  note: string?
            tests:
              the roster lists who guessed:
                given:
                  - e: Game / GuessSubmitted
                    props: { gameId: g1, playerId: p1, direction: mer, difference: 40, submittedAt: 2026-12-20T19:00:00Z }
                then:
                  - v: Roster
                    props:
                      players: [martin, { playerId: p2, name: Åsa, isHost: false }]
                      day: 2026-12-20
                      note: null
          Decision Model:
            steps:
              - s: Game
                props:
                  gameId: Guid
                  players: Player[]
                  current: int = -1
                  rounds: Round[]
                  last: Round?
        """;

    [Fact]
    public void A_typed_document_has_no_finding_of_a_type_rule() =>
        Findings(Typed).Should().BeEmpty();

    [Fact]
    public void The_types_section_is_read_into_enums_and_records_in_document_order()
    {
        var types = EmParser.Parse(Yaml(Typed)).Types;

        types.Enums.Select(e => (e.Name, string.Join("|", e.Cases))).Should().Equal(("Direction", "mer|mindre"));
        types.Records.Select(r => r.Name).Should().Equal("Player", "Round", "Card");
        // A record may name a record declared after it: document order carries no meaning.
        types.Record("Round")!.Fields.Select(f => (f.Name, Type: f.Type!.ToString(), Default: f.Default?.ToString())).Should().Equal(
            ("card", "Card", null),
            ("guesses", "map<Guid, Direction>", "{}"),
            ("scores", "map<Guid, int (-10..100)>", "{}"),
            ("answer", "Direction?", "none"),
            ("scored", "bool", "false"));
        types.Record("Round")!.Find("card")!.Type.Should().Be(new EmRecordType("Card"));
        types.Resolve("Direction").Should().Be(new EmEnumType("Direction"));
        types.Resolve("Nothing").Should().Be(new EmUnknownType("Nothing"));
    }

    // --- em-type-malformed --------------------------------------------------------------------

    [Fact]
    public void An_annotation_that_is_not_in_the_grammar_is_malformed_where_it_stands()
    {
        var issue = Lint("""
            slices:
              S:
                - v: Card
                  props:
                    difference: byte (0-100)
            """).Single(i => i.Rule == "em-type-malformed");

        issue.Should().Be(new LintIssue(
            "em-type-malformed",
            "prop 'difference' of view 'Card': `(0-100)` is not a range: a range is written with two dots, `(0..100)`",
            5, 9, LintSeverity.Error));
    }

    [Theory]
    [InlineData("  direction: mer | | mindre\n", "enum 'direction' has an empty case", false)]
    [InlineData("  Direction: mer | | mindre\n", "enum 'Direction' has an empty case: an enum is written `a | b | c`", true)]
    [InlineData("  Direction: mer | mer\n", "enum 'Direction' lists the case 'mer' twice", true)]
    [InlineData("  Direction: mer | none\n", "enum 'Direction': 'none' is a reserved word and cannot be a case", true)]
    [InlineData("  Direction: mer, mindre\n", "enum 'Direction': 'mer, mindre' is not a case name; an enum is written `a | b | c`", true)]
    [InlineData("  Direction: [mer, mindre]\n", "type 'Direction' is neither an enum (`a | b | c`) nor a record (a mapping from field to type)", true)]
    [InlineData("  Guid: a | b\n", "type 'Guid' has the name of a scalar", true)]
    [InlineData("  direction: mer | mindre\n", "type 'direction' is not a PascalCase name", true)]
    [InlineData("  Player:\n    name: string the name\n", "field 'name' of record 'Player': `the name` follows the type: a type is followed by no free text, prose goes in a YAML comment", true)]
    [InlineData("  Player:\n    name: string (@param)\n", "field 'name' of record 'Player': `(@param)` marks a projection argument and belongs on a view prop", true)]
    [InlineData("  Player:\n    name: { first: string }\n", "field 'name' of record 'Player' is a mapping, not a type: a prop in `steps` is one type annotation; a record is declared in the root `types:` section and named here", true)]
    public void The_types_section_is_held_to_its_own_grammar(string entry, string message, bool expected)
    {
        var messages = Findings("types:\n" + entry + "slices:\n  S:\n    - v: Card\n", "em-type-malformed").Select(f => f.Message);

        if (expected)
            messages.Should().Contain(message);
        else
            messages.Should().NotContain(message);
    }

    [Fact]
    public void A_prop_in_steps_that_is_a_list_or_has_no_value_is_no_type() =>
        Findings("slices:\n  S:\n    - v: Card\n      props:\n        tags: [a, b]\n        text:\n", "em-type-malformed")
            .Select(f => f.Message).Should().Equal(
                "prop 'tags' of view 'Card' is a list, not a type: a prop in `steps` is one type annotation; a record is declared in the root `types:` section and named here",
                "prop 'text' of view 'Card' has no type: a prop in `steps` is one type annotation");

    // --- em-type-unknown ----------------------------------------------------------------------

    [Fact]
    public void A_name_that_types_does_not_declare_is_unknown_once_per_prop() =>
        Findings("""
            types:
              Player: { playerId: Guid, team: Team }
            slices:
              S:
                - v: Roster
                  props:
                    players: Player[]
                    scores: map<Guid, Score>
            """).Should().Equal(
            ("em-type-unknown", "field 'team' of record 'Player' names the type 'Team', which `types:` does not declare"),
            ("em-type-unknown", "prop 'scores' of view 'Roster' names the type 'Score', which `types:` does not declare"),
            ("em-type-map-on-wire",
                "prop 'scores' of view 'Roster' is a map (`map<Guid, Score>`): a map belongs to the folded state, and a view stays flat (a list of records that carry the key)"));

    // --- em-type-default ----------------------------------------------------------------------

    [Theory]
    [InlineData("current: int = none", "prop 'current' of state 'Game': the default `none` is not a value of `int`: `none` is the empty optional, and `int` always has a value")]
    [InlineData("current: int = 1.5", "prop 'current' of state 'Game': the default `1.5` is not a value of `int`: `1.5` is not a whole number")]
    [InlineData("current: int (0..9) = -1", "prop 'current' of state 'Game': the default `-1` is not a value of `int (0..9)`: `-1` is outside the range (0..9)")]
    [InlineData("current: byte = 300", "prop 'current' of state 'Game': the default `300` is not a value of `byte`: `300` does not fit a `byte` (0..255)")]
    [InlineData("current: bool = 1", "prop 'current' of state 'Game': the default `1` is not a value of `bool`: it is of another type")]
    [InlineData("current: string = unknown", "prop 'current' of state 'Game': the default `unknown` is not a value of `string`: 'unknown' is a bare word, and only an enum has cases")]
    [InlineData("current: Direction = upp", "prop 'current' of state 'Game': the default `upp` is not a value of `Direction`: 'upp' is no case of Direction (mer, mindre)")]
    [InlineData("current: Direction = 1", "prop 'current' of state 'Game': the default `1` is not a value of `Direction`: a case of Direction is expected (mer, mindre)")]
    [InlineData("current: \"Guid[] = {}\"", "prop 'current' of state 'Game': the default `{}` is not a value of `Guid[]`: the only default of a list is `[]`")]
    [InlineData("current: \"map<Guid, int> = []\"", "prop 'current' of state 'Game': the default `[]` is not a value of `map<Guid, int>`: the only default of a map is `{}`")]
    [InlineData("current: Guid = 0", "prop 'current' of state 'Game': the default `0` is not a value of `Guid`: `Guid` has no literal: a state prop starts at its zero value, and a record field without a default must be given")]
    [InlineData("current: string (1..5)", "prop 'current' of state 'Game': the range (1..5) stands on `string`: a range is for `int`, `byte` and `decimal`")]
    [InlineData("current: int (9..0)", "prop 'current' of state 'Game': the range (9..0) is empty: its lower end is above its upper end")]
    [InlineData("current: int (..)", "prop 'current' of state 'Game': the range (..) has no end and says nothing")]
    [InlineData("current: int (0.5..2)", "prop 'current' of state 'Game': the range (0.5..2) stands on `int` and its ends are not whole numbers")]
    [InlineData("current: byte (0..300)", "prop 'current' of state 'Game': the range (0..300) stands on `byte`, which is within (0..255)")]
    [InlineData("current: Player", "prop 'current' of state 'Game' is a record (`Player`), and the empty state has no value for it: a state prop of a record type is optional (`Player?`)")]
    public void A_default_is_a_value_of_its_type_and_a_range_makes_sense(string prop, string message) =>
        Findings($"types:\n  Direction: mer | mindre\n  Player: {{ name: string }}\nslices:\n  S:\n    - v: Roster\n      props:\n        players: Player[]\n        direction: Direction\n    - s: Game\n      props:\n        {prop}\n")
            .Should().Equal(("em-type-default", message));

    [Theory]
    [InlineData("current: int = -1")]
    [InlineData("current: decimal (0..) = 0.5")]
    [InlineData("current: int? = 5")]
    [InlineData("current: Direction? = none")]
    [InlineData("current: Direction = mindre")]
    [InlineData("current: string = \"\"")]
    [InlineData("current: Player?")]
    public void A_state_prop_starts_at_its_default_or_at_the_zero_of_its_type(string prop) =>
        Findings($"types:\n  Direction: mer | mindre\n  Player: {{ name: string }}\nslices:\n  S:\n    - v: Roster\n      props:\n        players: Player[]\n        direction: Direction\n    - s: Game\n      props:\n        {prop}\n")
            .Should().BeEmpty();

    [Fact]
    public void A_default_means_nothing_on_a_command_an_event_or_a_view() =>
        Findings("slices:\n  S:\n    - c: Go\n      props:\n        count: int = 1\n    - e: Game / Went\n      props:\n        gameId: Guid\n").Should().Equal(
            ("em-type-default",
                "prop 'count' of command 'Go' has a default: a default is written on a state prop or on a record field, and means nothing on a command"));

    // --- em-type-map-on-wire ------------------------------------------------------------------

    [Fact]
    public void A_map_belongs_to_the_folded_state_also_when_a_record_carries_it() =>
        Findings("""
            types:
              Round:
                bids: map<Guid, decimal>
              Deck:
                rounds: Round[]
            slices:
              S:
                - e: Game / Dealt
                  props:
                    gameId: Guid
                    deck: Deck
                - s: Game
                  props:
                    gameId: Guid
                    rounds: Round[]
            """).Should().Equal(
            ("em-type-map-on-wire",
                "prop 'deck' of event 'Dealt' reaches a map through record 'Deck', whose field 'rounds' reaches a map through record 'Round' (field 'bids': `map<Guid, decimal>`): a map belongs to the folded state, and an event stays flat (a list of records that carry the key)"));

    // --- em-type-unused -----------------------------------------------------------------------

    [Fact]
    public void A_declared_type_no_prop_reaches_is_unused()
    {
        var issue = Lint("""
            types:
              Player: { name: string, team: Team }
              Team: red | blue
              Orphan: { x: int }
            slices:
              S:
                - v: Roster
                  props:
                    players: Player[]
            """).Where(i => i.Rule.StartsWith("em-type-", StringComparison.Ordinal)).Should().ContainSingle().Subject;

        // Team is reached through Player; Orphan through nothing.
        issue.Should().Be(new LintIssue(
            "em-type-unused", "type 'Orphan' is declared and no prop reaches it", 4, 3, LintSeverity.Warning));
    }

    [Fact]
    public void A_type_only_a_derived_prop_names_is_reached() =>
        Findings("""
            types:
              Standing: { playerId: Guid, total: int }
            slices:
              Decision Model:
                - s: Game
                  props:
                    gameId: Guid
                  derived:
                    leader: Standing?
            """, "em-type-unused").Should().BeEmpty();

    // --- em-test-value-type and em-test-prop-undeclared -------------------------------------

    /// <summary>One view prop of type <paramref name="type"/> and one projection test that pins
    /// <paramref name="value"/> on it.</summary>
    private static string Pinned(string type, string value) => $"""
        types:
          Direction: mer | mindre
          Player: {"{"} playerId: Guid, name: string {"}"}
        slices:
          S:
            steps:
              - e: Game / Happened
                props:
                  gameId: Guid
              - v: Card
                props:
                  p: {type}
                  players: Player[]
                  direction: Direction
            tests:
              pinned:
                given:
                  - e: Game / Happened
                then:
                  - v: Card
                    props:
                      p: {value}
        """;

    [Theory]
    [InlineData("int", "5")]
    [InlineData("int", "-5")]
    [InlineData("int", "five")]
    [InlineData("int (0..100)", "100")]
    [InlineData("byte", "255")]
    [InlineData("decimal", "0.24")]
    [InlineData("decimal", "12500")]
    [InlineData("bool", "true")]
    [InlineData("bool", "isReady")]
    [InlineData("string", "Acme AB")]
    [InlineData("string", "5")]
    [InlineData("string", "\"\"")]
    [InlineData("string?", "null")]
    [InlineData("Direction", "mer")]
    [InlineData("Direction?", "null")]
    [InlineData("Direction?", "mindre")]
    [InlineData("Guid", "g1")]
    [InlineData("Guid", "minted")]
    [InlineData("Guid", "550e8400-e29b-41d4-a716-446655440000")]
    [InlineData("DateOnly", "2026-10-01")]
    [InlineData("DateOnly", "today")]
    [InlineData("DateTimeOffset", "2026-09-01T09:00:00Z")]
    [InlineData("DateTimeOffset", "2026-09-01T09:00:00+02:00")]
    [InlineData("\"Guid[]\"", "[a, b]")]
    [InlineData("\"Guid[]\"", "[]")]
    [InlineData("\"Guid[]\"", "theIds")]
    [InlineData("\"Direction[]\"", "[mer, mindre, mer]")]
    [InlineData("Player", "martin")]
    [InlineData("Player", "{ playerId: p1, name: Martin }")]
    [InlineData("Player?", "null")]
    [InlineData("\"Player[]\"", "[martin, { playerId: p2, name: Åsa }]")]
    [InlineData("Score", "anything")]
    public void A_value_of_the_declared_type_or_a_bare_word_that_names_a_fixture_is_accepted(string type, string value) =>
        Findings(Pinned(type, value), "em-test-").Should().BeEmpty();

    [Theory]
    [InlineData("int", "5.5", "`5.5` is not a whole number")]
    [InlineData("int", "true", "`true` is neither a number nor the name of a fixture")]
    [InlineData("int", "\"5\"", "the quoted string \"5\" is neither a number nor the name of a fixture")]
    [InlineData("int", "9999999999", "`9999999999` does not fit an `int`")]
    [InlineData("int", "null", "`null` is not a value of it: only an optional (`int?`) can be none")]
    [InlineData("int (0..100)", "101", "`101` is outside the range (0..100), which is a law on an event, a state or a view")]
    [InlineData("byte", "256", "`256` does not fit a `byte` (0..255)")]
    [InlineData("int", "[1, 2]", "a list is not a value of it")]
    [InlineData("int", "{ a: 1 }", "a mapping is not a value of it")]
    [InlineData("bool", "1", "`1` is neither `true`, `false` nor the name of a fixture")]
    [InlineData("Direction", "upp", "'upp' is no case of Direction (mer, mindre)")]
    [InlineData("Direction", "theDirection", "'theDirection' is no case of Direction (mer, mindre)")]
    [InlineData("Guid", "5", "`5` is neither a Guid nor the name of a fixture")]
    [InlineData("Guid", "not a name", "`not a name` is neither a Guid nor the name of a fixture")]
    [InlineData("Guid", "true", "`true` is neither a Guid nor the name of a fixture")]
    [InlineData("DateOnly", "2026-13-01", "`2026-13-01` is neither a date (`yyyy-MM-dd`) nor the name of a fixture")]
    [InlineData("DateTimeOffset", "2026-09-01", "`2026-09-01` is neither a date and time with its offset (`2026-09-01T09:00:00Z`) nor the name of a fixture")]
    [InlineData("\"Guid[]\"", "[a, 5]", "item 2: `5` is neither a Guid nor the name of a fixture")]
    [InlineData("\"Guid[]\"", "5", "`5` is neither a list nor the name of a fixture")]
    [InlineData("\"Direction[]\"", "[mer, upp]", "item 2: 'upp' is no case of Direction (mer, mindre)")]
    [InlineData("Player", "5", "`5` is neither a record nor the name of a fixture")]
    [InlineData("Player", "{ playerId: p1, nick: M }", "record 'Player' has no field 'nick' (playerId, name)")]
    [InlineData("Player", "{ playerId: 7 }", "field 'playerId' is `Guid`, and `7` is neither a Guid nor the name of a fixture")]
    [InlineData("\"Player[]\"", "[martin, { playerId: 7 }]", "item 2: an element is `Player`, and field 'playerId' is `Guid`, and `7` is neither a Guid nor the name of a fixture")]
    public void A_literal_that_is_not_a_value_of_the_declared_type_is_an_error(string type, string value, string problem) =>
        Findings(Pinned(type, value), "em-test-").Should().Equal(
            ("em-test-value-type", $"test \"pinned\": prop 'p' of view 'Card' is `{type.Trim('"')}`, and {problem}"));

    [Fact]
    public void A_range_is_a_domain_on_a_command_and_a_law_on_an_event()
    {
        // A value outside the range can arrive in a command: the body answers with a rejection,
        // and a scenario may show exactly that. No accepted decision emits one.
        var findings = Findings("""
            slices:
              Open:
                steps:
                  - c: OpenLobby
                    props:
                      roundCount: int (4..21)
                  - x: RoundCountOutOfRange
                  - e: Game / LobbyOpened
                    props:
                      gameId: Guid
                      roundCount: int (4..21)
                tests:
                  three rounds are too few:
                    given:
                      - s: Game
                    when:
                      - c: OpenLobby
                        props: { roundCount: 3 }
                    then:
                      - x: RoundCountOutOfRange
                  a lobby of three rounds:
                    given:
                      - s: Game
                    when:
                      - c: OpenLobby
                        props: { roundCount: 3 }
                    then:
                      - e: Game / LobbyOpened
                        props: { roundCount: 3 }
            """, "em-test-");

        findings.Should().Equal(("em-test-value-type",
            "test \"a lobby of three rounds\": prop 'roundCount' of event 'LobbyOpened' is `int (4..21)`, and `3` is outside the range (4..21), which is a law on an event, a state or a view"));
        EmRange.IsLawOn('c').Should().BeFalse();
        EmRange.IsLawOn('e').Should().BeTrue();
        EmRange.IsLawOn('s').Should().BeTrue();
    }

    [Fact]
    public void A_prop_a_test_gives_and_its_element_does_not_declare_has_no_type_to_be_checked_against()
    {
        var issue = Lint(Pinned("int", "5").ReplaceLineEndings("\n").Replace("              p: 5", "              p: 5\n              q: 6"))
            .Single(i => i.Rule.StartsWith("em-test-", StringComparison.Ordinal));

        issue.Should().Be(new LintIssue(
            "em-test-prop-undeclared",
            "test \"pinned\": prop 'q' is not declared on view 'Card' (p, players, direction)",
            23, 15, LintSeverity.Error));
    }

    [Fact]
    public void An_element_no_step_declares_is_not_checked() =>
        // Nothing in `steps` writes Game, so nothing says what `ready` is.
        Findings("""
            slices:
              S:
                steps:
                  - c: Go
                  - e: Game / Went
                tests:
                  goes:
                    given:
                      - s: Game
                        props: { ready: 5 }
                    when:
                      - c: Go
                    then:
                      - e: Game / Went
            """, "em-test-").Should().BeEmpty();

    [Fact]
    public void A_view_is_declared_by_the_occurrence_in_its_own_swimlane()
    {
        // Two views may share a name across swimlanes: the test's `Todo / Progress` is typed by
        // the Todo one, not by the richer screen view of the same name.
        var findings = Findings("""
            slices:
              S:
                steps:
                  - e: Game / Happened
                    props:
                      gameId: Guid
                  - v: Progress
                    props:
                      done: int
                      total: int
                      label: string
                  - v: Todo / Progress
                    props:
                      done: bool
                tests:
                  pinned:
                    given:
                      - e: Game / Happened
                    then:
                      - v: Todo / Progress
                        props: { done: true }
            """, "em-test-");

        findings.Should().BeEmpty();
    }
}
