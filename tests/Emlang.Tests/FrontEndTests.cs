using System.Runtime.CompilerServices;
using AwesomeAssertions;
using Emlang.Linting;
using Emlang.Predicates;
using Xunit;

namespace Emlang.Tests;

/// <summary>
/// The library as the front end of a generator: one call from YAML text to a model, and in
/// the model everything an emitter needs, read once and by the code the linter runs. Each
/// test is one thing an application's generator used to walk the YAML for.
/// </summary>
public class FrontEndTests
{
    /// <summary>A small complete document: types, two commands with their lifecycle, tests
    /// with values of every shape, a state with a derived prop and an invariant. Line numbers
    /// are pinned below, so the document is not to be reflowed.</summary>
    private static readonly string Document = """
        types:
          GamePhase: lobby | started
          Player: { playerId: Guid, name: string }
        slices:
          ✍️ Open lobby:
            steps:
              - a: 🧑‍🏫 host /Quiz catalog
              - c: OpenLobby
                props:
                  hostName: string
                  roundCount: int (4..21)
                during: absent
                otherwise: LobbyAlreadyOpen
              - x: PackNotFound
              - e: Game / LobbyOpened
                props:
                  gameId: Guid
                  hostPlayerId: Guid
                  players: Player[]
                enters: lobby
            tests:
              lobby opens:
                given:
                  - s: Game
                when:
                  - c: OpenLobby
                    props: { hostName: Martin, roundCount: 7 }
                then:
                  - e: Game / LobbyOpened
                    props: { gameId: minted, players: [martin, { playerId: p2, name: "Åsa" }] }
          ✍️ Start game:
            steps:
              - c: StartGame
                props:
                  gameId: Guid
                during: lobby
                otherwise: GameAlreadyStarted
              - e: Game / GameStarted
                props:
                  gameId: Guid
                  hostPlayerId: Guid
                enters: started
            tests:
              game starts:
                given:
                  - s: Game
                    props: { phase: lobby }
                when:
                  - c: StartGame
                then:
                  - e: Game / GameStarted
          👀 Decision Model:
            steps:
              - s: Game
                absent: GameNotFound
                props:
                  gameId: Guid
                  phase: GamePhase
                  players: Player[]
                  round: int = -1
                derived:
                  hostName: string
                invariants:
                  a started game has players and a host:
                    during: started
                    holds: count(players) > 0 and hostName != ""
            tests:
              an opened lobby:
                given:
                  - e: Game / LobbyOpened
                then:
                  - s: Game
                    props: { phase: lobby }
              a started game:
                given:
                  - e: Game / LobbyOpened
                  - e: Game / GameStarted
                then:
                  - s: Game
                    props: { phase: started }
        """.ReplaceLineEndings("\n");

    private static readonly EmSpec Spec = EmParser.Parse(Document);

    [Fact]
    public void The_document_lints_clean() =>
        Linter.Lint(EmAst.Parse(Document)).Should().BeEmpty();

    [Fact]
    public void The_elements_come_in_document_order_and_a_rejection_declared_by_naming_comes_last() =>
        Spec.Elements.Select(e => (e.Kind, e.Lane, e.Name, e.Line)).Should().Equal(
            ('c', "", "OpenLobby", 8),
            ('x', "", "PackNotFound", 14),
            ('e', "Game", "LobbyOpened", 15),
            ('c', "", "StartGame", 33),
            ('e', "Game", "GameStarted", 38),
            ('s', "", "Game", 54),
            ('x', "", "LobbyAlreadyOpen", 13),
            ('x', "", "GameAlreadyStarted", 37),
            ('x', "", "GameNotFound", 55));

