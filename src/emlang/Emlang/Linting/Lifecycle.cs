namespace Emlang.Linting;

/// <summary>Test shapes shared by the linter's passes.</summary>
internal static class EmShapes
{
    /// <summary>A fold test: no `when`, at least one event given and nothing else, exactly one state pinned.</summary>
    public static bool IsFold(EmTest test) => test.Kind() == EmTestKind.Fold;

    public static string? Scalar(EmNode element, string key) =>
        element.Props.FirstOrDefault(p => p.Key == key)?.Text;
}

/// <summary>
/// The declared lifecycle of one YAML document (emlang-dialect.md, "The lifecycle"): for every
/// decision model its positions, the positions each command is taken in, the rejections that
/// answer elsewhere and the phase each event enters, read from the four keys `absent:`,
/// `during:`, `otherwise:` and `enters:`, together with every finding of the nine lifecycle
/// rules. `em lint` reports the findings, `em matrix` prints the models. The positions of a
/// model with phases are the cases of the enum that types its `phase` prop, declared in the
/// root `types:` section and read by the <see cref="TypeAnalysis"/>.
/// </summary>
internal sealed class LifecycleAnalysis
{
    private const string Absent = EmLifecycle.AbsentPosition;
    private const string Present = EmLifecycle.PresentPosition;

    /// <summary>A decision test that gives exactly one state. Position is null when the state
    /// has props and pins no phase the model declares.</summary>
    internal sealed class Scenario(EmTest test, EmNode state)
    {
        public EmTest Test { get; } = test;
        public EmNode State { get; } = state;
        public string? Position { get; set; }
        public bool Success => Test.Then.Count > 0 && Test.Then.All(e => e.Type != EmElementType.Rejection);
        public IReadOnlyList<string> Rejections =>
            [.. Test.Then.Where(e => e.Type == EmElementType.Rejection).Select(e => e.Name)];
        public IReadOnlyList<string> Events =>
            [.. Test.Then.Where(e => e.Type == EmElementType.Event).Select(e => e.Name)];
    }

    internal sealed class Event(string name)
    {
        public string Name { get; } = name;
        public List<EmLifecycleEntry> Keys { get; } = [];
        public List<Command> Writers { get; } = [];

        /// <summary>The phases the event enters; null when it declares none.</summary>
        public IReadOnlyList<string>? Enters { get; set; }
    }

    internal sealed class Command(string name, EmNode at)
    {
        public string Name { get; } = name;

        /// <summary>The steps declaration, or the first `when` that names the command.</summary>
        public EmNode At { get; set; } = at;
        public bool InSteps { get; set; }
        public Model? Model { get; set; }

        /// <summary>True when `em-lifecycle-model` was reported for the command: its events are not reported again.</summary>
        public bool Unplaced { get; set; }
        public List<EmLifecycleEntry> Keys { get; } = [];
        public List<Scenario> Scenarios { get; } = [];
        public List<string> StepEvents { get; } = [];

        /// <summary>The `x:` steps that follow the command in its slice: what its body may answer.</summary>
        public List<EmNode> StepRejections { get; } = [];

        /// <summary>The positions the command is taken in; null when the document does not say.</summary>
        public IReadOnlyList<string>? During { get; set; }

        /// <summary>`otherwise:` written as one name: it answers in every position where the command is not taken, other than absent.</summary>
        public string? Otherwise { get; set; }

        /// <summary>`otherwise:` written as a mapping: position to the rejection that answers there.</summary>
        public Dictionary<string, string>? OtherwiseIn { get; set; }

        /// <summary>The rejection `otherwise:` names for a position; null when it names none.</summary>
        public string? Refusal(string position) =>
            OtherwiseIn is { } byPosition
                ? byPosition.TryGetValue(position, out var rejection) ? rejection : null
                : Otherwise;

        /// <summary>Every rejection the command's `otherwise:` names: the guard returns them, a body never does.</summary>
        public IEnumerable<string> LifecycleRejections =>
            OtherwiseIn is { } byPosition ? byPosition.Values.Distinct() : new[] { Otherwise }.OfType<string>();

        /// <summary>Every event type the command writes: the events after it in its slice and those its success scenarios expect.</summary>
        public IEnumerable<string> Writes =>
            StepEvents.Concat(Scenarios.Where(s => s.Success).SelectMany(s => s.Events)).Distinct();

