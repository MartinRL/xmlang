using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace Emlang.Predicates;

/// <summary>What is wrong with a predicate: it is not in the grammar (Malformed), it asks for
/// something the language refuses on purpose (Refused, with the reason), or it is in the
/// grammar and does not type (Type).</summary>
public enum PredicateIssueKind { Malformed, Refused, Type }

/// <summary>One finding about a predicate; Offset is the position in its text.</summary>
public sealed record PredicateIssue(PredicateIssueKind Kind, string Message, int Offset);

/// <summary>
/// The parser of the predicate language (emlang-dialect.md, "The predicate language"):
/// <code>
/// predicate   ::= disjunction [ "implies" predicate ]
/// disjunction ::= conjunction { "or" conjunction }
/// conjunction ::= unit { "and" unit }
/// unit        ::= "not" unit | quantifier | comparison
/// quantifier  ::= ( "all" | "any" ) binder "in" term [ "where" predicate ] "," predicate
/// binder      ::= name [ "at" name ] | "(" name "," name ")"
/// comparison  ::= term { relop term } | term [ "not" ] "in" term | term "is" ( "set" | "none" | "empty" )
/// relop       ::= "==" | "!=" | "&lt;" | "&lt;=" | "&gt;" | "&gt;="
/// term        ::= literal | path | "count" "(" term ")" | "count" "(" name "in" term "where" predicate ")" | "(" predicate ")"
/// path        ::= name [ "(" [ term { "," term } ] ")" ] { "." name }
/// literal     ::= integer | decimal-number | "true" | "false" | quoted-string | enum-case
/// </code>
/// A quantifier's body runs to the end of the predicate, or to the closing parenthesis it is
/// in; a quantifier inside a `where` is written in parentheses. What the language refuses
/// (indexing and lookup, arithmetic and aggregates, null) is recognised here and answered
/// with the reason, not with "unexpected character".
/// </summary>
public static class PredicateParser
{
    /// <summary>The words that are never names.</summary>
    public static IReadOnlyList<string> ReservedWords { get; } =
        ["all", "any", "in", "where", "is", "not", "and", "or", "implies", "count", "true", "false"];

    /// <summary>The words that mean something only in one place and are names elsewhere:
    /// `at` in a binder, `set`, `none` and `empty` after `is`.</summary>
    public static IReadOnlyList<string> ContextualWords { get; } = ["at", "set", "none", "empty"];

    public const string IndexingRefused =
        "indexing and lookup are not in the predicate language: `x[i]` and `m[k]` are partial, and the first thing they do is throw on the states an invariant exists to catch (the index outside the list, the key that is not there). Enter the collection with a quantifier: `all l at i in lots where i == currentLotIndex, ...`, `all (k, v) in m where k == p, ...`";

    public const string ArithmeticRefused =
        "arithmetic is not in the predicate language: a computation in a predicate is the body written a second time, with its own rounding. A function goes into a derived prop (`derived:`), where it has a name and one body";

    public const string NullRefused =
        "there is no null in the predicate language: ask an optional `is set` or `is none`, or enter it with a quantifier (`all v in t, ...`)";

    public const string LetRefused =
        "named sub-predicates and `let` are not in the predicate language: a predicate is one expression over the state; what needs a name is a derived prop (`derived:`) or a second invariant";

    /// <summary>Parses a predicate. Returns null, with the one issue that stopped it, when the
    /// text is not a predicate.</summary>
    public static Predicate? Parse(string text, out PredicateIssue? issue)
    {
        issue = null;
        try
        {
            var parser = new Run(Lex(text));
            var predicate = parser.Predicate(inWhere: false);
            parser.End();
            return predicate;
        }
        catch (Refusal refused)
        {
            issue = new PredicateIssue(refused.Kind, refused.Message, refused.Offset);
            return null;
        }
    }

    // --- lexer -------------------------------------------------------------------------------

    private enum TokenKind { Name, Number, String, Symbol, Unreadable, End }

