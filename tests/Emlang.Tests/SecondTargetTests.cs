using System.Runtime.CompilerServices;
using AwesomeAssertions;
using Emlang.Linting;
using Xunit;

namespace Emlang.Tests;

/// <summary>
/// What a second target had to work out for itself, now offered by the library (kvissig.se,
/// prototypes/lean/s8-generated-bench, RESULTS section 8): which decision model a slice is
/// of; the typed props of a step as it is written; what a value of a scenario IS; `types:`
/// in an order a target can emit; and a lifecycle answer in which "taken" and "not declared"
/// cannot be mistaken for each other. The Lean target uses all five and derives none itself;
/// that its output did not move is held by <see cref="LeanTargetTests"/>.
/// </summary>
public class SecondTargetTests
{
    private static string Root([CallerFilePath] string source = "") =>
        Path.GetFullPath(Path.Combine(Path.GetDirectoryName(source)!, "..", ".."));

    private static string Read(string path) => File.ReadAllText(Path.Combine(Root(), path)).ReplaceLineEndings("\n");

    private static readonly string SmallText = Read("tests/Emlang.Tests/fixtures/lean-small.em.yaml");
    private static readonly EmSpec Small = EmParser.Parse(SmallText);
    private static readonly EmSpec LobAp = EmParser.Parse(Read("rfcs/0001-evidence/lob-ap.em.yaml"));

    private static EmSlice Slice(EmSpec spec, string name) => spec.Sources().SelectMany(d => d.Slices).Single(s => s.Name == name);

    // --- 1. which decision model a slice is of ------------------------------------------------------

    [Theory]
    [InlineData("✍️ Create Supplier", "Supplier")]     // the model of its command
    [InlineData("✍️ Draft Invoice", "Invoice")]
    [InlineData("👀 Payment Run Log", "Invoice")]       // a view slice: the model whose events its tests fold
    public void A_slice_of_the_two_model_testbed_is_of_one_of_them(string slice, string model) =>
        LobAp.ModelOf(slice).Should().Be(model);

    [Fact]
    public void A_slice_is_of_the_model_of_its_state_element_its_command_or_the_events_it_names()
    {
        Small.ModelOf("👀 Decision Model").Should().Be("Counter");   // it holds the state element
        Small.ModelOf("✍️ Count Up").Should().Be("Counter");         // its command's decision tests give that state
        Small.ModelOf("👀 Count").Should().Be("Counter");            // its projection test folds events the model writes
        // A view nothing is said about, and a name that is no slice: none.
        Small.ModelOf("📋 Full Counters").Should().BeNull();
        Small.ModelOf("No such slice").Should().BeNull();

        // Every slice of the testbed that says anything is of one of its two models.
        LobAp.Slices.Select(LobAp.ModelOf).OfType<string>().Distinct().Should().BeEquivalentTo(["Supplier", "Invoice"]);
        LobAp.Slices.Where(slice => LobAp.Chains.Single(c => c.Slice == slice).Commands.Any())
            .Should().OnlyContain(slice => LobAp.ModelOf(slice) != null);
    }

    // --- 2. the typed props of a step as it is written ------------------------------------------------