        /// <summary>What the command writes in one step: the event list of each success
        /// scenario, or, without one, the events after it in its slice.</summary>
        public IReadOnlyList<IReadOnlyList<string>> Chunks
        {
            get
            {
                var chunks = new List<IReadOnlyList<string>>();
                foreach (var events in Scenarios.Where(s => s.Success).Select(s => s.Events).Where(e => e.Count > 0))
                    if (!chunks.Any(c => c.SequenceEqual(events)))
                        chunks.Add(events);
                if (chunks.Count == 0 && StepEvents.Count > 0)
                    chunks.Add(StepEvents);
                return chunks;
            }
        }
    }

    internal sealed class Model(string name)
    {
        public string Name { get; } = name;

        /// <summary>Where a finding about the model points: its steps declaration, or the first test element that names it.</summary>
        public EmNode? Anchor { get; set; }
        public IReadOnlyList<string> Phases { get; set; } = [];

        /// <summary>The enum that types the `phase` prop; null for a model without phases.</summary>
        public string? PhaseEnum { get; set; }

        /// <summary>False when the model has a `phase` prop whose enum cannot be read: its positions are not known.</summary>
        public bool Readable { get; set; } = true;
        public string? Absent { get; set; }
        public List<Command> Commands { get; } = [];
        public List<Event> Events { get; } = [];

        /// <summary>False when the positions cannot be read, or when a declaration of the model
        /// is unusable: the walks over the model would only repeat that finding.</summary>
        public bool Sound { get; set; } = true;

        public bool HasPhases => Phases.Count > 0;
        public IReadOnlyList<string> Positions => EmLifecycle.PositionsOf(Phases);
        public bool Walkable => Sound && Commands.Count > 0 && Commands.All(c => c.During is not null);
        public Event? Find(string name) => Events.FirstOrDefault(e => e.Name == name);
    }

    private readonly Dictionary<string, List<EmNode>> stateSteps = new();
    private readonly List<string> modelOrder = [];
    private readonly Dictionary<string, Model> models = new();
    private readonly Dictionary<string, Command> commands = new();
    private readonly List<Command> commandOrder = [];
    private readonly Dictionary<string, Event> events = new();
    private readonly List<Event> eventOrder = [];

    public List<Finding> Findings { get; } = [];
    public IReadOnlyList<Model> Models => [.. modelOrder.Select(n => models[n])];

    private readonly TypeAnalysis types;

    public LifecycleAnalysis(EmSubDoc doc, TypeAnalysis types)
    {
        this.types = types;
        CollectSteps(doc);
        CollectTests(doc);
        ResolveModels();
        ResolveCommands();
        ResolveEvents();
        CheckDeclarations();
        CheckStepRejections();
        CheckScenarios();
        CheckWalks();
        CheckFolds(doc);
    }

    // --- reading -----------------------------------------------------------------------

    private void CollectSteps(EmSubDoc doc)
    {
        foreach (var slice in doc.Slices)
        {
            Command? writer = null;
            foreach (var element in slice.Elements)
            {
                CheckPlacement(element, test: null);
                switch (element.Type)
                {
                    case EmElementType.State:
                        ModelOf(element.Name, element);
                        if (!stateSteps.TryGetValue(element.Name, out var occurrences))
                            stateSteps[element.Name] = occurrences = [];
                        occurrences.Add(element);
                        break;
                    case EmElementType.Command:
                        writer = CommandOf(element);
                        if (!writer.InSteps)
                            writer.At = element;
                        writer.InSteps = true;
                        writer.Keys.AddRange(Usable(element));
                        break;
                    case EmElementType.Rejection:
                        writer?.StepRejections.Add(element);
                        break;
                    case EmElementType.Event:
                        var @event = EventOf(element.Name);
                        @event.Keys.AddRange(Usable(element));
                        // An event before the slice's command is an input of the slice, not written by it.
                        if (writer is null)
                            break;
                        if (!writer.StepEvents.Contains(element.Name))
                            writer.StepEvents.Add(element.Name);
                        if (!@event.Writers.Contains(writer))
                            @event.Writers.Add(writer);
                        break;
                }
            }
        }
    }

