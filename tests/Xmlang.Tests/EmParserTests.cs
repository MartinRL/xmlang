using AwesomeAssertions;
using Emlang;
using Emlang.Linting;
using Xunit;

namespace Xmlang.Tests;

public class EmParserTests
{
    [Fact]
    public void ShortAndLongElementKeysCollectAlike()
    {
        var em = EmParser.Parse("""
            slices:
              Short:
                - c: DoThing
                - e: Log / ThingDone
                - x: ThingBroken
                - v: Things
              Long:
                - command: DoOther
                - event: Log / OtherDone
                - rejection: OtherBroken
                - view: Others
            """);
        em.Elements.Select(e => (e.Kind, e.Name)).Should().BeEquivalentTo(new[]
        {
            ('c', "DoThing"), ('e', "ThingDone"), ('x', "ThingBroken"), ('v', "Things"),
            ('c', "DoOther"), ('e', "OtherDone"), ('x', "OtherBroken"), ('v', "Others"),
        });
    }

    [Fact]
    public void LaneIsThePrefixBeforeTheFirstSlash()
    {
        // RFC emlang-0003: the swimlane is the text before the first '/', as in the Go reference.
        var em = EmParser.Parse("""
            slices:
              S:
                - e: Shop / Sub / ItemAdded
            """);
        var element = em.Elements.Single();
        element.Lane.Should().Be("Shop");
        element.Name.Should().Be("Sub / ItemAdded");
    }

    [Fact]
    public void PropsRichestOccurrenceDefinesTheElement()
    {
        var em = EmParser.Parse("""
            slices:
              A:
                - e: Shop / ItemAdded
                  props:
                    itemId: Guid
                    quantity: int
              B:
                - e: Shop / ItemAdded
            """);
        em.Elements.Single().Fields.Select(f => (f.Name, f.Annotation, f.Type, f.Line)).Should().Equal(
            ("itemId", "Guid", new EmScalarType(EmScalar.Guid), 5),
            ("quantity", "int", new EmScalarType(EmScalar.Int), 6));
    }

    [Fact]
    public void InitiatorRolesAreDistinctInitiatorLanePrefixes()
    {
        Fixtures.ParsedEm.InitiatorRoles.Should().BeEquivalentTo("owner", "customer");
    }

    [Fact]
    public void SliceKeysAreKeptVerbatim()
    {
        Fixtures.ParsedEm.Slices.Should().Equal("🧑 OpenShop", "🛒 BrowseShop");
    }

    [Fact]
    public void ExtendedSliceFormWithStepsKeyIsCollected()
    {
        var em = EmParser.Parse("""
            slices:
              Extended:
                steps:
                  - c: DoThing
                  - e: Log / ThingDone
            """);
        em.Elements.Select(e => e.Name).Should().BeEquivalentTo("DoThing", "ThingDone");
    }

    [Fact]
    public void TheModelIsBuiltFromTheOneParserAndRefusesWhatItRefuses()
    {
        // EmParser used to walk the YAML by itself and pass over a key it did not know. There
        // is one reader now: what `em lint` cannot parse, the model does not accept either.
        var act = () => EmParser.Parse("""
            slices:
              Extended:
                notes: some prose
                steps:
                  - c: DoThing
            """);
        act.Should().Throw<FormatException>().WithMessage("*unknown slice key \"notes\" at line 3*");
    }

    [Fact]
    public void PhaseValuesComeFromTheStateElementsPhaseEnumAnnotationPerDecisionModel()
    {
        Fixtures.ParsedEm.Phases.Should().ContainKey("Shop").WhoseValue.Should().Equal("closed", "open");
        Fixtures.ParsedEm.PhaseValues.Should().Equal("closed", "open");
    }

    [Fact]
    public void InitiatorsCarryRoleOriginAndKind()
    {
        var em = EmParser.Parse("""
            slices:
              Pay:
                - a: 🧾 Clerk /Invoice list
                - auto: ⚙️ System / Payment run
                - c: Pay
                - e: Invoice / Paid
            """);
        em.Initiators.Should().Equal(
            new EmInitiator("Pay", "🧾 Clerk", "Invoice list", false),
            new EmInitiator("Pay", "⚙️ System", "Payment run", true));
        em.InitiatorRoles.Should().Equal("clerk", "system");
        em.InitiatorsOf("Pay").Should().HaveCount(2);
        em.Chains.Single().TerminalView.Should().BeNull();
    }

