using AwesomeAssertions;
using Emlang;
using Xunit;

namespace Xmlang.Tests;

/// <summary>
/// The resolver, one test per ruling D1 to D17 (xmlang-spec.md, "Defaults"; the rulings are in
/// kvissig.se docs/analysis/examples-to-laws/proposals/xm-decisions.md, section 2), on the toy
/// pair of <see cref="Toy"/>. Where a ruling needs a document the toy is not, the toy is mutated
/// in the test, one text at a time.
/// </summary>
public class XmResolverTests
{
    // --- roles, personas, cells -----------------------------------------------------------------

    [Fact]
    public void D01_With_no_personas_there_is_one_per_actor_role_named_without_its_decoration()
    {
        // The Event Model writes `🛒 Buyer` and `🧑‍💼 Ägare`; an automation (`⚙️ System`) is no person.
        XmResolver.Personas(Toy.Em, Toy.Silent).Select(p => (p.Name, Roles: string.Join(",", p.Roles)))
            .Should().Equal(("Buyer", "Buyer"), ("Ägare", "Ägare"));

        // Written personas are taken as written.
        XmResolver.Personas(Toy.Em, Toy.Xm).Select(p => p.Name).Should().Equal("Kund", "Ägare", "Gäst");
    }

    [Fact]
    public void D02_Roles_compare_normalized_on_both_sides_with_Unicode_letters_and_case()
    {
        // `🛒 Buyer` in the xm against `🛒 Buyer` in the em; `ägare` against `🧑‍💼 Ägare`: the
        // capital Ä is no ASCII letter, which is where an ASCII-only reading goes wrong.
        Toy.Resolve(Toy.Kund, Toy.Order("open")).Surface("Beställning").Command("PayOrder").Rendered.Should().BeTrue();
        Toy.Resolve(Toy.Ägare, Toy.Order("open")).Surface("Hantering").Command("HoldOrder").Rendered.Should().BeTrue();

        var shouting = Toy.Mutated(("roles: [ägare]", "roles: [\"  ⭐ ÄGARE \"]"));
        Toy.Resolve(Toy.Persona("Ägare", shouting), Toy.Order("open"), xm: shouting)
            .Surface("Hantering").Command("HoldOrder").Rendered.Should().BeTrue();
    }

    [Fact]
    public void D03_A_persona_without_roles_is_an_observer()
    {
        Toy.Gäst.Roles.Should().BeEmpty();
        foreach (var position in XmResolver.Positions(Toy.Em))
        {
            var resolved = Toy.Resolve(Toy.Gäst, position);

            // Surfaces apply to her; no command is rendered to her, composed or bare.
            resolved.Surfaces.Should().Contain(s => s.Name == "Butik");
            resolved.Surfaces.SelectMany(s => s.Commands).Should().OnlyContain(c => !c.Rendered);
            resolved.Surfaces.Should().NotContain(s => s.Kind == XmSurfaceKind.BareForm);
        }

        Toy.Resolve(Toy.Gäst, Toy.Order("open")).Current!.Name.Should().Be("Beställning");
    }

    [Fact]
    public void D04_A_cell_is_a_persona_in_a_position_and_positions_of_two_models_are_never_combined()
    {
        XmResolver.Positions(Toy.Em).Select(p => p.ToString())
            .Should().Equal("absent", "Order.open", "Order.paid", "Order.held", "Order.shipped", "Stock.present");

        // No instance in view: only the surfaces that carry no `during`.
        Toy.Resolve(Toy.Ägare, Toy.Absent).Surfaces.Should().OnlyContain(s => !s.Bound);
        Toy.Resolve(Toy.Ägare, Toy.Absent).Current.Should().BeNull();

        // A surface without `during` is active in every position; a bound one in its own.
        Toy.Resolve(Toy.Ägare, Toy.Order("held")).Surfaces.Select(s => s.Name)
            .Should().Equal("Butik", "Parkerad", "Arbetslista", "👀 History");

        // A model without phases is `present`, and a surface may be bound to that. An order's
        // surfaces are not active there: no product of positions is formed.
        var stock = Toy.Resolve(Toy.Ägare, Toy.Stock);
        stock.Current!.Name.Should().Be("Lager");
        stock.Surfaces.Where(s => s.Bound).Select(s => s.Name).Should().Equal("Lager");

        // `absent` is no position a surface can be bound to: it activates nothing.
        var nowhere = Toy.Mutated(("during: [present]", "during: [absent]"));
        XmResolver.Positions(Toy.Em).Should().NotContain(p =>
            Toy.Resolve(Toy.Persona("Ägare", nowhere), p, null, nowhere).Surfaces.Any(s => s.Name == "Lager"));
    }