    private void CollectTests(EmSubDoc doc)
    {
        foreach (var test in doc.Slices.SelectMany(s => s.Tests))
        {
            foreach (var element in test.Given.Concat(test.When).Concat(test.Then))
                CheckPlacement(element, test);

            if (EmShapes.IsFold(test))
                ModelOf(test.Then[0].Name, test.Then[0]);
            if (test.When.Count == 0)
                continue;
            var command = CommandOf(test.When[0]);
            var states = test.Given.Where(e => e.Type == EmElementType.State).ToList();
            // Rule 1: the one state a decision test gives says which model the command is of.
            if (states.Count != 1)
                continue;
            ModelOf(states[0].Name, states[0]);
            command.Scenarios.Add(new Scenario(test, states[0]));
        }
    }

    /// <summary>`em-lifecycle-unknown`, the key itself: inside a test, on the wrong kind of element, or with a value that is no name.</summary>
    private void CheckPlacement(EmNode element, EmTest? test)
    {
        foreach (var entry in element.Lifecycle)
        {
            var key = entry.Key.Display();
            var where = $"{element.Type.Display()} '{element.Name}'";
            if (test is not null)
                Add("em-lifecycle-unknown",
                    $"`{key}:` is written on {where} inside test \"{test.Name}\"; lifecycle keys belong in steps, never in a test", entry);
            else if (element.Type != entry.Key.Home())
                Add("em-lifecycle-unknown",
                    $"`{key}:` belongs on {Article(entry.Key.Home())}; it is written on {where}", entry);
            else if (!IsUsable(entry))
                Add("em-lifecycle-unknown", entry.Key switch
                {
                    EmLifecycleKey.Absent => $"`{key}:` of {where} is not a single rejection name",
                    EmLifecycleKey.Otherwise => $"`{key}:` of {where} is neither one rejection name nor a mapping from position to rejection name",
                    _ => $"`{key}:` of {where} is not a {Noun(entry.Key)} or a list of {Noun(entry.Key)}s",
                }, entry);
        }
    }

    private static string Article(EmElementType type) =>
        type == EmElementType.Event ? "an event" : $"a {type.Display()}";

    private static string Noun(EmLifecycleKey key) => key == EmLifecycleKey.Enters ? "phase" : "position";

    /// <summary>The shape each key takes: `during:` and `enters:` a name or a list of names,
    /// `absent:` one name, `otherwise:` one name or a mapping. A list of one name is no name.</summary>
    private static bool IsUsable(EmLifecycleEntry entry)
    {
        var oneName = entry.ByPosition is null && !entry.IsList && entry.Names.Count == 1;
        return entry.IsWellFormed && entry.Key switch
        {
            EmLifecycleKey.Absent => oneName,
            EmLifecycleKey.Otherwise => oneName || entry.ByPosition is not null,
            _ => entry.ByPosition is null,
        };
    }

    /// <summary>The entries of a steps element that sit on the right kind and have a readable value.</summary>
    private static IEnumerable<EmLifecycleEntry> Usable(EmNode element) =>
        element.Lifecycle.Where(e => e.Key.Home() == element.Type && IsUsable(e));

    /// <summary>The names one key declares for one element. Written on several occurrences
    /// of the element, the values must agree (`em-lifecycle-unknown` otherwise).</summary>
    private IReadOnlyList<string>? Declared(IEnumerable<EmLifecycleEntry> keys, EmLifecycleKey key, string what)
    {
        var entries = keys.Where(e => e.Key == key).ToList();
        if (entries.Count == 0)
            return null;
        var names = entries[0].Names.Distinct().ToList();
        foreach (var other in entries.Skip(1).Where(e => !new HashSet<string>(e.Names).SetEquals(names)))
            Add("em-lifecycle-unknown",
                $"`{key.Display()}:` of {what} is written twice with different values: {Join(names)} at line {entries[0].Line}, {Join(other.Names)} here", other);
        return names;
    }

    private Model ModelOf(string name, EmNode seenAt)
    {
        if (!models.TryGetValue(name, out var model))
        {
            models[name] = model = new Model(name) { Anchor = seenAt };
            modelOrder.Add(name);
        }

        return model;
    }

    private Command CommandOf(EmNode element)
    {
        if (!commands.TryGetValue(element.Name, out var command))
        {
            commands[element.Name] = command = new Command(element.Name, element);
            commandOrder.Add(command);
        }

        return command;
    }

    private Event EventOf(string name)
    {
        if (!events.TryGetValue(name, out var @event))
        {
            events[name] = @event = new Event(name);
            eventOrder.Add(@event);
        }

        return @event;
    }

    // --- resolving ---------------------------------------------------------------------

