using System.Runtime.CompilerServices;
using AwesomeAssertions;
using Emlang.Linting;
using Emlang.Predicates;
using Xunit;

namespace Emlang.Tests;

/// <summary>
/// `em-invariant-never-exercised` (emlang-dialect.md, "What a predicate means, and when it is
/// checked"): an invariant must have been exercised, exercised is followed inward, and a
/// conjunction of two implications whose premises exclude each other is exercised by no
/// state. The generated test of an application finds that at run time; where the text alone
/// shows it, the linter says it first.
/// </summary>
public class ExercisedTests
{
    private static string Fixture(string name, [CallerFilePath] string source = "") =>
        File.ReadAllText(Path.Combine(Path.GetDirectoryName(source)!, "fixtures", name)).ReplaceLineEndings("\n");

    private static Predicate Parsed(string text)
    {
        var predicate = PredicateParser.Parse(text, out var issue);
        issue.Should().BeNull();
        return predicate!;
    }

    [Theory]
    [InlineData("l.resolved", "not l.resolved")]
    [InlineData("not l.resolved", "l.resolved")]
    [InlineData("not (a and b)", "a and b")]
    [InlineData("i <= n", "i > n")]
    [InlineData("i < n", "i >= n")]
    [InlineData("phase == ended", "phase != ended")]
    [InlineData("i <= n", "n < i")]                // the complement, its sides exchanged
    [InlineData("count(xs) > 0", "0 >= count(xs)")]
    [InlineData("l.trueWorth is set", "l.trueWorth is none")]
    [InlineData("p in winnerIds", "p not in winnerIds")]
    public void Two_premises_written_as_negations_of_each_other_exclude_each_other(string first, string second)
    {
        PredicateExercise.Excludes(Parsed(first), Parsed(second)).Should().BeTrue();
        PredicateExercise.Excludes(Parsed(second), Parsed(first)).Should().BeTrue();
    }

    [Theory]
    [InlineData("l.resolved", "l.resolved")]
    [InlineData("l.resolved", "not m.resolved")]
    [InlineData("x > 0", "x < 0")]                  // they exclude each other; the check is syntactic and does not solve
    [InlineData("i <= n", "i >= n")]
    [InlineData("i <= n", "n > i")]
    [InlineData("xs is empty", "xs is set")]
    [InlineData("p in winnerIds", "q not in winnerIds")]
    public void What_is_not_written_as_a_negation_is_not_found(string first, string second) =>
        PredicateExercise.Excludes(Parsed(first), Parsed(second)).Should().BeFalse();

    [Theory]
    // The shape, at every depth "exercised" reaches.
    [InlineData("(a implies b) and (not a implies c)", 1)]
    [InlineData("all l in lots, (l.resolved implies l.trueWorth is set) and (not l.resolved implies l.trueWorth is none)", 1)]
    [InlineData("all r at i in rounds, (i <= current implies r.startedAt is set) and (i > current implies r.startedAt is none)", 1)]
    [InlineData("all l in lots, (l.resolved implies x) and (all w in l.trueWorth, w == l.worth) and (not l.resolved implies y)", 1)]
    [InlineData("q implies ((a implies b) and (not a implies c))", 1)]
    [InlineData("all l in lots where l.open, all w in l.trueWorth, (w > 0 implies a) and (w <= 0 implies b)", 1)]
    [InlineData("(a implies b) and (not a implies c) and (d implies e) and (not d implies f)", 2)]
    // Each half exercised on its own: two quantifiers, two elements.
    [InlineData("(all l in lots, l.resolved implies x) and (all l in lots, not l.resolved implies y)", 0)]
    // An `any`, an `or`, a `not` and a premise are exercised whenever they are checked.
    [InlineData("any l in lots, (l.resolved implies x) and (not l.resolved implies y)", 0)]
    [InlineData("z or ((a implies b) and (not a implies c))", 0)]
    [InlineData("not ((a implies b) and (not a implies c))", 0)]
    [InlineData("((a implies b) and (not a implies c)) implies z", 0)]
    // Not the shape.
    [InlineData("(a implies b) and (c implies d)", 0)]
    [InlineData("(x > 0 implies a) and (x < 0 implies b)", 0)]
    [InlineData("all q in questions, (q.scored implies q.correctDifference is set) and (all (_, g) in q.differences, g >= 0)", 0)]
    [InlineData("0 <= currentLotIndex < count(lots)", 0)]
    public void A_conjunction_of_two_implications_whose_premises_exclude_each_other_is_exercised_by_no_state(string predicate, int pairs) =>
        PredicateExercise.NeverExercised(Parsed(predicate)).Should().HaveCount(pairs);

