using Jason.Cli;
using Jason.Cli.CardsPlugin;

namespace Jason.Cli.Tests.CardsPlugin;

/// <summary>
/// The plugin's folder in the data directory: a placement writes what differs and takes away what is no longer carried,
/// never emptying it first; and a folder of that name that is not Jason's is never written into.
/// </summary>
public class CardsPluginFolderTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>
    /// A second placement at the same version writes nothing: every file keeps its time and bytes, so a session that starts
    /// while a deployment runs never meets a folder emptied for rewriting. One no longer carried goes; the record stays.
    /// </summary>
    [Fact]
    public async Task A_placement_writes_what_differs_and_removes_what_is_no_longer_carried()
    {
        using var dir = new TempPaths();
        var claude = new StandInClaudeCode();
        var (env, _, error) = CardsPluginSkillsTests.Machine(dir, claude);
        Assert.Equal(ExitCodes.Success, await CliApp.RunAsync(["skills", "install", "--source", CardsPluginSkillsTests.Source(dir)], env, Ct));
        var folder = CardsPluginFolder.Of(dir.Paths);
        var stray = Path.Combine(folder, "jason", "hooks", "left-over.ts");
        File.WriteAllText(stray, "// no longer carried");
        var before = CardsPluginWhereTests.Snapshot(folder);
        before.Remove(Path.GetRelativePath(folder, stray));
        before.Remove(CardsPluginFolder.RecordName);

        var exit = await CliApp.RunAsync(["skills", "install", "--source", CardsPluginSkillsTests.Source(dir)], env, Ct);

        Assert.True(exit == ExitCodes.Success, error.ToString());
        var after = CardsPluginWhereTests.Snapshot(folder);
        Assert.False(File.Exists(stray), "a file no longer carried stays in the plugin's folder");
        after.Remove(CardsPluginFolder.RecordName);
        Assert.Equal(before, after);
    }

    /// <summary>
    /// A folder named <c>claude-code</c> in the data directory that holds neither this marketplace's file nor Jason's record is
    /// somebody else's: the placement refuses, says so, and writes nothing into it; the skills are deployed all the same.
    /// </summary>
    [Fact]
    public async Task A_folder_of_the_name_that_is_not_Jasons_is_refused_and_left_as_it_is()
    {
        using var dir = new TempPaths();
        var claude = new StandInClaudeCode();
        var (env, _, error) = CardsPluginSkillsTests.Machine(dir, claude);
        var folder = Directory.CreateDirectory(CardsPluginFolder.Of(dir.Paths)).FullName;
        var theirs = Path.Combine(folder, "notes.txt");
        File.WriteAllText(theirs, "a person's own");

        var exit = await CliApp.RunAsync(["skills", "install", "--source", CardsPluginSkillsTests.Source(dir)], env, Ct);

        Assert.Equal(ExitCodes.ApiError, exit);
        Assert.True(File.Exists(Path.Combine(CardsPluginSkillsTests.Home(dir), ".claude", "skills", "operating", "SKILL.md")));
        Assert.Equal(["notes.txt"], Directory.EnumerateFileSystemEntries(folder).Select(Path.GetFileName));
        Assert.Equal("a person's own", File.ReadAllText(theirs));
        Assert.Empty(claude.Ran);
        Assert.Contains($"{folder} holds neither the marketplace file of jason-cards nor Jason's record, so it is not Jason's and nothing was written into it.", error.ToString(), StringComparison.Ordinal);
    }
}