    [Fact]
    public void D05_A_bare_during_value_belongs_to_the_one_model_that_has_it_and_a_map_key_is_its_name_exactly()
    {
        // `Kvitto` is written in the map form, `Beställning` in the list form.
        Toy.Resolve(Toy.Kund, Toy.Order("paid")).Surfaces.Where(s => s.Bound).Select(s => s.Name)
            .Should().Equal("Beställning", "Kvitto");

        // The swimlane spelling of a state is not a name: the surface is active nowhere.
        var lane = Toy.Mutated(("during: { Order: [paid] }", "during: { State / Order: [paid] }"));
        Toy.Resolve(Toy.Persona("Kund", lane), Toy.Order("paid"), xm: lane).Surfaces.Should().NotContain(s => s.Name == "Kvitto");
        Toy.Lint(lane).Of("xm-unknown-phase").Should().ContainSingle();
    }

    // --- defaults ---------------------------------------------------------------------------------

    [Fact]
    public void D06_A_slice_a_person_can_use_gives_a_default_surface_of_what_the_written_ones_leave()
    {
        // The whole default experience, of a document that says nothing: one surface per slice a
        // person can use. The automation's slice (Ship) gives none, and neither does its input
        // view (Todo / Unshipped), nor the decision model slice.
        var buyer = Toy.Persona("Buyer", Toy.Silent);
        var silent = Toy.Resolve(buyer, Toy.Absent, xm: Toy.Silent).Surfaces;
        silent.Select(s => s.Name).Should().Equal(
            "👀 Shop", "✍️ Follow Order", "✍️ Open Order", "✍️ Pay", "✍️ Add Note", "✍️ Hold", "✍️ Release", "👀 History", "✍️ Restock");
        silent.SelectMany(s => s.Views).Select(v => v.View).Should().NotContain("Todo / Unshipped").And.NotContain("Shipment");
        silent.Should().OnlyContain(s => s.Kind == XmSurfaceKind.Default && !s.Bound);
        // Every field primary, every action primary, no confirm.
        silent.Single(s => s.Name == "✍️ Pay").Views.Single().Should().BeEquivalentTo(
            new XmResolvedView("Receipt", null, ["orderId", "amount"], [], [], ["orderId", "amount"]));
        silent.Single(s => s.Name == "✍️ Pay").Commands.Single().Should().Match<XmResolvedCommand>(c =>
            c.Command == "PayOrder" && c.Prominence == "primary" && !c.Confirm && c.Rendered);

        // With surfaces written, a slice owes what they leave. Views are owed globally: `Order
        // history` is composed nowhere. Commands are owed per persona: `FollowOrder` is composed
        // nowhere, so the buyer has its bare form (a default surface with no view).
        Toy.Resolve(Toy.Kund, Toy.Absent).Surfaces.Select(s => (s.Name, s.Kind)).Should().Equal(
            ("Butik", XmSurfaceKind.Written), ("✍️ Follow Order", XmSurfaceKind.BareForm), ("👀 History", XmSurfaceKind.Default));

        // (b) An Experience Model can scope a view with `for:`; it cannot take a command from a
        // persona who holds its role. With the shop given to the observer alone, the buyer keeps
        // the bare form of OpenOrder in every position, and is not owed the catalog again.
        var scoped = Toy.Mutated(("  Butik:\n    compose:", "  Butik:\n    for: [Gäst]\n    compose:"));
        foreach (var position in XmResolver.Positions(Toy.Em))
        {
            var kund = Toy.Resolve(Toy.Persona("Kund", scoped), position, xm: scoped);
            kund.Surface("✍️ Open Order").Should().Match<XmResolvedSurface>(s => s.Kind == XmSurfaceKind.BareForm && s.Commands.Single().Rendered);
            kund.Surfaces.SelectMany(s => s.Views).Should().NotContain(v => v.View == "Catalog");
        }

        // An automation's input is shown only where a surface composes it.
        Toy.Resolve(Toy.Ägare, Toy.Order("paid")).Surface("Packning").Views.Select(v => v.View).Should().Contain("Todo / Unshipped");
    }

