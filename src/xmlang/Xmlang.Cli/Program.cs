// xm — the xmlang CLI (xmlang-spec.md).
//   xm lint <spec.xm.yaml>
//   xm resolve <spec.xm.yaml> [--persona <name>|none] [--position <absent|Model.position|position>]
//                             [--last <slice> | --history <slice[*];slice[*];...>] [--json]
// Both resolve the xm's `model:` Event Model(s) relative to the xm file.
// lint exits 1 on any error. resolve prints what each viewer is shown in each position (the
// Defaults of the specification, computed): as text, or as JSON. For selection within a cell
// it takes the slice whose event last advanced the viewer (--last), or the instance's history
// as slices in order, a `*` after each one the viewer herself sent (--history, with --persona
// and --position), from which that slice is derived. It exits 1 if the resolver breaks its
// own conformance statement on the pair, which it cannot.

using System.Text;
using Emlang;
using Xmlang;

Console.OutputEncoding = Encoding.UTF8;
Console.Out.NewLine = "\n";

const string Usage =
    "usage: xm lint <spec.xm.yaml>\n" +
    "       xm resolve <spec.xm.yaml> [--persona <name>|none] [--position <absent|Model.position|position>]\n" +
    "                                 [--last <slice> | --history <slice[*];slice[*];...>] [--json]";

if (args.Length < 2 || args[0] is not ("lint" or "resolve") || (args[0] == "lint" && args.Length != 2))
{
    Console.Error.WriteLine(Usage);
    return 2;
}

var xmPath = args[1];
var xm = XmParser.Parse(File.ReadAllText(xmPath));
if (xm.Models.Count == 0)
{
    Console.Error.WriteLine($"{xmPath}: no 'model:' key — cannot resolve references");
    return 2;
}

var xmDir = Path.GetDirectoryName(Path.GetFullPath(xmPath))!;
EmSpec em;
try
{
    em = EmParser.Merge([.. xm.Models.Select(m => EmParser.Parse(File.ReadAllText(Path.Combine(xmDir, m))))]);
}
catch (FormatException refused)
{
    // A text that is no emlang document (EmSyntaxException, with line and column). What a
    // parsed document gets wrong is `em lint`'s to report, not this tool's.
    Console.Error.WriteLine($"{xmPath}: the Event Model is refused: {refused.Message}");
    return 2;
}

return args[0] == "lint" ? Lint() : Resolve(args[2..]);

int Lint()
{
    var findings = XmLinter.Lint(xm, em);
    foreach (var finding in findings)
        Console.WriteLine($"{finding.Severity.ToString().ToLowerInvariant(),-7} {finding.Rule}: {finding.Message}");

    var errors = findings.Count(f => f.Severity == XmSeverity.Error);
    Console.WriteLine(findings.Count == 0
        ? "OK (no issues found)"
        : $"{errors} error(s), {findings.Count(f => f.Severity == XmSeverity.Warning)} warning(s), "
          + $"{findings.Count(f => f.Severity == XmSeverity.Info)} info");
    return errors > 0 ? 1 : 0;
}

int Fail(string message)
{
    Console.Error.WriteLine($"{xmPath}: {message}");
    return 2;
}

int Resolve(string[] options)
{
    string? persona = null, positionText = null, last = null, history = null;
    var json = false;
    for (var i = 0; i < options.Length; i++)
    {
        switch (options[i])
        {
            case "--json":
                json = true;
                break;
            case "--persona" when i + 1 < options.Length:
                persona = options[++i];
                break;
            case "--position" when i + 1 < options.Length:
                positionText = options[++i];
                break;
            case "--last" when i + 1 < options.Length:
                last = options[++i];
                break;
            case "--history" when i + 1 < options.Length:
                history = options[++i];
                break;
            default:
                Console.Error.WriteLine(Usage);
                return 2;
        }
    }

    XmPosition? position = null;
    if (positionText is not null && (position = XmReport.ParsePosition(em, positionText)) is null)
        return Fail($"'{positionText}' names no position (the positions are {string.Join(", ", XmResolver.Positions(em))})");

    if (history is not null)
    {
        if (last is not null || persona is null || position is null)
            return Fail("--history takes the place of --last and needs --persona and --position: an event advances one viewer, in one cell");
        var viewer = XmResolver.Personas(em, xm).FirstOrDefault(p => p.Name == persona);
        if (viewer is null && persona != XmReport.Unidentified)
            return Fail($"no persona '{persona}'");
        var events = history.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(e => new XmHistoryEvent(e.TrimEnd('*').TrimEnd(), e.EndsWith('*'))).ToList();
        if (events.FirstOrDefault(e => !em.Slices.Contains(e.Slice)) is { } unknown)
            return Fail($"'{unknown.Slice}' names no slice of the Event Model");
        last = XmResolver.LastAdvancing(em, xm, viewer, position, events);
    }

    if (last is not null && !em.Slices.Contains(last))
        return Fail($"'{last}' names no slice of the Event Model");

    try
    {
        Console.Write(json ? XmReport.Json(em, xm, persona, position, last) : XmReport.Text(em, xm, persona, position, last));
    }
    catch (ArgumentException unknown)
    {
        return Fail(unknown.Message);
    }

    // The two statements of the conformance theorem, checked for this pair.
    var violations = XmConformance.Violations(em, xm);
    foreach (var violation in violations)
        Console.Error.WriteLine($"conformance: {violation}");
    if (!json)
        Console.WriteLine(violations.Count == 0
            ? $"conformance: never grants, never removes ({XmResolver.Personas(em, xm).Count + 1} viewers by {XmResolver.Positions(em).Count} positions)"
            : $"conformance: {violations.Count} violation(s)");
    return violations.Count > 0 ? 1 : 0;
}