    [Fact]
    public void A_prop_has_its_name_its_type_as_data_its_default_and_its_line()
    {
        Spec.FindCommand("OpenLobby")!.Fields.Select(f => (f.Name, f.Annotation, f.Type, f.Line)).Should().Equal(
            ("hostName", "string", new EmScalarType(EmScalar.String), 10),
            ("roundCount", "int (4..21)", new EmScalarType(EmScalar.Int, new EmRange(4, 21)), 11));
        Spec.FindEvent("LobbyOpened")!.Fields[2].Type.Should().Be(new EmListType(new EmRecordType("Player")));

        var state = Spec.FindState("Game")!;
        state.Fields.Select(f => (f.Name, Type: f.Type!.ToString(), Default: f.Default?.ToString())).Should().Equal(
            ("gameId", "Guid", null), ("phase", "GamePhase", null), ("players", "Player[]", null), ("round", "int", "-1"));
        state.Fields[3].Default.Should().Be(new EmNumberLiteral(-1, true));
    }

    [Fact]
    public void The_types_section_is_enums_and_records_with_typed_fields()
    {
        Spec.Types.Enums.Should().ContainSingle().Which.Should().BeEquivalentTo(
            new { Name = "GamePhase", Cases = new[] { "lobby", "started" }, Line = 2 });
        var player = Spec.Types.Record("Player")!;
        player.Fields.Select(f => (f.Name, f.Type)).Should().Equal(
            ("playerId", new EmScalarType(EmScalar.Guid)), ("name", new EmScalarType(EmScalar.String)));
        Spec.Types.RecordOf(Spec.FindEvent("LobbyOpened")!.Fields[2].Type is EmListType list ? list.Of : null).Should().BeSameAs(player);
        Spec.Types.CasesOf(Spec.FindState("Game")!.Fields[1].Type).Should().Equal("lobby", "started");
    }

    [Fact]
    public void Every_test_has_its_given_when_and_then_with_the_values_as_written()
    {
        var tests = Spec.Tests().ToList();

        tests.Select(t => (t.Slice, t.Test.Name, t.Test.Line)).Should().Equal(
            ("✍️ Open lobby", "lobby opens", 22),
            ("✍️ Start game", "game starts", 44),
            ("👀 Decision Model", "an opened lobby", 68),
            ("👀 Decision Model", "a started game", 74));

        // What a test is, by its shape, as the linter reads it: a generator emits a different fact for each.
        tests.Select(t => t.Test.Kind()).Should().Equal(EmTestKind.Decision, EmTestKind.Decision, EmTestKind.Fold, EmTestKind.Fold);
        tests[0].Test.When[0].Type.Kind().Should().Be('c');
        tests[2].Test.Then[0].Type.Kind().Should().Be('s');

        var opens = tests[0].Test;
        opens.Given.Should().ContainSingle().Which.Should().BeEquivalentTo(new { Type = EmElementType.State, Name = "Game", Line = 24 });
        opens.Given[0].Props.Should().BeEmpty("the empty state");
        var when = opens.When.Single();
        when.Props.Select(p => (p.Key, p.Text, p.Line)).Should().Equal(("hostName", "Martin", 27), ("roundCount", "7", 27));
        when.Props[1].Value.Should().Be(new EmScalarValue("7", IsQuoted: false, IsNull: false, 27, 52));

        // A bare word, a list, and a mapping inside the list: each as it is written.
        var then = opens.Then.Single();
        then.Swimlane.Should().Be("Game");
        then.Props[0].Value.Should().BeOfType<EmScalarValue>().Which.Text.Should().Be("minted");
        var players = then.Props[1].Value.Should().BeOfType<EmListValue>().Subject;
        players.Items[0].Should().BeOfType<EmScalarValue>().Which.Text.Should().Be("martin");
        var written = players.Items[1].Should().BeOfType<EmMapValue>().Subject;
        written.Entries.Select(e => (e.Key, e.Text)).Should().Equal(("playerId", "p2"), ("name", "Åsa"));
        written.Entries[1].Value.Should().BeOfType<EmScalarValue>().Which.IsQuoted.Should().BeTrue();
    }

