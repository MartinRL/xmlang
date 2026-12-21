using AwesomeAssertions;
using Xunit;

namespace Xmlang.Tests;

/// <summary>
/// The lint rules of 2026-12-20, each with a document on which it fires and one on which it
/// is silent: the five new rules (`xm-cell-empty` has its pair in XmLinterTests), the two the
/// parser feeds (`xm-unknown-key`, `xm-malformed`), and the rules that read a role, now that a
/// persona holds several. The silent document is the toy pair of <see cref="Toy"/>, whose own
/// findings the first test pins; the firing one is the toy with one text replaced.
/// </summary>
public class XmLintRulesTests
{
    [Fact]
    public void The_toy_pair_reports_exactly_what_it_was_written_to_show() =>
        Toy.Lint().Should().Equal(
            new XmFinding("xm-field-untiered", XmSeverity.Warning,
                "surface 'Beställning': view 'Order card' writes a primary list and leaves note in no tier; it joins primary"),
            new XmFinding("xm-command-phase-mismatch", XmSeverity.Warning,
                "surface 'Beställning' offers 'PayOrder' during 'paid', where the Event Model does not take it (during: open)"),
            new XmFinding("xm-persona-waits", XmSeverity.Info,
                "persona 'Kund' waits in phase 'held' of 'Order': FollowOrder, ReleaseOrder are taken there, and her surfaces (Parkerad) render her none of them"));

    // --- what the parser cannot place ------------------------------------------------------------

    [Fact]
    public void A_leftover_role_key_is_an_error_and_no_longer_a_persona_who_is_rendered_nothing()
    {
        var leftover = Toy.Mutated(("roles: [ägare]", "role: ägare"));

        Toy.Lint(leftover).Of("xm-unknown-key").Should().ContainSingle().Which.Should().Be(new XmFinding(
            "xm-unknown-key", XmSeverity.Error,
            "persona 'Ägare' carries the key 'role'; a persona's roles are a list: write `roles: [...]`"));
        // What the key used to hide: the parser passed over it, and the owner held no role.
        Toy.Persona("Ägare", leftover).Roles.Should().BeEmpty();
        Toy.Lint().Of("xm-unknown-key").Should().BeEmpty();
    }

    [Fact]
    public void An_unknown_key_is_an_error_wherever_the_specification_fixes_the_keys()
    {
        var shape = XmParser.Parse("""
            xmlang: "0.6"
            colour: red
            personas:
              Kund:
                roles: [buyer]
                age: 42
            surfaces:
              Butik:
                layout: grid
                compose:
                  - v: Catalog
                    slot: header
                    fields:
                      tertiary: [items]
                  - c: OpenOrder
                    hidden: true
            journeys:
              Köp:
                steps: [ "✍️ Open Order" ]
            labels:
              sv:
                OpenOrder:
                  $tooltip: Öppna
                Catalog:
                  items:
                    $self: Varor
                    colour: red
            """).Shape;

        shape.Should().OnlyContain(f => f.Rule == "xm-unknown-key");
        shape.Select(f => f.Message).Should().Equal(
            "the root carries the key 'colour'; its keys are xmlang, model, personas, surfaces, journeys, labels, tokens",
            "label 'OpenOrder' (sv) carries the key '$tooltip'; the reserved keys are $self, $empty, $confirm, $values",
            "label 'Catalog' (sv), field 'items' carries the key 'colour'; a field's label map takes $self, $empty, $confirm, $values",
            "persona 'Kund' carries the key 'age'; its keys are roles, props",
            "surface 'Butik' carries the key 'layout'; its keys are compose, for, during, props",
            "surface 'Butik', composition item 1 (v: Catalog) carries the key 'slot'; its keys are v, fields, self",
            "surface 'Butik', composition item 1 (v: Catalog), 'fields' carries the key 'tertiary'; its keys are primary, secondary, on-demand",
            "surface 'Butik', composition item 2 (c: OpenOrder) carries the key 'hidden'; its keys are c, prominence, confirm, then",
            "journey 'Köp' carries the key 'steps'; its keys are slices, for, props");
    }

