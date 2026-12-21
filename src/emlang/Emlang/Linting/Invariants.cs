using Emlang.Predicates;

namespace Emlang.Linting;

/// <summary>
/// The invariants of one YAML document (emlang-dialect.md, "Invariants"): for every decision
/// model the derived props it declares and the invariants written on its state element, each
/// `holds:` parsed in the predicate language and checked against the typed props of the
/// state. With the findings of the rules that keep an invariant honest. What an invariant
/// means at run time (it holds after every accepted decision, and it was exercised) is the
/// business of a generated test; nothing here evaluates a predicate.
/// </summary>
internal sealed class InvariantAnalysis
{
    public InvariantAnalysis(EmSubDoc doc, TypeAnalysis types, LifecycleAnalysis lifecycle)
    {
        CheckPlacement(doc);

        var states = new Dictionary<string, List<EmNode>>();
        foreach (var state in doc.Slices.SelectMany(s => s.Elements).Where(e => e.Type == EmElementType.State))
        {
            if (!states.TryGetValue(state.Name, out var occurrences))
                states[state.Name] = occurrences = [];
            occurrences.Add(state);
        }

        Models = [.. lifecycle.Models.Select(model =>
            Read(model, states.TryGetValue(model.Name, out var written) ? written : [], types))];
    }

    public List<Finding> Findings { get; } = [];

    /// <summary>One per decision model, in the order of the lifecycle analysis.</summary>
    public IReadOnlyList<EmDecisionModel> Models { get; }

    /// <summary>`em-invariant-malformed`, the keys themselves: on a state element in `steps`, and nowhere else.</summary>
    private void CheckPlacement(EmSubDoc doc)
    {
        foreach (var slice in doc.Slices)
        {
            foreach (var element in slice.Elements.Where(e => e.Type != EmElementType.State))
                foreach (var key in Keys(element))
                    Add("em-invariant-malformed",
                        $"`{key.Key}:` belongs on a state element in `steps`; it is written on {TypeAnalysis.Describe(element)}", key);
            foreach (var test in slice.Tests)
                foreach (var element in test.Given.Concat(test.When).Concat(test.Then))
                    foreach (var key in Keys(element))
                        Add("em-invariant-malformed",
                            $"`{key.Key}:` is written on {TypeAnalysis.Describe(element)} inside test \"{test.Name}\"; it belongs on a state element in `steps`, never in a test", key);
        }
    }

    private static IEnumerable<EmProp> Keys(EmNode element) =>
        new[] { element.Derived, element.Invariants }.OfType<EmProp>();

    private EmDecisionModel Read(LifecycleAnalysis.Model model, List<EmNode> states, TypeAnalysis types)
    {
        var derived = new List<EmDerived>();
        foreach (var declared in states.SelectMany(types.Derived))
        {
            if (derived.Any(d => d.Name == declared.Name))
            {
                Add("em-invariant-malformed", $"derived prop '{declared.Name}' of '{model.Name}' is declared twice", declared.Line, declared.Column);
                continue;
            }

            // On one state element the type analysis has said so already; this is for two
            // occurrences of the state element that declare one each.
            if (derived.FirstOrDefault(d => EmNames.NameKey(d.Name) == EmNames.NameKey(declared.Name)) is { } alike
                && !Findings.Concat(types.Findings).Any(f => f.Line == declared.Line && f.Column == declared.Column && f.Rule == "em-invariant-malformed"))
                Add("em-invariant-malformed",
                    $"derived prop '{declared.Name}' of '{model.Name}' and the derived prop '{alike.Name}' differ only in case: a generator would give both one member name",
                    declared.Line, declared.Column);
            derived.Add(declared);
        }

        // The environment of a predicate: the props of the state as its richest occurrence
        // declares them, and the derived props.
        var props = new Dictionary<string, EmType?>();
        if (states.Count > 0 && types.Declared(states[0]) is { } state)
            foreach (var field in types.Fields(state))
                props[field.Name] = field.Type;
        var signatures = new Dictionary<string, EmSignature?>();
        foreach (var declared in derived)
            signatures[declared.Name] = declared.Signature;
        var scope = new PredicateScope(types.Types, props, signatures) { Owner = $"'{model.Name}'" };

        var invariants = new List<EmInvariant>();
        foreach (var written in states.Select(s => s.Invariants).OfType<EmProp>())
            ReadInvariants(written, model, scope, invariants);

        var read = new HashSet<string>(invariants.SelectMany(i => i.ReadsDerived()));
        foreach (var unused in derived.Where(d => !read.Contains(d.Name)))
            Add("em-derived-unused",
                $"derived prop '{unused.Name}' of '{model.Name}' is read by no invariant: the declaration exists for the predicates",
                unused.Line, unused.Column);

        return new EmDecisionModel(model.Name, model.PhaseEnum, derived, invariants);
    }