    [Fact]
    public void The_slices_keep_their_steps_in_order_and_their_initiators()
    {
        Spec.Slices.Should().Equal("✍️ Open lobby", "✍️ Start game", "👀 Decision Model");
        Spec.Chains[0].Steps.Select(s => (s.Kind, s.Name)).Should().Equal(('c', "OpenLobby"), ('x', "PackNotFound"), ('e', "LobbyOpened"));
        Spec.Initiators.Should().ContainSingle().Which.Should().BeEquivalentTo(
            new { Slice = "✍️ Open lobby", Role = "🧑‍🏫 host", Origin = "Quiz catalog", IsAutomation = false, NormalizedRole = "host" });
        Spec.Sources().Should().ContainSingle().Which.Slices.Select(s => (s.Name, s.Line)).Should().Equal(
            ("✍️ Open lobby", 5), ("✍️ Start game", 31), ("👀 Decision Model", 52));
    }

    [Fact]
    public void The_lifecycle_is_the_matrix_as_data()
    {
        var game = Spec.Lifecycle("Game")!;

        game.Positions.Should().Equal("absent", "lobby", "started");
        game.Phases().Should().Equal("lobby", "started");
        game.Absent.Should().Be("GameNotFound");
        // A row is a guard: every position in order, and what answers there (taken: the body).
        game.Row("OpenLobby").Should().Equal(
            new KeyValuePair<string, EmAnswer>("absent", new EmAnswer.Taken()),
            new KeyValuePair<string, EmAnswer>("lobby", new EmAnswer.Refused("LobbyAlreadyOpen")),
            new KeyValuePair<string, EmAnswer>("started", new EmAnswer.Refused("LobbyAlreadyOpen")));
        game.Row("StartGame").Should().Equal(
            new KeyValuePair<string, EmAnswer>("absent", new EmAnswer.Refused("GameNotFound")),
            new KeyValuePair<string, EmAnswer>("lobby", new EmAnswer.Taken()),
            new KeyValuePair<string, EmAnswer>("started", new EmAnswer.Refused("GameAlreadyStarted")));
        game.IsTaken("StartGame", "lobby").Should().BeTrue();
        game.IsTaken("StartGame", "started").Should().BeFalse();
        game.Entered("LobbyOpened").Should().Be("lobby");
        game.Entered("GameStarted").Should().Be("started");
        game.Entered("Nothing").Should().BeNull();
        Spec.LifecycleOf("StartGame").Should().BeSameAs(game);
    }

    [Fact]
    public void A_model_has_its_phase_enum_its_derived_props_and_its_invariants_as_checked_trees()
    {
        var game = Spec.Model("Game")!;

        game.PhaseEnum.Should().Be("GamePhase");
        game.Derived.Single().Signature.Should().Be(new EmSignature([], new EmScalarType(EmScalar.String)));
        var invariant = game.Invariants.Single();
        invariant.Sentence.Should().Be("a started game has players and a host");
        invariant.During.Should().Equal("started");
        invariant.Reads().Should().Equal("players");
        invariant.ReadsDerived().Should().Equal("hostName");

        // The tree an emitter walks: every term typed, every name resolved.
        var and = invariant.Holds.Single().Predicate.Should().BeOfType<AndPredicate>().Subject;
        var count = and.Left.Should().BeOfType<ComparePredicate>().Which.Left.Should().BeOfType<CountTerm>().Subject;
        count.Over.Should().Be(CollectionKind.List);
        count.Of.Should().BeEquivalentTo(new { Name = "players", Kind = NameKind.Prop });
        and.Right.Should().BeOfType<ComparePredicate>().Which.Left.Should().BeEquivalentTo(
            new { Name = "hostName", Kind = NameKind.Derived, Type = new EmScalarType(EmScalar.String) });
    }