    [Fact]
    public void Free_form_props_and_tokens_take_any_key()
    {
        XmParser.Parse("""
            xmlang: "0.6"
            personas:
              Kund:
                props: { goal: buy tea, device: phone }
            surfaces:
              Butik:
                props: { note: anything }
                compose:
                  - v: Catalog
            journeys:
              Köp:
                props: { owner: someone }
                slices: [ "✍️ Open Order" ]
            tokens:
              color: { brand: { $type: color, $value: "#0B5FFF" } }
            """).Shape.Should().BeEmpty();
        Toy.Xm.Shape.Should().BeEmpty();
    }

    [Fact]
    public void A_value_of_the_wrong_shape_is_an_error_and_is_still_read()
    {
        // A scalar where a list is asked is reported and read as a list of one: the slip does
        // not also turn the persona into an observer, or the surface into one active everywhere.
        var slips = Toy.Mutated(
            ("roles: [ägare]", "roles: ägare"),
            ("    during: [present]", "    during: present"),
            ("    for: [Kund]\n    slices:", "    for: Kund\n    slices:"));

        slips.Shape.Select(f => (f.Rule, f.Message)).Should().Equal(
            ("xm-malformed", "persona 'Ägare': 'roles' must be a list"),
            ("xm-malformed", "surface 'Lager': 'during' must be a list of positions or a map from a decision model to a list of its positions"),
            ("xm-malformed", "journey 'Köp': 'for' must be a list"));
        Toy.Persona("Ägare", slips).Roles.Should().Equal("ägare");
        slips.Surfaces.Single(s => s.Name == "Lager").During.Bare.Should().Equal("present");
        Toy.Lint(slips).Of("xm-malformed").Should().HaveCount(3).And.OnlyContain(f => f.Severity == XmSeverity.Error);

        // A prominence outside the three.
        Toy.Lint(Toy.Mutated(("        prominence: secondary\n\n  Kvitto", "        prominence: huge\n\n  Kvitto")))
            .Of("xm-malformed").Should().ContainSingle().Which.Message.Should().Be(
                "surface 'Beställning': command 'AddNote' prominence 'huge' is not one of primary, secondary, overflow");
        Toy.Lint().Of("xm-malformed").Should().BeEmpty();
    }

    // --- the rules that read a role ---------------------------------------------------------------

    [Fact]
    public void An_automations_role_is_no_role_a_persona_can_hold()
    {
        Toy.Lint(Toy.Mutated(("roles: [ägare]", "roles: [ägare, system]"))).Of("xm-unknown-role").Should().ContainSingle()
            .Which.Message.Should().Be(
                "persona 'Ägare' role 'system' matches no actor initiator role in the Event Model: it is the role of an automation or a translator, and no command is rendered for it");
        Toy.Lint().Of("xm-unknown-role").Should().BeEmpty();
    }

    [Fact]
    public void A_composed_command_that_none_of_the_surfaces_personas_may_send_is_reported()
    {
        // A surface without `for:` applies to every persona, the owner among them: silent.
        Toy.Lint().Of("xm-command-trigger-mismatch").Should().BeEmpty();

        var scoped = Toy.Mutated(("  Parkerad:\n    during: [held]\n    compose:", "  Parkerad:\n    during: [held]\n    for: [Kund, Gäst]\n    compose:"));
        Toy.Lint(scoped).Of("xm-command-trigger-mismatch").Should().ContainSingle().Which.Message.Should().Be(
            "surface 'Parkerad' composes 'ReleaseOrder' for Kund, Gäst, and none of them holds the role of one of its actor initiators (ägare): it is rendered to nobody there");

        // An automation no longer counts as a match: nobody is rendered its command.
        Toy.Lint(Toy.Mutated(("      - v: Shipment", "      - v: Shipment\n      - c: ShipOrder")))
            .Of("xm-command-trigger-mismatch").Should().ContainSingle().Which.Message.Should().Be(
                "surface 'Skickad' composes 'ShipOrder' for Kund, Ägare, Gäst, and none of them holds the role of one of its actor initiators (auto system): it is rendered to nobody there");
    }