    [Fact]
    public void D07_The_role_clause_applies_to_composed_commands_and_bare_forms_alike()
    {
        // Composed: the buyer sees the held order and is not rendered its release. The item
        // stays in the output, so that a test can see what was withheld.
        Toy.Resolve(Toy.Kund, Toy.Order("held")).Surface("Parkerad").Command("ReleaseOrder").Rendered.Should().BeFalse();
        Toy.Resolve(Toy.Ägare, Toy.Order("held")).Surface("Parkerad").Command("ReleaseOrder").Rendered.Should().BeTrue();

        // Default: a bare form is owed only to a persona who may send its command.
        var buyer = Toy.Resolve(Toy.Persona("Buyer", Toy.Silent), Toy.Absent, xm: Toy.Silent);
        var owner = Toy.Resolve(Toy.Persona("Ägare", Toy.Silent), Toy.Absent, xm: Toy.Silent);
        buyer.Surface("✍️ Hold").Commands.Should().BeEmpty();
        owner.Surface("✍️ Hold").Command("HoldOrder").Rendered.Should().BeTrue();
        owner.Surface("✍️ Pay").Commands.Should().BeEmpty();
    }

    [Fact]
    public void D08_The_lifecycle_takes_or_refuses_by_declaration_and_a_state_guard_is_asked_of_the_decider()
    {
        var open = Toy.Resolve(Toy.Kund, Toy.Order("open")).Surface("Beställning");
        var paid = Toy.Resolve(Toy.Kund, Toy.Order("paid")).Surface("Beställning");

        // Taken in `open`. CardDeclined is a state guard: a rejection scenario and a success
        // scenario in the same position send the same props from different states.
        open.Command("PayOrder").Enablement.Should().BeOfType<XmEnablement.Taken>().Which.StateGuards.Should().Equal("CardDeclined");
        // Refused in `paid`, with the rejection `otherwise:` declares for that position.
        paid.Command("PayOrder").Enablement.Should().Be(new XmEnablement.Refused("OrderAlreadyPaid"));
        // Taken in both, and nothing to ask.
        open.Command("AddNote").Enablement.Should().BeOfType<XmEnablement.Taken>().Which.StateGuards.Should().BeEmpty();
        paid.Command("AddNote").Enablement.Should().BeOfType<XmEnablement.Taken>();

        // On a surface about no instance: a command taken in `absent` needs none (and
        // OutOfStock is no state guard: the scenario that expects it sends other props).
        Toy.Resolve(Toy.Kund, Toy.Absent).Surface("Butik").Command("OpenOrder").Enablement
            .Should().BeOfType<XmEnablement.Taken>().Which.StateGuards.Should().BeEmpty();
        // Every other command addresses an instance the surface does not fix: a row of a worklist.
        Toy.Resolve(Toy.Ägare, Toy.Absent).Surface("Arbetslista").Command("HoldOrder").Enablement
            .Should().BeOfType<XmEnablement.PerInstance>();

        // ... and for that instance the same two answers, from the lifecycle alone.
        XmResolver.Enablement(Toy.Em, "HoldOrder", Toy.Order("open")).Should().BeOfType<XmEnablement.Taken>();
        XmResolver.Enablement(Toy.Em, "HoldOrder", Toy.Order("held")).Should().Be(new XmEnablement.Refused("OrderNotHoldable"));
        XmResolver.Enablement(Toy.Em, "PayOrder", Toy.Order("held")).Should().Be(new XmEnablement.Refused("OrderOnHold"));
        XmResolver.Enablement(Toy.Em, "PayOrder", Toy.Absent).Should().Be(new XmEnablement.Refused("OrderNotFound"));
        XmResolver.Enablement(Toy.Em, "PayOrder", Toy.Stock).Should().BeOfType<XmEnablement.PerInstance>();

        // A model without phases: taken while it is present.
        Toy.Resolve(Toy.Ägare, Toy.Stock).Surface("Lager").Command("Restock").Enablement.Should().BeOfType<XmEnablement.Taken>();
    }