    /// <summary>Unreadable carries why: the parser raises it when it gets there, so that what
    /// stands before it is diagnosed first.</summary>
    private readonly record struct Token(TokenKind Kind, string Text, int Offset, Refusal? Why = null);

    private sealed class Refusal(PredicateIssueKind kind, string message, int offset) : Exception(message)
    {
        public PredicateIssueKind Kind { get; } = kind;

        public int Offset { get; } = offset;
    }

    private static Refusal Malformed(string message, int offset) => new(PredicateIssueKind.Malformed, message, offset);

    private static Refusal Refused(string message, int offset) => new(PredicateIssueKind.Refused, message, offset);

    private static List<Token> Lex(string text)
    {
        var tokens = new List<Token>();
        var i = 0;
        while (i < text.Length)
        {
            var c = text[i];
            if (char.IsWhiteSpace(c))
            {
                i++;
                continue;
            }

            var endsTerm = tokens.Count > 0 && tokens[tokens.Count - 1] is { Kind: TokenKind.Name or TokenKind.Number or TokenKind.String } or { Text: ")" };
            if (EmTypeSyntax.IsIdentifierStart(c))
            {
                var start = i;
                while (i < text.Length && EmTypeSyntax.IsIdentifierPart(text[i]))
                    i++;
                tokens.Add(new Token(TokenKind.Name, text.Substring(start, i - start), start));
            }
            else if (IsDigit(c) || (c == '-' && i + 1 < text.Length && IsDigit(text[i + 1]) && !endsTerm))
            {
                var start = i++;
                while (i < text.Length && IsDigit(text[i]))
                    i++;
                if (i + 1 < text.Length && text[i] == '.' && IsDigit(text[i + 1]))
                {
                    i++;
                    while (i < text.Length && IsDigit(text[i]))
                        i++;
                }

                tokens.Add(new Token(TokenKind.Number, text.Substring(start, i - start), start));
            }
            else if (c == '"')
            {
                var start = i;
                var value = new StringBuilder();
                for (i++; ; i++)
                {
                    if (i >= text.Length)
                        return Stop(tokens, text, Malformed("a quoted string is not closed", start));
                    if (text[i] == '\\' && i + 1 < text.Length)
                        value.Append(text[++i]);
                    else if (text[i] == '"')
                        break;
                    else
                        value.Append(text[i]);
                }

                i++;
                tokens.Add(new Token(TokenKind.String, value.ToString(), start));
            }
            else
            {
                var two = i + 1 < text.Length ? text.Substring(i, 2) : "";
                var symbol = two is "==" or "!=" or "<=" or ">=" ? two
                    : c is '<' or '>' or '(' or ')' or ',' or '.' ? c.ToString()
                    : null;
                // `<>`, `=>` and `->` are read as a hint, not as `<` and `>`.
                if (symbol is null || two is "<>" or "=>" or "->")
                    return Stop(tokens, text, Unreadable(text, i, two, tokens));
                tokens.Add(new Token(TokenKind.Symbol, symbol, i));
                i += symbol.Length;
            }
        }

        tokens.Add(new Token(TokenKind.End, "", text.Length));
        return tokens;
    }

    private static List<Token> Stop(List<Token> tokens, string text, Refusal why)
    {
        tokens.Add(new Token(TokenKind.Unreadable, text.Substring(why.Offset, 1), why.Offset, why));
        tokens.Add(new Token(TokenKind.End, "", text.Length));
        return tokens;
    }

    private static bool IsDigit(char c) => c >= '0' && c <= '9';

