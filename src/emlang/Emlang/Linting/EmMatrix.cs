using System.Text;

namespace Emlang.Linting;

/// <summary>
/// `em matrix`: the command-by-position matrix of every decision model, as plain text. A cell
/// says `taken` (with the number of success scenarios that show it) or names the rejection
/// that answers there by declaration (`absent:` in the absent column; elsewhere the command's
/// `otherwise:`, which is one name or one name per position). A `?` is a cell the document
/// does not declare.
/// </summary>
public static class EmMatrix
{
    private const string Legend = """

        taken (n)  the command is taken there; n success scenarios show it
        Name       the rejection that answers there, by declaration
        Name (n)   the same, and n scenarios show that refusal
        ?          not declared; what follows it is only what scenarios show

        """;

    public static string Render(EmDocument document)
    {
        var buf = new StringBuilder();
        foreach (var model in document.SubDocs.SelectMany(d => Resolution.Of(d).Lifecycle.Models))
            RenderModel(buf, model);
        return buf.Length == 0 ? "no decision model\n" : buf.Append(Legend.Replace("\r\n", "\n")).ToString();
    }

    private static void RenderModel(StringBuilder buf, LifecycleAnalysis.Model model)
    {
        if (buf.Length > 0)
            buf.Append('\n');
        buf.Append(model.Name).Append('\n');
        if (model.Commands.Count == 0)
        {
            buf.Append("  no command has a decision test on this model\n");
            return;
        }

        var positions = model.Positions;
        var rows = new List<string[]> { new[] { "command" }.Concat(positions).ToArray() };
        int taken = 0, refused = 0, undeclared = 0, shown = 0;
        foreach (var command in model.Commands)
        {
            var row = new string[positions.Count + 1];
            row[0] = command.Name;
            for (var i = 0; i < positions.Count; i++)
            {
                var here = command.Scenarios.Where(s => s.Position == positions[i] && s.Test.Then.Count > 0).ToList();
                var successes = here.Count(s => s.Success);
                var refusals = here.Where(s => !s.Success).ToList();
                if (here.Count > 0)
                    shown++;

                if (command.During is not { } during)
                {
                    undeclared++;
                    row[i + 1] = Shown(successes, refusals);
                }
                else if (during.Contains(positions[i]))
                {
                    taken++;
                    row[i + 1] = $"taken ({successes})";
                }
                else if ((positions[i] == EmLifecycle.AbsentPosition ? model.Absent : command.Refusal(positions[i])) is { } answer)
                {
                    refused++;
                    row[i + 1] = refusals.Count > 0 ? $"{answer} ({refusals.Count})" : answer;
                }
                else
                {
                    // Not taken, and the rejection that answers is not declared either.
                    undeclared++;
                    row[i + 1] = Shown(0, refusals);
                }
            }

            rows.Add(row);
        }

        var widths = Enumerable.Range(0, positions.Count + 1).Select(c => rows.Max(r => r[c].Length)).ToArray();
        for (var r = 0; r < rows.Count; r++)
        {
            buf.Append("  ").Append(string.Join(" | ", rows[r].Select((cell, c) => cell.PadRight(widths[c]))).TrimEnd()).Append('\n');
            if (r == 0)
                buf.Append("  ").Append(string.Join("-+-", widths.Select(w => new string('-', w)))).Append('\n');
        }

        var cells = model.Commands.Count * positions.Count;
        var unpinned = model.Commands.Sum(c => c.Scenarios.Count(s => s.Position is null));
        buf.Append($"  {model.Commands.Count} commands x {positions.Count} positions = {cells} cells: ")
            .Append($"{taken} taken, {refused} refused, {undeclared} not declared; ")
            .Append($"{shown} have a scenario, {cells - shown} have none")
            .Append(unpinned > 0 ? $"; {unpinned} scenario(s) pin no position" : "")
            .Append('\n');
    }

    /// <summary>An undeclared cell: `?`, and after it what the scenarios show there.</summary>
    private static string Shown(int successes, IReadOnlyList<LifecycleAnalysis.Scenario> refusals) =>
        successes > 0 ? $"? taken ({successes})"
        : refusals.Count > 0 ? $"? {string.Join("/", refusals.SelectMany(s => s.Rejections).Distinct())} ({refusals.Count})"
        : "?";
}
