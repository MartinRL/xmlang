using System.Reflection;
using System.Text;
using Emlang;
using Emlang.Lean;
using Emlang.Linting;

// em — the .NET clone of the Go emlang CLI (github.com/emlang-project/emlang).
// Phase 1: parse, lint, version, help + the .emlang.yaml lint.ignore config
// (kvissig's Go lint depends on it). Output formats mirror the reference CLI
// byte-for-byte on valid specs (props/tests print in document order, which the
// Go CLI leaves to map iteration order).
// Phase 2: fmt (-w, --keys short|long, fmt.keys config) + stdin '-' everywhere.
// Like the reference, fmt renders from the AST — comments are dropped.
// The dialect adds matrix: the command-by-position matrix of each decision model.
// And lean: the document in the Lean notation a proof bench elaborates (a second target of
// the one reader; the first is the application's C# generator).

Console.OutputEncoding = Encoding.UTF8;
// Byte parity with the Go CLI, which emits \n on every platform.
Console.Out.NewLine = "\n";
Console.Error.NewLine = "\n";

const string SpecVersion = "1.1.0 dialect, forked from upstream 1.0.0";

var (remaining, configPath) = ExtractConfigFlag(args);

if (remaining.Count < 1)
{
    PrintUsage();
    return 1;
}

switch (remaining[0])
{
    case "version":
        Console.WriteLine($"em version {ToolVersion()} (emlang spec {SpecVersion})");
        return 0;
    case "help" or "-h" or "--help":
        PrintUsage();
        return 0;
    case "parse":
        return CmdParse(remaining.Skip(1).ToArray());
    case "lint":
        return CmdLint(remaining.Skip(1).ToArray(), configPath);
    case "fmt":
        return CmdFmt(remaining.Skip(1).ToArray(), configPath);
    case "matrix":
        return CmdMatrix(remaining.Skip(1).ToArray());
    case "lean":
        return CmdLean(remaining.Skip(1).ToArray(), configPath);
    default:
        Console.Error.WriteLine($"Unknown command: {remaining[0]}");
        PrintUsage();
        return 1;
}

static (List<string> Remaining, string ConfigPath) ExtractConfigFlag(string[] args)
{
    var remaining = new List<string>();
    var configPath = "";
    for (var i = 0; i < args.Length; i++)
    {
        if (args[i] is "-c" or "--config" && i + 1 < args.Length)
            configPath = args[++i];
        else
            remaining.Add(args[i]);
    }

    return (remaining, configPath);
}

// The Go CLI's config resolution: -c flag > EMLANG_CONFIG env > .emlang.yaml in cwd.
// A missing default file is fine; a missing explicit path is an error. Phase 2 reads
// lint.ignore + fmt.keys.
static (IReadOnlyList<string> LintIgnore, string FmtKeys)? LoadConfig(string configPath)
{
    var explicitPath = configPath.Length > 0
        ? configPath
        : Environment.GetEnvironmentVariable("EMLANG_CONFIG") ?? "";
    var path = explicitPath.Length > 0 ? explicitPath : ".emlang.yaml";

    if (!File.Exists(path))
    {
        if (explicitPath.Length == 0)
            return ([], "");
        Console.Error.WriteLine($"Error loading config: reading config: {path}: file not found");
        return null;
    }

    try
    {
        // The library reads the configuration document; the CLI only finds the file.
        var config = LintConfig.Parse(File.ReadAllText(path));
        return (config.Ignore, config.FmtKeys);
    }
    catch (EmSyntaxException ex)
    {
        Console.Error.WriteLine($"Error loading config: parsing config {path}: {ex.Message}");
        return null;
    }
}

static string ToolVersion()
{
    var version = Assembly.GetExecutingAssembly()
        .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "0.0.0";
    var plus = version.IndexOf('+');
    return plus < 0 ? version : version[..plus];
}

