using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace Emlang.Lean;

/// <summary>Thrown when a document holds something the Lean target has no rendering for. The
/// message names the element and says why; Line and Column say where in the document.</summary>
public sealed class EmLeanException(string message, int line, int column) : Exception(message)
{
    public int Line { get; } = line;

    public int Column { get; } = column;
}

/// <summary>How a name, a text and a number of an em document are spelled in Lean source.</summary>
internal static class LeanText
{
    /// <summary>Words Lean's parser keeps for itself where the notation expects a name. A name
    /// of a document that is one of them is written in guillemets, which Lean reads as the
    /// plain name. The list is the reserved words of Lean 4 that are shaped like a name; a
    /// word that is missing shows as a parse error of Lean at that word.</summary>
    private static readonly HashSet<string> Reserved = new(StringComparer.Ordinal)
    {
        "abbrev", "at", "attribute", "axiom", "by", "calc", "catch", "class", "def", "deriving", "do", "elab",
        "else", "end", "example", "export", "extends", "finally", "for", "forall", "from", "fun", "generalizing",
        "have", "hiding", "if", "import", "in", "include", "inductive", "infix", "infixl", "infixr", "initialize",
        "instance", "let", "local", "macro", "match", "meta", "module", "mut", "mutual", "namespace", "nofun",
        "nomatch", "noncomputable", "notation", "obtain", "omit", "opaque", "open", "partial", "postfix", "prefix",
        "private", "protected", "public", "renaming", "return", "scoped", "section", "show", "structure",
        "suffices", "syntax", "then", "theorem", "try", "universe", "unless", "unsafe", "using", "variable",
        "where", "with", "Prop", "Sort", "Type",
    };

    /// <summary>A name of the document as a Lean identifier.</summary>
    public static string Name(string name) =>
        IsPlain(name) && !Reserved.Contains(name) ? name : "«" + name + "»";

    public static bool IsPlain(string name) =>
        name.Length > 0 && (IsAsciiLetter(name[0]) || name[0] == '_') && name.All(c => IsAsciiLetter(c) || c == '_' || (c >= '0' && c <= '9'));

    private static bool IsAsciiLetter(char c) => (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z');

    /// <summary>A text as a Lean string literal.</summary>
    public static string Quote(string text)
    {
        var quoted = new StringBuilder("\"");
        foreach (var c in text)
        {
            switch (c)
            {
                case '"': quoted.Append("\\\""); break;
                case '\\': quoted.Append("\\\\"); break;
                case '\n': quoted.Append("\\n"); break;
                case '\r': quoted.Append("\\r"); break;
                case '\t': quoted.Append("\\t"); break;
                default: quoted.Append(c); break;
            }
        }

        return quoted.Append('"').ToString();
    }

    /// <summary>A sentence as a Lean name: runs of characters that are no letter and no digit
    /// become one underscore ("the current lot is in the deck" is `the_current_lot_is_in_the_deck`).</summary>
    public static string Sentence(string sentence)
    {
        var name = new StringBuilder();
        var pending = false;
        foreach (var c in sentence)
        {
            if ((c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9'))
            {
                if (pending && name.Length > 0)
                    name.Append('_');
                pending = false;
                name.Append(c);
            }
            else
            {
                pending = true;
            }
        }

        return name.Length == 0 || (name[0] >= '0' && name[0] <= '9') ? "_" + name : name.ToString();
    }

    /// <summary>A whole number as Lean writes it; null for a number that is not whole.</summary>
    public static string? Whole(decimal value) =>
        value == decimal.Truncate(value) ? decimal.Truncate(value).ToString("0", CultureInfo.InvariantCulture) : null;

    /// <summary>`{ a, b }` on the line when it fits, else one item a line.</summary>
    public static string Braces(IReadOnlyList<string> items, int indent, int used)
    {
        if (items.Count == 0)
            return "";
        var inline = " { " + string.Join(", ", items) + " }";
        if (used + inline.Length <= 116)
            return inline;
        var pad = new string(' ', indent + 4);
        return " {\n" + string.Join(",\n", items.Select(item => pad + item)) + " }";
    }
}
