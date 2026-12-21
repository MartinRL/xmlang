using System.Runtime.CompilerServices;
using AwesomeAssertions;
using Emlang.Linting;
using Xunit;

namespace Emlang.Tests;

/// <summary>
/// `em-lifecycle-rejection-as-step` (emlang-dialect.md, "The lifecycle", rule 7): the `x:` steps
/// of a slice are what the body of its command may answer, so a rejection the lifecycle
/// answers that command with is no step of its slice. Until 2026-12-21 the step was "allowed
/// and adds nothing"; with the slice as the type of the body it would add a case to that type.
/// </summary>
public class SliceIsTheTypeOfTheBodyTests
{
    private static string Yaml(string text) => text.ReplaceLineEndings("\n");

    private static IReadOnlyList<LintIssue> Lint(string yaml) => Linter.Lint(EmAst.Parse(yaml));

    /// <summary>Two commands of one model. Each slice lists the one rejection its body answers;
    /// the lifecycle's are declared by naming them, and a scenario shows one of them.</summary>
    private static readonly string Game = Yaml("""
        types:
          Phase: lobby | started
        slices:
          Open:
            steps:
              - c: OpenGame
                during: absent
                otherwise: GameAlreadyOpen
              - x: PackNotFound
              - e: Game / GameOpened
                props: { gameId: Guid }
                enters: lobby
            tests:
              a game is opened:
                given: [ { s: Game } ]
                when: [ { c: OpenGame } ]
                then: [ { e: Game / GameOpened } ]
          Start:
            steps:
              - c: StartGame
                props: { gameId: Guid }
                during: lobby
                otherwise: { started: GameAlreadyStarted }
              - x: NotEnoughPlayers
              - e: Game / GameStarted
                props: { gameId: Guid }
                enters: started
            tests:
              a lobby is started:
                given: [ { s: Game, props: { phase: lobby } } ]
                when: [ { c: StartGame } ]
                then: [ { e: Game / GameStarted } ]
              a started game is not started again:
                given: [ { s: Game, props: { phase: started } } ]
                when: [ { c: StartGame } ]
                then: [ { x: GameAlreadyStarted } ]
          Decision Model:
            steps:
              - s: Game
                absent: GameNotFound
                props: { gameId: Guid, phase: Phase }
            tests:
              an opened game is a lobby:
                given: [ { e: Game / GameOpened } ]
                then: [ { s: Game, props: { phase: lobby } } ]
              a started game is started:
                given: [ { e: Game / GameOpened }, { e: Game / GameStarted } ]
                then: [ { s: Game, props: { phase: started } } ]
        """);

    private const string OpenStep = "      - x: PackNotFound\n";
    private const string StartStep = "      - x: NotEnoughPlayers\n";

    /// <summary><see cref="Game"/> with one more `x:` step after one of the two it has.</summary>
    private static string WithStep(string after, string rejection)
    {
        Game.Should().Contain(after);
        return Game.Replace(after, after + $"      - x: {rejection}\n");
    }

    [Fact]
    public void The_document_lints_clean_and_a_scenario_may_still_name_a_lifecycle_rejection() =>
        Lint(Game).Should().BeEmpty();

    [Fact]
    public void A_step_that_names_a_rejection_of_the_commands_otherwise_is_an_error()
    {
        // Written as a mapping, position by position ...
        var mapping = Lint(WithStep(StartStep, "GameAlreadyStarted"));
        mapping.Should().ContainSingle().Which.Should().BeEquivalentTo(new
        {
            Rule = "em-lifecycle-rejection-as-step",
            Severity = LintSeverity.Error,
            Line = 25,
            Message = "rejection 'GameAlreadyStarted' is an `x:` step of the slice of command 'StartGame' and the rejection its `otherwise:` names: the lifecycle answers with it before the body runs, and the `x:` steps of a slice are what its body may answer. Delete the step: the rejection is declared by naming it",
        });

        // ... and as one name.
        Lint(WithStep(OpenStep, "GameAlreadyOpen")).Should().ContainSingle()
            .Which.Message.Should().StartWith("rejection 'GameAlreadyOpen' is an `x:` step of the slice of command 'OpenGame' and the rejection its `otherwise:` names");
    }

    [Fact]
    public void A_step_that_names_the_absent_rejection_of_the_commands_model_is_an_error() =>
        Lint(WithStep(StartStep, "GameNotFound")).Should().ContainSingle().Which.Should().BeEquivalentTo(new
        {
            Rule = "em-lifecycle-rejection-as-step",
            Message = "rejection 'GameNotFound' is an `x:` step of the slice of command 'StartGame' and the `absent:` rejection of 'Game': the lifecycle answers with it before the body runs, and the `x:` steps of a slice are what its body may answer. Delete the step: the rejection is declared by naming it",
        });