    private void ResolveModels()
    {
        foreach (var model in Models)
        {
            if (!stateSteps.TryGetValue(model.Name, out var occurrences))
                continue;
            // The props-richest steps occurrence declares the state, as for every element.
            var declared = occurrences[0];
            foreach (var occurrence in occurrences.Where(o => o.Props.Count > declared.Props.Count))
                declared = occurrence;
            model.Anchor = declared;
            model.Absent = Declared(occurrences.SelectMany(Usable), EmLifecycleKey.Absent, $"state '{model.Name}'")?[0];
            if (occurrences.Any(o => o.Lifecycle.Any(e => e.Key == EmLifecycleKey.Absent && !IsUsable(e))))
                model.Sound = false;

            if (declared.Props.All(p => p.Key != "phase"))
                continue;
            // The phase enum is declared in the root `types:` section and named on the prop.
            var phaseType = types.Fields(declared).FirstOrDefault(f => f.Name == "phase")?.Type;
            var phases = types.Types.CasesOf(phaseType);
            if (phases.Count == 0)
            {
                model.Sound = false;
                model.Readable = false;
                Add("em-lifecycle-unknown",
                    $"state '{model.Name}' has a `phase` prop that is not typed as an enum of `types:` (`phase: <Enum>`, with `<Enum>: a | b | c` in the root `types:` section); its positions cannot be read", declared);
                continue;
            }

            model.PhaseEnum = ((EmEnumType)phaseType!).Name;

            foreach (var reserved in phases.Where(p => p is Absent or Present))
            {
                model.Sound = false;
                Add("em-lifecycle-unknown",
                    $"phase value '{reserved}' of '{model.Name}' is a reserved position name; `absent` and `present` cannot be phase values", declared);
            }

            model.Phases = phases;
        }
    }

    private void ResolveCommands()
    {
        foreach (var command in commandOrder)
        {
            var given = command.Scenarios.Select(s => s.State.Name).Distinct().ToList();
            var hasKeys = command.At.Lifecycle.Any(e => e.Key.Home() == EmElementType.Command);
            if (given.Count == 0)
            {
                if (command.InSteps && hasKeys)
                {
                    command.Unplaced = true;
                    Add("em-lifecycle-model",
                        $"command '{command.Name}' carries a lifecycle key and has no decision test that gives a state; nothing says which decision model it is of", command.At);
                }

                continue;
            }

            if (given.Count > 1)
            {
                // The walks over either model would miss this command: say it once, here.
                command.Unplaced = true;
                foreach (var name in given)
                    models[name].Sound = false;
                Add("em-lifecycle-model",
                    $"the decision tests of command '{command.Name}' give different states ({Join(given)}); a command is of exactly one decision model", command.At);
                continue;
            }

            var model = models[given[0]];
            command.Model = model;
            model.Commands.Add(command);
            if (!model.Sound)
                continue;
            foreach (var scenario in command.Scenarios)
                scenario.Position = PositionOf(model, scenario.State);

            var what = $"command '{command.Name}'";
            var unreadable = command.InSteps && command.At.Lifecycle.Any(
                e => e.Key is EmLifecycleKey.During or EmLifecycleKey.Otherwise && !IsUsable(e));
            if (unreadable)
                model.Sound = false;

            if (Declared(command.Keys, EmLifecycleKey.During, what) is { } during)
            {
                var unknown = during.Where(p => !model.Positions.Contains(p)).ToList();
                foreach (var position in unknown)
                    Add("em-lifecycle-unknown",
                        $"`during:` of {what} names '{position}', which is not a position of '{model.Name}' ({Join(model.Positions)})",
                        command.Keys.First(e => e.Key == EmLifecycleKey.During));
                if (unknown.Count == 0)
                    command.During = during;
                else
                    model.Sound = false;
            }
            else if (!model.HasPhases)
            {
                // Rule 2: on a command of a model without phases, `during` defaults to `present`.
                command.During = [Present];
            }
            else if (!unreadable)
            {
                Add("em-lifecycle-missing",
                    $"{what} of '{model.Name}' has no `during:`; every command of a model with phases says in which positions it is taken", command.At);
            }

            ResolveOtherwise(model, command, what);
            if (command.During is not { } taken || unreadable)
                continue;
            // Rule 3: every position where the command is not taken, other than `absent`, has an answer.
            var unanswered = model.Positions.Where(p => p != Absent && !taken.Contains(p) && command.Refusal(p) is null).ToList();
            if (unanswered.Count > 0)
                Add("em-lifecycle-missing", command.OtherwiseIn is null
                    ? $"{what} is not taken in {Join(unanswered)} and has no `otherwise:` rejection to answer there"
                    : $"{what} is not taken in {Join(unanswered)}, and its `otherwise:` names no rejection for {(unanswered.Count == 1 ? "it" : "them")}",
                    command.At);
        }
    }

