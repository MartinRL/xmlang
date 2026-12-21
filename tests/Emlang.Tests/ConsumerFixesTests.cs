using AwesomeAssertions;
using Emlang.Linting;
using Xunit;

namespace Emlang.Tests;

/// <summary>
/// What the first application that read its specs through the library asked for (2026-12-20):
/// one exception type for a refused document, with its position; the configuration document
/// read by the library; a model that never throws on a parsed document; and no second finding
/// for one misspelled type name.
/// </summary>
public class ConsumerFixesTests
{
    [Fact]
    public void A_text_that_is_not_YAML_is_refused_with_its_position_in_the_exception_and_in_the_message()
    {
        var parse = () => EmAst.Parse("slices:\n  S:\n    - c: Do\n      props: { a: [ }\n");

        var refused = parse.Should().Throw<EmSyntaxException>().Which;
        refused.Line.Should().Be(4);
        refused.Column.Should().BeGreaterThan(0);
        refused.Message.Should().StartWith($"yaml parse error at line 4, column {refused.Column}: ");
        // Still a FormatException: a consumer that caught that still does.
        refused.Should().BeAssignableTo<FormatException>();
        refused.InnerException.Should().NotBeNull();
    }

    [Fact]
    public void A_structure_the_dialect_refuses_is_the_same_exception_with_line_and_column()
    {
        var parse = () => EmAst.Parse("slices:\n  S:\n    - c: Do\n      colour: red\n");

        var refused = parse.Should().Throw<EmSyntaxException>().Which;
        // The context a refusal is wrapped in keeps the position of what was refused.
        refused.Message.Should().Be("slice \"S\": unknown key \"colour\" at line 4");
        (refused.Line, refused.Column).Should().Be((4, 7));

        var root = () => EmAst.Parse("- a list is no document\n");
        root.Should().Throw<EmSyntaxException>().Which.Should().Match<EmSyntaxException>(
            e => e.Line == 1 && e.Message == "expected mapping at root, got Sequence at line 1");
        // The model is built from the same parse: the same exception.
        var model = () => EmParser.Parse("foo: 1");
        model.Should().Throw<EmSyntaxException>().Which.Line.Should().Be(1);
    }

    [Fact]
    public void The_configuration_document_is_read_by_the_library()
    {
        var config = LintConfig.Parse("lint:\n  ignore:\n    - em-view-prop-untraced\n    - slice-missing-event\nfmt:\n  keys: short\nother: passed over\n");

        config.Ignore.Should().Equal("em-view-prop-untraced", "slice-missing-event");
        config.FmtKeys.Should().Be("short");
        // What a consumer does with it.
        Linter.Lint(EmAst.Parse("slices:\n  S:\n    - v: Paint\n      props: { colour: string }\n"), config.Ignore)
            .Select(i => i.Rule).Should().NotContain("em-view-prop-untraced");

        LintConfig.Parse("").Should().BeEquivalentTo(LintConfig.Empty);
        LintConfig.Parse("lint:\n").Should().BeEquivalentTo(LintConfig.Empty);
        var broken = () => LintConfig.Parse("lint: [");
        broken.Should().Throw<EmSyntaxException>().Which.Line.Should().BeGreaterThan(0);
    }

    [Fact]
    public void A_misspelled_type_name_is_one_finding_not_two()
    {
        static IReadOnlyList<string> Rules(string annotation, string declared = "Colour") => [.. Linter.Lint(EmAst.Parse(
            $"types:\n  {declared}: red | green\nslices:\n  S:\n    - v: Paint\n      props:\n        colour: {annotation}\n")).Select(i => i.Rule)];

        // `Color` is not declared: that is the finding. That `Colour` is then reached by no prop
        // is its echo, and saying so sends the author to the declaration, which is right.
        Rules("Color").Should().Contain("em-type-unknown").And.NotContain("em-type-unused");
        Rules("Colour").Should().NotContain("em-type-unknown").And.NotContain("em-type-unused");
        // A type nothing reaches, in a document whose every type name resolves, is still reported.
        Rules("string").Should().Contain("em-type-unused").And.NotContain("em-type-unknown");
    }
}
