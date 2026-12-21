namespace Emlang.Linting;

/// <summary>
/// The tool's own configuration document (`.emlang.yaml`): which lint rules to ignore
/// (`lint: ignore:`, a list of rule ids) and which key style `em fmt` writes (`fmt: keys:`,
/// `short` or `long`). It is a second, tiny YAML document and no Event Model. It is read by
/// the library's one reader all the same (<see cref="EmAst.ParseValue"/>) and walked here as
/// a plain value, so that still exactly one file of the library names the YAML parser and a
/// second consumer of the linter (a generator, an application's startup check) does not copy
/// this from the CLI. The text is given, never a path: the library opens no file.
/// </summary>
public sealed record LintConfig(IReadOnlyList<string> Ignore, string FmtKeys)
{
    /// <summary>No rule ignored, no key style chosen: what a missing file means.</summary>
    public static readonly LintConfig Empty = new([], "");

    /// <summary>Reads a configuration text. Keys it does not know are passed over, as the Go
    /// reference does. Throws <see cref="EmSyntaxException"/>, with the position, when the
    /// text is not YAML.</summary>
    public static LintConfig Parse(string text)
    {
        if (EmAst.ParseValue(text) is not EmMapValue root)
            return Empty;
        IReadOnlyList<string> ignore = Child(root, "lint") is EmMapValue lint && Child(lint, "ignore") is EmListValue rules
            ? [.. rules.Items.OfType<EmScalarValue>().Where(rule => !rule.IsNull).Select(rule => rule.Text)]
            : [];
        var keys = Child(root, "fmt") is EmMapValue fmt && Child(fmt, "keys") is EmScalarValue { IsNull: false } style
            ? style.Text
            : "";
        return new LintConfig(ignore, keys);
    }

    private static EmValue? Child(EmMapValue map, string key) =>
        map.Entries.FirstOrDefault(entry => entry.Key == key)?.Value;
}