    [Fact]
    public void An_origin_that_names_a_surface_must_be_admitted_there_by_a_persona_who_holds_the_role()
    {
        Toy.Lint().Of("xm-origin-mismatch").Should().BeEmpty();

        Toy.Lint(Toy.Mutated(("    during: [open]\n    for: [Ägare]", "    during: [open]\n    for: [Kund]")))
            .Of("xm-origin-mismatch").Should().ContainSingle().Which.Message.Should().Be(
                "initiator '🧑‍💼 Ägare /Hantering' names surface 'Hantering', which admits no persona with role 'ägare'");

        // A surface without `for:` admits every persona and is checked against all of them:
        // once nobody holds the buyer's role, the shop admits no buyer.
        Toy.Lint(Toy.Mutated(("roles: [🛒 Buyer]", "roles: []"))).Of("xm-origin-mismatch").Select(f => f.Message).Should().Contain(
            "initiator '🛒 Buyer /Butik' names surface 'Butik', which admits no persona with role 'buyer'");
    }

    [Fact]
    public void A_then_must_apply_to_the_personas_who_are_rendered_the_command_and_to_no_one_else()
    {
        // The receipt is for the buyer alone; `Beställning` applies to everyone. Only the buyer
        // is rendered PayOrder, so only she ever takes its `then`: no mismatch. (And the receipt
        // is where the default leads: the `then` restates it.)
        var receipt = Toy.Lint(Toy.Mutated(("then: Butik", "then: Kvitto")));
        receipt.Of("xm-then-persona-mismatch").Should().BeEmpty();
        receipt.Of("xm-then-restates-default").Should().ContainSingle().Which.Should().Be(new XmFinding(
            "xm-then-restates-default", XmSeverity.Info,
            "surface 'Beställning': command 'PayOrder' then 'Kvitto' is the destination default"));

        Toy.Lint(Toy.Mutated(("then: Butik", "then: Hantering"))).Of("xm-then-persona-mismatch").Should().ContainSingle()
            .Which.Should().Be(new XmFinding("xm-then-persona-mismatch", XmSeverity.Error,
                "surface 'Beställning': command 'PayOrder' then 'Hantering' does not apply to Kund, to whom 'Beställning' renders the command"));

        // The toy's own `then` is a return that departs from the default.
        Toy.Lint().Of("xm-then-restates-default").Should().BeEmpty();
        Toy.Lint().Of("xm-then-persona-mismatch").Should().BeEmpty();
    }

    [Fact]
    public void Confirm_habituation_is_about_a_habit_and_a_habit_needs_two_commands()
    {
        // One of two on `Beställning`: silent.
        Toy.Lint().Of("xm-confirm-habituation").Should().BeEmpty();
        // One of one: "more than half", and no habit.
        Toy.Lint(Toy.Mutated(("      - v: Order card\n      - c: HoldOrder\n", "      - v: Order card\n      - c: HoldOrder\n        confirm: true\n")))
            .Of("xm-confirm-habituation").Should().BeEmpty();
        // Two of two.
        Toy.Lint(Toy.Mutated(("      - c: AddNote\n        prominence: secondary", "      - c: AddNote\n        confirm: true")))
            .Of("xm-confirm-habituation").Should().ContainSingle().Which.Message.Should().Be(
                "surface 'Beställning': more than half of its commands ask for confirmation");
    }

    // --- positions ----------------------------------------------------------------------------------