static void PrintUsage()
{
    Console.WriteLine("em - the emlang toolchain for .NET (https://github.com/MartinRL/xmlang)");
    Console.WriteLine();
    Console.WriteLine("Usage: em [-c <config>] <command> [arguments]");
    Console.WriteLine();
    Console.WriteLine("Flags:");
    Console.WriteLine("  -c, --config <file>  Path to config file (default: .emlang.yaml, or EMLANG_CONFIG env)");
    Console.WriteLine();
    Console.WriteLine("Commands:");
    Console.WriteLine("  parse <file>         Parse a YAML source file and show structure (use - for stdin)");
    Console.WriteLine("  lint <file>          Lint a YAML source file for issues (use - for stdin)");
    Console.WriteLine("  fmt <file>           Format a YAML source file (use - for stdin, -w for in-place)");
    Console.WriteLine("                       --keys short|long: override key style");
    Console.WriteLine("  matrix <file>        Print the command-by-position matrix of each decision model");
    Console.WriteLine("  lean <file>          Print the document in the Lean notation (em_model), with its matrix");
    Console.WriteLine("                       -o <file>: write there; --namespace <Name>: the model's namespace;");
    Console.WriteLine("                       --notation <Module>, --import <Module>: what the file imports;");
    Console.WriteLine("                       --invariants: only one Prop per declared invariant");
    Console.WriteLine("  version              Print version information");
    Console.WriteLine("  help                 Show this help message");
}

static EmDocument? ParseFile(string path, out string name)
{
    name = path == "-" ? "<stdin>" : path;
    string text;
    try
    {
        text = path == "-" ? Console.In.ReadToEnd() : File.ReadAllText(path);
    }
    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
    {
        Console.Error.WriteLine($"Error reading input: {ex.Message}");
        return null;
    }

    try
    {
        return EmAst.Parse(text);
    }
    catch (FormatException ex)
    {
        Console.Error.WriteLine($"Parse error in {name}: {ex.Message}");
        return null;
    }
}

static int CmdParse(string[] args)
{
    if (args.Length < 1)
    {
        Console.Error.WriteLine("Usage: em parse <file>");
        return 1;
    }

    if (ParseFile(args[0], out var name) is not { } document)
        return 1;

    Console.WriteLine($"Parsed {name} successfully");
    Console.WriteLine("----------------------------------------");
    Console.WriteLine($"Document with {document.SliceCount} slice(s)");

    foreach (var subDoc in document.SubDocs)
    {
        if (subDoc.Types.Count > 0)
        {
            Console.WriteLine();
            Console.WriteLine($"Types: {subDoc.Types.Count} type(s)");
            foreach (var type in subDoc.Types)
                Console.WriteLine($"    {type.Name}: {FormatValue(type.Value)}");
        }

        foreach (var slice in subDoc.Slices)
        {
            Console.WriteLine();
            PrintSlice(slice);
        }
    }

    return 0;
}

static void PrintSlice(EmSlice slice)
{
    Console.WriteLine($"Slice: {(slice.Name.Length == 0 ? "(anonymous)" : slice.Name)}");
    Console.WriteLine($"  {slice.Elements.Count} element(s)");
    foreach (var element in slice.Elements)
        PrintElement("    ", element);

    if (slice.Tests.Count > 0)
    {
        Console.WriteLine($"  {slice.Tests.Count} attached test(s)");
        foreach (var test in slice.Tests)
            PrintTest(test);
    }
}

static void PrintTest(EmTest test)
{
    Console.WriteLine($"Test:   {test.Name}");
    PrintTestSection("Given", test.Given);
    PrintTestSection("When", test.When);
    PrintTestSection("Then", test.Then);
}

static void PrintTestSection(string label, IReadOnlyList<EmNode> elements)
{
    if (elements.Count == 0)
        return;
    Console.WriteLine($"  {label}: {elements.Count} element(s)");
    foreach (var element in elements)
        PrintElement("    ", element);
}

