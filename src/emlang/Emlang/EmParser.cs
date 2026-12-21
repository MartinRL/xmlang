using System;
using System.Collections.Generic;
using System.Linq;
using Emlang.Linting;
using Emlang.Predicates;

namespace Emlang;

/// <summary>One c:/e:/x:/v:/s: element as the document declares it. Lane is the prefix
/// before the FIRST slash ("Game" for events, "Todo" for a todo view, "" for bare commands,
/// rejections and states). Names stay RAW camelCase: xm references them verbatim, and what a
/// name becomes in C# is a generator's convention. Kind 's' is a decision model; the swimlane
/// text carries no meaning. Fields are the typed props, in the order written.</summary>
public record EmElement(char Kind, string Lane, string Name, IReadOnlyList<EmField> Fields)
{
    public int Line { get; init; }

    public int Column { get; init; }
}

/// <summary>One initiator of a slice: Role is the raw swimlane, Origin the free text after the
/// slash. Its kind is one of three (emlang-dialect.md, "Elements"): an actor (`a:`, a role
/// that decides on a screen), an automation (`auto:`, a processor that decides from a view)
/// or a translator (`t:`, an outside system whose event is translated into a command). Only
/// an actor is a person: only an actor's role is a role a persona can hold.</summary>
public record EmInitiator(string Slice, string Role, string Origin, bool IsAutomation)
{
    /// <summary>True for a `t:` initiator.</summary>
    public bool IsTranslator { get; init; }

    public string NormalizedRole => EmNames.NormalizeRole(Role);

    // A method, not a property: the snapshot tests serialize data, never derivations.
    public bool IsActor() => !IsAutomation && !IsTranslator;
}

/// <summary>A slice's ordered steps as referenced (kind + lane + name), the projection xmlang's
/// navigation defaults read: the command, its rejections and events, and the terminal view.</summary>
public record EmSliceChain(string Slice, IReadOnlyList<EmElement> Steps)
{
    public IEnumerable<EmElement> Commands => Steps.Where(e => e.Kind == 'c');
    public EmElement? TerminalView => Steps.LastOrDefault(e => e.Kind == 'v');
}

/// <summary>One decision test: the command, the state it gives (null when malformed), the
/// phase pinned on that state, and whether the outcome is events (success) or a rejection.
/// Beside them what makes two scenarios comparable: the rejection's name, the position the
/// given state is in, and the `when` props and the `given` as canonical text.</summary>
public record EmScenario(string Slice, string Command, string? State, string? Phase, bool Success)
{
    /// <summary>The rejection the test expects (the first `x:` of its `then`); null for a success.</summary>
    public string? Rejection { get; init; }

    /// <summary>The position the given state is in, as the lifecycle rules read it: `absent`
    /// for a state given without props, the pinned phase, `present` for a model without
    /// phases. Null when the test gives no single state, or no phase the model has.</summary>
    public string? Position { get; init; }

    /// <summary>The props of the `when` command as canonical text (keys sorted, values as
    /// YAML reads them). For comparison only: two scenarios send the same command when these
    /// are equal.</summary>
    public string When { get; init; } = "";

    /// <summary>The `given` section as canonical text, for comparison only.</summary>
    public string Given { get; init; } = "";
}

/// <summary>Values and elements of a test as canonical text: the order of the keys does not
/// count, and a scalar is what YAML reads (a quoted `"5"` is a string and differs from the
/// number `5`; a quoted `"abc"` is the string `abc`).</summary>
internal static class EmCanonical
{
    public static string Elements(IEnumerable<EmNode> elements) =>
        string.Join("; ", elements.Select(e =>
            $"{e.Type.Kind()} {(e.Type == EmElementType.State || e.Swimlane.Length == 0 ? "" : e.Swimlane + " / ")}{e.Name} {Props(e.Props)}"));

    public static string Props(IEnumerable<EmProp> props) =>
        "{" + string.Join(", ", props.OrderBy(p => p.Key, StringComparer.Ordinal).Select(p => $"{p.Key}: {Value(p.Value)}")) + "}";