    [Fact]
    public void D09_Tiers_are_as_written_and_an_unlisted_projected_prop_joins_primary()
    {
        // `note` is listed nowhere: it follows the listed primary fields, in Event Model order.
        Toy.Resolve(Toy.Kund, Toy.Order("open")).Surface("Beställning").Views.Single().Should().BeEquivalentTo(
            new XmResolvedView("Order card", null, ["item", "note"], [], ["orderId"], ["note"]));

        // A `(@param)` prop is an input of the projection: unlisted, it is no field ...
        Toy.Resolve(Toy.Kund, Toy.Absent).Surface("Butik").Views.Single().Should().BeEquivalentTo(
            new XmResolvedView("Catalog", null, ["items"], [], [], ["items"]));
        // ... listed, it stays in the tier written.
        Toy.Resolve(Toy.Ägare, Toy.Absent).Surface("Arbetslista").Views.Single(v => v.View == "Catalog").Should().BeEquivalentTo(
            new XmResolvedView("Catalog", null, ["items"], ["query"], [], ["items"]));
    }

    [Fact]
    public void D10_The_abstract_surface_is_views_then_commands_each_in_compose_order()
    {
        // `Butik` composes its command first; it is rendered after the view all the same.
        var shop = Toy.Resolve(Toy.Kund, Toy.Absent).Surface("Butik");
        shop.Views.Select(v => v.View).Should().Equal("Catalog");
        shop.Commands.Select(c => c.Command).Should().Equal("OpenOrder");

        var order = Toy.Resolve(Toy.Kund, Toy.Order("open")).Surface("Beställning");
        order.Commands.Select(c => (c.Command, c.Prominence, c.Confirm))
            .Should().Equal(("PayOrder", "primary", true), ("AddNote", "secondary", false));
    }