    /// <summary>`otherwise:` is one name, or a mapping whose keys are positions of the model
    /// other than `absent` in which the command is not taken.</summary>
    private void ResolveOtherwise(Model model, Command command, string what)
    {
        Declared(command.Keys, EmLifecycleKey.Otherwise, what);
        if (command.Keys.FirstOrDefault(e => e.Key == EmLifecycleKey.Otherwise) is not { } otherwise)
            return;
        if (otherwise.ByPosition is not { } byPosition)
        {
            command.Otherwise = otherwise.Names[0];
            return;
        }

        command.OtherwiseIn = new Dictionary<string, string>();
        foreach (var answer in byPosition)
        {
            if (answer.Key == Absent || !model.Positions.Contains(answer.Key))
                Add("em-lifecycle-unknown",
                    $"`otherwise:` of {what} has the key '{answer.Key}', which is not a position of '{model.Name}' other than absent ({Join(model.Positions.Where(p => p != Absent))})",
                    otherwise);
            else if (command.During is { } taken && taken.Contains(answer.Key))
                Add("em-lifecycle-unknown",
                    $"`otherwise:` of {what} names a rejection for '{answer.Key}', a position in which the command is taken", otherwise);
            else
                command.OtherwiseIn[answer.Key] = answer.Value;
        }
    }

    internal static string? PositionOf(Model model, EmNode state)
    {
        if (state.Props.Count == 0)
            return Absent;
        if (!model.HasPhases)
            return Present;
        return EmShapes.Scalar(state, "phase") is { } phase && model.Phases.Contains(phase) ? phase : null;
    }

    private void ResolveEvents()
    {
        foreach (var @event in eventOrder)
        {
            // Rule 1: an event is of the model of the command it follows in its slice.
            var owners = @event.Writers.Where(c => c.Model is not null).Select(c => c.Model!).Distinct().ToList();
            foreach (var owner in owners)
                owner.Events.Add(@event);

            var what = $"event '{@event.Name}'";
            if (Declared(@event.Keys, EmLifecycleKey.Enters, what) is not { } enters)
                continue;
            var key = @event.Keys.First(e => e.Key == EmLifecycleKey.Enters);
            if (owners.Count == 0)
            {
                if (!@event.Writers.Any(w => w.Unplaced))
                    Add("em-lifecycle-model",
                        $"{what} declares `enters:` and follows no command that has a decision model; nothing says which model's phase it enters", key);
                continue;
            }

            if (owners.Count > 1)
            {
                foreach (var owner in owners)
                    owner.Sound = false;
                Add("em-lifecycle-model",
                    $"{what} declares `enters:` and is written by commands of different models ({Join(owners.Select(o => o.Name))}); `enters:` cannot say whose phase it means", key);
                continue;
            }

            var model = owners[0];
            if (!model.Sound)
                continue;
            if (!model.HasPhases)
            {
                Add("em-lifecycle-unknown", $"`enters:` of {what} names a phase, and '{model.Name}' has no phases", key);
                continue;
            }

            var unknown = enters.Where(p => !model.Phases.Contains(p)).ToList();
            foreach (var phase in unknown)
                Add("em-lifecycle-unknown",
                    $"`enters:` of {what} names '{phase}', which is not a phase of '{model.Name}' ({Join(model.Phases)})", key);
            if (unknown.Count == 0)
                @event.Enters = enters;
            else
                model.Sound = false;
        }
    }

    // --- rules --------------------------------------------------------------------------