    [Fact]
    public void ScenariosReadTheDecisionTests()
    {
        var em = EmParser.Parse("""
            types:
              GamePhase: lobby | started
            slices:
              Start:
                steps:
                  - c: Start
                    props: { gameId: Guid }
                  - x: NotOpen
                  - e: Game / Started
                tests:
                  starts:
                    given:
                      - s: Game
                        props: { phase: lobby }
                    when:
                      - c: Start
                        props: { gameId: g }
                    then:
                      - e: Game / Started
                  rejects:
                    given:
                      - s: Game
                    when:
                      - c: Start
                    then:
                      - x: NotOpen
              Decision Model:
                steps:
                  - s: Game
                    props: { gameId: Guid, phase: GamePhase }
            """);
        em.Scenarios.Should().Equal(
            new EmScenario("Start", "Start", "Game", "lobby", true)
            {
                Position = "lobby", When = "{gameId: g}", Given = "s Game {phase: lobby}",
            },
            new EmScenario("Start", "Start", "Game", null, false)
            {
                Rejection = "NotOpen", Position = "absent", When = "{}", Given = "s Game {}",
            });
    }

    [Fact]
    public void MergeConcatenatesElementsAndDistinctsRolesAndPhases()
    {
        var merged = EmParser.Merge([Fixtures.ParsedEm, Fixtures.ParsedEm]);
        merged.Elements.Should().HaveCount(Fixtures.ParsedEm.Elements.Count * 2);
        merged.Slices.Should().HaveCount(4);
        merged.InitiatorRoles.Should().BeEquivalentTo("owner", "customer");
        merged.PhaseValues.Should().Equal("closed", "open");
    }

    [Fact]
    public void FindViewAndFindCommandNormalizeReferences()
    {
        var em = Fixtures.ParsedEm;
        em.FindView("Storefront")!.Name.Should().Be("Storefront");
        em.FindState("Shop")!.Kind.Should().Be('s');
        em.FindState("State /  Shop ")!.Name.Should().Be("Shop");
        em.FindView("Todo / Outstanding bids")!.Fields.Select(f => (f.Name, f.Annotation, f.Type)).Should().Equal(
            ("bids", "Bid[]", new EmListType(new EmRecordType("Bid"))));
        em.FindView("Ghost").Should().BeNull();
        em.FindCommand("OpenShop")!.Kind.Should().Be('c');
        em.FindCommand("Ghost").Should().BeNull();
    }

    /// <summary>One decision model with phases and its lifecycle declared.</summary>
    private const string Lifecycle = """
        slices:
          Open:
            steps:
              - c: OpenShop
                during: absent
                otherwise: ShopAlreadyOpen
              - e: Shop / ShopOpened
                enters: open
            tests:
              opens:
                given:
                  - s: Shop
                when:
                  - c: OpenShop
                then:
                  - e: Shop / ShopOpened
          Close:
            steps:
              - c: CloseShop
                during: open
                otherwise: ShopNotOpen
              - e: Shop / ShopClosed
                enters: closed
            tests:
              closes:
                given:
                  - s: Shop
                    props: { phase: open }
                when:
                  - c: CloseShop
                then:
                  - e: Shop / ShopClosed
          Decision Model:
            - s: Shop
              absent: ShopNotFound
              props:
                phase: ShopPhase
        types:
          ShopPhase: open | closed
        """;

    [Fact]
    public void TheDeclaredLifecycleIsReadPerDecisionModel()
    {
        var em = EmParser.Parse(Lifecycle);

        em.Lifecycles.Single().Should().BeEquivalentTo(new EmLifecycle(
            "Shop",
            ["absent", "open", "closed"],
            "ShopNotFound",
            [new("OpenShop", ["absent"], "ShopAlreadyOpen"), new("CloseShop", ["open"], "ShopNotOpen")],
            [new("ShopOpened", ["open"]), new("ShopClosed", ["closed"])]));
        em.During("CloseShop").Should().Equal("open");
        em.During("Ghost").Should().BeNull();
    }

    [Fact]
    public void TheLifecycleAnswersEveryCellOfACommand()
    {
        var shop = EmParser.Parse(Lifecycle).LifecycleOf("CloseShop")!;

        shop.Answer("CloseShop", "absent").Should().Be(new EmAnswer.Refused("ShopNotFound"));
        shop.Answer("CloseShop", "open").Should().Be(new EmAnswer.Taken(), "the command is taken there");
        shop.Answer("CloseShop", "closed").Should().Be(new EmAnswer.Refused("ShopNotOpen"));
    }

