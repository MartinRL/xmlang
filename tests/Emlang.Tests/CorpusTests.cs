using System.Globalization;
using System.Runtime.CompilerServices;
using AwesomeAssertions;
using Emlang.Linting;
using Emlang.Predicates;
using Xunit;

namespace Emlang.Tests;

/// <summary>
/// The predicate language was sized by a corpus: the 34 properties someone wanted to state
/// that are predicates over a state (docs/analysis/examples-to-laws/proposals/types-and-invariants.md
/// in kvissig.se, section 2.4). The three fixtures write the ones of each game as real
/// invariants; this holds them to the type and invariant rules, and shows on three of them
/// that one walk over the checked tree gives a C# expression and another a Lean Prop.
/// </summary>
public class CorpusTests
{
    private static string Fixture(string name, [CallerFilePath] string source = "") =>
        File.ReadAllText(Path.Combine(Path.GetDirectoryName(source)!, "fixtures", name)).ReplaceLineEndings("\n");

    [Theory]
    [InlineData("corpus-blindbudet.em.yaml", 19, 24, 3)]
    [InlineData("corpus-mer-eller-mindre.em.yaml", 15, 21, 2)]
    [InlineData("corpus-tank-till-tusen.em.yaml", 15, 20, 3)]
    public void Every_state_predicate_of_the_corpus_is_written_in_the_language(string fixture, int invariants, int predicates, int onDerived)
    {
        var text = Fixture(fixture);

        Linter.Lint(EmAst.Parse(text)).Should().BeEmpty();

        var game = EmParser.Parse(text).Model("Game")!;
        game.Invariants.Should().HaveCount(invariants);
        game.Invariants.SelectMany(i => i.Holds).Should().HaveCount(predicates).And.OnlyContain(h => h.Predicate != null);
        // The ones that stand on a derived prop are independent of the body in their logic and
        // not in their vocabulary: a report counts them.
        game.Invariants.Count(i => i.ReadsDerived().Count > 0).Should().Be(onDerived);
    }

    [Fact]
    public void The_features_of_the_language_are_the_ones_the_corpus_uses()
    {
        var predicates = new[] { "corpus-blindbudet.em.yaml", "corpus-mer-eller-mindre.em.yaml", "corpus-tank-till-tusen.em.yaml" }
            .SelectMany(f => EmParser.Parse(Fixture(f)).Model("Game")!.Invariants)
            .SelectMany(i => i.Holds).Select(h => h.Predicate!).ToList();
        var parts = predicates.SelectMany(Parts).ToList();
        var terms = predicates.SelectMany(PredicateWalk.Terms).ToList();
        var quantifiers = parts.OfType<QuantifiedPredicate>().ToList();

        // Every form of the grammar is there because a row of the corpus needed it.
        quantifiers.Select(q => q.Over).Distinct().Should().BeEquivalentTo(
            [CollectionKind.List, CollectionKind.Optional, CollectionKind.Map]);
        quantifiers.Select(q => q.Quantifier).Distinct().Should().BeEquivalentTo([Quantifier.All, Quantifier.Any]);
        quantifiers.Any(q => q.Binder is ElementBinder { Index: not null }).Should().BeTrue("`x at i`");
        quantifiers.Any(q => q.Binder is EntryBinder { Key: null }).Should().BeTrue("`(_, v)`");
        quantifiers.Any(q => q.Where is not null).Should().BeTrue("`where`");
        terms.Select(t => t.GetType()).Distinct().Should().BeEquivalentTo(
        [
            typeof(LiteralTerm), typeof(EnumCaseTerm), typeof(NameTerm), typeof(CallTerm),
            typeof(FieldTerm), typeof(CountTerm), typeof(CountWhereTerm),
        ]);
        parts.Select(p => p.GetType()).Distinct().Should().BeEquivalentTo(
        [
            typeof(ImpliesPredicate), typeof(OrPredicate), typeof(AndPredicate), typeof(NotPredicate),
            typeof(QuantifiedPredicate), typeof(ComparePredicate), typeof(MemberPredicate),
            typeof(IsPredicate), typeof(TermPredicate),
        ]);
        parts.OfType<MemberPredicate>().Select(m => (m.Over, m.Negated)).Distinct().Should().BeEquivalentTo(
            [(CollectionKind.List, false), (CollectionKind.List, true), (CollectionKind.Map, false), (CollectionKind.Map, true)]);
        parts.OfType<IsPredicate>().Select(i => i.Is).Distinct().Should().BeEquivalentTo(
            [Presence.Set, Presence.None, Presence.Empty]);
    }