    /// <summary>`em-lifecycle-missing`, per model: rule 4, and the phase a history starts in.</summary>
    private void CheckDeclarations()
    {
        foreach (var model in Models.Where(m => m.Sound))
        {
            var refusedInAbsent = model.Commands.Where(c => c.During is { } taken && !taken.Contains(Absent)).ToList();
            if (refusedInAbsent.Count > 0 && model.Absent is null)
                Add("em-lifecycle-missing",
                    $"state '{model.Name}' has no `absent:` rejection, and {refusedInAbsent.Count} of its commands {(refusedInAbsent.Count == 1 ? "is" : "are")} not taken in absent ({Join(refusedInAbsent.Select(c => c.Name))})",
                    model.Anchor!);

            if (!model.HasPhases)
                continue;
            // `No enters: the phase stays as it is` has no phase to stay in while the model is absent.
            foreach (var command in model.Commands.Where(c => c.During is { } taken && taken.Contains(Absent)))
            {
                if (!command.Writes.Any() || command.Writes.Any(e => model.Find(e)?.Enters is not null))
                    continue;
                model.Sound = false;
                Add("em-lifecycle-missing",
                    $"command '{command.Name}' is taken in absent and none of its events declares `enters:`; the phase '{model.Name}' starts in is not declared", command.At);
            }
        }
    }

    /// <summary>`em-lifecycle-rejection-as-step`: the `x:` steps of a slice are what the body
    /// of its command may answer (they are the type of the body in whatever a generator
    /// emits). A rejection the lifecycle answers that command with, the `absent:` of its model
    /// or a name of its own `otherwise:`, is returned by the guard and never by the body: it
    /// is declared by naming it, and it is no step of the slice. The names are read from the
    /// keys as written, so the rule holds for a command whose model is in doubt as well.</summary>
    private void CheckStepRejections()
    {
        foreach (var command in commandOrder)
        {
            var otherwise = command.Keys.Where(e => e.Key == EmLifecycleKey.Otherwise).SelectMany(e => e.Names).ToList();
            foreach (var step in command.StepRejections)
            {
                if (otherwise.Contains(step.Name))
                    Add("em-lifecycle-rejection-as-step",
                        $"rejection '{step.Name}' is an `x:` step of the slice of command '{command.Name}' and the rejection its `otherwise:` names: the lifecycle answers with it before the body runs, and the `x:` steps of a slice are what its body may answer. Delete the step: the rejection is declared by naming it",
                        step);
                else if (command.Model is { } model && model.Absent == step.Name)
                    Add("em-lifecycle-rejection-as-step",
                        $"rejection '{step.Name}' is an `x:` step of the slice of command '{command.Name}' and the `absent:` rejection of '{model.Name}': the lifecycle answers with it before the body runs, and the `x:` steps of a slice are what its body may answer. Delete the step: the rejection is declared by naming it",
                        step);
            }
        }
    }

    /// <summary>`em-scenario-contradicts-lifecycle` and `em-during-uncovered`: the examples against the declaration.</summary>
    private void CheckScenarios()
    {
        foreach (var command in commandOrder)
        {
            if (command.Model is not { } model || command.During is not { } taken)
                continue;
            foreach (var scenario in command.Scenarios.Where(s => s.Test.Then.Count > 0))
                CheckScenario(model, command, taken, scenario);

            foreach (var position in taken.Where(p => !command.Scenarios.Any(s => s.Success && s.Position == p)))
            {
                var unpinned = command.Scenarios.Count(s => s.Success && s.Position is null);
                Add("em-during-uncovered",
                    $"command '{command.Name}' is taken in '{position}' and no success scenario shows it there"
                    + (unpinned > 0 ? $" ({unpinned} success scenario(s) give '{model.Name}' with props and pin no phase, so they count for no position)" : ""),
                    command.At);
            }
        }
    }

    private void CheckScenario(Model model, Command command, IReadOnlyList<string> taken, Scenario scenario)
    {
        var name = scenario.Test.Name;
        if (scenario.Position is not { } position)
        {
            // A state with props and no pinned phase is somewhere other than absent.
            if (scenario.Success && taken.All(p => p == Absent))
                Add("em-scenario-contradicts-lifecycle",
                    $"test \"{name}\": '{command.Name}' succeeds on a '{model.Name}' that exists, and its `during:` lists absent only", scenario.State);
            return;
        }

        var lifecycleRejections = command.LifecycleRejections.Concat(new[] { model.Absent }.OfType<string>()).ToList();
        if (taken.Contains(position))
        {
            // Rule 6: only the guard returns a lifecycle rejection, so never where the command is taken.
            foreach (var rejection in scenario.Rejections.Where(lifecycleRejections.Contains).Distinct())
                Add("em-scenario-contradicts-lifecycle",
                    $"test \"{name}\": '{command.Name}' is taken in '{position}', and the test expects '{rejection}', the rejection the lifecycle answers with where the command is not taken",
                    scenario.Test.Then.First(e => e.Name == rejection));
            return;
        }

        if (scenario.Success)
        {
            Add("em-scenario-contradicts-lifecycle",
                $"test \"{name}\": '{command.Name}' succeeds in '{position}', a position outside its `during:` ({Join(taken)})", scenario.State);
            return;
        }

        // A refused position: the guard answers before the body runs, with exactly the declared rejection.
        var expected = position == Absent ? model.Absent : command.Refusal(position);
        if (expected is null)
            return; // em-lifecycle-missing already says so
        if (scenario.Test.Then.Count != 1 || scenario.Test.Then[0].Name != expected)
            Add("em-scenario-contradicts-lifecycle",
                $"test \"{name}\": '{command.Name}' is not taken in '{position}', where the lifecycle answers '{expected}'; the test expects {Join(scenario.Test.Then.Select(e => $"'{e.Name}'"))}",
                scenario.Test.Then[0]);
    }