    [Fact]
    public void A_step_has_its_own_props_typed_in_the_order_written()
    {
        var open = Slice(Small, "✍️ Open Counter").Elements;

        var command = Small.FieldsOf(open.Single(e => e.Type == EmElementType.Command));
        command.Select(f => f.Name).Should().Equal("label", "limit");
        command[1].Type.Should().Be(new EmScalarType(EmScalar.Int, new EmRange(1, 100)));
        command[1].Line.Should().BeGreaterThan(command[0].Line);
        Small.FieldsOf(open.Single(e => e.Type == EmElementType.Event)).Select(f => $"{f.Name}: {f.Type}")
            .Should().Equal("counterId: Guid", "ownerId: Guid", "label: string", "limit: int (1..100)", "openedAt: DateTimeOffset");

        // An initiator has no props, and a bare occurrence has none of its own, though the
        // element it names is declared elsewhere with four.
        Small.FieldsOf(open.Single(e => e.Type == EmElementType.Actor)).Should().BeEmpty();
        var input = Slice(Small, "✍️ Close Counter").Elements[0];
        input.Should().Match<EmNode>(e => e.Type == EmElementType.Event && e.Name == "Counted");
        Small.FieldsOf(input).Should().BeEmpty();
        Small.FindEvent("Counted")!.Fields.Should().HaveCount(4);

        // A default and the `(@param)` note are part of the reading.
        var state = Small.FieldsOf(Slice(Small, "👀 Decision Model").Elements.Single());
        state.Single(f => f.Name == "spare").Default.Should().Be(new EmNumberLiteral(-1, true));
        LobAp.Sources().SelectMany(d => d.Slices).SelectMany(s => s.Elements).SelectMany(LobAp.FieldsOf)
            .Where(f => f.IsParam).Select(f => f.Name).Should().Contain("approverId");
    }

    [Fact]
    public void Every_annotation_of_every_step_is_read_once_and_is_what_the_grammar_reads()
    {
        foreach (var spec in new[] { Small, LobAp })
            foreach (var step in spec.Sources().SelectMany(d => d.Slices).SelectMany(s => s.Elements).Where(e => !e.Type.IsInitiator()))
            {
                var typed = spec.FieldsOf(step);
                typed.Select(f => f.Name).Should().Equal(step.Props.Select(p => p.Key));
                foreach (var (field, prop) in typed.Zip(step.Props))
                    field.Type!.ToString().Should().Be(EmTypeSyntax.ParseProp(prop.Text!, spec.Types.Resolve, out _)!.Type.ToString());
            }
    }

    // --- 3. what a value in a scenario IS ---------------------------------------------------------------

    /// <summary>A view with one prop of the given type, and a test that pins the given value on it.</summary>
    private static EmSpec Pinned(string annotation, string value, char kind = 'v') => EmParser.Parse(
        "types:\n  Phase: open | closed\n  Mark:\n    by: Guid\n    note: string? = none\n"
        + "slices:\n  S:\n    steps:\n      - e: M / Happened\n        props:\n          id: Guid\n"
        + $"      - {kind}: Seen\n        props:\n          p: {annotation}\n"
        + "    tests:\n      t:\n        given:\n          - e: M / Happened\n"
        + (kind == 'v' ? "        then:\n" : "        when:\n") + $"          - {kind}: Seen\n            props:\n              p: {value}\n");

    private static string Reading(string annotation, string value, bool inThen, char kind = 'v')
    {
        var spec = Pinned(annotation, value, kind);
        var test = spec.Tests().Single().Test;
        return spec.Read(kind == 'v' ? test.Then[0] : test.When[0], inThen).Single().Reading.ToString();
    }

    [Theory]
    [InlineData("string", "tea", "text \"tea\"")]
    [InlineData("string", "5", "text \"5\"")]                 // anything is a string
    [InlineData("string", "\"true\"", "text \"true\"")]
    [InlineData("int", "5", "number 5")]
    [InlineData("decimal", "7.50", "number 7.50")]
    [InlineData("int", "anna", "fixture anna")]                // a bare word that is no number names a fixture
    [InlineData("bool", "true", "true")]
    [InlineData("bool", "isOpen", "fixture isOpen")]
    [InlineData("Phase", "open", "case Phase.open")]
    [InlineData("Phase?", "null", "none")]
    [InlineData("string?", "~", "none")]
    [InlineData("Guid", "anna", "fixture anna")]
    [InlineData("Guid", "3f2504e0-4f89-11d3-9a0c-0305e82c3301", "guid 3f2504e0-4f89-11d3-9a0c-0305e82c3301")]
    [InlineData("DateOnly", "2026-09-30", "day 2026-09-30")]
    [InlineData("DateTimeOffset", "2026-09-01T09:00:00Z", "instant 2026-09-01T09:00:00+00:00")]
    [InlineData("DateTimeOffset", "2026-09-01T11:30:00+02:00", "instant 2026-09-01T11:30:00+02:00")]
    [InlineData("Guid[]", "[anna, bo]", "[fixture anna, fixture bo]")]
    [InlineData("Guid[]", "ids", "fixture ids")]
    [InlineData("Mark?", "{ by: anna, note: null }", "Mark { by: fixture anna, note: none }")]
    [InlineData("map<Guid, int>", "{ anna: 3 }", "{fixture anna: number 3}")]
    public void A_value_is_read_against_the_type_its_prop_declares(string annotation, string value, string reading) =>
        Reading(annotation, value, inThen: false).Should().Be(reading);