    /// <summary>A character the grammar has no use for: most of them are a habit from another
    /// language, and three are what the language refuses.</summary>
    private static Refusal Unreadable(string text, int at, string two, List<Token> tokens)
    {
        var before = tokens.Count > 0 ? tokens[tokens.Count - 1].Text : "x";
        switch (text[at])
        {
            case '[' or ']':
                return Refused($"`{before}[...]`: {IndexingRefused}", at);
            case '+' or '*' or '/' or '%' or '-' when two != "->":
                return Refused($"`{text[at]}`: {ArithmeticRefused}", at);
        }

        return two switch
        {
            "&&" => Malformed("`&&` is written `and`", at),
            "||" => Malformed("`||` is written `or`", at),
            "=>" or "->" => Malformed($"`{two}` is written `implies`", at),
            "<>" => Malformed("`<>` is written `!=`", at),
            _ => text[at] switch
            {
                '!' => Malformed("`!` is written `not`", at),
                '=' => Malformed("`=` is not a comparison: equality is written `==`", at),
                ':' => Malformed("`:` is not in the predicate language: the body of a quantifier follows a comma (`all x in xs, ...`), because a colon and a space end a plain YAML scalar", at),
                '\'' => Malformed("a string is written in double quotes", at),
                '&' or '|' => Malformed($"`{text[at]}` is not in the predicate language: the connectives are `and`, `or`, `not` and `implies`", at),
                '{' or '}' => Malformed($"`{text[at]}` is not in the predicate language", at),
                _ => Malformed($"`{text[at]}` is not in the predicate language", at),
            },
        };
    }

    // --- parser -------------------------------------------------------------------------------

    private sealed class Run(List<Token> tokens)
    {
        private int at;

        /// <summary>The token the parser stands on; an unreadable one is raised here.</summary>
        private Token Peek => tokens[at] is { Why: { } why } ? throw why : tokens[at];

        private Token Next => tokens[Math.Min(at + 1, tokens.Count - 1)];

        private bool Is(string word) => Peek.Kind == TokenKind.Name && Peek.Text == word;

        private bool IsSymbol(string symbol) => Peek.Kind == TokenKind.Symbol && Peek.Text == symbol;

        private bool Eat(string word)
        {
            if (!Is(word))
                return false;
            at++;
            return true;
        }

        private bool EatSymbol(string symbol)
        {
            if (!IsSymbol(symbol))
                return false;
            at++;
            return true;
        }

        private string Seen => Peek.Kind == TokenKind.End ? "the end of the predicate" : $"`{Peek.Text}`";

        public void End()
        {
            if (Peek.Kind == TokenKind.End)
                return;
            throw IsSymbol(")") ? Malformed("`)` closes nothing", Peek.Offset)
                : IsSymbol(",") ? Malformed("a comma stands only between a quantifier and its body, between the two names of a map binder and between arguments; nothing here takes one", Peek.Offset)
                : Malformed($"{Seen} follows a complete predicate; `and`, `or` or `implies` is expected between two", Peek.Offset);
        }

        public Predicate Predicate(bool inWhere)
        {
            var start = Peek.Offset;
            var left = Disjunction(inWhere);
            return Eat("implies") ? new ImpliesPredicate(left, Predicate(inWhere)) { Offset = start } : left;
        }

        private Predicate Disjunction(bool inWhere)
        {
            var start = Peek.Offset;
            var left = Conjunction(inWhere);
            while (Eat("or"))
                left = new OrPredicate(left, Conjunction(inWhere)) { Offset = start };
            return left;
        }

        private Predicate Conjunction(bool inWhere)
        {
            var start = Peek.Offset;
            var left = Unit(inWhere);
            while (Eat("and"))
                left = new AndPredicate(left, Unit(inWhere)) { Offset = start };
            return left;
        }

        private Predicate Unit(bool inWhere)
        {
            var start = Peek.Offset;
            if (Eat("not"))
                return new NotPredicate(Unit(inWhere)) { Offset = start };
            if (Is("all") || Is("any"))
            {
                if (inWhere)
                    throw Malformed("a quantifier inside a `where` is written in parentheses: its body would run past the comma that ends the `where`", start);
                return Quantified();
            }

            // Habits from other languages, recognised by the word that opens them.
            if (Peek.Kind == TokenKind.Name && Next.Kind is TokenKind.Name or TokenKind.Unreadable)
            {
                switch (Peek.Text)
                {
                    case "forall" or "every" or "each":
                        throw Malformed($"`{Peek.Text}` is written `all`: the quantifiers are `all` and `any`", start);
                    case "exists" or "some":
                        throw Malformed($"`{Peek.Text}` is written `any`: the quantifiers are `all` and `any`", start);
                    case "if":
                        throw Malformed("`if ... then ...` is written `... implies ...`", start);
                    case "let":
                        throw Refused(LetRefused, start);
                }
            }

            return Comparison();
        }