    [Fact]
    public void D11_The_resolver_returns_names_and_labels_are_looked_up_per_locale()
    {
        // Names: the surface is `Butik`, never `Butiken`.
        Toy.Resolve(Toy.Kund, Toy.Absent).Surfaces.Select(s => s.Name).Should().Contain("Butik").And.NotContain("Butiken");

        // With no locale to prefer, the first of the document.
        XmLabels.DefaultLocale(Toy.Xm).Should().Be("sv");
        XmLabels.Of(Toy.Xm, null, "Butik").Should().Be("Butiken");
        XmLabels.Of(Toy.Xm, "en", "Butik").Should().Be("The shop");
        // An element, and a field, without a label is called by its name.
        XmLabels.Of(Toy.Xm, "en", "Kvitto").Should().Be("Kvitto");
        XmLabels.Of(Toy.Xm, null, "Order card", "item").Should().Be("Vara");
        XmLabels.Of(Toy.Xm, null, "Order card", "orderId").Should().Be("orderId");
        // The assent question: `$confirm`, else the command's own label as a question.
        XmLabels.Confirm(Toy.Xm, null, "PayOrder").Should().Be("Betala nu?");
        XmLabels.Confirm(Toy.Xm, "en", "PayOrder").Should().Be("Pay?");
        XmLabels.Confirm(Toy.Xm, null, "AddNote").Should().Be("AddNote?");
        XmLabels.Empty(Toy.Xm, null, "Order card", "note").Should().Be("Ingen anteckning");
        XmLabels.Empty(Toy.Xm, null, "Order card").Should().BeNull();
        XmLabels.Value(Toy.Xm, null, "Order card", "item", "tea").Should().Be("tea");
        // A rejection's label is what a refused or guarded command is disabled with.
        XmLabels.Of(Toy.Xm, null, "OrderAlreadyPaid").Should().Be("Ordern är redan betald.");
        XmLabels.Of(Toy.Xm, null, "CardDeclined").Should().Be("Kortet nekades.");
    }

    // --- navigation -------------------------------------------------------------------------------

    [Fact]
    public void D12_Entry_is_the_first_surface_without_during_else_the_bare_form_of_a_command_taken_in_absent()
    {
        XmResolver.Entry(Toy.Em, Toy.Xm, Toy.Kund).Should().Be("Butik");
        // It is where she starts whether or not it renders her a command: an observer has an entry too.
        XmResolver.Entry(Toy.Em, Toy.Xm, Toy.Gäst).Should().Be("Butik");
        XmResolver.Entry(Toy.Em, Toy.Xm, null).Should().Be("Butik");

        // No such surface: the bare form of the first command she may send that is taken in
        // `absent`. `Follow Order` comes first in the Event Model and needs an order to exist.
        var scoped = Toy.Mutated(("  Butik:\n    compose:", "  Butik:\n    for: [Gäst]\n    compose:"));
        XmResolver.Entry(Toy.Em, scoped, Toy.Persona("Kund", scoped)).Should().Be("✍️ Open Order");
        XmResolver.Entry(Toy.Em, Toy.Silent, Toy.Persona("Buyer", Toy.Silent)).Should().Be("✍️ Open Order");

        // None taken in `absent`: the bare form of the first command she may send.
        var stranded = Toy.Mutated(
            ("  Butik:\n    compose:", "  Butik:\n    for: [Gäst]\n    compose:"),
            ("    during: [open]\n    for: [Ägare]", "    during: [open]\n    for: [Gäst]"),
            ("    during: [paid]\n    for: [Ägare]", "    during: [paid]\n    for: [Gäst]"),
            ("  Arbetslista:\n    for: [Ägare]", "  Arbetslista:\n    for: [Gäst]"));
        XmResolver.Entry(Toy.Em, stranded, Toy.Persona("Ägare", stranded)).Should().Be("✍️ Hold");
        // A viewer without a persona: the one command no surface composes that she can send.
        XmResolver.Entry(Toy.Em, scoped, null).Should().Be("✍️ Follow Order");
    }

    [Fact]
    public void D13_Global_navigation_is_the_surfaces_without_during_that_apply_in_document_order()
    {
        XmResolver.Navigation(Toy.Xm, Toy.Kund).Should().Equal("Butik");
        XmResolver.Navigation(Toy.Xm, Toy.Ägare).Should().Equal("Butik", "Arbetslista");
        XmResolver.Navigation(Toy.Xm, null).Should().Equal("Butik");

        // A terminal phase is one in which no command is taken: `shipped`. Its surface offers a
        // return to the entry surface, which is the transformer's to draw.
        Toy.Em.Lifecycle("Order")!.Commands.Should().NotContain(c => c.During!.Contains("shipped"));
    }