    [Fact]
    public void A_consumer_checks_a_predicate_of_its_own_in_the_scope_of_a_model()
    {
        var scope = Spec.ScopeOf("Game");

        PredicateChecker.Check(PredicateParser.Parse("phase == started implies round >= 0", out _)!, scope, out var issues);
        issues.Should().BeEmpty();
        PredicateChecker.Check(PredicateParser.Parse("rounds is empty", out _)!, scope, out issues);
        issues.Single().Message.Should().Be("'rounds' is no prop of 'Game', no derived prop and no bound name");
    }

    [Fact]
    public void The_same_text_gives_the_same_model()
    {
        var again = EmParser.Parse(Document);

        again.Should().BeEquivalentTo(Spec, options => options.WithStrictOrdering());
        Linter.Lint(EmAst.Parse(Document)).Should().Equal(Linter.Lint(EmAst.Parse(Document)));
    }

    [Fact]
    public void The_model_is_the_linters_own_reading_of_the_document()
    {
        // There is no second reader to drift from the first: the lifecycle of the model is
        // the lifecycle the lint rules ran on.
        foreach (var path in new[] { "rfcs/0001-evidence/lob-ap.em.yaml", "src/samples/RequestSample/Specs/time-off.em.yaml", "tests/Emlang.Tests/fixtures/ring.em.yaml", "tests/Emlang.Tests/fixtures/backwards.em.yaml" })
        {
            var text = File.ReadAllText(Path.Combine(Root(), path));
            EmParser.Parse(text).Lifecycles.Should().BeEquivalentTo(
                EmLifecycles.Of(EmAst.Parse(text).SubDocs[0]), options => options.WithStrictOrdering());
        }
    }

    // --- the library is fit to run inside a compiler ------------------------------------------

    private static string Root([CallerFilePath] string source = "") =>
        Path.GetFullPath(Path.Combine(Path.GetDirectoryName(source)!, "..", ".."));

    private static IReadOnlyList<(string Name, string Text)> Sources()
    {
        var library = Path.Combine(Root(), "src", "emlang", "Emlang");
        return [.. Directory.EnumerateFiles(library, "*.cs", SearchOption.AllDirectories)
            .Select(file => (Name: Path.GetRelativePath(library, file).Replace('\\', '/'), Text: File.ReadAllText(file)))
            .Where(file => !file.Name.StartsWith("obj/", StringComparison.Ordinal) && !file.Name.StartsWith("bin/", StringComparison.Ordinal))];
    }

    [Fact]
    public void Exactly_one_file_of_the_library_walks_the_yaml() =>
        Sources().Where(file => file.Text.Contains("YamlDotNet")).Select(file => file.Name)
            .Should().Equal("Linting/EmAst.cs");

    [Theory]
    [InlineData("File.")]
    [InlineData("Directory.")]
    [InlineData("Console.")]
    [InlineData("Environment.")]
    [InlineData("DateTime.Now")]
    [InlineData("DateTime.UtcNow")]
    [InlineData("DateTimeOffset.Now")]
    [InlineData("DateTimeOffset.UtcNow")]
    [InlineData("Guid.NewGuid")]
    [InlineData("Random")]
    [InlineData("Thread")]
    public void The_library_is_a_function_of_the_text_it_is_given(string forbidden) =>
        // No file, no console, no clock, no randomness: the same text gives the same model in
        // a test run and inside a source generator.
        Sources().Where(file => file.Text.Contains(forbidden)).Select(file => file.Name).Should().BeEmpty();

    [Fact]
    public void The_library_targets_netstandard_and_depends_on_yamldotnet_alone()
    {
        var project = File.ReadAllText(Path.Combine(Root(), "src", "emlang", "Emlang", "Emlang.csproj"));

        project.Should().Contain("<TargetFrameworks>netstandard2.0;net10.0</TargetFrameworks>");
        System.Text.RegularExpressions.Regex.Matches(project, "<PackageReference Include=\"([^\"]+)\"")
            .Select(m => m.Groups[1].Value).Should().Equal("YamlDotNet");
        project.Should().NotContain("<ProjectReference");
    }
}