    /// <summary>Every sub-predicate, outermost first.</summary>
    private static IEnumerable<Predicate> Parts(Predicate predicate) => new[] { predicate }.Concat(predicate switch
    {
        ImpliesPredicate p => Parts(p.Premise).Concat(Parts(p.Conclusion)),
        OrPredicate p => Parts(p.Left).Concat(Parts(p.Right)),
        AndPredicate p => Parts(p.Left).Concat(Parts(p.Right)),
        NotPredicate p => Parts(p.Operand),
        QuantifiedPredicate p => (p.Where is null ? [] : Parts(p.Where)).Concat(Parts(p.Body)),
        _ => PredicateWalk.Terms(predicate).SelectMany(t => t switch
        {
            GroupTerm g => Parts(g.Predicate),
            CountWhereTerm c => Parts(c.Where),
            _ => [],
        }),
    });

    // --- one walk to C#, one to Lean ------------------------------------------------------------

    private static Predicate Checked(string fixture, string predicate)
    {
        var scope = EmParser.Parse(Fixture(fixture)).ScopeOf("Game");
        var typed = PredicateChecker.Check(PredicateParser.Parse(predicate, out _)!, scope, out var issues);
        issues.Should().BeEmpty();
        return typed;
    }

    [Fact]
    public void The_current_lot_is_in_the_deck()
    {
        var predicate = Checked("corpus-blindbudet.em.yaml", "0 <= currentLotIndex < count(lots)");

        CSharp.Of(predicate).Should().Be("0 <= s.CurrentLotIndex && s.CurrentLotIndex < s.Lots.Count");
        Lean.Of(predicate).Should().Be("0 ≤ s.currentLotIndex ∧ s.currentLotIndex < s.lots.length");
    }

    [Fact]
    public void Every_bidder_is_a_player()
    {
        var predicate = Checked("corpus-blindbudet.em.yaml", "all l in lots, all (p, _) in l.bids, any q in players, q.playerId == p");

        CSharp.Of(predicate).Should().Be("s.Lots.All(l => l.Bids.All(kv => s.Players.Any(q => q.PlayerId == kv.Key)))");
        Lean.Of(predicate).Should().Be("∀ l ∈ s.lots, ∀ kv ∈ l.bids, ∃ q ∈ s.players, q.playerId = kv.1");
    }

    [Fact]
    public void A_revealed_direction_is_mer_exactly_when_a_is_at_least_b()
    {
        var predicate = Checked("corpus-mer-eller-mindre.em.yaml",
            "all q in questions, all d in q.correctDirection, (d == mer and q.card.valueA >= q.card.valueB) or (d == mindre and q.card.valueA < q.card.valueB)");

        CSharp.Of(predicate).Should().Be(
            "s.Questions.All(q => q.CorrectDirection is not { } d || d == Direction.Mer && q.Card.ValueA >= q.Card.ValueB || d == Direction.Mindre && q.Card.ValueA < q.Card.ValueB)");
        Lean.Of(predicate).Should().Be(
            "∀ q ∈ s.questions, ∀ d ∈ q.correctDirection, d = .mer ∧ q.card.valueA ≥ q.card.valueB ∨ d = .mindre ∧ q.card.valueA < q.card.valueB");
    }

    [Fact]
    public void Everything_before_the_current_lot_is_resolved_and_names_are_unique()
    {
        var before = Checked("corpus-blindbudet.em.yaml", "all l at i in lots where i < currentLotIndex, l.resolved");
        var unique = Checked("corpus-blindbudet.em.yaml", "all p in players, count(q in players where q.name == p.name) == 1");
        var winners = Checked("corpus-blindbudet.em.yaml", "all p in players, p.playerId in winnerIds implies totalScore(p.playerId) >= 0");

        CSharp.Of(before).Should().Be("s.Lots.Select((l, i) => (l, i)).Where(t => t.i < s.CurrentLotIndex).All(t => t.l.Resolved)");
        Lean.Of(before).Should().Be("∀ li ∈ s.lots.zipIdx, li.2 < s.currentLotIndex → li.1.resolved");
        CSharp.Of(unique).Should().Be("s.Players.All(p => s.Players.Count(q => q.Name == p.Name) == 1)");
        Lean.Of(unique).Should().Be("∀ p ∈ s.players, (s.players.filter fun q => decide (q.name = p.name)).length = 1");
        CSharp.Of(winners).Should().Be("s.Players.All(p => !(s.WinnerIds.Contains(p.PlayerId)) || s.TotalScore(p.PlayerId) >= 0)");
        Lean.Of(winners).Should().Be("∀ p ∈ s.players, p.playerId ∈ s.winnerIds → totalScore s p.playerId ≥ 0");
    }