        private Predicate Quantified()
        {
            var start = Peek.Offset;
            var quantifier = tokens[at++].Text == "all" ? Quantifier.All : Quantifier.Any;
            Binder binder;
            if (EatSymbol("("))
            {
                var key = BoundName("the key of a map entry", allowIgnored: true);
                if (!EatSymbol(","))
                    throw Malformed($"a map binder is `(key, value)`; {Seen} stands where the comma is expected", Peek.Offset);
                var value = BoundName("the value of a map entry", allowIgnored: true);
                if (!EatSymbol(")"))
                    throw Malformed($"a map binder is `(key, value)`; {Seen} stands where `)` is expected", Peek.Offset);
                binder = new EntryBinder(key == "_" ? null : key, value == "_" ? null : value);
            }
            else
            {
                var name = BoundName("the bound name of a quantifier", allowIgnored: false);
                binder = new ElementBinder(name, Eat("at") ? BoundName("the position after `at`", allowIgnored: false) : null);
            }

            if (!Eat("in"))
                throw Malformed($"`in` and the collection are expected after the binder of `{quantifier.ToString().ToLowerInvariant()}`, not {Seen}", Peek.Offset);
            var collection = Term();
            var where = Eat("where") ? Predicate(inWhere: true) : null;
            if (!EatSymbol(","))
                throw Malformed($"a comma is expected before the body of the quantifier (`{quantifier.ToString().ToLowerInvariant()} x in xs, ...`), not {Seen}", Peek.Offset);
            return new QuantifiedPredicate(quantifier, binder, collection, where, Predicate(inWhere: false)) { Offset = start };
        }

        private string BoundName(string what, bool allowIgnored)
        {
            if (Peek.Kind != TokenKind.Name)
                throw Malformed($"{what} is expected, not {Seen}", Peek.Offset);
            var name = Peek.Text;
            if (ReservedWords.Contains(name))
                throw Malformed($"`{name}` is a reserved word and cannot be {what}", Peek.Offset);
            if (name == "_" && !allowIgnored)
                throw Malformed("`_` ignores the key or the value of a map entry; an element is given a name", Peek.Offset);
            at++;
            return name;
        }

        private Predicate Comparison()
        {
            var start = Peek.Offset;
            var first = Term();
            if (Operator() is not null)
            {
                Predicate? chain = null;
                var left = first;
                while (Operator() is { } comparison)
                {
                    at++;
                    var right = Term();
                    var link = new ComparePredicate(left, comparison, right) { Offset = left.Offset };
                    chain = chain is null ? link : new AndPredicate(chain, link) { Offset = start };
                    left = right;
                }

                return chain!;
            }

            if (Is("not") && Next is { Kind: TokenKind.Name, Text: "in" })
            {
                at += 2;
                return new MemberPredicate(first, Term(), Negated: true) { Offset = start };
            }

            if (Eat("in"))
                return new MemberPredicate(first, Term(), Negated: false) { Offset = start };
            if (Eat("is"))
            {
                var word = Peek.Kind == TokenKind.Name ? Peek.Text : "";
                Presence presence = word switch
                {
                    "set" => Presence.Set,
                    "none" => Presence.None,
                    "empty" => Presence.Empty,
                    "not" => throw Malformed("`is not ...` is not in the grammar: `is set` is the opposite of `is none`, and `not (t is empty)` of `is empty`", Peek.Offset),
                    "null" => throw Refused(NullRefused, Peek.Offset),
                    _ => throw Malformed($"`is` is followed by `set`, `none` or `empty`, not {Seen}; equality is written `==`", Peek.Offset),
                };
                at++;
                return new IsPredicate(first, presence) { Offset = start };
            }

            // `( predicate )` standing alone is that predicate.
            return first is GroupTerm group ? group.Predicate : new TermPredicate(first) { Offset = start };
        }

