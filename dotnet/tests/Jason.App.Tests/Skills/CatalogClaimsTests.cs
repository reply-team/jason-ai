using System.Text.RegularExpressions;
using Jason.Runtime.Tests;

namespace Jason.App.Tests.Skills;

/// <summary>
/// What the runtime pack's catalog says the skills do not teach yet is read from the skills themselves: a skill that
/// gains one of the verbs fails here until the catalog says so.
/// </summary>
[Pages]
public sealed partial class CatalogClaimsTests
{
    /// <summary>The skills a person's own session reads, by the verbs each mentions.</summary>
    private static IReadOnlyList<string> Mentioning(string verb) =>
        [.. SkillPack.All()
            .Where(skill => !skill.IsRole && File.ReadAllText(skill.File).Contains(verb, StringComparison.Ordinal))
            .Select(skill => skill.Name)
            .Order(StringComparer.Ordinal)];

    [Fact]
    [Critical(Family.D4, "a skill pack teaches what was not decided")]
    public void The_catalog_says_which_skills_mention_the_newer_verbs()
    {
        var catalog = Whitespace().Replace(File.ReadAllText(SkillPack.Catalog()), " ");

        Assert.Equal(["operating-the-installation"], Mentioning("jason skills install"));
        Assert.Equal(["operating-the-installation"], Mentioning("jason skills update"));
        Assert.Equal(["customising-jason", "managed-campaign-work", "operating-the-installation", "troubleshooting-jason"], Mentioning("jason status"));
        Assert.Contains(
            $"Of the {InteractiveCount()}, `jason skills install` and `jason skills update` are mentioned only by `operating-the-installation`, `jason status` only by it, `troubleshooting-jason`, `customising-jason` and `managed-campaign-work`",
            catalog,
            StringComparison.Ordinal);
        Assert.DoesNotContain("`jason skills update` and `jason status` are mentioned only by `operating-the-installation`", catalog, StringComparison.Ordinal);

        // The feedback skill makes the doctor's file too, so the catalog that named one skill for the verb sent a reader
        // past the other.
        Assert.Equal(["troubleshooting-jason"], Mentioning("jason logs"));
        Assert.Equal(["feedback-on-jason", "troubleshooting-jason"], Mentioning("jason doctor"));
        Assert.Contains("`jason logs` is taught by `troubleshooting-jason` only, and `jason doctor` by it and `feedback-on-jason`.", catalog, StringComparison.Ordinal);
        Assert.DoesNotContain($"None of the {InteractiveCount()} mentions `jason skills install`", catalog, StringComparison.Ordinal);
        Assert.DoesNotContain("mentions `jason skills install` or `jason skills update`", catalog, StringComparison.Ordinal);
        Assert.DoesNotContain("None of the five mentions `jason skills install`, `jason skills update` or `jason status`", catalog, StringComparison.Ordinal);
    }

    /// <summary>
    /// The catalog and the walkthrough count the skills a person's session reads, and a count is the claim that goes
    /// stale when a skill is added: the sixth arrived while three sentences still said five, and a reader told five
    /// never looks for the sixth. The handbook's count was left at five while the pack grew to nine, so it is held too.
    /// </summary>
    [Fact]
    [Critical(Family.D4, "a skill pack teaches what was not decided")]
    public void The_pages_count_the_skills_a_person_s_session_reads_as_the_pack_holds_them()
    {
        var word = InteractiveCount();
        var catalog = Whitespace().Replace(File.ReadAllText(SkillPack.Catalog()), " ");
        var golden = Whitespace().Replace(File.ReadAllText(Path.Combine(SkillPack.RepositoryRoot(), "docs", "golden-path.md")), " ");
        var handbook = Whitespace().Replace(File.ReadAllText(Path.Combine(SkillPack.RepositoryRoot(), "docs", "handbook.md")), " ");

        foreach (var (page, text, pattern, expected) in new[]
        {
            ("skills/runtime/README.md", catalog, @"Of the (\w+), `jason skills install`", word),
            ("skills/runtime/README.md", catalog, @"That deploys the (\w+) interactive skills", word),
            ("docs/golden-path.md", golden, @"(\w+) skills, one per moment", char.ToUpperInvariant(word[0]) + word[1..]),
            ("docs/handbook.md", handbook, @"\): (\w+) for a person's own session", word),
        })
        {
            var said = Regex.Match(text, pattern);
            Assert.True(
                said.Success && said.Groups[1].Value == expected,
                $"'{page}' counts the skills a person's session reads as '{(said.Success ? said.Groups[1].Value : "nothing")}', "
                + $"and the pack holds {expected.ToLowerInvariant()} of them (the pattern is '{pattern}').");
        }
    }

    /// <summary>How many skills a person's session reads, as the pages spell it.</summary>
    private static string InteractiveCount()
    {
        string[] words = ["no", "one", "two", "three", "four", "five", "six", "seven", "eight", "nine", "ten", "eleven", "twelve"];
        var count = SkillPack.All().Count(skill => !skill.IsRole);
        Assert.True(count < words.Length, $"The pack holds {count} skills a person's session reads, past the words this guard spells.");
        return words[count];
    }

    [GeneratedRegex(@"\s+")]
    private static partial Regex Whitespace();
}