    /// <summary>A sketch of the C# emitter a generator needs: one walk, the names PascalCased,
    /// the state called `s`. Operators are written by precedence, as C# reads them.</summary>
    private sealed class CSharp
    {
        private readonly Dictionary<string, string> names = new();

        public static string Of(Predicate predicate) => new CSharp().Write(predicate, 0);

        private static string Pascal(string name) => char.ToUpperInvariant(name[0]) + name.Substring(1);

        // 0 implies, 1 or, 2 and, 3 unit
        private string Write(Predicate predicate, int level)
        {
            var (text, own) = predicate switch
            {
                ImpliesPredicate p => ($"!({Write(p.Premise, 0)}) || {Write(p.Conclusion, 1)}", 1),
                OrPredicate p => ($"{Write(p.Left, 1)} || {Write(p.Right, 2)}", 1),
                AndPredicate p => ($"{Write(p.Left, 2)} && {Write(p.Right, 3)}", 2),
                NotPredicate p => ($"!({Write(p.Operand, 0)})", 3),
                QuantifiedPredicate p => Quantified(p),
                ComparePredicate p => ($"{Write(p.Left)} {PredicateText.Of(p.Operator)} {Write(p.Right)}", 3),
                MemberPredicate p => ((p.Negated ? "!" : "") + $"{Write(p.In)}.{(p.Over == CollectionKind.Map ? "ContainsKey" : "Contains")}({Write(p.Item)})", 3),
                IsPredicate { Is: Presence.Set } p => ($"{Write(p.Subject)} is not null", 3),
                IsPredicate { Is: Presence.None } p => ($"{Write(p.Subject)} is null", 3),
                IsPredicate p => ($"{Write(p.Subject)}.Count == 0", 3),
                TermPredicate p => (Write(p.Term), 3),
                _ => throw new NotSupportedException(predicate.GetType().Name),
            };
            return own < level ? $"({text})" : text;
        }

        private (string Text, int Level) Quantified(QuantifiedPredicate p)
        {
            var all = p.Quantifier == Quantifier.All;
            var source = Write(p.In);
            if (p.Over == CollectionKind.Optional)
            {
                // An optional is a list of none or one: `is { } v` enters it.
                var name = ((ElementBinder)p.Binder).Name;
                var where = p.Where is null ? "" : all ? $" || !({Write(p.Where, 0)})" : $" && {Write(p.Where, 3)}";
                return all
                    ? ($"{source} is not {{ }} {name}{where} || {Write(p.Body, 1)}", 1)
                    : ($"{source} is {{ }} {name}{where} && {Write(p.Body, 3)}", 2);
            }

            var parameter = p.Binder switch
            {
                EntryBinder entry => Bind("kv", (entry.Key, "kv.Key"), (entry.Value, "kv.Value")),
                ElementBinder { Index: { } index } element => Bind("t", (element.Name, $"t.{element.Name}"), (index, $"t.{index}")),
                ElementBinder element => element.Name,
                _ => throw new NotSupportedException(),
            };
            if (p.Binder is ElementBinder { Index: { } position } indexed)
                source += $".Select(({indexed.Name}, {position}) => ({indexed.Name}, {position}))";
            if (p.Where is not null)
                source += $".Where({parameter} => {Write(p.Where, 0)})";
            return ($"{source}.{(all ? "All" : "Any")}({parameter} => {Write(p.Body, 0)})", 3);
        }

        private string Bind(string parameter, params (string? Name, string As)[] bound)
        {
            foreach (var (name, @as) in bound)
                if (name is not null)
                    names[name] = @as;
            return parameter;
        }

        private string Write(Term term) => term switch
        {
            LiteralTerm { Value: EmNumberLiteral number } => number.Value.ToString(CultureInfo.InvariantCulture) + (number.IsInteger ? "" : "m"),
            LiteralTerm literal => literal.Value.ToString(),
            EnumCaseTerm enumCase => $"{enumCase.Enum}.{Pascal(enumCase.Case)}",
            NameTerm { Kind: NameKind.Variable } name => names.TryGetValue(name.Name, out var bound) ? bound : name.Name,
            NameTerm name => $"s.{Pascal(name.Name)}",
            CallTerm call => $"s.{Pascal(call.Name)}({string.Join(", ", call.Arguments.Select(Write))})",
            FieldTerm field => $"{Write(field.Of)}.{Pascal(field.Field)}",
            CountTerm count => $"{Write(count.Of)}.Count",
            CountWhereTerm count => $"{Write(count.In)}.Count({count.Variable} => {Write(count.Where, 0)})",
            GroupTerm group => $"({Write(group.Predicate, 0)})",
            _ => throw new NotSupportedException(term.GetType().Name),
        };
    }