        private Comparison? Operator() => Peek.Kind != TokenKind.Symbol ? null : Peek.Text switch
        {
            "==" => Predicates.Comparison.Equal,
            "!=" => Predicates.Comparison.NotEqual,
            "<" => Predicates.Comparison.Less,
            "<=" => Predicates.Comparison.LessOrEqual,
            ">" => Predicates.Comparison.Greater,
            ">=" => Predicates.Comparison.GreaterOrEqual,
            _ => null,
        };

        private Term Term()
        {
            var token = Peek;
            switch (token.Kind)
            {
                case TokenKind.Number:
                    at++;
                    if (!EmTypeSyntax.TryNumber(token.Text, out var number, out var isInteger))
                        throw Malformed($"`{token.Text}` is too large to be a number", token.Offset);
                    return new LiteralTerm(new EmNumberLiteral(number, isInteger)) { Offset = token.Offset };
                case TokenKind.String:
                    at++;
                    return new LiteralTerm(new EmStringLiteral(token.Text)) { Offset = token.Offset };
                case TokenKind.Symbol when token.Text == "(":
                    at++;
                    var inner = Predicate(inWhere: false);
                    if (!EatSymbol(")"))
                        throw Malformed($"`)` is expected to close the parenthesis, not {Seen}", Peek.Offset);
                    return new GroupTerm(inner) { Offset = token.Offset };
                case TokenKind.Name:
                    return Named(token);
                default:
                    throw Malformed($"a term is expected (a name, a literal, `count(...)` or a parenthesis), not {Seen}", token.Offset);
            }
        }

        private Term Named(Token token)
        {
            switch (token.Text)
            {
                case "true" or "false":
                    at++;
                    return new LiteralTerm(new EmBoolLiteral(token.Text == "true")) { Offset = token.Offset };
                case "null":
                    throw Refused(NullRefused, token.Offset);
                case "count":
                    at++;
                    if (!EatSymbol("("))
                        throw Malformed("`count` is followed by `(`: `count(t)` or `count(x in t where ...)`", Peek.Offset);
                    Term count;
                    if (Peek.Kind == TokenKind.Name && Next is { Kind: TokenKind.Name, Text: "in" })
                    {
                        var variable = BoundName("the bound name of a count", allowIgnored: false);
                        at++;
                        var collection = Term();
                        if (!Eat("where"))
                            throw Malformed($"`count(x in t where ...)` needs its `where`; without a condition it is `count(t)`. Found {Seen}", Peek.Offset);
                        count = new CountWhereTerm(variable, collection, Predicate(inWhere: true)) { Offset = token.Offset };
                    }
                    else
                    {
                        count = new CountTerm(Term()) { Offset = token.Offset };
                    }

                    if (!EatSymbol(")"))
                        throw Malformed($"`)` is expected to close `count(`, not {Seen}", Peek.Offset);
                    return count;
            }

            if (ReservedWords.Contains(token.Text))
                throw Malformed($"`{token.Text}` is a reserved word and stands where a term is expected", token.Offset);

            at++;
            Term term;
            if (EatSymbol("("))
            {
                var arguments = new List<Term>();
                if (!IsSymbol(")"))
                {
                    do
                        arguments.Add(Term());
                    while (EatSymbol(","));
                }

                if (!EatSymbol(")"))
                    throw Malformed($"`)` is expected to close the arguments of `{token.Text}`, not {Seen}", Peek.Offset);
                term = new CallTerm(token.Text, arguments) { Offset = token.Offset };
            }
            else
            {
                term = new NameTerm(token.Text) { Offset = token.Offset };
            }

            while (EatSymbol("."))
            {
                if (Peek.Kind != TokenKind.Name)
                    throw Malformed($"a field name is expected after `.`, not {Seen}", Peek.Offset);
                term = new FieldTerm(term, tokens[at++].Text) { Offset = token.Offset };
                if (IsSymbol("("))
                    throw Malformed("a call stands at the head of a path only: `f(x).field`, never `x.f(...)`; a derived prop is a function of the state", Peek.Offset);
            }

            return term;
        }
    }
}