    [Fact]
    public void D14_The_destination_is_then_or_the_surface_for_the_phase_the_commands_events_enter()
    {
        // A written `then`.
        Toy.Resolve(Toy.Kund, Toy.Order("open")).Surface("Beställning").Command("PayOrder").Destination
            .Should().Be(new XmDestination.To("Butik"));
        // Without it: PayOrder enters `paid`, and the surface of the buyer's cell there that
        // composes the slice's terminal view (Receipt) is the receipt.
        var plain = Toy.Mutated(("        then: Butik", "        prominence: primary"));
        Toy.Resolve(Toy.Persona("Kund", plain), Toy.Order("open"), xm: plain).Surface("Beställning").Command("PayOrder").Destination
            .Should().Be(new XmDestination.To("Kvitto"));

        // From a surface about no instance: OpenOrder enters `open`.
        Toy.Resolve(Toy.Kund, Toy.Absent).Surface("Butik").Command("OpenOrder").Destination
            .Should().Be(new XmDestination.To("Beställning"));

        // No event of the slice enters a phase: the issuing position, and there the issuing
        // surface composes the terminal view. She stays.
        Toy.Resolve(Toy.Kund, Toy.Order("paid")).Surface("Beställning").Command("AddNote").Destination
            .Should().Be(new XmDestination.Stay());

        // No surface of the owner's cell in `held` composes the terminal view of Hold (the
        // worklist): the first surface without `during` that does. Back to the worklist.
        Toy.Resolve(Toy.Ägare, Toy.Order("open")).Surface("Hantering").Command("HoldOrder").Destination
            .Should().Be(new XmDestination.To("Arbetslista"));
        // ... and from the worklist itself that is the issuing surface: stay.
        Toy.Resolve(Toy.Ägare, Toy.Absent).Surface("Arbetslista").Command("HoldOrder").Destination
            .Should().Be(new XmDestination.Stay());

        // `enters` is a list (back to where it was held from): one destination per phase.
        Toy.Resolve(Toy.Ägare, Toy.Order("held")).Surface("Parkerad").Command("ReleaseOrder").Destination
            .Should().BeOfType<XmDestination.ByPhase>().Which.SurfaceByPhase
            .Should().Equal(new Dictionary<string, string> { ["open"] = "Hantering", ["paid"] = "Packning" });
    }

