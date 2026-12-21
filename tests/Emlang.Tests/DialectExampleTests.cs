using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using AwesomeAssertions;
using Emlang.Linting;
using Emlang.Predicates;
using Xunit;

namespace Emlang.Tests;

/// <summary>The dialect text against the implementation: every fenced yaml block in
/// emlang-dialect.md parses and holds to the type and invariant rules, its lint table lists
/// exactly the rules the linter has, its element table lists exactly the keys the parser
/// reads, its two grammars name exactly the scalars and the words the parsers know, every
/// predicate it shows as a form is in the language, and every predicate it shows as refused
/// is refused.</summary>
public class DialectExampleTests
{
    private static readonly string Dialect = File.ReadAllText(DialectPath()).ReplaceLineEndings("\n");

    private static readonly IReadOnlyList<string> YamlBlocks =
        [.. Regex.Matches(Dialect, "```yaml\n(.*?)```", RegexOptions.Singleline).Select(m => m.Groups[1].Value)];

    private static string DialectPath([CallerFilePath] string source = "") =>
        Path.Combine(Path.GetDirectoryName(source)!, "..", "..", "emlang-dialect.md");

    /// <summary>The text of the fenced block that holds <paramref name="marker"/>.</summary>
    private static string Block(string marker) =>
        Regex.Matches(Dialect, "```text\n(.*?)```", RegexOptions.Singleline)
            .Select(m => m.Groups[1].Value).Single(b => b.Contains(marker));

    /// <summary>The first cell of every row of the table between two markers, without its backticks.</summary>
    private static IReadOnlyList<string> FirstCells(string marker)
    {
        var start = Dialect.IndexOf($"<!-- {marker} -->", StringComparison.Ordinal);
        start.Should().BeGreaterThan(0, $"the text marks a table with <!-- {marker} -->");
        var end = Dialect.IndexOf("<!-- /", start + 1, StringComparison.Ordinal);
        return [.. Regex.Matches(Dialect.Substring(start, end - start), @"^\| `([^`]+)` \|", RegexOptions.Multiline)
            .Select(m => m.Groups[1].Value)];
    }

    /// <summary>The model of the "Invariants" example: what the predicate tables are written against.</summary>
    private static PredicateScope ExampleScope() =>
        EmParser.Parse(YamlBlocks.Single(b => b.Contains("invariants:"))).ScopeOf("Game");

    [Fact]
    public void Every_yaml_example_parses()
    {
        YamlBlocks.Should().HaveCount(3);
        foreach (var block in YamlBlocks)
            EmAst.Parse(block).SliceCount.Should().BeGreaterThan(0);
    }

    [Fact]
    public void Every_yaml_example_holds_to_the_type_and_invariant_rules()
    {
        // The examples are fragments, so the rules about scenarios and folds have nothing to
        // say about them; what an example declares of types and invariants is held in full.
        foreach (var block in YamlBlocks)
            Linter.Lint(EmAst.Parse(block))
                .Where(i => Regex.IsMatch(i.Rule, "^em-(type|test|invariant|derived)-"))
                .Should().BeEmpty();
    }

    [Fact]
    public void The_lint_table_lists_exactly_the_rules_the_linter_has()
    {
        var listed = Regex.Matches(Dialect, @"^\| `([a-z-]+)` \| (error|warning|info) \|", RegexOptions.Multiline)
            .ToDictionary(m => m.Groups[1].Value, m => m.Groups[2].Value);

        listed.Should().BeEquivalentTo(Linter.Severities.ToDictionary(r => r.Key, r => r.Value.Display()));
    }