    [Fact]
    public void The_pair_is_handed_over_as_the_two_implications()
    {
        var pair = PredicateExercise.NeverExercised(Parsed("all l in lots, (l.resolved implies l.trueWorth is set) and (not l.resolved implies l.trueWorth is none)")).Single();

        pair.First.ToString().Should().Be("l.resolved implies l.trueWorth is set");
        pair.Second.ToString().Should().Be("not l.resolved implies l.trueWorth is none");
    }

    // --- the corpus -------------------------------------------------------------------------------

    private const string Row31 = """
                    holds:
                      - all l in lots, l.resolved implies l.trueWorth is set
                      - all l in lots, not l.resolved implies l.trueWorth is none
                      - all l in lots, all w in l.trueWorth, w == l.lot.trueWorth

        """;

    private const string Row31AsItWas = """
                    holds: all l in lots, (l.resolved implies l.trueWorth is set)
                      and (not l.resolved implies l.trueWorth is none)
                      and (all w in l.trueWorth, w == l.lot.trueWorth)

        """;

    private const string Row47 = """
                    holds:
                      - all r at i in rounds, i <= currentRoundIndex implies r.startedAt is set
                      - all r at i in rounds, i > currentRoundIndex implies r.startedAt is none

        """;

    private const string Row47AsItWas = """
                    holds: all r at i in rounds, (i <= currentRoundIndex implies r.startedAt is set) and (i > currentRoundIndex implies r.startedAt is none)

        """;

    [Theory]
    [InlineData("corpus-blindbudet.em.yaml", Row31, Row31AsItWas,
        "invariant \"a resolved lot shows its worth, and it is the worth of its card\" of 'Game': `l.resolved implies l.trueWorth is set` and `not l.resolved implies l.trueWorth is none` stand in one conjunction, and their premises `l.resolved` and `not l.resolved` exclude each other. A conjunction is exercised only by a state that exercises both sides, so no state exercises this one: it holds of every state and says nothing. Write the two implications as two members of `holds:`")]
    [InlineData("corpus-tank-till-tusen.em.yaml", Row47, Row47AsItWas,
        "invariant \"every round up to the current one has a start time and no later one has\" of 'Game': `i <= currentRoundIndex implies r.startedAt is set` and `i > currentRoundIndex implies r.startedAt is none` stand in one conjunction, and their premises `i <= currentRoundIndex` and `i > currentRoundIndex` exclude each other. A conjunction is exercised only by a state that exercises both sides, so no state exercises this one: it holds of every state and says nothing. Write the two implications as two members of `holds:`")]
    public void The_rows_of_the_corpus_that_no_state_could_exercise_were_reported_and_are_now_two_members(
        string fixture, string asItIs, string asItWas, string message)
    {
        var text = Fixture(fixture);
        asItIs = asItIs.ReplaceLineEndings("\n");
        text.Should().Contain(asItIs);

        // As the row stood (and linted clean until 2026-12-21): one finding, a warning.
        Linter.Lint(EmAst.Parse(text.Replace(asItIs, asItWas.ReplaceLineEndings("\n")))).Should().ContainSingle()
            .Which.Should().BeEquivalentTo(new { Rule = "em-invariant-never-exercised", Severity = LintSeverity.Warning, Message = message });
        // As it is written now: each implication a member of its own.
        Linter.Lint(EmAst.Parse(text)).Should().BeEmpty();
    }

    [Fact]
    public void Row_39_of_the_corpus_was_said_to_have_the_shape_and_has_not()
    {
        // "a scored question shows its difference, and no guess is negative": one implication
        // and one quantifier. A scored question with a guess exercises both sides.
        var text = Fixture("corpus-mer-eller-mindre.em.yaml");

        text.Should().Contain("holds: all q in questions, (q.scored implies q.correctDifference is set) and (all (_, g) in q.differences, g >= 0)");
        Linter.Lint(EmAst.Parse(text)).Should().BeEmpty();
    }
}
