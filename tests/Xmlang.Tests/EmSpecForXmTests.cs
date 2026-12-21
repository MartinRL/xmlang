using AwesomeAssertions;
using Emlang;
using Emlang.Linting;
using Xunit;

namespace Xmlang.Tests;

/// <summary>What the resolver reads off an Event Model beside the lifecycle (EmSpec, "what
/// xmlang's resolver reads"): the kind of an initiator, the views an automation decides from,
/// the actor prop of a command's events, the phases a command leads to, and scenarios that can
/// be compared. All of it comes from the one reader of the YAML; nothing here is parsed twice.</summary>
public class EmSpecForXmTests
{
    [Fact]
    public void An_initiator_is_an_actor_an_automation_or_a_translator()
    {
        var em = EmParser.Parse("""
            slices:
              Pay:
                - a: 🧾 Clerk /Invoice list
                - auto: ⚙️ System / Payment run
                - t: 🏦 Bank /Webhook
                - c: Pay
                - e: Invoice / Paid
            """);

        em.Initiators.Select(i => (i.NormalizedRole, Actor: i.IsActor(), i.IsAutomation, i.IsTranslator)).Should().Equal(
            ("clerk", true, false, false), ("system", false, true, false), ("bank", false, false, true));
        // Only an actor is a person: only an actor's role is a role a persona can hold.
        em.ActorRoles().Should().Equal("clerk");
        em.InitiatorRoles.Should().Equal("clerk", "system", "bank");
    }

    [Fact]
    public void A_role_is_named_without_its_decoration_and_with_its_case()
    {
        EmNames.UndecoratedRole("🧑‍🎓 Player").Should().Be("Player");
        EmNames.UndecoratedRole("  host ").Should().Be("host");
        EmNames.NormalizeRole("🧑‍💼 Ägare").Should().Be("ägare");
    }

    [Fact]
    public void The_views_that_stand_before_an_automation_are_its_inputs()
    {
        // "An automation names a processor that decides from a view": Todo / Unshipped. The
        // view after the command (Shipment) is what the slice ends in, not an input.
        Toy.Em.AutomationInputs().Select(v => (v.Lane, v.Name)).Should().Equal(("Todo", "Unshipped"));
        Fixtures.ParsedEm.AutomationInputs().Should().BeEmpty();
    }

    [Fact]
    public void The_actor_prop_of_a_commands_events_says_whether_the_command_carries_an_identity()
    {
        // Decider rule 8, the definition `em-actor-identity` counts by: `<role>Id` or `<verb>By`.
        Toy.Em.ActorPropsOf("PayOrder").Should().Equal("buyerId");
        Toy.Em.ActorPropsOf("OpenOrder").Should().Equal("buyerId");
        Toy.Em.ActorPropsOf("HoldOrder").Should().Equal("heldBy");
        Toy.Em.ActorPropsOf("Restock").Should().Equal("restockedBy");
        // No actor initiates it: its event names no actor.
        Toy.Em.ActorPropsOf("ShipOrder").Should().BeEmpty();

        // PayOrder(orderId, buyerId) says who pays. OpenOrder(item) does not: its event mints
        // the buyer's identity, so a viewer who has none yet can send it.
        Toy.Em.CarriesActorIdentity("PayOrder").Should().BeTrue();
        Toy.Em.CarriesActorIdentity("AddNote").Should().BeTrue();
        Toy.Em.CarriesActorIdentity("OpenOrder").Should().BeFalse();
        Toy.Em.CarriesActorIdentity("FollowOrder").Should().BeFalse();
        Toy.Em.CarriesActorIdentity("HoldOrder").Should().BeFalse();
        Toy.Em.CarriesActorIdentity("ShipOrder").Should().BeFalse();
    }

    [Fact]
    public void A_command_leads_to_the_phases_the_last_event_of_its_slice_enters()
    {
        Toy.Em.EntersOf("OpenOrder").Should().Equal("open");
        Toy.Em.EntersOf("ReleaseOrder").Should().Equal("open", "paid");
        // No event of the slice enters a phase: the phase stays.
        Toy.Em.EntersOf("AddNote").Should().BeNull();
        Toy.Em.EntersOf("Restock").Should().BeNull();
        Toy.Em.EntersOf("NoSuchCommand").Should().BeNull();
    }

    [Fact]
    public void Scenarios_carry_what_makes_them_comparable()
    {
        var pay = Toy.Em.Scenarios.Where(s => s.Command == "PayOrder").ToList();

        pay.Select(s => (s.Position, s.Rejection, s.Success)).Should().Equal(
            ("open", null, true), ("open", "CardDeclined", false), ("paid", "OrderAlreadyPaid", false));
        // The same command from another state: what makes CardDeclined a state guard.
        pay[0].When.Should().Be("{buyerId: b1, orderId: o1}").And.Be(pay[1].When);
        pay[0].Given.Should().Be("s Order {cardOnFile: true, phase: open}").And.NotBe(pay[1].Given);
        // A state given without props is the absent model; a model without phases is present.
        Toy.Em.Scenarios.Where(s => s.Command == "Restock").Select(s => s.Position).Should().Equal("absent", "present");
    }

    [Fact]
    public void Canonical_text_ignores_the_order_of_keys_and_keeps_what_YAML_reads()
    {
        static string When(string props) => EmParser.Parse(
            "slices:\n  S:\n    steps:\n      - c: Do\n      - e: T / Done\n    tests:\n      t:\n        given: [ { s: T } ]\n"
            + $"        when: [ {{ c: Do, props: {props} }} ]\n        then: [ {{ e: T / Done }} ]\n").Scenarios.Single().When;

        When("{ a: x, b: [1, 2], c: { k: v } }").Should().Be("{a: x, b: [1, 2], c: {k: v}}");
        When("{ b: 1, a: 2 }").Should().Be(When("{ a: 2, b: 1 }"));
        // A quoted `"x"` is the string `x`; a quoted `"5"` is a string and no number.
        When("{ a: \"x\" }").Should().Be(When("{ a: x }"));
        When("{ a: \"5\" }").Should().NotBe(When("{ a: 5 }"));
        When("{ a: null }").Should().Be(When("{ a: ~ }")).And.NotBe(When("{ a: \"null\" }"));
    }

    [Fact]
    public void The_toy_Event_Model_lints_with_nothing_but_untraced_view_props() =>
        // It carries no projection tests; every lifecycle, type and decider rule holds.
        Linter.Lint(EmAst.Parse(Toy.EmText)).Select(i => i.Rule).Distinct().Should().Equal("em-view-prop-untraced");
}