    [Fact]
    public void ARejectionNamedByTheLifecycleIsDeclaredByThat()
    {
        var em = EmParser.Parse(Lifecycle);

        em.FindRejection("ShopNotFound").Should().NotBeNull();
        em.FindRejection("ShopAlreadyOpen").Should().NotBeNull();
        em.FindRejection("ShopNotOpen").Should().NotBeNull();
    }

    [Fact]
    public void OtherwiseMayAnswerPositionByPosition()
    {
        var text = Lifecycle.Replace(
            "otherwise: ShopAlreadyOpen", "otherwise: { open: ShopAlreadyOpen, closed: ShopClosedForGood }");
        var em = EmParser.Parse(text);
        var shop = em.LifecycleOf("OpenShop")!;

        shop.Find("OpenShop").Should().BeEquivalentTo(new EmCommandLifecycle(
            "OpenShop", ["absent"], null,
            new Dictionary<string, string> { ["open"] = "ShopAlreadyOpen", ["closed"] = "ShopClosedForGood" }));
        shop.Answer("OpenShop", "absent").Should().Be(new EmAnswer.Taken(), "the command is taken there");
        shop.Answer("OpenShop", "open").Should().Be(new EmAnswer.Refused("ShopAlreadyOpen"));
        shop.Answer("OpenShop", "closed").Should().Be(new EmAnswer.Refused("ShopClosedForGood"));
        // Every rejection the mapping names is declared by naming.
        em.FindRejection("ShopClosedForGood").Should().NotBeNull();
        // And the linter's own reading of the document is the same.
        em.Lifecycles.Should().BeEquivalentTo(EmLifecycles.Of(EmAst.Parse(text).SubDocs[0]));
    }

    [Fact]
    public void ACommandOfAModelWithPhasesThatDeclaresNoDuringHasNone() =>
        EmParser.Parse(Lifecycle.Replace("during: open", "# during: open")).During("CloseShop").Should().BeNull();

    [Fact]
    public void DuringDefaultsToPresentOnAModelWithoutPhases()
    {
        var em = EmParser.Parse("""
            slices:
              Rename:
                steps:
                  - c: RenameSupplier
                  - e: Supplier / SupplierRenamed
                tests:
                  renames:
                    given:
                      - s: Supplier
                        props: { supplierId: s1 }
                    when:
                      - c: RenameSupplier
                    then:
                      - e: Supplier / SupplierRenamed
            """);

        em.Lifecycles.Single().Positions.Should().Equal("absent", "present");
        em.During("RenameSupplier").Should().Equal("present");
    }

    [Fact]
    public void ALifecycleKeyOnTheWrongKindOfElementIsTheLintersFindingAndNotAnException()
    {
        // One fact, one channel: the model used to throw what the linter also reported.
        const string text = "slices:\n  S:\n    - e: Shop / ShopOpened\n      during: open\n      otherwise: Nope\n";

        var em = EmParser.Parse(text);
        em.FindEvent("ShopOpened").Should().NotBeNull();
        // The misplaced keys are not read: no lifecycle, and no rejection declared by naming.
        em.Lifecycles.SelectMany(l => l.Commands).Should().BeEmpty();
        em.FindRejection("Nope").Should().BeNull();
        Linter.Lint(EmAst.Parse(text)).Where(i => i.Rule == "em-lifecycle-unknown").Select(i => (i.Line, i.Message)).Should().Contain(
            (4, "`during:` belongs on a command; it is written on event 'ShopOpened'"));
    }

    [Fact]
    public void ALifecycleKeyInsideATestIsTheLintersFindingAndNotAnException()
    {
        const string text =
            "slices:\n  S:\n    steps:\n      - c: Go\n    tests:\n      goes:\n        when:\n          - c: Go\n            during: absent\n";

        EmParser.Parse(text).During("Go").Should().BeNull();
        Linter.Lint(EmAst.Parse(text)).Where(i => i.Rule == "em-lifecycle-unknown").Select(i => (i.Line, i.Message)).Should().Contain(
            (9, "`during:` is written on command 'Go' inside test \"goes\"; lifecycle keys belong in steps, never in a test"));
    }

    [Fact]
    public void AKeyTheRootDoesNotHaveIsRefused()
    {
        var act = () => EmParser.Parse("foo: 1");
        act.Should().Throw<FormatException>().WithMessage("unknown top-level key \"foo\" at line 1");
    }

    [Fact]
    public void ADocumentWithoutSlicesIsAModelOfItsTypesAndNothingElse()
    {
        var em = EmParser.Parse("types:\n  Colour: red | green\n");

        em.Elements.Should().BeEmpty();
        em.Slices.Should().BeEmpty();
        em.Types.Enum("Colour")!.Cases.Should().Equal("red", "green");
    }
}