    [Theory]
    [InlineData("int", "\"5\"", "not a value: the quoted string \"5\" is neither a number nor the name of a fixture")]
    [InlineData("int (0..100)", "101", "not a value: `101` is outside the range (0..100), which is a law on an event, a state or a view")]
    [InlineData("Phase", "ajar", "not a value: 'ajar' is no case of Phase (open, closed)")]
    [InlineData("int", "null", "not a value: `null` is not a value of it: only an optional (`int?`) can be none")]
    [InlineData("Guid[]", "[anna, \"bo\"]", "not a value: item 2: the quoted string \"bo\" is neither a Guid nor the name of a fixture")]
    [InlineData("Mark?", "{ by: anna, colour: red }", "not a value: record 'Mark' has no field 'colour' (by, note)")]
    [InlineData("Guid", "{ a: b }", "not a value: a mapping is not a value of it")]
    public void What_is_no_value_of_the_type_reads_as_that_with_the_reason(string annotation, string value, string reading) =>
        Reading(annotation, value, inThen: false).Should().Be(reading);

    [Fact]
    public void Minted_pins_presence_in_a_then_and_is_a_bare_word_anywhere_else()
    {
        Reading("Guid", "minted", inThen: true).Should().Be("minted");
        Reading("DateTimeOffset", "minted", inThen: true).Should().Be("minted");
        // Whatever the type: on a `string` too. Quoted, it is the text.
        Reading("string", "minted", inThen: true).Should().Be("minted");
        Reading("string", "\"minted\"", inThen: true).Should().Be("text \"minted\"");
        // Outside a `then` it is a bare word like any other.
        Reading("Guid", "minted", inThen: false).Should().Be("fixture minted");
        Reading("string", "minted", inThen: false).Should().Be("text \"minted\"");
        // An enum has cases, and nothing else.
        Reading("Phase", "minted", inThen: true).Should().Be("not a value: 'minted' is no case of Phase (open, closed)");
    }

    [Fact]
    public void A_range_is_a_law_on_an_event_a_state_and_a_view_and_a_domain_on_a_command()
    {
        Reading("int (4..21)", "3", inThen: false, kind: 'c').Should().Be("number 3");
        Reading("int (4..21)", "3", inThen: false, kind: 'v').Should().StartWith("not a value: `3` is outside the range (4..21)");

        // The scenario of the fixture that sends a limit below one is read, and refused by the body.
        var refused = Small.Tests().Single(t => t.Test.Name == "a limit below one is refused").Test;
        Small.Read(refused.When[0], inThen: false).Select(r => $"{r.Prop.Key}: {r.Reading}").Should().Equal("label: text \"x\"", "limit: number -1");
    }