    [Theory]
    [InlineData("a", "actor")]
    [InlineData("auto", "automation")]
    [InlineData("t", "translator")]
    [InlineData("c", "command")]
    [InlineData("cmd", "command")]
    [InlineData("e", "event")]
    [InlineData("evt", "event")]
    [InlineData("x", "rejection")]
    [InlineData("rej", "rejection")]
    [InlineData("v", "view")]
    [InlineData("s", "state")]
    [InlineData("st", "state")]
    public void Every_key_of_the_element_table_is_read(string key, string kind)
    {
        Dialect.Should().Contain($"`{key}:`").And.Contain($"`{kind}:`");
        EmAst.Parse($"slices:\n  S:\n    - {key}: Name\n").SubDocs[0].Slices[0].Elements[0].Type.Display().Should().Be(kind);
        EmAst.Parse($"slices:\n  S:\n    - {kind}: Name\n").SubDocs[0].Slices[0].Elements[0].Type.Display().Should().Be(kind);
    }

    [Theory]
    [InlineData("trg")]
    [InlineData("trigger")]
    [InlineData("err")]
    [InlineData("exception")]
    public void The_keys_of_upstream_that_the_dialect_dropped_are_parse_errors(string key)
    {
        var parse = () => EmAst.Parse($"slices:\n  S:\n    - {key}: Name\n");

        parse.Should().Throw<FormatException>().WithMessage($"*unknown key \"{key}\"*");
    }

    [Fact]
    public void The_root_of_a_document_has_the_two_keys_the_text_names()
    {
        EmAst.Parse("types:\n  Colour: red | green\nslices:\n  S:\n    - v: Card\n").SubDocs[0].Types.Should().ContainSingle();
        var parse = () => EmAst.Parse("slices:\n  S:\n    - v: Card\nlaws:\n  x: y\n");

        parse.Should().Throw<FormatException>().WithMessage("unknown top-level key \"laws\" at line 4");
    }

    // --- types -------------------------------------------------------------------------------

    [Fact]
    public void The_scalars_of_the_type_grammar_are_the_scalars_of_the_parser()
    {
        var line = Block("scalar    ::=").Split('\n').Single(l => l.StartsWith("scalar", StringComparison.Ordinal));

        Regex.Matches(line, "\"([A-Za-z]+)\"").Select(m => m.Groups[1].Value).Should().Equal(EmTypeSyntax.Scalars);
        Enum.GetNames<EmScalar>().Should().Equal(EmTypeSyntax.Scalars.Select(s => char.ToUpperInvariant(s[0]) + s.Substring(1)));
    }

    [Fact]
    public void The_literals_of_the_type_grammar_are_the_defaults_the_parser_reads()
    {
        var line = Block("literal   ::=").Split('\n').Single(l => l.StartsWith("literal", StringComparison.Ordinal));
        var written = Regex.Matches(line, "\"([^\"]+)\"").Select(m => m.Groups[1].Value).ToList();

        written.Should().Equal("true", "false", "none", "[]", "{}");
        foreach (var (type, literal) in new[] { ("bool", "true"), ("bool", "false"), ("int?", "none"), ("int[]", "[]"), ("map<Guid, int>", "{}"), ("int", "-1"), ("decimal", "0.5"), ("string", "\"x\"") })
            EmTypeSyntax.ParseProp($"{type} = {literal}", EmTypes.None.Resolve, out _)!.Default!.ToString().Should().Be(literal);
    }

    [Fact]
    public void The_reserved_words_the_text_lists_are_the_ones_the_grammars_reserve()
    {
        var sentence = Regex.Match(Dialect, "MUST NOT be a word the grammars reserve: ([^.]+)\\.").Groups[1].Value;

        Regex.Matches(sentence, "`([a-z]+)`").Select(m => m.Groups[1].Value).Should().BeEquivalentTo(EmTypeSyntax.ReservedWords);
    }

    [Fact]
    public void Every_type_of_the_zero_value_table_is_a_type_and_every_scalar_is_in_it()
    {
        var types = FirstCells("types:zero");

        types.Should().Contain(EmTypeSyntax.Scalars).And.Contain(["T?", "T[]", "map<K, T>", "Name"]);
        foreach (var type in types)
            EmTypeSyntax.ParseProp(type, EmTypes.None.Resolve, out var error).Should().NotBeNull(error);
    }