    private void ReadInvariants(EmProp written, LifecycleAnalysis.Model model, PredicateScope scope, List<EmInvariant> invariants)
    {
        if (written.Value is not EmMapValue mapping)
        {
            Add("em-invariant-malformed",
                $"`invariants:` of state '{model.Name}' is not a mapping from a sentence to its `holds:`", written);
            return;
        }

        foreach (var entry in mapping.Entries)
        {
            var what = $"invariant \"{entry.Key}\" of '{model.Name}'";
            if (invariants.Any(i => i.Sentence == entry.Key))
            {
                Add("em-invariant-malformed", $"{what} is declared twice", entry);
                continue;
            }

            // The sentence is the name of whatever a generator emits. Two sentences with the
            // same letters and digits would be one member there; the second is refused here.
            if (invariants.FirstOrDefault(i => EmNames.NameKey(i.Sentence) == EmNames.NameKey(entry.Key)) is { } alike)
                Add("em-invariant-malformed",
                    $"{what} and \"{alike.Sentence}\" (line {alike.Line}) are one name: a sentence is named by its letters and digits, these two differ only in case, spacing or punctuation, and a generator would give both one member name",
                    entry);

            if (entry.Value is not EmMapValue body)
            {
                Add("em-invariant-malformed",
                    $"{what} has no `holds:`: an invariant is a sentence with `holds:` (one predicate, or a list of predicates) and an optional `during:`", entry);
                continue;
            }

            var before = Findings.Count;
            EmProp? holdsKey = null, duringKey = null;
            foreach (var key in body.Entries)
            {
                if (key.Key == "holds")
                    holdsKey = key;
                else if (key.Key == "during")
                    duringKey = key;
                else
                    Add("em-invariant-malformed", $"{what} has the key `{key.Key}:`; an invariant has `holds:` and an optional `during:`", key);
            }

            var during = duringKey is null ? null : ReadDuring(what, duringKey, model);
            var holds = new List<EmHolds>();
            switch (holdsKey?.Value)
            {
                case null:
                    Add("em-invariant-malformed", $"{what} has no `holds:`", entry);
                    break;
                case EmScalarValue { IsNull: false } one:
                    holds.Add(ReadPredicate(what, one, scope));
                    break;
                case EmListValue { Items.Count: > 0 } list:
                    foreach (var item in list.Items)
                    {
                        if (item is EmScalarValue { IsNull: false } predicate)
                            holds.Add(ReadPredicate(what, predicate, scope));
                        else
                            Add("em-invariant-malformed", $"{what}: an item of `holds:` is one predicate", item.Line, item.Column);
                    }

                    break;
                default:
                    Add("em-invariant-malformed", $"{what}: `holds:` is one predicate, or a list of predicates", holdsKey);
                    break;
            }

            var invariant = new EmInvariant(entry.Key, holds, during, entry.Line, entry.Column);
            invariants.Add(invariant);
            if (Findings.Count > before || holds.Count == 0 || invariant.ReadsDerived().Count > 0)
                continue;
            var reads = invariant.Reads();
            if (reads.All(p => p == "phase"))
                Add("em-invariant-only-phase", reads.Count == 0
                    ? $"{what} reads no prop: it says nothing about the state"
                    : $"{what} reads no prop but `phase`: it is a statement about the lifecycle and belongs in `during:` and `enters:`", entry);
        }
    }