    [Fact]
    public void A_during_may_name_present_and_never_absent()
    {
        // `Lager` is bound to `present`, the one position of a stock record that exists.
        Toy.Lint().Of("xm-unknown-phase").Should().BeEmpty();
        Toy.Lint(Toy.Mutated(("during: [present]", "during: { Stock: [present] }"))).Of("xm-unknown-phase").Should().BeEmpty();

        Toy.Lint(Toy.Mutated(("during: [present]", "during: [absent]"))).Of("xm-unknown-phase").Should().ContainSingle()
            .Which.Should().Be(new XmFinding("xm-unknown-phase", XmSeverity.Error,
                "surface 'Lager' during 'absent': a surface about no instance carries no `during`"));
        Toy.Lint(Toy.Mutated(("during: [present]", "during: { Stock: [absent] }"))).Of("xm-unknown-phase").Should().ContainSingle();
        // A phase of another model is no position of this one.
        Toy.Lint(Toy.Mutated(("during: [present]", "during: { Stock: [open] }"))).Of("xm-unknown-phase").Should().ContainSingle()
            .Which.Message.Should().Be("surface 'Lager' during 'Stock: open' is not a declared phase value of 'Stock'");
    }

    [Fact]
    public void A_command_on_a_surface_bound_to_a_phase_that_does_not_take_it_is_a_warning()
    {
        // The toy offers PayOrder in `paid` on purpose (see the first test). Bound to `open` alone: silent.
        Toy.Lint(Toy.Mutated(("    during: [open, paid]\n    compose:", "    during: [open]\n    compose:")))
            .Of("xm-command-phase-mismatch").Should().BeEmpty();
        // A surface without `during` is about no instance and is never reported: the row decides.
        Toy.Lint().Of("xm-command-phase-mismatch").Should().NotContain(f => f.Message.Contains("Arbetslista"));
    }

    [Fact]
    public void A_persona_with_a_surface_in_some_phases_and_none_in_another_has_an_empty_cell()
    {
        Toy.Lint().Of("xm-cell-empty").Should().BeEmpty();

        Toy.Lint(Toy.Mutated(("  Parkerad:\n    during: [held]", "  Parkerad:\n    during: [shipped]")))
            .Of("xm-cell-empty").Select(f => f.Message).Should().Equal(
                "persona 'Kund' has no surface in phase 'held' of 'Order'; she has one in open, paid, shipped",
                "persona 'Ägare' has no surface in phase 'held' of 'Order'; she has one in open, paid, shipped",
                "persona 'Gäst' has no surface in phase 'held' of 'Order'; she has one in open, paid, shipped");
    }

    [Fact]
    public void Only_surfaces_bound_to_one_position_can_be_ambiguous()
    {
        IReadOnlyList<XmFinding> Ambiguous(string surfaces) =>
            XmLinter.Lint(XmParser.Parse("xmlang: \"0.6\"\nsurfaces:\n" + surfaces), Toy.Em).Of("xm-cell-ambiguous");

        Ambiguous("  A:\n    during: [open]\n    compose: [{ v: Order card }]\n  B:\n    during: [open, paid]\n    compose: [{ v: Order card }]\n")
            .Should().ContainSingle();
        // Two surfaces about no instance are two entries of navigation: nothing selects between
        // them, and a surface about no instance never competes with one about an instance.
        Ambiguous("  A:\n    compose: [{ v: Order card }]\n  B:\n    compose: [{ v: Order card }]\n").Should().BeEmpty();
        Ambiguous("  A:\n    compose: [{ v: Order card }]\n  B:\n    during: [open]\n    compose: [{ v: Order card }]\n").Should().BeEmpty();
    }

    // --- the new rules ------------------------------------------------------------------------------