    [Fact]
    public void The_props_of_a_test_element_are_read_with_the_field_each_is_declared_by()
    {
        var opened = Small.Tests().Single(t => t.Test.Name == "a counter can be opened").Test.Then[0];

        var read = Small.Read(opened, inThen: true);
        read.Select(r => $"{r.Prop.Key}: {r.Reading}").Should().Equal(
            "counterId: minted", "label: text \"Visitors: today\"", "limit: number 3", "openedAt: fixture openedAt");
        read.Select(r => r.Field!.Type!.ToString()).Should().Equal("Guid", "string", "int (1..100)", "DateTimeOffset");
        // The reading says where it stands, for a target that has to refuse it.
        read[2].Reading.Line.Should().Be(SmallText.Split('\n').TakeWhile(line => !line.Contains("counterId: minted")).Count() + 1);
        // The step that declares it is the linter's own lookup.
        Small.Declaring(opened).Should().BeSameAs(Slice(Small, "✍️ Open Counter").Elements.Single(e => e.Type == EmElementType.Event));
    }

    [Fact]
    public void The_linter_reports_exactly_the_values_that_do_not_read()
    {
        // One reader. A value the linter reports reads as "not a value", with the linter's reason ...
        var wrong = SmallText.Replace("props: { label: Visitors, total: 1, open: true }", "props: { label: Visitors, total: \"1\", open: true, colour: red }");
        wrong.Should().NotBe(SmallText);
        var spec = EmParser.Parse(wrong);
        var pinned = spec.Tests().Single(t => t.Test.Name == "the count shows the label and the total").Test.Then[0];
        var read = spec.Read(pinned, inThen: true);

        read.Where(r => r.Reading is EmNotAValue).Select(r => $"{r.Prop.Key}: {((EmNotAValue)r.Reading).Problem}").Should().Equal(
            "total: the quoted string \"1\" is neither a number nor the name of a fixture",
            "colour: its element declares no prop of that name");
        Linter.Lint(EmAst.Parse(wrong)).Where(i => i.Rule.StartsWith("em-test-", StringComparison.Ordinal)).Select(i => $"{i.Rule}: {i.Message}").Should().Equal(
            "em-test-value-type: test \"the count shows the label and the total\": prop 'total' of view 'Count' is `int (0..)`, and the quoted string \"1\" is neither a number nor the name of a fixture",
            "em-test-prop-undeclared: test \"the count shows the label and the total\": prop 'colour' is not declared on view 'Count' (label, total, open)");

        // ... and a document that lints has no such value: every value of every scenario reads.
        foreach (var document in new[] { Small, LobAp })
            foreach (var test in document.Tests())
            {
                foreach (var element in test.Test.Given.Concat(test.Test.When))
                    document.Read(element, inThen: false).Should().NotContain(r => r.Reading is EmNotAValue, "{0}", test.Test.Name);
                foreach (var element in test.Test.Then)
                    document.Read(element, inThen: true).Should().NotContain(r => r.Reading is EmNotAValue, "{0}", test.Test.Name);
            }
    }

    // --- 4. `types:` in an order a target can emit -----------------------------------------------------

    [Fact]
    public void A_record_stands_after_the_records_it_holds_and_everything_else_stays_in_document_order()
    {
        var types = LobAp.Types;
        var (written, emitted) = (types.Names(), types.EmitOrder());

        // The testbed declares BulkResult before the SkippedInvoice it holds.
        written.IndexOf("BulkResult").Should().BeLessThan(written.IndexOf("SkippedInvoice"));
        emitted.IndexOf("SkippedInvoice").Should().BeLessThan(emitted.IndexOf("BulkResult"));
        emitted.Should().BeEquivalentTo(written).And.HaveCount(types.Enums.Count + types.Records.Count);
        types.Recursive().Should().BeEmpty();
        // Only what had to move has moved.
        emitted.Where(name => name != "BulkResult").Should().Equal(written.Where(name => name != "BulkResult"));
        foreach (var record in types.Records)
            foreach (var held in record.Fields.Select(f => f.Type).Select(t => t is EmListType l ? l.Of : t is EmOptionalType o ? o.Of : t is EmMapType m ? m.Value : t).OfType<EmRecordType>())
                emitted.IndexOf(held.Name).Should().BeLessThan(emitted.IndexOf(record.Name));

        // Document order is the order written, enums and records together.
        Small.Types.Names().Should().Equal("Phase", "Mark", "Tally");
        Small.Types.EmitOrder().Should().Equal("Phase", "Mark", "Tally");
    }

