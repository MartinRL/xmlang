using System.Runtime.CompilerServices;
using AwesomeAssertions;
using Emlang;
using Emlang.Linting;
using Xunit;

namespace Xmlang.Tests;

/// <summary>The documents this repository ships, held to its own linters: the accounts-payable
/// testbed and the time-off sample. Their lifecycle, their types and their invariants are
/// read through <see cref="EmParser"/>, which is the linter's own reading of the document.</summary>
public class DocumentsTests
{
    private const string LobAp = "rfcs/0001-evidence/lob-ap";
    private const string TimeOff = "src/samples/RequestSample/Specs/time-off";

    private static string Read(string path, [CallerFilePath] string source = "") =>
        File.ReadAllText(Path.Combine(Path.GetDirectoryName(source)!, "..", "..", path));

    [Fact]
    public void The_accounts_payable_testbed_lints_without_an_error()
    {
        var issues = Linter.Lint(EmAst.Parse(Read(LobAp + ".em.yaml")));

        // What is left is a warning about projections that is older than the lifecycle.
        issues.Select(i => i.Rule).Distinct().Should().Equal("em-view-prop-untraced");
    }

    [Fact]
    public void The_accounts_payable_experience_model_has_no_error_and_no_warning()
    {
        var findings = XmLinter.Lint(XmParser.Parse(Read(LobAp + ".xm.yaml")), EmParser.Parse(Read(LobAp + ".em.yaml")));

        // What is left is information: the ten cells in which a persona has a surface and none
        // of the commands taken there is hers (the clerk while an invoice is on hold or
        // scheduled; the approver and the controller on the read-only record). Waiting is a
        // design. Before 2026-12-20 this document linted clean under rules that could not see
        // 14 empty cells, 13 view items with untiered props and 2 journey steps nobody of the
        // journey performs.
        findings.Select(f => (f.Rule, f.Severity)).Distinct().Should().Equal(("xm-persona-waits", XmSeverity.Info));
        findings.Should().HaveCount(10);
    }

    [Fact]
    public void Every_cell_of_the_invoice_matrix_is_answered_by_declaration()
    {
        var invoice = EmParser.Parse(Read(LobAp + ".em.yaml")).Lifecycles.Single(l => l.Model == "Invoice");
        var cells = invoice.Commands.SelectMany(c => invoice.Positions.Select(p => (Command: c, Position: p))).ToList();

        cells.Should().HaveCount(160); // 16 commands by 10 positions
        cells.Count(cell => cell.Command.During!.Contains(cell.Position)).Should().Be(18);
        cells.Where(cell => !cell.Command.During!.Contains(cell.Position))
            .Should().OnlyContain(cell => invoice.Answer(cell.Command.Command, cell.Position) is EmAnswer.Refused);

        // The cells through which a body that passed every test paid a voided invoice
        // (prototypes/lean/s5-lob-lean-first, I4): no scenario looks at them.
        invoice.Answer("SubmitInvoice", "voided").Should().Be(new EmAnswer.Refused("InvoiceNotDraft"));
        invoice.Answer("ExecutePaymentRun", "voided").Should().Be(new EmAnswer.Refused("InvoiceNotScheduled"));
    }

    [Fact]
    public void Every_prop_of_the_accounts_payable_testbed_is_typed()
    {
        var em = EmParser.Parse(Read(LobAp + ".em.yaml"));

        em.Types.Enums.Select(e => e.Name).Should().Equal("InvoicePhase", "SupplierStatus");
        em.Types.Enum("InvoicePhase")!.Cases.Should().Equal(
            "draft", "submitted", "onHold", "approved", "rejected", "scheduled", "paid", "voided", "discarded");
        // Fourteen names in the comments of the untyped document; one of them had two shapes.
        em.Types.Records.Select(r => r.Name).Should().BeEquivalentTo(
            "InvoiceLine", "SupplierRow", "OpenInvoiceRow", "InvoiceRow", "ApprovalRow", "BulkResult", "SkippedInvoice",
            "OutstandingCounts", "OutflowBucket", "AccountOutflow", "AuditEntry", "DuePayment", "ExecutedPayment",
            "PaymentRunRow", "StaleApproval");

        var props = em.Elements.SelectMany(e => e.Fields).Concat(em.Types.Records.SelectMany(r => r.Fields)).ToList();
        props.Should().HaveCountGreaterThan(300).And.OnlyContain(f => f.Type != null);
        // A parenthesis after a type is a range now, never a note.
        props.Select(f => f.Type!.ToString()).Should().Contain("int (0..)").And.Contain("decimal (0..100)");
        props.Select(f => f.Annotation).Should().NotContain(a => a.Contains('|') || a.Contains('<') && !a.StartsWith("map<"));
        em.Phases.Should().ContainKey("Invoice").And.NotContainKey("Supplier");
        em.Model("Invoice")!.PhaseEnum.Should().Be("InvoicePhase");
    }

