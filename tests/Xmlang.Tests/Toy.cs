using System.Runtime.CompilerServices;
using Emlang;

namespace Xmlang.Tests;

/// <summary>The made-up shop of `fixtures/toy.em.yaml` and `fixtures/toy.xm.yaml`: the pair the
/// resolver's tests stand on. Its three personas are a buyer (Kund), the owner (Ägare) and an
/// observer (Gäst); an order has four phases, a stock record none.</summary>
internal static class Toy
{
    private static string Read(string path, [CallerFilePath] string source = "") =>
        File.ReadAllText(Path.Combine(Path.GetDirectoryName(source)!, path)).ReplaceLineEndings("\n");

    public static readonly string EmText = Read("fixtures/toy.em.yaml");
    public static readonly string XmText = Read("fixtures/toy.xm.yaml");
    public static readonly EmSpec Em = EmParser.Parse(EmText);
    public static readonly XmSpec Xm = XmParser.Parse(XmText);

    /// <summary>An Experience Model that says nothing: the default experience.</summary>
    public static readonly XmSpec Silent = XmParser.Parse("""xmlang: "0.6" """);

    public static XmPersona Kund => Persona("Kund");
    public static XmPersona Ägare => Persona("Ägare");
    public static XmPersona Gäst => Persona("Gäst");

    public static XmPersona Persona(string name, XmSpec? xm = null) =>
        XmResolver.Personas(Em, xm ?? Xm).Single(p => p.Name == name);

    public static XmPosition Absent => new XmPosition.Absent();

    public static XmPosition Order(string phase) => new XmPosition.In("Order", phase);

    public static XmPosition Stock => new XmPosition.In("Stock", "present");

    /// <summary>The toy Experience Model with texts replaced; each must be there exactly once.</summary>
    public static XmSpec Mutated(params (string Old, string New)[] edits)
    {
        var text = XmText;
        foreach (var (old, replacement) in edits)
        {
            var first = text.IndexOf(old, StringComparison.Ordinal);
            if (first < 0 || text.IndexOf(old, first + 1, StringComparison.Ordinal) >= 0)
                throw new InvalidOperationException($"the toy Experience Model does not hold exactly one '{old}'");
            text = text.Replace(old, replacement);
        }

        return XmParser.Parse(text);
    }

    public static XmResolved Resolve(XmPersona? viewer, XmPosition position, string? last = null, XmSpec? xm = null) =>
        XmResolver.Resolve(Em, xm ?? Xm, new XmSituation(viewer, position, last));

    public static XmResolvedSurface Surface(this XmResolved resolved, string name) =>
        resolved.Surfaces.Single(s => s.Name == name);

    public static XmResolvedCommand Command(this XmResolvedSurface surface, string name) =>
        surface.Commands.Single(c => c.Command == name);

    public static IReadOnlyList<XmFinding> Lint(XmSpec? xm = null, EmSpec? em = null) => XmLinter.Lint(xm ?? Xm, em ?? Em);

    public static IReadOnlyList<XmFinding> Of(this IReadOnlyList<XmFinding> findings, string rule) =>
        [.. findings.Where(f => f.Rule == rule)];
}