    [Fact]
    public void A_rejection_only_another_command_is_refused_with_may_be_a_step()
    {
        // `GameAlreadyOpen` is what the lifecycle answers OpenGame with. As a step of Start it
        // is something the body of StartGame answers: the rule is about a command's own guard.
        Lint(WithStep(StartStep, "GameAlreadyOpen")).Should().BeEmpty();
    }

    [Fact]
    public void A_lifecycle_rejection_is_declared_by_naming_it_and_the_steps_are_the_type_of_the_body()
    {
        var em = EmParser.Parse(Game);
        var game = em.Lifecycle("Game")!;

        // Declared, though no step lists them (xm labels them, a generator puts them in the union).
        em.FindRejection("GameAlreadyStarted").Should().NotBeNull();
        em.FindRejection("GameNotFound").Should().NotBeNull();
        // What the guard of a command answers, and never its body ...
        game.RejectionsOf("StartGame").Should().Equal("GameNotFound", "GameAlreadyStarted");
        game.RejectionsOf("OpenGame").Should().Equal("GameNotFound", "GameAlreadyOpen");
        game.Find("StartGame")!.Refusals().Should().Equal("GameAlreadyStarted");
        // ... and what its body may answer: the `x:` steps of its slice, and nothing of the guard's.
        var body = em.Chains.Single(c => c.Slice == "Start").Steps.Where(e => e.Kind == 'x').Select(e => e.Name).ToList();
        body.Should().Equal("NotEnoughPlayers");
        body.Should().NotIntersectWith(game.RejectionsOf("StartGame"));
    }

    [Fact]
    public void The_rule_reads_the_keys_as_written_so_a_command_of_no_model_is_held_to_it_too()
    {
        // No decision test says which model Probe is of (`em-lifecycle-model`); its `otherwise:`
        // still names what the lifecycle would answer.
        var probe = Game.Replace("  Decision Model:\n", """
              Probe:
                steps:
                  - c: ProbeGame
                    during: lobby
                    otherwise: GameNotProbable
                  - x: GameNotProbable
                  - e: Game / GameProbed
                    props: { gameId: Guid }
              Decision Model:

            """.ReplaceLineEndings("\n").Replace("\n\n", "\n"));

        Lint(probe).Select(i => i.Rule).Should().Contain("em-lifecycle-model").And.Contain("em-lifecycle-rejection-as-step");
    }

    public static TheoryData<string> Documents()
    {
        var root = Root();
        var documents = new TheoryData<string>
        {
            "rfcs/0001-evidence/lob-ap.em.yaml",
            "src/samples/RequestSample/Specs/time-off.em.yaml",
        };
        foreach (var fixture in Directory.GetFiles(Path.Combine(root, "tests", "Emlang.Tests", "fixtures"), "*.em.yaml")
                     .Concat(Directory.GetFiles(Path.Combine(root, "tests", "Xmlang.Tests", "fixtures"), "*.em.yaml")).Order())
            documents.Add(Path.GetRelativePath(root, fixture).Replace('\\', '/'));
        return documents;
    }

    private static string Root([CallerFilePath] string source = "") =>
        Path.GetFullPath(Path.Combine(Path.GetDirectoryName(source)!, "..", ".."));

    [Theory]
    [MemberData(nameof(Documents))]
    public void No_document_of_the_repository_lists_a_lifecycle_rejection_as_a_step(string document) =>
        Lint(File.ReadAllText(Path.Combine(Root(), document)))
            .Where(issue => issue.Rule == "em-lifecycle-rejection-as-step").Should().BeEmpty();

    [Fact]
    public void The_accounts_payable_testbed_still_lists_what_its_bodies_answer()
    {
        // It listed its lifecycle rejections as steps in 16 slices: 28 steps (12 `InvoiceNotFound`,
        // 3 `SupplierNotFound`, 13 names of an `otherwise:`), deleted on 2026-12-21. What stays are the rejections a body answers, among them the
        // `absent:` rejection of the OTHER model: drafting an invoice for a supplier that does
        // not exist is the invoice body's to refuse.
        var em = EmParser.Parse(File.ReadAllText(Path.Combine(Root(), "rfcs/0001-evidence/lob-ap.em.yaml")));

        em.Lifecycle("Supplier")!.Absent.Should().Be("SupplierNotFound");
        em.Chains.Single(c => c.Slice == "✍️ Draft Invoice").Steps.Where(e => e.Kind == 'x').Select(e => e.Name)
            .Should().Equal("SupplierNotFound", "SupplierInactive");
        foreach (var lifecycle in em.Lifecycles)
            foreach (var command in lifecycle.Commands)
                em.Chains.Where(c => c.Commands.FirstOrDefault()?.Name == command.Command)
                    .SelectMany(c => c.Steps).Where(e => e.Kind == 'x').Select(e => e.Name)
                    .Should().NotIntersectWith(lifecycle.RejectionsOf(command.Command), "{0} of {1}", command.Command, lifecycle.Model);
    }
}