    [Fact]
    public void D15_Selection_within_a_cell_is_by_the_slice_whose_event_last_advanced_the_viewer()
    {
        // One bound surface in the cell: that one.
        Toy.Resolve(Toy.Kund, Toy.Order("open")).Current!.Name.Should().Be("Beställning");

        // Two in the buyer's cell in `paid`: the one composing the terminal view of the slice.
        Toy.Resolve(Toy.Kund, Toy.Order("paid"), "✍️ Pay").Current!.Name.Should().Be("Kvitto");
        Toy.Resolve(Toy.Kund, Toy.Order("paid"), "✍️ Add Note").Current!.Name.Should().Be("Beställning");
        // No event known, or one whose terminal view no surface of the cell composes: a surface
        // rendering her a command that is taken there comes first; then document order.
        Toy.Resolve(Toy.Kund, Toy.Order("paid")).Current!.Name.Should().Be("Beställning");
        Toy.Resolve(Toy.Kund, Toy.Order("paid"), "✍️ Hold").Current!.Name.Should().Be("Beställning");
        // The owner's cell in `open` holds `Beställning` first in document order, and it renders
        // her nothing; `Hantering` renders her a command that is taken there.
        Toy.Resolve(Toy.Ägare, Toy.Order("open")).Current!.Name.Should().Be("Hantering");

        // An event advances every viewer but a peer: one who holds a role of its slice's actors
        // and was not its actor.
        XmResolver.Advances(Toy.Em, Toy.Kund, "✍️ Pay", viewerIsActor: true).Should().BeTrue();
        XmResolver.Advances(Toy.Em, Toy.Kund, "✍️ Pay", viewerIsActor: false).Should().BeFalse();
        XmResolver.Advances(Toy.Em, Toy.Ägare, "✍️ Pay", viewerIsActor: false).Should().BeTrue();
        XmResolver.Advances(Toy.Em, Toy.Kund, "✍️ Ship", viewerIsActor: false).Should().BeTrue();
        // Whoever holds no role is nobody's peer: an observer and a viewer without a persona
        // are advanced by every event (ViewerWithoutPersonaTests, DecidedGamesTests).
        XmResolver.Advances(Toy.Em, Toy.Gäst, "✍️ Pay", viewerIsActor: false).Should().BeTrue();
        XmResolver.Advances(Toy.Em, null, "✍️ Pay", viewerIsActor: false).Should().BeTrue();
        XmResolver.Advances(Toy.Em, null, "✍️ Ship", viewerIsActor: false).Should().BeTrue();

        // The rule is about capacity, so it is worded by role: a persona who also holds the
        // buyer's role is not moved by another buyer's payment, whatever she is called.
        var both = Toy.Mutated(("personas:\n  Kund:", "personas:\n  Båda:\n    roles: [ägare, buyer]\n  Kund:"));
        XmResolver.Advances(Toy.Em, Toy.Persona("Båda", both), "✍️ Pay", viewerIsActor: false).Should().BeFalse();
        XmResolver.Advances(Toy.Em, Toy.Persona("Båda", both), "✍️ Hold", viewerIsActor: false).Should().BeFalse();

        // Over a history: the most recent event that advanced her and whose slice's terminal
        // view a surface of her cell composes. A peer's note does not advance her; the owner's
        // hold does, and ends in a view her cell does not compose.
        XmHistoryEvent[] history =
        [
            new("✍️ Open Order", true), new("✍️ Pay", true), new("✍️ Add Note", false), new("✍️ Hold", false),
        ];
        var last = XmResolver.LastAdvancing(Toy.Em, Toy.Xm, Toy.Kund, Toy.Order("paid"), history);
        last.Should().Be("✍️ Pay");
        Toy.Resolve(Toy.Kund, Toy.Order("paid"), last).Current!.Name.Should().Be("Kvitto");

        // The slice an event belongs to is the one in which it follows a command.
        XmResolver.SliceOf(Toy.Em, "OrderPaid").Should().Be("✍️ Pay");
        XmResolver.SliceOf(Toy.Em, "Nothing").Should().BeNull();
    }

    [Fact]
    public void D16_A_viewer_without_a_persona_lacks_an_identity_not_a_role()
    {
        // She sees the surfaces with no `for:` ...
        var nowhere = Toy.Resolve(null, Toy.Absent);
        nowhere.Surfaces.Select(s => s.Name).Should().Equal("Butik", "✍️ Follow Order", "👀 History");
        // ... and is rendered a command only if it can be sent without an actor identity:
        // OrderOpened carries `buyerId` and OpenOrder does not, so the event mints it.
        nowhere.Surface("Butik").Command("OpenOrder").Rendered.Should().BeTrue();

        // PayOrder and AddNote carry `buyerId`: a viewer who has none cannot send them.
        var open = Toy.Resolve(null, Toy.Order("open"));
        open.Surface("Beställning").Commands.Should().OnlyContain(c => !c.Rendered);
        // At an instance she is routed to the bare form of the first such command taken there.
        open.Current!.Name.Should().Be("✍️ Follow Order");
        Toy.Resolve(null, Toy.Order("held")).Current!.Name.Should().Be("✍️ Follow Order");
        Toy.Resolve(null, Toy.Order("shipped")).Current!.Name.Should().Be("Skickad");

        // The weakness the ruling names: ReleaseOrder carries no identity either (the server
        // stamps `releasedBy`), and `Parkerad` has no `for:`. A surface without `for:` that
        // composes such a command offers it to anyone.
        Toy.Resolve(null, Toy.Order("held")).Surface("Parkerad").Command("ReleaseOrder").Rendered.Should().BeTrue();
        // What a `for:` scopes she does not get back as a bare form: she holds no role.
        Toy.Resolve(null, Toy.Order("open")).Surfaces.Should().NotContain(s => s.Name == "✍️ Hold");

        // Which persona a viewer is, is the transformer's input. Where roles are taken by
        // acting: the persona with the fewest roles that holds every role she has acted in.
        XmResolver.PersonaFor(Toy.Em, Toy.Xm, ["buyer"])!.Name.Should().Be("Kund");
        XmResolver.PersonaFor(Toy.Em, Toy.Xm, ["🧑‍💼 Ägare"])!.Name.Should().Be("Ägare");
        XmResolver.PersonaFor(Toy.Em, Toy.Xm, []).Should().BeNull();
        XmResolver.PersonaFor(Toy.Em, Toy.Xm, ["buyer", "ägare"]).Should().BeNull();
        var both = Toy.Mutated(("personas:\n  Kund:", "personas:\n  Båda:\n    roles: [ägare, buyer]\n  Kund:"));
        XmResolver.PersonaFor(Toy.Em, both, ["buyer"])!.Name.Should().Be("Kund");
        XmResolver.PersonaFor(Toy.Em, both, ["buyer", "ägare"])!.Name.Should().Be("Båda");
    }