static void PrintElement(string indent, EmNode element)
{
    var swimlane = element.Swimlane.Length == 0 ? "" : element.Swimlane + "/";
    Console.WriteLine($"{indent}{element.Type.Display()}: {swimlane}{element.Name}");

    if (element.Props.Count > 0)
    {
        Console.WriteLine($"{indent}  props:");
        foreach (var prop in element.Props)
            Console.WriteLine($"{indent}    {prop.Key}: {FormatValue(prop.Value)}");
    }

    foreach (var key in new[] { element.Derived, element.Invariants }.OfType<EmProp>())
        Console.WriteLine($"{indent}  {key.Key}: {FormatValue(key.Value)}");
}

// Go fmt's %v: scalars verbatim, sequences as [a b c], mappings as map[k:v].
static string FormatValue(EmValue value) => value switch
{
    EmMapValue mapping =>
        "map[" + string.Join(" ", mapping.Entries.Select(e => $"{e.Key}:{FormatValue(e.Value)}")) + "]",
    EmListValue sequence =>
        "[" + string.Join(" ", sequence.Items.Select(FormatValue)) + "]",
    EmScalarValue { IsNull: true } => "<nil>",
    EmScalarValue scalar => scalar.Text,
    _ => "",
};

static int CmdLint(string[] args, string configPath)
{
    if (args.Length < 1)
    {
        Console.Error.WriteLine("Usage: em lint <file>");
        return 1;
    }

    if (LoadConfig(configPath) is not { } config)
        return 1;
    if (ParseFile(args[0], out var name) is not { } document)
        return 1;

    var issues = Linter.Lint(document, config.LintIgnore);

    if (issues.Count == 0)
    {
        Console.WriteLine($"{name}: OK (no issues found)");
        return 0;
    }

    var errorCount = issues.Count(i => i.Severity == LintSeverity.Error);
    var warningCount = issues.Count - errorCount;

    Console.WriteLine($"{name}: {issues.Count} issue(s) found");
    Console.WriteLine("----------------------------------------");
    foreach (var issue in issues)
        Console.WriteLine(
            $"{name}:{issue.Line}:{issue.Column}: {issue.Severity.Display()}: {issue.Message} [{issue.Rule}]");
    Console.WriteLine("----------------------------------------");
    Console.WriteLine($"Summary: {errorCount} error(s), {warningCount} warning(s)");

    return errorCount > 0 ? 1 : 0;
}

static int CmdMatrix(string[] args)
{
    if (args.Length < 1)
    {
        Console.Error.WriteLine("Usage: em matrix <file>");
        return 1;
    }

    if (ParseFile(args[0], out _) is not { } document)
        return 1;

    Console.Out.Write(EmMatrix.Render(document));
    return 0;
}

