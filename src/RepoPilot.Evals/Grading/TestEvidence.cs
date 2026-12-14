using System.Text.RegularExpressions;

namespace RepoPilot.Evals.Grading;

/// <summary>Evidence for one allow-listed VSTest filter. Infrastructure failures have no score.</summary>
public sealed record TestEvidence(int Passed, int Failed, string[] FailingTests)
{
    private static readonly Regex Summary = new(
        @"Failed:\s+(\d+),\s+Passed:\s+(\d+),\s+Skipped:\s+(\d+),\s+Total:\s+(\d+)",
        RegexOptions.NonBacktracking, TimeSpan.FromSeconds(1));

    private static readonly Regex Failure = new(
        @"^\s*Failed\s+[\w.]+\.(\w+)(?:\(|\s)",
        RegexOptions.Multiline | RegexOptions.NonBacktracking, TimeSpan.FromSeconds(1));

    public static TestEvidence? Parse(bool passed, int? exit, bool timeout, string output)
    {
        if (timeout || exit is not (0 or 1) || passed != (exit == 0))
        {
            return null;
        }

        var matches = Summary.Matches(output);
        if (matches.Count != 1) return null;
        var fields = matches[0].Groups;
        if (!int.TryParse(fields[1].Value, out var failed) ||
            !int.TryParse(fields[2].Value, out var succeeded) ||
            fields[3].Value != "0" || !int.TryParse(fields[4].Value, out var total) ||
            total <= 0 || total != (long)failed + succeeded || passed != (failed == 0))
        {
            return null;
        }

        var names = Failure.Matches(output).Select(m => m.Groups[1].Value).ToArray();
        return names.Length == failed ? new(succeeded, failed, names) : null;
    }
}