    private static string Value(EmValue value) => value switch
    {
        EmScalarValue { IsNull: true } => "~",
        EmScalarValue scalar => scalar.IsQuoted && ReadsAsNoString(scalar.Text) ? "\"" + scalar.Text + "\"" : scalar.Text,
        EmListValue list => "[" + string.Join(", ", list.Items.Select(Value)) + "]",
        EmMapValue mapping => Props(mapping.Entries),
        _ => "~",
    };

    private static bool ReadsAsNoString(string text) =>
        text.Length == 0 || text is "true" or "false" or "null" or "~"
        || decimal.TryParse(text, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out _);
}

/// <summary>One test with the slice it stands in. The test is the syntax node: its `given`,
/// `when` and `then` elements, and on each the props with their values as written (a bare
/// word, a number, a list, a mapping) and their lines.</summary>
public record EmSpecTest(string Slice, EmTest Test);

/// <summary>
/// One Event Model document as data: what xm references resolve against, and what a
/// generator emits from. Elements are the declared elements in document order (the
/// occurrence with the most props declares an element; a rejection named only by the
/// lifecycle comes last). Beside them: slice keys, initiators, slice chains, decision
/// scenarios, the root `types:` section, the declared lifecycle of every decision model, and
/// per model its derived props and invariants. It is built from the parsed document
/// (<see cref="EmAst"/>) and from the analyses the linter runs, by the same code: nothing in
/// it is read a second time.
/// </summary>
public record EmSpec(
    IReadOnlyList<EmElement> Elements,
    IReadOnlyList<string> Slices,
    IReadOnlyList<string> InitiatorRoles,
    IReadOnlyDictionary<string, IReadOnlyList<string>> Phases,
    IReadOnlyList<EmInitiator> Initiators,
    IReadOnlyList<EmSliceChain> Chains,
    IReadOnlyList<EmScenario> Scenarios,
    IReadOnlyList<EmLifecycle> Lifecycles,
    EmTypes Types,
    IReadOnlyList<EmDecisionModel> Models)
{
    private IReadOnlyList<EmSubDoc> sources = [];

    // Methods, not properties: the snapshot tests serialize data, never derivations.

    /// <summary>The parsed documents this model was built from (one, or several after a
    /// <see cref="EmParser.Merge"/>): slices in document order, with their steps and tests.</summary>
    public IReadOnlyList<EmSubDoc> Sources() => sources;

    /// <summary>Every test of the document, in document order.</summary>
    public IEnumerable<EmSpecTest> Tests() =>
        sources.SelectMany(d => d.Slices).SelectMany(s => s.Tests.Select(t => new EmSpecTest(s.Name, t)));

    public EmElement? FindView(string reference)
    {
        var (lane, name) = Split(reference);
        return Elements.FirstOrDefault(e => e.Kind == 'v' && e.Lane == lane && e.Name == name);
    }

    public EmElement? FindCommand(string name) =>
        Elements.FirstOrDefault(e => e.Kind == 'c' && e.Name == name);

    public EmElement? FindEvent(string name) =>
        Elements.FirstOrDefault(e => e.Kind == 'e' && e.Name == name);

    public EmElement? FindRejection(string name) =>
        Elements.FirstOrDefault(e => e.Kind == 'x' && e.Name == name);

    /// <summary>A decision model by name; the swimlane, if any was written, is ignored.</summary>
    public EmElement? FindState(string reference) =>
        Elements.FirstOrDefault(e => e.Kind == 's' && e.Name == Split(reference).Name);

    /// <summary>What a decision model declares beside its lifecycle; null when the document has no such model.</summary>
    public EmDecisionModel? Model(string name) => Models.FirstOrDefault(m => m.Name == name);

    /// <summary>The declared lifecycle of a decision model; null when the document has no such model.</summary>
    public EmLifecycle? Lifecycle(string model) => Lifecycles.FirstOrDefault(l => l.Model == model);

    /// <summary>What a predicate about a decision model may read: the typed props of its state
    /// element by their bare names, and its derived props. It is the scope every `holds:` of
    /// the model was checked in; a consumer that has a predicate of its own (a decision law
    /// would add the roots `before`, `command`, `events` and `after`) checks it in the same.</summary>
    public PredicateScope ScopeOf(string model)
    {
        var props = new Dictionary<string, EmType?>();
        foreach (var field in FindState(model)?.Fields ?? [])
            props[field.Name] = field.Type;
        var derived = new Dictionary<string, EmSignature?>();
        foreach (var declared in Model(model)?.Derived ?? [])
            derived[declared.Name] = declared.Signature;
        return new PredicateScope(Types, props, derived) { Owner = $"'{model}'" };
    }

    /// <summary>Every phase value declared by any decision model, flattened.</summary>
    public IEnumerable<string> PhaseValues => Phases.Values.SelectMany(v => v).Distinct();

    /// <summary>The lifecycle of the decision model <paramref name="command"/> is of; null when
    /// its decision tests give no single model.</summary>
    public EmLifecycle? LifecycleOf(string command) =>
        Lifecycles.FirstOrDefault(l => l.Find(command) is not null);

    /// <summary>The positions <paramref name="command"/> is taken in by declaration: its
    /// `during:`, or `present` on a model without phases. Null when the document does not say.</summary>
    public IReadOnlyList<string>? During(string command) => LifecycleOf(command)?.Find(command)?.During;

    /// <summary>The initiators of every slice whose first command is <paramref name="command"/>.</summary>
    public IEnumerable<EmInitiator> InitiatorsOf(string command) =>
        Chains.Where(c => c.Commands.FirstOrDefault()?.Name == command)
            .SelectMany(c => Initiators.Where(i => i.Slice == c.Slice));

    // --- what xmlang's resolver reads beside the lifecycle ------------------------------------

    /// <summary>The normalized roles of the actor initiators, in order of first occurrence:
    /// the roles a person can hold. An automation's and a translator's role are not among
    /// them (<see cref="InitiatorRoles"/> holds every initiator's).</summary>
    public IReadOnlyList<string> ActorRoles() =>
        [.. Initiators.Where(i => i.IsActor()).Select(i => i.NormalizedRole).Where(r => r.Length > 0).Distinct()];

    /// <summary>The views an automation decides from: every view that stands before an
    /// `auto:` step in some slice ("an automation names a processor that decides from a
    /// view"). Such a view is a processor's input, not something a person is shown.</summary>
    public IReadOnlyList<EmElement> AutomationInputs()
    {
        var inputs = new List<EmElement>();
        foreach (var slice in sources.SelectMany(d => d.Slices))
        {
            var seen = new List<EmNode>();
            foreach (var step in slice.Elements)
            {
                if (step.Type == EmElementType.View)
                    seen.Add(step);
                if (step.Type != EmElementType.Automation)
                    continue;
                foreach (var view in seen)
                    if (Elements.FirstOrDefault(e => e.Kind == 'v' && e.Lane == view.Swimlane && e.Name == view.Name) is { } declared
                        && !inputs.Contains(declared))
                        inputs.Add(declared);
            }
        }

        return inputs;
    }

    /// <summary>The actor props (decider rule 8: `&lt;verb&gt;By` or `&lt;role&gt;Id`) that the events of
    /// the slices headed by <paramref name="command"/> carry: who acted, as the events record
    /// it. Empty for a command no actor initiates.</summary>
    public IReadOnlyList<string> ActorPropsOf(string command)
    {
        var props = new List<string>();
        foreach (var slice in sources.SelectMany(d => d.Slices))
        {
            if (slice.Elements.FirstOrDefault(e => e.Type == EmElementType.Command)?.Name != command)
                continue;
            var roles = slice.Elements.Where(e => e.Type == EmElementType.Actor)
                .Select(e => EmNames.NormalizeRole(e.Swimlane)).Where(r => r.Length > 0).ToList();
            if (roles.Count == 0)
                continue;
            foreach (var written in slice.Elements.SkipWhile(e => e.Type != EmElementType.Command).Where(e => e.Type == EmElementType.Event))
                foreach (var field in FindEvent(written.Name)?.Fields ?? [])
                    if (EmNames.IsActorProp(field.Name, roles) && !props.Contains(field.Name))
                        props.Add(field.Name);
        }

        return props;
    }

    /// <summary>True when <paramref name="command"/> itself carries the identity of who sends
    /// it: one of the actor props of its events is a prop of the command (`PlaceBid` carries
    /// `playerId`). A command that does not (`OpenAuction`, `JoinAuction`: their events mint
    /// the identity) can be sent by a viewer who has none yet.</summary>
    public bool CarriesActorIdentity(string command) =>
        FindCommand(command) is { } declared
        && ActorPropsOf(command).Any(prop => declared.Fields.Any(f => f.Name == prop));

    /// <summary>The phases <paramref name="command"/> leads to: the `enters:` of the last
    /// event of its slice that carries one. Null when none does: the phase stays as it is.</summary>
    public IReadOnlyList<string>? EntersOf(string command)
    {
        if (LifecycleOf(command) is not { } lifecycle
            || Chains.FirstOrDefault(c => c.Commands.FirstOrDefault()?.Name == command) is not { } chain)
            return null;
        return chain.Steps.SkipWhile(e => e.Kind != 'c').Where(e => e.Kind == 'e')
            .Select(e => lifecycle.Events.FirstOrDefault(declared => declared.Event == e.Name)?.Enters)
            .LastOrDefault(enters => enters is { Count: > 0 });
    }

    // --- what a second target reads (the Lean notation was the first to need them) -------------

    /// <summary>The decision model a slice is of: the model whose state element it holds; else
    /// the model of its command (the one its decision tests give); else the first model that
    /// its tests give or pin as a state, or that writes an event its steps or its tests name
    /// (a view slice is of the model whose events its projection tests fold). Null for a slice
    /// that names none of these (a catalog view), and for a name that is no slice.</summary>
    public string? ModelOf(string slice)
    {
        if (sources.SelectMany(d => d.Slices).FirstOrDefault(s => s.Name == slice) is not { } written)
            return null;
        if (written.Elements.FirstOrDefault(e => e.Type == EmElementType.State) is { } state)
            return state.Name;
        if (written.Elements.FirstOrDefault(e => e.Type == EmElementType.Command) is { } command && LifecycleOf(command.Name) is { } lifecycle)
            return lifecycle.Model;
        var states = written.Tests.SelectMany(t => t.Given.Concat(t.Then)).Where(e => e.Type == EmElementType.State).Select(e => e.Name);
        var events = written.Elements.Concat(written.Tests.SelectMany(t => t.Given)).Where(e => e.Type == EmElementType.Event).Select(e => e.Name);
        return states.Concat(events.Select(name => Lifecycles.FirstOrDefault(l => l.Events.Any(e => e.Event == name))?.Model))
            .FirstOrDefault(model => model is not null && Lifecycles.Any(l => l.Model == model));
    }

    /// <summary>The typed props of a step as it is written: the props of THIS occurrence, each
    /// with its annotation parsed (type, default, `(@param)`), in the order written. An
    /// element is declared by its richest occurrence (<see cref="Elements"/>); a target that
    /// prints a slice step by step wants each step's own, and need not parse an annotation
    /// again. Empty for an initiator, for an occurrence without props, and for a node that is
    /// no step of this document (an element of a test: see <see cref="Declaring"/>).</summary>
    public IReadOnlyList<EmField> FieldsOf(EmNode step)
    {
        foreach (var source in sources)
            if (Resolution.Of(source).Types.Fields(step) is { Count: > 0 } typed)
                return typed;
        return [];
    }

    /// <summary>The step that declares what a test element names, as the linter looks it up:
    /// the `steps` occurrence of that kind and name with the most props, among those in the
    /// element's swimlane when there are any. Null when no step writes the element.</summary>
    public EmNode? Declaring(EmNode element) =>
        sources.Select(source => Resolution.Of(source).Types.Declared(element)).FirstOrDefault(declared => declared is not null);

    /// <summary>Every prop of a test element, read against the type its element declares in
    /// `steps` (<see cref="EmValues.Read"/>): what each value IS. <paramref name="inThen"/>
    /// says the element stands in a `then`, where `minted` pins presence; a range is a law on
    /// an event, a state and a view, and not on a command. It is the linter's own reading: a
    /// value the linter reports (`em-test-value-type`, `em-test-prop-undeclared`) reads as
    /// <see cref="EmNotAValue"/>, and a document that lints has none.</summary>
    public IReadOnlyList<EmPropReading> Read(EmNode element, bool inThen)
    {
        var declared = Declaring(element) is { } declaring ? FieldsOf(declaring) : [];
        var rangeIsLaw = EmRange.IsLawOn(element.Type.Kind());
        return [.. element.Props.Select(prop =>
        {
            var field = declared.FirstOrDefault(f => f.Name == prop.Key);
            EmReading reading = field is null
                ? new EmNotAValue("its element declares no prop of that name") { Line = prop.Value.Line, Column = prop.Value.Column }
                : field.Type is null
                    ? new EmNotAValue("the annotation of its prop is not in the type grammar") { Line = prop.Value.Line, Column = prop.Value.Column }
                    : EmValues.Read(prop.Value, field.Type, Types, rangeIsLaw, inThen);
            return new EmPropReading(prop, field, reading);
        })];
    }

    /// <summary>The prefix before the FIRST slash is the lane; both sides are trimmed so
    /// "host /Auction catalog" and "State / Game" normalize alike.</summary>
    public static (string Lane, string Name) Split(string reference)
    {
        var slash = reference.IndexOf('/');
        return slash < 0
            ? ("", reference.Trim())
            : (reference.Substring(0, slash).Trim(), reference.Substring(slash + 1).Trim());
    }

    /// <summary>The model of a parsed text: its one YAML document, or the merge of its several.</summary>
    public static EmSpec Of(EmDocument document) =>
        document.SubDocs.Count == 1 ? Of(document.SubDocs[0]) : EmParser.Merge([.. document.SubDocs.Select(Of)]);

    /// <summary>The model of one YAML document. It never throws on a document
    /// <see cref="EmAst.Parse"/> accepted, and it has no findings channel: what a document
    /// gets wrong is <see cref="Linter.Lint"/>'s to report, on one channel. A lifecycle key on
    /// the wrong kind of element or inside a test is such a thing (`em-lifecycle-unknown`): the
    /// model does not read it, and a consumer that must not build on a document with errors
    /// asks the linter first.</summary>
    public static EmSpec Of(EmSubDoc doc)
    {
        var resolved = Resolution.Of(doc);

        var order = new List<(char Kind, string Lane, string Name)>();
        var byKey = new Dictionary<(char Kind, string Lane, string Name), EmElement>();
        var initiators = new List<EmInitiator>();
        var chains = new List<EmSliceChain>();
        var scenarios = new List<EmScenario>();
        foreach (var slice in doc.Slices)
        {
            var steps = new List<EmElement>();
            foreach (var step in slice.Elements)
            {
                if (step.Type.IsInitiator())
                {
                    initiators.Add(new EmInitiator(slice.Name, step.Swimlane, step.Name, step.Type == EmElementType.Automation)
                    {
                        IsTranslator = step.Type == EmElementType.Translator,
                    });
                    continue;
                }

                var kind = step.Type.Kind();
                // A swimlane on a state carries no meaning.
                var element = new EmElement(kind, kind == 's' ? "" : step.Swimlane, step.Name, resolved.Types.Fields(step))
                {
                    Line = step.Line,
                    Column = step.Column,
                };
                steps.Add(element);
                // The props-richest occurrence declares the element: elements reappear bare
                // as slice inputs (`- e: Game / BidPlaced` feeding a processor).
                var key = (element.Kind, element.Lane, element.Name);
                if (!byKey.TryGetValue(key, out var existing))
                    order.Add(key);
                if (existing is null || element.Fields.Count > existing.Fields.Count)
                    byKey[key] = element;
            }

            chains.Add(new EmSliceChain(slice.Name, steps));
            scenarios.AddRange(slice.Tests.Where(t => t.When.Count > 0).Select(t => Scenario(slice.Name, t, resolved.Lifecycle)));
        }

        // A rejection named in `absent:` or `otherwise:` is declared by that.
        foreach (var step in doc.Slices.SelectMany(s => s.Elements))
            foreach (var entry in step.Lifecycle.Where(e => e.Key is EmLifecycleKey.Absent or EmLifecycleKey.Otherwise && e.Key.Home() == step.Type))
                foreach (var name in entry.Names)
                    if (!byKey.Keys.Any(k => k.Kind == 'x' && k.Name == name))
                    {
                        order.Add(('x', "", name));
                        byKey[('x', "", name)] = new EmElement('x', "", name, []) { Line = entry.Line, Column = entry.Column };
                    }

        var lifecycle = resolved.Lifecycle;
        return new EmSpec(
            [.. order.Select(key => byKey[key])],
            [.. doc.Slices.Select(s => s.Name)],
            [.. initiators.Select(i => i.NormalizedRole).Where(r => r.Length > 0).Distinct()],
            lifecycle.Models.Where(m => m.HasPhases).ToDictionary(m => m.Name, m => m.Phases),
            initiators,
            chains,
            scenarios,
            EmLifecycles.Of(doc),
            resolved.Types.Types,
            resolved.Invariants.Models)
        {
            sources = [doc],
        };
    }

    internal EmSpec WithSources(IReadOnlyList<EmSubDoc> merged) => this with { sources = merged };

    private static EmScenario Scenario(string slice, EmTest test, LifecycleAnalysis lifecycle)
    {
        var states = test.Given.Where(e => e.Type == EmElementType.State).ToList();
        var state = states.Count == 1 ? states[0] : null;
        // The position is the lifecycle rules' own reading of the given state.
        var model = state is null ? null : lifecycle.Models.FirstOrDefault(m => m.Name == state.Name);
        return new EmScenario(
            slice,
            test.When[0].Name,
            state?.Name,
            state?.Props.FirstOrDefault(p => p.Key == "phase")?.Text,
            test.Then.Count > 0 && test.Then.All(e => e.Type != EmElementType.Rejection))
        {
            Rejection = test.Then.FirstOrDefault(e => e.Type == EmElementType.Rejection)?.Name,
            Position = model is null ? null : LifecycleAnalysis.PositionOf(model, state!),
            When = EmCanonical.Props(test.When[0].Props),
            Given = EmCanonical.Elements(test.Given),
        };
    }

}