    /// <summary>`em-phase-unreachable` and `em-phase-no-way-out`: the walks from absent over taken commands and what their events enter.</summary>
    private void CheckWalks()
    {
        foreach (var model in Models.Where(m => m.Walkable))
        {
            var reached = Reach(model, Absent);
            foreach (var position in model.Positions.Where(p => !reached.Contains(p)))
                Add("em-phase-unreachable", model.HasPhases
                    ? $"phase '{position}' of '{model.Name}' is reached by no walk from absent: no command taken in a position that is reached writes an event that enters it"
                    : $"'{model.Name}' never leaves absent: no command that writes an event is taken there, so no history of it can begin",
                    model.Anchor!);

            if (!model.HasPhases)
                continue;
            var terminal = model.Phases.Where(p => !model.Commands.Any(c => c.During!.Contains(p))).ToList();
            foreach (var phase in model.Phases.Where(p => reached.Contains(p) && !terminal.Contains(p)))
                if (!Reach(model, phase).Any(terminal.Contains))
                    Add("em-phase-no-way-out",
                        $"phase '{phase}' of '{model.Name}' has no way out: a command is taken there, and no terminal phase (one where no command is taken) can be reached from it",
                        model.Anchor!);
        }
    }

    private static HashSet<string> Reach(Model model, string from)
    {
        var reached = new HashSet<string> { from };
        var open = new Queue<string>();
        open.Enqueue(from);
        while (open.Count > 0)
        {
            var position = open.Dequeue();
            foreach (var command in model.Commands.Where(c => c.During!.Contains(position)))
                foreach (var next in Enters(model, command))
                    if (reached.Add(next))
                        open.Enqueue(next);
        }

        return reached;
    }

    /// <summary>Every position one step of the command can lead to.</summary>
    private static IEnumerable<string> Enters(Model model, Command command)
    {
        if (!model.HasPhases)
            return command.Writes.Any() ? [Present] : [];
        return command.Writes.SelectMany(e => model.Find(e)?.Enters ?? []).Distinct();
    }

    /// <summary>`em-fold-contradicts-lifecycle` and `em-fold-unproducible`: a fold test's event list against the declaration.</summary>
    private void CheckFolds(EmSubDoc doc)
    {
        foreach (var test in doc.Slices.SelectMany(s => s.Tests).Where(EmShapes.IsFold))
        {
            var model = models[test.Then[0].Name];
            if (!model.Sound)
                continue;
            if (model.HasPhases)
                CheckPinnedPhase(model, test);
            if (model.Walkable)
                CheckProducible(model, test);
        }
    }

    private void CheckPinnedPhase(Model model, EmTest test)
    {
        if (EmShapes.Scalar(test.Then[0], "phase") is not { } pinned)
            return;
        IReadOnlyList<string>? entered = null;
        var by = "";
        foreach (var given in test.Given)
            if (model.Find(given.Name)?.Enters is { } enters)
                (entered, by) = (enters, given.Name);
        if (entered is null || entered.Contains(pinned))
            return;
        Add("em-fold-contradicts-lifecycle",
            $"fold test \"{test.Name}\" pins '{model.Name}' in phase '{pinned}', and its events lead to {(entered.Count == 1 ? $"'{entered[0]}'" : $"one of {Join(entered)}")}: the last of them to enter a phase is '{by}'",
            test.Then[0]);
    }

