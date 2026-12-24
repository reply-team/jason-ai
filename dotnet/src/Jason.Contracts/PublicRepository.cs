using System.Runtime.InteropServices;

namespace Jason.Contracts;

/// <summary>
/// Where Jason is developed in the open, and where a person writes when something is wrong: the one place this program
/// names either. The skills come from its releases or a clone of it, a problem is reported as an issue in it through its
/// problem form, an idea or a question is asked in its discussions, and a file that carries what people typed goes to
/// the support address its README gives under "Getting help" instead.
/// </summary>
public static class PublicRepository
{
    /// <summary>The repository's address.</summary>
    public const string Url = "https://github.com/reply-team/jason-ai";

    /// <summary>
    /// The README's "Getting help": where the support address is given, to which help with a person's own installation
    /// and a diagnostic file made with the journal's entries are sent — never an issue, which is public the moment it is
    /// submitted. The address itself is the README's to give; this program names no vendor.
    /// </summary>
    public const string GettingHelp = Url + "#getting-help";

    /// <summary>
    /// The release page's section on going back from 0.49, to which <c>jason update rollback</c> points once a command-line install
    /// was moved into Jason Desktop: the one thing it says for now is that the command does not do it.
    /// </summary>
    public const string GoingBackFrom049 = Url + "/blob/main/docs/release-and-update.md#going-back-from-049";

    /// <summary>The repository's discussions, where an idea or a question is asked in public.</summary>
    public const string Discussions = Url + "/discussions";

    /// <summary>The problem form's file under <c>.github/ISSUE_TEMPLATE/</c>, which the form's address names.</summary>
    public const string ProblemForm = "problem.yml";

    /// <summary>The problem form's field for the version, filled in from the build.</summary>
    public const string ProblemFormVersionField = "version";

    /// <summary>The problem form's field for the platform, filled in from the machine.</summary>
    public const string ProblemFormPlatformField = "platform";

    /// <summary>
    /// The platform this program runs on, as a bundle's versions and the problem form name it: the system's description
    /// and its architecture.
    /// </summary>
    public static string Platform => $"{RuntimeInformation.OSDescription} {RuntimeInformation.OSArchitecture.ToString().ToLowerInvariant()}";

    /// <summary>The problem form's address with a version and a platform filled in, each encoded as a query value is.</summary>
    public static string ProblemFormUrl(string version, string platform) =>
        $"{Url}/issues/new?template={ProblemForm}&{ProblemFormVersionField}={Uri.EscapeDataString(version)}&{ProblemFormPlatformField}={Uri.EscapeDataString(platform)}";
}