// The Lean target. A document with a lint error is not generated from: the findings are
// printed as `em lint` prints them. What the tool wants said beside the file goes to stderr.
static int CmdLean(string[] args, string configPath)
{
    var (output, @namespace, notation, invariants) = ("", "", "", false);
    var imports = new List<string>();
    var files = new List<string>();
    for (var i = 0; i < args.Length; i++)
    {
        switch (args[i])
        {
            case "-o" or "--output" when i + 1 < args.Length:
                output = args[++i];
                break;
            case "--namespace" when i + 1 < args.Length:
                @namespace = args[++i];
                break;
            case "--notation" when i + 1 < args.Length:
                notation = args[++i];
                break;
            case "--import" when i + 1 < args.Length:
                imports.Add(args[++i]);
                break;
            case "--invariants":
                invariants = true;
                break;
            default:
                files.Add(args[i]);
                break;
        }
    }

    if (files.Count != 1 || files[0] == "-")
    {
        Console.Error.WriteLine("Usage: em lean <file> [-o <file>] [--namespace <Name>] [--notation <Module>] [--import <Module>]... [--invariants]");
        return 1;
    }

    if (LoadConfig(configPath) is not { } config)
        return 1;
    string text;
    try
    {
        text = File.ReadAllText(files[0]);
    }
    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
    {
        Console.Error.WriteLine($"Error reading input: {ex.Message}");
        return 1;
    }

    var name = Path.GetFileName(files[0]);
    try
    {
        var errors = Linter.Lint(EmAst.Parse(text), config.LintIgnore).Where(i => i.Severity == LintSeverity.Error).ToList();
        if (errors.Count > 0)
        {
            foreach (var issue in errors)
                Console.Error.WriteLine($"{files[0]}:{issue.Line}:{issue.Column}: {issue.Severity.Display()}: {issue.Message} [{issue.Rule}]");
            Console.Error.WriteLine($"{name}: {errors.Count} lint error(s); nothing is generated from a document that does not lint");
            return 1;
        }

        // The default namespace is the file's stem in PascalCase: blindbudet.em.yaml is Blindbudet.
        var stem = name.Split('.')[0];
        var options = new LeanOptions(@namespace.Length > 0
            ? @namespace
            : string.Concat(stem.Split('-', '_').Where(part => part.Length > 0).Select(part => char.ToUpperInvariant(part[0]) + part[1..])))
        {
            Source = name,
            Imports = imports,
        };
        if (notation.Length > 0)
            options = options with { Notation = notation };
        var generated = invariants ? LeanTarget.Invariants(text, options) : LeanTarget.Document(text, options);
        foreach (var note in generated.Notes)
            Console.Error.WriteLine($"{name}: {note}");
        if (output.Length > 0)
            File.WriteAllText(output, generated.Text);
        else
            Console.Out.Write(generated.Text);
        return 0;
    }
    catch (FormatException ex)
    {
        Console.Error.WriteLine($"Parse error in {files[0]}: {ex.Message}");
        return 1;
    }
    catch (EmLeanException ex)
    {
        Console.Error.WriteLine($"{files[0]}:{ex.Line}:{ex.Column}: no Lean rendering: {ex.Message}");
        return 1;
    }
    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
    {
        Console.Error.WriteLine($"Error writing {output}: {ex.Message}");
        return 1;
    }
}

static int CmdFmt(string[] args, string configPath)
{
    var write = false;
    var keysFlag = "";
    var keysFlagSet = false;
    var files = new List<string>();
    for (var i = 0; i < args.Length; i++)
    {
        switch (args[i])
        {
            case "-w" or "--write":
                write = true;
                break;
            case "--keys" when i + 1 < args.Length:
                keysFlag = args[++i];
                keysFlagSet = true;
                break;
            case var arg when arg.StartsWith("--keys=", StringComparison.Ordinal):
                keysFlag = arg.Substring("--keys=".Length);
                keysFlagSet = true;
                break;
            default:
                files.Add(args[i]);
                break;
        }
    }

    if (files.Count < 1)
    {
        Console.Error.WriteLine("Usage: em fmt [-w] [--keys short|long] <file>");
        return 1;
    }

    var input = files[0];
    if (write && input == "-")
    {
        Console.Error.WriteLine("Error: -w cannot be used with stdin");
        return 1;
    }

    if (LoadConfig(configPath) is not { } config)
        return 1;
    if (ParseFile(input, out _) is not { } document)
        return 1;

    // Priority mirrors the Go CLI: flag > config fmt.keys > "long".
    var keyStyle = config.FmtKeys.Length > 0 ? config.FmtKeys : "long";
    if (keysFlagSet)
        keyStyle = keysFlag;

    var output = EmFormatter.Format(document, keyStyle);

    if (write)
    {
        try
        {
            File.WriteAllText(input, output);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine($"Error writing {input}: {ex.Message}");
            return 1;
        }
    }
    else
    {
        Console.Out.Write(output);
    }

    return 0;
}
