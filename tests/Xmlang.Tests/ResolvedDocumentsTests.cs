using System.Runtime.CompilerServices;
using AwesomeAssertions;
using Emlang;
using Xunit;

namespace Xmlang.Tests;

/// <summary>What the resolver gives for the documents this repository ships, pinned: the text
/// `xm resolve` prints for the toy pair, the accounts-payable testbed and the time-off sample,
/// and the sample once more as JSON. A change of a default, of a document or of the report
/// fails with a line diff.</summary>
public class ResolvedDocumentsTests
{
    private static string Read(string path, [CallerFilePath] string source = "") =>
        File.ReadAllText(Path.Combine(Path.GetDirectoryName(source)!, "..", "..", path));

    private static (EmSpec Em, XmSpec Xm) Document(string path) =>
        (EmParser.Parse(Read(path + ".em.yaml")), XmParser.Parse(Read(path + ".xm.yaml")));

    private static readonly (EmSpec Em, XmSpec Xm) LobAp = Document("rfcs/0001-evidence/lob-ap");
    private static readonly (EmSpec Em, XmSpec Xm) TimeOff = Document("src/samples/RequestSample/Specs/time-off");

    [Fact]
    public Task ToyPair() => Verifier.Verify(XmReport.Text(Toy.Em, Toy.Xm), extension: "txt");

    [Fact]
    public Task AccountsPayable() => Verifier.Verify(XmReport.Text(LobAp.Em, LobAp.Xm), extension: "txt");

    [Fact]
    public Task TimeOffSample() => Verifier.Verify(XmReport.Text(TimeOff.Em, TimeOff.Xm), extension: "txt");

    [Fact]
    public Task TimeOffSampleAsJson() => Verifier.Verify(XmReport.Json(TimeOff.Em, TimeOff.Xm), extension: "json");

    [Fact]
    public void The_default_destination_returns_the_approver_to_her_inbox()
    {
        // Wish W-11 of the testbed: "after approve, ADVANCE to the next pending invoice (inbox
        // rhythm)", recorded as inexpressible. With `enters:` declared it is the default: the
        // approver's cell in `approved` composes no `Approval queue`, the terminal view of the
        // slice, so she is returned to the first surface without `during` that does.
        var approver = LobAp.Xm.Personas.Single(p => p.Name == "Approver");
        var decision = XmResolver.Resolve(LobAp.Em, LobAp.Xm, new XmSituation(approver, new XmPosition.In("Invoice", "submitted")));

        decision.Current!.Name.Should().Be("InvoiceDecision");
        var approve = decision.Surfaces.Single(s => s.Name == "InvoiceDecision").Commands.Single(c => c.Command == "ApproveInvoice");
        approve.Destination.Should().Be(new XmDestination.To("ApproverHome"));
        // Two state guards to ask the decider about before the button is drawn.
        approve.Enablement.Should().BeOfType<XmEnablement.Taken>().Which.StateGuards
            .Should().Equal("CannotApproveOwnInvoice", "ExceedsApprovalLimit");

        // From the inbox itself the same command stays, and is decided per row.
        var inbox = XmResolver.Resolve(LobAp.Em, LobAp.Xm, new XmSituation(approver, new XmPosition.Absent()))
            .Surfaces.Single(s => s.Name == "ApproverHome").Commands.Single(c => c.Command == "ApproveInvoice");
        inbox.Destination.Should().Be(new XmDestination.Stay());
        inbox.Enablement.Should().BeOfType<XmEnablement.PerInstance>();
    }

    [Fact]
    public void A_release_leads_back_to_where_the_invoice_was_held_from()
    {
        // `enters: [submitted, approved]`: the body picks, and the destination is one surface
        // per phase. For the controller both are the same surface, so it is one destination.
        var controller = LobAp.Xm.Personas.Single(p => p.Name == "Controller");
        XmResolver.Resolve(LobAp.Em, LobAp.Xm, new XmSituation(controller, new XmPosition.In("Invoice", "onHold")))
            .Surfaces.Single(s => s.Name == "InvoiceControllerHeld").Commands.Single(c => c.Command == "ReleaseHold")
            .Destination.Should().Be(new XmDestination.To("InvoiceControllerOpen"));
    }

    [Fact]
    public void A_position_is_named_absent_by_model_and_phase_or_by_a_phase_only_one_model_has()
    {
        XmReport.ParsePosition(Toy.Em, "absent").Should().Be(new XmPosition.Absent());
        XmReport.ParsePosition(Toy.Em, "Order.paid").Should().Be(new XmPosition.In("Order", "paid"));
        XmReport.ParsePosition(Toy.Em, "paid").Should().Be(new XmPosition.In("Order", "paid"));
        XmReport.ParsePosition(Toy.Em, "present").Should().Be(new XmPosition.In("Stock", "present"));
        XmReport.ParsePosition(Toy.Em, "nowhere").Should().BeNull();
    }

    [Fact]
    public void One_situation_is_printed_in_full_for_one_viewer()
    {
        XmReport.Text(Toy.Em, Toy.Xm, "Kund", new XmPosition.In("Order", "paid"), "✍️ Pay")
            .Should().StartWith("persona Kund (roles: 🛒 Buyer)\n  Order.paid, after ✍️ Pay: on Kvitto\n    Butik (written)\n");
        XmReport.Text(Toy.Em, Toy.Xm, XmReport.Unidentified, new XmPosition.Absent())
            .Should().StartWith("viewer without a persona\n  absent: nothing is bound here\n");

        var unknown = () => XmReport.Text(Toy.Em, Toy.Xm, "Nobody");
        unknown.Should().Throw<ArgumentException>().WithMessage("no persona 'Nobody'*");
    }
}