    /// <summary>`em-lifecycle-unknown`, extended to an invariant: its `during:` names
    /// positions of its model, and never `absent`.</summary>
    private IReadOnlyList<string>? ReadDuring(string what, EmProp key, LifecycleAnalysis.Model model)
    {
        var names = key.Value switch
        {
            EmScalarValue { IsNull: false } one => [one.Text.Trim()],
            EmListValue { Items.Count: > 0 } list when list.Items.All(i => i is EmScalarValue { IsNull: false }) =>
                list.Items.Select(i => ((EmScalarValue)i).Text.Trim()).ToList(),
            _ => null,
        };
        if (names is null)
        {
            Add("em-lifecycle-unknown", $"`during:` of {what} is not a position or a list of positions", key);
            return null;
        }

        foreach (var name in names)
        {
            if (name == EmLifecycle.AbsentPosition)
                Add("em-lifecycle-unknown",
                    $"`during:` of {what} names 'absent': an invariant is never checked while the model is absent", key);
            else if (model.Readable && !model.Positions.Contains(name))
                Add("em-lifecycle-unknown",
                    $"`during:` of {what} names '{name}', which is not a position of '{model.Name}' other than absent ({string.Join(", ", model.Positions.Where(p => p != EmLifecycle.AbsentPosition))})", key);
        }

        return names;
    }

    private EmHolds ReadPredicate(string what, EmScalarValue written, PredicateScope scope)
    {
        // On one line: a predicate folded over several lines of YAML is one sentence, and the
        // offsets of the tree are offsets into the text a report prints.
        var text = PredicateText.OneLine(written.Text);
        var parsed = PredicateParser.Parse(text, out var stopped);
        if (parsed is null)
        {
            Add(RuleOf(stopped!.Kind), $"{what}: {stopped.Message}{At(text, stopped.Offset)}", written.Line, written.Column);
            return new EmHolds(text, null, written.Line, written.Column);
        }

        var typed = PredicateChecker.Check(parsed, scope, out var issues);
        foreach (var issue in issues)
            Add(RuleOf(issue.Kind), $"{what}: {issue.Message}", written.Line, written.Column);
        foreach (var pair in PredicateExercise.NeverExercised(typed))
            Add("em-invariant-never-exercised",
                $"{what}: `{pair.First}` and `{pair.Second}` stand in one conjunction, and their premises `{pair.First.Premise}` and `{pair.Second.Premise}` exclude each other. A conjunction is exercised only by a state that exercises both sides, so no state exercises this one: it holds of every state and says nothing. Write the two implications as two members of `holds:`",
                written.Line, written.Column);
        return new EmHolds(text, typed, written.Line, written.Column);
    }

    private static string RuleOf(PredicateIssueKind kind) => kind switch
    {
        PredicateIssueKind.Refused => "em-invariant-refused",
        PredicateIssueKind.Type => "em-invariant-type",
        _ => "em-invariant-malformed",
    };

    /// <summary>Where in a predicate the parser stopped: the text from there on, cut short.</summary>
    private static string At(string text, int offset)
    {
        if (offset >= text.Length)
            return " (at the end of the predicate)";
        var rest = text.Substring(offset);
        return $" (at `{(rest.Length > 28 ? rest.Substring(0, 28) + "..." : rest)}`)";
    }

    private void Add(string rule, string message, EmProp at) => Add(rule, message, at.Line, at.Column);

    private void Add(string rule, string message, int line, int column) =>
        Findings.Add(new Finding(rule, message, line, column));
}