    [Fact]
    public void The_invoice_model_declares_the_invariants_of_the_corpus_that_the_language_can_say()
    {
        var em = EmParser.Parse(Read(LobAp + ".em.yaml"));

        em.Model("Invoice")!.Invariants
            .Select(i => (i.Sentence, During: i.During is null ? "" : string.Join(" ", i.During), Holds: string.Join(" && ", i.Holds.Select(h => h.Text))))
            .Should().Equal(
                ("outside draft and discarded the total is positive",
                    "submitted onHold approved rejected scheduled paid voided",
                    "totalAmount > 0"),
                ("a hold remembers where it was held from, and nothing else does",
                    "",
                    "phase == onHold implies any h in heldFromPhase, h == submitted or h == approved && phase != onHold implies heldFromPhase is none"),
                ("a paid invoice has a payment run on record",
                    "paid",
                    "paymentRunId is set"));
        em.Model("Invoice")!.Invariants.SelectMany(i => i.Holds).Should().OnlyContain(h => h.Predicate != null);
        em.Model("Invoice")!.Invariants.Select(i => string.Join(",", i.Reads())).Should().Equal(
            "totalAmount", "phase,heldFromPhase", "paymentRunId");
        // The one rule ever asked of a supplier is about another model's state.
        em.Model("Supplier")!.Invariants.Should().BeEmpty();
    }

    [Fact]
    public void The_time_off_sample_lints_clean() =>
        Linter.Lint(EmAst.Parse(Read(TimeOff + ".em.yaml"))).Should().BeEmpty();

    [Fact]
    public void The_time_off_sample_declares_its_types_and_two_invariants()
    {
        var em = EmParser.Parse(Read(TimeOff + ".em.yaml"));

        em.Types.Enum("RequestPhase")!.Cases.Should().Equal("pending", "awaiting_review", "approved", "rejected");
        em.FindState("Request")!.Fields.Select(f => $"{f.Name}: {f.Type}").Should().Equal(
            "requestId: Guid", "employeeId: Guid", "startDate: DateOnly", "endDate: DateOnly", "reason: string",
            "phase: RequestPhase", "managerId: Guid?", "rejectionReason: string?", "createdAt: DateTimeOffset?",
            "approvedAt: DateTimeOffset?", "rejectedAt: DateTimeOffset?");
        var request = em.Model("Request")!;
        request.Invariants.Select(i => (i.Sentence, Holds: i.Holds.Single().Text)).Should().Equal(
            ("a request ends no earlier than it starts", "startDate <= endDate"),
            ("a request under review or decided has a reviewer", "managerId is set"));
        request.Invariants[0].PositionsIn(em.Lifecycle("Request")!).Should().Equal("pending", "awaiting_review", "approved", "rejected");
        request.Invariants[1].PositionsIn(em.Lifecycle("Request")!).Should().Equal("awaiting_review", "approved", "rejected");
    }

    [Fact]
    public void The_time_off_experience_model_lints_clean() =>
        // The judgment that was still to be made is made: the bare `SubmitForm` surface is gone
        // and SubmitRequest is composed on the requester's history.
        XmLinter.Lint(XmParser.Parse(Read(TimeOff + ".xm.yaml")), EmParser.Parse(Read(TimeOff + ".em.yaml")))
            .Should().BeEmpty();

    [Theory]
    [InlineData(LobAp + ".em.yaml")]
    [InlineData(TimeOff + ".em.yaml")]
    public void Formatting_keeps_everything_a_document_declares(string path)
    {
        var text = Read(path);
        var formatted = EmFormatter.Format(EmAst.Parse(text), "short");
        var (before, after) = (EmParser.Parse(text), EmParser.Parse(formatted));

        // Comments are dropped; nothing a rule or a generator reads is lost, the order of the props included.
        Linter.Lint(EmAst.Parse(formatted)).Select(i => i.Rule).Order()
            .Should().Equal(Linter.Lint(EmAst.Parse(text)).Select(i => i.Rule).Order());
        after.Types.Enums.Select(e => (e.Name, string.Join("|", e.Cases)))
            .Should().Equal(before.Types.Enums.Select(e => (e.Name, string.Join("|", e.Cases))));
        after.Types.Records.Select(r => (r.Name, string.Join(";", r.Fields.Select(f => $"{f.Name}: {f.Annotation}"))))
            .Should().Equal(before.Types.Records.Select(r => (r.Name, string.Join(";", r.Fields.Select(f => $"{f.Name}: {f.Annotation}")))));
        after.Elements.Select(e => (e.Kind, e.Name, string.Join(";", e.Fields.Select(f => $"{f.Name}: {f.Type}"))))
            .Should().Equal(before.Elements.Select(e => (e.Kind, e.Name, string.Join(";", e.Fields.Select(f => $"{f.Name}: {f.Type}")))));
        after.Lifecycles.Should().BeEquivalentTo(before.Lifecycles, options => options.WithStrictOrdering());
        after.Models.SelectMany(m => m.Invariants.Select(i => (m.Name, i.Sentence, string.Join(",", i.During ?? []), string.Join(" && ", i.Holds.Select(h => h.Text)))))
            .Should().Equal(before.Models.SelectMany(m => m.Invariants.Select(i => (m.Name, i.Sentence, string.Join(",", i.During ?? []), string.Join(" && ", i.Holds.Select(h => h.Text))))));
        EmFormatter.Format(EmAst.Parse(formatted), "short").Should().Be(formatted);
    }
}