    /// <summary>Can the event list be written, from absent, by commands that are taken in the
    /// position the history has reached? One command's events are one step: the list of a
    /// success scenario, where a run of one event type may be longer or shorter than the
    /// scenario's. Events of other models are no step of this one and are passed over.</summary>
    private void CheckProducible(Model model, EmTest test)
    {
        var given = test.Given;
        var known = new Dictionary<(int, string), bool>();
        var furthest = -1;
        var reasons = new List<string>();

        void Stop(int at, string reason)
        {
            if (at > furthest)
            {
                furthest = at;
                reasons.Clear();
            }

            if (at == furthest && !reasons.Contains(reason))
                reasons.Add(reason);
        }

        bool Walk(int at, string position)
        {
            if (at == given.Count)
                return true;
            if (known.TryGetValue((at, position), out var result))
                return result;

            var name = given[at].Name;
            var writers = model.Commands.Where(c => c.Writes.Contains(name)).ToList();
            if (writers.Count == 0)
            {
                if (commandOrder.Any(c => c.Writes.Contains(name)))
                    result = Walk(at + 1, position);
                else
                    Stop(at, $"'{name}' is written by no command");
            }

            foreach (var writer in writers)
            {
                if (!writer.During!.Contains(position))
                {
                    Stop(at, $"'{name}' is written by '{writer.Name}', which is not taken in '{position}' (during: {Join(writer.During!)})");
                    continue;
                }

                var steps = writer.Chunks.SelectMany(chunk => Fits(chunk, given, at)).Distinct().ToList();
                if (steps.Count == 0)
                    Stop(at, $"'{writer.Name}' is taken in '{position}', and none of its success scenarios writes '{name}' and the events after it as one step");
                foreach (var length in steps)
                    foreach (var next in After(model, position, given, at, length))
                        result |= Walk(at + length, next);
            }

            known[(at, position)] = result;
            return result;
        }

        if (!Walk(0, Absent))
            Add("em-fold-unproducible",
                $"fold test \"{test.Name}\" cannot be produced: at event {furthest + 1} of {given.Count}, {string.Join("; ", reasons)}",
                given[Math.Max(furthest, 0)]);
    }

    /// <summary>The lengths at which <paramref name="chunk"/> fits the list from <paramref name="start"/>,
    /// equal up to the length of each run of one event type.</summary>
    private static IEnumerable<int> Fits(IReadOnlyList<string> chunk, IReadOnlyList<EmNode> given, int start)
    {
        var runs = new List<string>();
        foreach (var name in chunk)
            if (runs.Count == 0 || runs[runs.Count - 1] != name)
                runs.Add(name);
        return Extend(0, start);

        IEnumerable<int> Extend(int run, int at)
        {
            if (run == runs.Count)
            {
                yield return at - start;
                yield break;
            }

            for (var end = at; end < given.Count && given[end].Name == runs[run]; end++)
                foreach (var length in Extend(run + 1, end + 1))
                    yield return length;
        }
    }

    /// <summary>The positions the model may be in after one step's events.</summary>
    private static IReadOnlyList<string> After(Model model, string position, IReadOnlyList<EmNode> given, int start, int length)
    {
        if (!model.HasPhases)
            return [Present];
        IReadOnlyList<string> positions = [position];
        for (var i = start; i < start + length; i++)
            if (model.Find(given[i].Name)?.Enters is { } enters)
                positions = enters;
        return positions;
    }

    // --- helpers ------------------------------------------------------------------------

    private static string Join(IEnumerable<string> names) => string.Join(", ", names);

    private void Add(string rule, string message, EmNode at) =>
        Findings.Add(new Finding(rule, message, at.Line, at.Column));

    private void Add(string rule, string message, EmLifecycleEntry at) =>
        Findings.Add(new Finding(rule, message, at.Line, at.Column));
}

/// <summary>The declared lifecycles of a document as data, for tools that want the models and not the findings.</summary>
public static class EmLifecycles
{
    public static IReadOnlyList<EmLifecycle> Of(EmSubDoc doc) =>
        [.. Resolution.Of(doc).Lifecycle.Models.Select(m => new EmLifecycle(
            m.Name,
            m.Positions,
            m.Absent,
            [.. m.Commands.Select(c => new EmCommandLifecycle(c.Name, c.During, c.Otherwise, c.OtherwiseIn))],
            [.. m.Events.Select(e => new EmEventLifecycle(e.Name, e.Enters ?? []))]))];
}
