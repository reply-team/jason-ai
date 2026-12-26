using System.Text.RegularExpressions;
using Jason.Runtime.Notifications;

namespace Jason.Runtime.Tests.Documentation;

/// <summary>
/// What the READMEs of Jason's own plugins say a person does with the settings file and when the first notification
/// comes, held to the code and to the notifications page. A README that said another quiet window or another floor than
/// the options carry would send a person to wait for a message that is not coming, and one that showed a settings block
/// before the command that cannot damage the file invites pasting the block over a file that holds a person's routes.
/// </summary>
[Pages]
public partial class NotificationPluginReadmeWordsTests
{
    public static TheoryData<string> NotificationPlugins =>
        ["discord", "matrix", "ntfy", "pushover", "resend-email", "slack", "teams", "telegram"];

    /// <summary>The first command each README gives before its first block of settings, by plugin.</summary>
    public static TheoryData<string, string> FirstCommands => new()
    {
        { "discord", "jason plugin grant discord" },
        { "matrix", "jason plugin grant matrix" },
        { "ntfy", "jason plugin grant ntfy" },
        { "pushover", "jason plugin grant pushover" },
        { "resend-email", "jason plugin grant resend-email" },
        { "slack", "jason plugin grant slack" },
        { "teams", "jason plugin grant teams" },
        { "telegram", "jason plugin grant telegram" },
        { "journal-forwarder", "jason plugin grant journal-forwarder" },
        { "reply", "jason plugin grant reply" },
        { "hubspot", "jason plugin set-config hubspot" },
        { "pipedrive", "jason plugin set-config pipedrive" },
        { "salesforce", "jason plugin set-config salesforce" },
    };

    [Fact]
    public void The_notifications_page_gives_the_numbers_the_readmes_repeat()
    {
        var options = new NotificationsOptions();
        var page = Flattened(File.ReadAllText(Path.Combine(Root(), "docs", "notifications.md")));

        Assert.Equal(60, options.QuietSeconds);
        Assert.Equal(30, options.MinIntervalMinutes);
        Assert.Contains("\n## 2. When\n", File.ReadAllText(Path.Combine(Root(), "docs", "notifications.md")).ReplaceLineEndings("\n"), StringComparison.Ordinal);
        Assert.Contains("| `Notifications:QuietSeconds` | `60` |", page, StringComparison.Ordinal);
        Assert.Contains("| `Notifications:MinIntervalMinutes` | `30` |", page, StringComparison.Ordinal);
    }

    [Theory]
    [MemberData(nameof(NotificationPlugins))]
    public void A_notification_readme_says_when_the_first_notification_comes(string id)
    {
        var readme = Flattened(Readme(id));

        Assert.Contains("**When the first one comes.**", readme, StringComparison.Ordinal);
        Assert.Contains("nothing is sent in the first minute after the runtime starts", readme, StringComparison.Ordinal);
        Assert.Contains("only after about 60 quiet seconds (`Notifications:QuietSeconds`)", readme, StringComparison.Ordinal);
        Assert.Contains("the toast included, the next waits `Notifications:MinIntervalMinutes`, 30 by default", readme, StringComparison.Ordinal);
        Assert.Contains($"jason notification test {id}", readme, StringComparison.Ordinal);
        Assert.Contains("(../../docs/notifications.md#2-when)", readme, StringComparison.Ordinal);
    }

    [Theory]
    [MemberData(nameof(FirstCommands))]
    public void A_readme_gives_the_command_before_the_settings_block_and_says_the_block_is_added_to_the_file(string id, string command)
    {
        var readme = Readme(id).ReplaceLineEndings("\n");
        var block = SettingsBlocks().Match(readme);
        while (block.Success && !block.Groups[1].Value.Contains("\"Plugins\"", StringComparison.Ordinal))
        {
            block = block.NextMatch();
        }

        Assert.True(block.Success, $"{id}'s README shows no settings block.");
        var firstCommand = readme.IndexOf(command, StringComparison.Ordinal);
        Assert.True(firstCommand >= 0, $"{id}'s README never gives '{command}'.");
        Assert.True(firstCommand < block.Index, $"{id}'s README shows its first settings block before the command '{command}'.");
        Assert.Matches(@"(?s)\bin place of the file\b", Flattened(readme));
        Assert.Contains("**add**", readme, StringComparison.Ordinal);
    }

    [Fact]
    public void The_pushover_readme_names_an_account_with_no_active_device()
    {
        var readme = Flattened(Readme("pushover"));

        Assert.Contains("With no active device on the account, Pushover still accepts the message", readme, StringComparison.Ordinal);
        Assert.Contains("Jason records `delivered` with a receipt and nothing reaches a phone", readme, StringComparison.Ordinal);
        Assert.Contains("`users/validate`", readme, StringComparison.Ordinal);
        Assert.Contains("look in the Pushover app, signed in on a device that follows the account", readme, StringComparison.Ordinal);
    }

    private static string Readme(string id) => File.ReadAllText(Path.Combine(Root(), "plugins", id, "README.md"));

    private static string Root() => Workflows.RepositoryRoot();

    private static string Flattened(string text) => Whitespace().Replace(text, " ");

    [GeneratedRegex(@"\s+")]
    private static partial Regex Whitespace();

    [GeneratedRegex("```json\n(.*?)```", RegexOptions.Singleline)]
    private static partial Regex SettingsBlocks();
}
