using System.Text.RegularExpressions;

namespace Jason.Runtime.Tests.Documentation;

/// <summary>
/// What a release's own notes, <c>RELEASE-NOTES.md</c>, are held to beyond their shape, which
/// <see cref="ReleaseWorkflowTests"/> reads. A pull request that changes only the notes runs the critical tier in CI,
/// and the whole suite runs at the release's pull request into <c>main</c>; between the two, whoever changes the notes
/// runs the documentation classes by hand. So every test that reads them is one of those: one elsewhere would be left
/// unrun by that change and found red only at the release.
/// </summary>
[Pages]
public partial class ReleaseNotesTests
{
    /// <summary>
    /// Every test source that reads the notes, by their name or by <see cref="Links.ReleaseNotes"/>, is in a
    /// documentation namespace, in every test project.
    /// </summary>
    [Fact]
    public void Every_test_that_reads_the_notes_is_in_a_documentation_namespace()
    {
        var root = RepositoryTree.Root();
        var sources = RepositoryTree.Files(root, "dotnet/tests").Where(file => file.EndsWith(".cs", StringComparison.Ordinal)).ToList();
        Assert.Contains("dotnet/tests/Jason.Runtime.Tests/Documentation/ReleaseNotesTests.cs", sources);

        var elsewhere = sources
            .Where(file =>
            {
                var text = File.ReadAllText(Path.Combine(root, file.Replace('/', Path.DirectorySeparatorChar)));
                var reads = text.Contains("\"" + Links.ReleaseNotes + "\"", StringComparison.Ordinal)
                    || text.Contains("Links." + nameof(Links.ReleaseNotes), StringComparison.Ordinal);
                return reads && !Namespace(text).EndsWith(".Documentation", StringComparison.Ordinal);
            })
            .ToList();

        Assert.True(elsewhere.Count == 0, "These read the release's notes outside a documentation namespace:\n" + string.Join('\n', elsewhere));
    }

    /// <summary>
    /// A LinkedIn message may name a Reply sending schedule from the Reply package's 0.14.3, so no release's notes keep
    /// the known issue that a schedule times an email only. The package's item in the notes of its own release, 0.23.0,
    /// stays at that release's tag; a later release's notes are not held to it.
    /// </summary>
    [Fact]
    public void No_notes_keep_the_known_issue_that_a_sending_schedule_times_an_email_only()
    {
        var path = Path.Combine(RepositoryTree.Root(), Links.ReleaseNotes);
        var notes = File.Exists(path) ? Regex.Replace(File.ReadAllText(path), @"\s+", " ") : "";

        Assert.DoesNotContain("a sending schedule times an email only", notes, StringComparison.Ordinal);
    }

    /// <summary>
    /// A card drawn for a fresh answer only tries to scroll itself into view: that scroll was never seen to move the view.
    /// And the person's Enter on a press the jason plugin left alone in the message box was seen, in Claude Code's desktop
    /// app on Windows, to send the press with its stamp, because the app had put a note of its own after the person's
    /// words. So no release's notes say that such a card scrolls itself into view, that an Enter on a press left in the
    /// box sends the sentence without its stamp, or that stopping Claude with Esc had anything to do with it.
    /// </summary>
    [Fact]
    public void No_notes_say_a_fresh_card_scrolls_itself_into_view_or_that_an_Enter_on_a_press_left_in_the_box_drops_its_stamp()
    {
        var path = Path.Combine(RepositoryTree.Root(), Links.ReleaseNotes);
        var notes = File.Exists(path) ? Regex.Replace(File.ReadAllText(path), @"\s+", " ") : "";

        Assert.DoesNotContain("scrolls itself into view", notes, StringComparison.Ordinal);
        Assert.DoesNotContain("your Enter on the box as it stands sends the sentence without it", notes, StringComparison.Ordinal);
        Assert.DoesNotContain("stopped Claude with Esc", notes, StringComparison.Ordinal);
    }

    /// <summary>The namespace a source file declares, file-scoped or in a block, or nothing where it declares none.</summary>
    private static string Namespace(string text) => NamespaceLine().Match(text) is { Success: true } match ? match.Groups[1].Value : "";

    [GeneratedRegex(@"^namespace\s+([A-Za-z0-9_.]+)", RegexOptions.Multiline | RegexOptions.CultureInvariant)]
    private static partial Regex NamespaceLine();
}