    [Fact]
    public void A_view_item_that_writes_primary_and_leaves_a_projected_prop_untiered_is_reported()
    {
        // One finding on the toy: `Beställning` lists `item` as primary and forgets `note`.
        // Not reported: an item with no `fields` (`Hantering`), and one that writes only
        // `secondary` (`Arbetslista` leaves `items` to the default on purpose).
        Toy.Lint().Of("xm-field-untiered").Should().ContainSingle();

        // A `(@param)` prop is no field: leaving `query` out is leaving nothing out.
        var listed = Toy.Mutated(("      - v: Catalog                      # ", "      - v: Catalog\n        fields:\n          primary: [items]\n      # "));
        Toy.Lint(listed).Of("xm-field-untiered").Should().ContainSingle().Which.Message.Should().Contain("'Beställning'");

        // With every projected prop in a tier: silent.
        Toy.Lint(Toy.Mutated(("          on-demand: [orderId]", "          on-demand: [orderId, note]"))).Of("xm-field-untiered").Should().BeEmpty();
    }

    [Fact]
    public void A_journey_step_only_people_perform_and_none_of_the_journeys_personas_is_one_of_them()
    {
        // The toy's journey ends in a step an automation performs: observed, not performed.
        Toy.Lint().Of("xm-journey-step-unperformable").Should().BeEmpty();

        var held = ("slices: [ \"✍️ Open Order\", \"✍️ Pay\", \"✍️ Ship\" ]", "slices: [ \"✍️ Open Order\", \"✍️ Hold\", \"✍️ Ship\" ]");
        Toy.Lint(Toy.Mutated(held)).Of("xm-journey-step-unperformable").Should().ContainSingle().Which.Should().Be(new XmFinding(
            "xm-journey-step-unperformable", XmSeverity.Warning,
            "journey 'Köp' step '✍️ Hold': 'HoldOrder' is sent by ägare, and no persona of the journey (Kund) holds that role"));

        // A journey for several personas is a relay: fine if any of them performs the step.
        Toy.Lint(Toy.Mutated(held, ("    for: [Kund]\n    slices:", "    for: [Kund, Ägare]\n    slices:")))
            .Of("xm-journey-step-unperformable").Should().BeEmpty();
    }

    [Fact]
    public void A_persona_whose_surfaces_in_a_phase_render_her_none_of_the_commands_taken_there_waits()
    {
        // The buyer in `held` (see the first test). An observer is never reported: she waits
        // everywhere by definition.
        Toy.Lint().Of("xm-persona-waits").Should().ContainSingle().Which.Severity.Should().Be(XmSeverity.Info);
        Toy.Lint().Of("xm-persona-waits").Should().NotContain(f => f.Message.Contains("'Gäst'"));

        // Compose a command she may send that is taken there, and she no longer waits.
        Toy.Lint(Toy.Mutated(("      - c: ReleaseOrder", "      - c: FollowOrder\n      - c: ReleaseOrder")))
            .Of("xm-persona-waits").Should().BeEmpty();
        // A terminal phase (no command is taken in `shipped`) is nobody's wait.
        Toy.Lint().Of("xm-persona-waits").Should().NotContain(f => f.Message.Contains("'shipped'"));
    }

    // --- labels -------------------------------------------------------------------------------------

    [Fact]
    public void A_rejection_label_is_keyed_by_any_rejection_the_Event_Model_declares()
    {
        // The toy labels three: one declared by an `x:` step (CardDeclined), one only by naming
        // it in `otherwise:` (OrderAlreadyPaid), one only by naming it in `absent:` (OrderNotFound).
        Toy.Em.FindRejection("OrderAlreadyPaid").Should().NotBeNull();
        Toy.Lint().Of("xm-orphan-label").Should().BeEmpty();

        // String form only, whichever way it was declared.
        Toy.Lint(Toy.Mutated(("    OrderNotFound: Ordern finns inte.", "    OrderNotFound:\n      $self: Ordern finns inte.")))
            .Of("xm-orphan-label").Should().ContainSingle().Which.Message.Should().Be(
                "label 'OrderNotFound' (sv) is a rejection and takes the string form only");
        Toy.Lint(Toy.Mutated(("    OrderNotFound: Ordern finns inte.", "    OrderLost: Ordern finns inte.")))
            .Of("xm-orphan-label").Should().ContainSingle().Which.Message.Should().Be("label 'OrderLost' (sv) resolves to no element");
    }
}