    [Fact]
    public void D17_One_document_per_file_and_several_model_files_are_read_as_one()
    {
        // A second YAML document in an Experience Model is not read, and said so.
        XmParser.Parse("xmlang: \"0.6\"\n---\nxmlang: \"0.6\"\n").Shape.Should().ContainSingle()
            .Which.Rule.Should().Be("xm-malformed");

        // Several model files are concatenated in the order written. This one adds a slice a
        // translator initiates: an outside system, no person.
        var bank = EmParser.Parse("""
            slices:
              ✍️ Import Payment:
                steps:
                  - t: 🏦 Bank /Webhook
                  - c: RecordBankPayment
                    props: { orderId: Guid, reference: string }
                  - e: Order / BankPaymentRecorded
                    props: { orderId: Guid, reference: string }
                  - v: Bank statement
                    props: { reference: string }
            """);
        var merged = EmParser.Merge([Toy.Em, bank]);
        merged.Slices.Should().StartWith(Toy.Em.Slices).And.EndWith("✍️ Import Payment");
        // Initiators attach to the first command of their slice; only an actor's role is a role.
        merged.InitiatorsOf("RecordBankPayment").Should().ContainSingle().Which.IsTranslator.Should().BeTrue();
        merged.ActorRoles().Should().Equal("buyer", "ägare");
        XmResolver.Personas(merged, Toy.Silent).Select(p => p.Name).Should().Equal("Buyer", "Ägare");
        XmResolver.Resolve(merged, Toy.Silent, new XmSituation(XmResolver.Personas(merged, Toy.Silent)[0], Toy.Absent))
            .Surfaces.Should().NotContain(s => s.Name == "✍️ Import Payment");
        XmLinter.Lint(XmParser.Parse("xmlang: \"0.6\"\npersonas:\n  Bank:\n    roles: [bank]\n"), merged)
            .Should().ContainSingle().Which.Should().Be(new XmFinding("xm-unknown-role", XmSeverity.Warning,
                "persona 'Bank' role 'bank' matches no actor initiator role in the Event Model: it is the role of an automation or a translator, and no command is rendered for it"));

        // A slice two model documents declare is an error.
        Toy.Lint(em: EmParser.Merge([Toy.Em, bank, bank])).Of("xm-model-collision").Should().ContainSingle()
            .Which.Should().Be(new XmFinding("xm-model-collision", XmSeverity.Error,
                "slice '✍️ Import Payment' is declared by 2 of the model documents"));
        Toy.Lint(em: merged).Of("xm-model-collision").Should().BeEmpty();
    }
}
