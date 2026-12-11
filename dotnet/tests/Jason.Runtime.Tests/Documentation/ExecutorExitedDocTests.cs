using System.Globalization;
using Jason.Runtime.Execution;

namespace Jason.Runtime.Tests.Documentation;

/// <summary>
/// <c>executor_exited</c> as the work-execution contract publishes it: its row sends the reader to the trace by the verb
/// that prints it, and the section says what the trace holds and the bound the runtime enforces.
/// </summary>
[Pages]
public sealed class ExecutorExitedDocTests
{
    [Fact]
    public void The_page_says_where_what_the_host_said_is_read_and_how_much_of_it_is_kept()
    {
        var page = File.ReadAllText(Path.Combine(RepositoryTree.Root(), "docs", "work-execution.md")).ReplaceLineEndings("\n");
        var row = Assert.Single(page.Split('\n'), line => line.StartsWith("| `executor_exited` | attempt |", StringComparison.Ordinal));
        Assert.Contains("read what the host said in the attempt's trace, with `jason workitem get <id> --human`", row, StringComparison.Ordinal);

        var flat = string.Join(' ', page.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        var bound = AttemptTrace.PartLength.ToString(CultureInfo.InvariantCulture);
        Assert.Contains($"each kept to its last {bound} characters, the token taken out before the cut", flat, StringComparison.Ordinal);
    }
}