    [Theory]
    [InlineData("phase: GamePhase (lobby|started)")]
    [InlineData("difference: byte (0-100)")]
    [InlineData("names: IReadOnlyList<string>")]
    [InlineData("name: string the name the player typed")]
    public void What_the_text_says_is_no_longer_read_is_malformed(string prop) =>
        Linter.Lint(EmAst.Parse($"slices:\n  S:\n    - v: Card\n      props:\n        {prop}\n"))
            .Select(i => i.Rule).Should().Contain("em-type-malformed");

    // --- the predicate language ---------------------------------------------------------------

    [Fact]
    public void The_words_of_the_predicate_grammar_are_the_words_of_the_parser()
    {
        var grammar = Block("predicate   ::=");
        var terminals = Regex.Matches(grammar, "\"([^\"]+)\"").Select(m => m.Groups[1].Value).Distinct().ToList();

        terminals.Where(t => char.IsLetter(t[0])).Should().BeEquivalentTo(
            PredicateParser.ReservedWords.Concat(PredicateParser.ContextualWords));
        terminals.Where(t => !char.IsLetter(t[0])).Should().BeEquivalentTo(
            ["==", "!=", "<", "<=", ">", ">=", "(", ")", ",", ".", "_"]);
    }

    [Fact]
    public void Every_form_the_text_shows_is_in_the_language_and_types_on_the_example_model()
    {
        var scope = ExampleScope();
        var forms = FirstCells("predicates:ok");

        forms.Should().HaveCountGreaterThan(10);
        foreach (var form in forms)
        {
            var parsed = PredicateParser.Parse(form, out var stopped);
            stopped.Should().BeNull($"`{form}` is shown as a form of the language");
            PredicateChecker.Check(parsed!, scope, out var issues);
            issues.Should().BeEmpty($"`{form}` is shown as a form of the language");
        }
    }

    [Fact]
    public void Every_predicate_the_text_shows_as_refused_is_refused_with_a_reason()
    {
        var scope = ExampleScope();
        var refused = FirstCells("predicates:refused");

        refused.Should().HaveCount(8);
        foreach (var predicate in refused)
        {
            var parsed = PredicateParser.Parse(predicate, out var stopped);
            IReadOnlyList<PredicateIssue> issues = stopped is null ? [] : [stopped];
            if (parsed is not null)
                PredicateChecker.Check(parsed, scope, out issues);

            issues.Should().NotBeEmpty($"`{predicate}` is shown as refused");
            issues.Should().OnlyContain(i => i.Kind == PredicateIssueKind.Refused, $"`{predicate}` is shown as refused");
            issues[0].Message.Length.Should().BeGreaterThan(80, "a refusal gives its reason");
        }
    }

    [Fact]
    public void What_the_text_offers_instead_of_what_it_refuses_is_in_the_language()
    {
        var scope = ExampleScope();
        var start = Dialect.IndexOf("<!-- predicates:refused -->", StringComparison.Ordinal);
        var table = Dialect.Substring(start, Dialect.IndexOf("<!-- /", start + 1, StringComparison.Ordinal) - start);
        // In the "Why not" column, a code span that holds a quantifier is an alternative the text offers.
        var offered = Regex.Matches(table, "`((all|any) [^`]+)`").Select(m => m.Groups[1].Value)
            .Where(p => !p.EndsWith("...", StringComparison.Ordinal) && !FirstCells("predicates:refused").Contains(p)).ToList();

        offered.Should().NotBeEmpty();
        foreach (var predicate in offered)
        {
            PredicateChecker.Check(PredicateParser.Parse(predicate, out var stopped)!, scope, out var issues);
            stopped.Should().BeNull($"`{predicate}` is offered as the way to say it");
            issues.Should().BeEmpty($"`{predicate}` is offered as the way to say it");
        }
    }
}