/// <summary>
/// The front door for a consumer that wants the model and not the syntax: one call from YAML
/// text to <see cref="EmSpec"/>. It reads nothing itself: <see cref="EmAst"/> parses the
/// text, and the model is built from that tree.
/// </summary>
public static class EmParser
{
    /// <summary>Parses an emlang document. Throws <see cref="EmSyntaxException"/> (a
    /// <see cref="FormatException"/>), with the line and the column, when the text is not an
    /// emlang document; and for nothing else (see <see cref="EmSpec.Of(EmSubDoc)"/>).</summary>
    public static EmSpec Parse(string yamlText) => EmSpec.Of(EmAst.Parse(yamlText));

    public static EmSpec Merge(IReadOnlyList<EmSpec> specs) => new EmSpec(
        [.. specs.SelectMany(s => s.Elements)],
        [.. specs.SelectMany(s => s.Slices)],
        [.. specs.SelectMany(s => s.InitiatorRoles).Distinct()],
        specs.SelectMany(s => s.Phases)
            .GroupBy(p => p.Key)
            .ToDictionary(g => g.Key, g => (IReadOnlyList<string>)[.. g.SelectMany(p => p.Value).Distinct()]),
        [.. specs.SelectMany(s => s.Initiators)],
        [.. specs.SelectMany(s => s.Chains)],
        [.. specs.SelectMany(s => s.Scenarios)],
        [.. specs.SelectMany(s => s.Lifecycles)],
        new EmTypes([.. specs.SelectMany(s => s.Types.Enums)], [.. specs.SelectMany(s => s.Types.Records)]),
        [.. specs.SelectMany(s => s.Models)])
        .WithSources([.. specs.SelectMany(s => s.Sources())]);
}