    /// <summary>A sketch of the Lean emitter: the same walk, to a Prop over a `State` called
    /// `s`. Bounded quantifiers over lists and decidable atoms, so every Prop it gives is decidable.</summary>
    private sealed class Lean
    {
        private readonly Dictionary<string, string> names = new();

        public static string Of(Predicate predicate) => new Lean().Write(predicate, 0);

        // 0 implies and quantifiers, 1 or, 2 and, 3 unit
        private string Write(Predicate predicate, int level)
        {
            var (text, own) = predicate switch
            {
                ImpliesPredicate p => ($"{Write(p.Premise, 1)} → {Write(p.Conclusion, 0)}", 0),
                OrPredicate p => ($"{Write(p.Left, 1)} ∨ {Write(p.Right, 2)}", 1),
                AndPredicate p => ($"{Write(p.Left, 2)} ∧ {Write(p.Right, 3)}", 2),
                NotPredicate p => ($"¬ {Write(p.Operand, 3)}", 3),
                QuantifiedPredicate p => (Quantified(p), 0),
                ComparePredicate p => ($"{Write(p.Left)} {Symbol(p.Operator)} {Write(p.Right)}", 3),
                MemberPredicate { Over: CollectionKind.Map } p => ((p.Negated ? "¬ " : "") + $"{Write(p.Item)} ∈ {Write(p.In)}.map Prod.fst", 3),
                MemberPredicate p => ($"{Write(p.Item)} {(p.Negated ? "∉" : "∈")} {Write(p.In)}", 3),
                IsPredicate { Is: Presence.Set } p => ($"{Write(p.Subject)}.isSome", 3),
                IsPredicate { Is: Presence.None } p => ($"{Write(p.Subject)} = none", 3),
                IsPredicate p => ($"{Write(p.Subject)} = []", 3),
                TermPredicate p => (Write(p.Term), 3),
                _ => throw new NotSupportedException(predicate.GetType().Name),
            };
            return own < level ? $"({text})" : text;
        }

        private string Quantified(QuantifiedPredicate p)
        {
            var all = p.Quantifier == Quantifier.All;
            var source = Write(p.In);
            string variable;
            switch (p.Binder)
            {
                case EntryBinder entry:
                    variable = "kv";
                    Bind((entry.Key, "kv.1"), (entry.Value, "kv.2"));
                    break;
                case ElementBinder { Index: { } index } element:
                    variable = element.Name + index;
                    source += ".zipIdx";
                    Bind((element.Name, $"{variable}.1"), (index, $"{variable}.2"));
                    break;
                default:
                    variable = ((ElementBinder)p.Binder).Name;
                    break;
            }

            var where = p.Where is null ? "" : all ? $"{Write(p.Where, 1)} → " : $"{Write(p.Where, 3)} ∧ ";
            return $"{(all ? "∀" : "∃")} {variable} ∈ {source}, {where}{Write(p.Body, 0)}";
        }

        private void Bind(params (string? Name, string As)[] bound)
        {
            foreach (var (name, @as) in bound)
                if (name is not null)
                    names[name] = @as;
        }

        private static string Symbol(Comparison comparison) => comparison switch
        {
            Comparison.Equal => "=",
            Comparison.NotEqual => "≠",
            Comparison.LessOrEqual => "≤",
            Comparison.GreaterOrEqual => "≥",
            _ => PredicateText.Of(comparison),
        };

        private string Write(Term term) => term switch
        {
            LiteralTerm literal => literal.Value.ToString(),
            EnumCaseTerm enumCase => $".{enumCase.Case}",
            NameTerm { Kind: NameKind.Variable } name => names.TryGetValue(name.Name, out var bound) ? bound : name.Name,
            NameTerm name => $"s.{name.Name}",
            CallTerm call => $"{call.Name} s {string.Join(" ", call.Arguments.Select(Write))}",
            FieldTerm field => $"{Write(field.Of)}.{field.Field}",
            CountTerm count => $"{Write(count.Of)}.length",
            CountWhereTerm count => $"({Write(count.In)}.filter fun {count.Variable} => decide ({Write(count.Where, 0)})).length",
            GroupTerm group => $"({Write(group.Predicate, 0)})",
            _ => throw new NotSupportedException(term.GetType().Name),
        };
    }
}