    [Fact]
    public void Records_that_hold_each_other_have_no_such_order_and_are_named()
    {
        var types = EmParser.Parse("""
            types:
              A:
                b: B?
              B:
                all: A[]
              C:
                a: A?
              E: x | y
              Self:
                next: Self?
            """.ReplaceLineEndings("\n")).Types;

        types.Names().Should().Equal("A", "B", "C", "E", "Self");
        // What can be placed comes first; what cannot comes last, as written.
        types.EmitOrder().Should().Equal("E", "Self", "A", "B", "C");
        // A and B hold each other, C holds one of them. A record that holds only itself is not among them.
        types.Recursive().Should().Equal("A", "B", "C");
    }

    // --- 5. taken, refused, not declared ------------------------------------------------------------------

    [Fact]
    public void Taken_and_not_declared_are_two_answers()
    {
        var counter = Small.Lifecycle("Counter")!;

        counter.Answer("CountUp", "open").Should().Be(new EmAnswer.Taken());
        counter.Answer("CountUp", "closed").Should().Be(new EmAnswer.Refused("CounterClosed"));
        counter.Answer("CountUp", "absent").Should().Be(new EmAnswer.Refused("CounterNotFound"));
        // A command and a position the model has not: the document does not say.
        counter.Answer("Nobody", "open").Should().Be(new EmAnswer.Undeclared());
        counter.Answer("CountUp", "ajar").Should().Be(new EmAnswer.Undeclared());
        counter.Row("CountUp").Select(cell => $"{cell.Key}={cell.Value}").Should().Equal("absent=CounterNotFound", "open=taken", "closed=CounterClosed");

        // A cell the document leaves open (`em-lifecycle-missing`) was null, as a taken one was.
        var open = SmallText.Replace("        otherwise: { closed: CounterClosed }\n", "");
        open.Should().NotBe(SmallText);
        Linter.Lint(EmAst.Parse(open)).Select(i => i.Rule).Should().Contain("em-lifecycle-missing");
        var left = EmParser.Parse(open).Lifecycle("Counter")!;
        left.Answer("CountUp", "closed").Should().Be(new EmAnswer.Undeclared());
        left.Answer("CountUp", "open").Should().Be(new EmAnswer.Taken());
        left.IsTaken("CountUp", "closed").Should().BeFalse();
        left.Row("CountUp").Select(cell => cell.Value.ToString()).Should().Equal("CounterNotFound", "taken", "?");
    }

    [Fact]
    public void A_document_that_lints_has_no_cell_that_is_not_declared()
    {
        var cells = LobAp.Lifecycles.SelectMany(l => l.Commands.SelectMany(c => l.Row(c.Command).Select(cell => cell.Value))).ToList();

        cells.Should().HaveCount(168); // 16 commands by 10 positions, 4 by 2
        cells.Should().NotContain(new EmAnswer.Undeclared());
        cells.OfType<EmAnswer.Taken>().Should().HaveCount(18 + 4);
    }

    // --- the Lean target derives none of it itself ----------------------------------------------------------

    [Theory]
    [InlineData("ParseProp(")]                  // the typed props of a step
    [InlineData("TryNumber(")]                  // what a value is
    [InlineData("TryParse")]
    [InlineData(".LifecycleOf(")]               // which model a slice is of
    [InlineData("IsTaken(")]                    // taken, or not declared
    [InlineData("waiting")]                     // the order of the types
    public void The_Lean_target_reads_what_the_library_read(string derivation) =>
        File.ReadAllText(Path.Combine(Root(), "src", "emlang", "Emlang", "Lean", "LeanTarget.cs")).Should().NotContain(derivation);
}

internal static class Lists
{
    public static int IndexOf(this IReadOnlyList<string> list, string item)
    {
        for (var i = 0; i < list.Count; i++)
            if (list[i] == item)
                return i;
        return -1;
    }
}
