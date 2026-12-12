using Jason.Contracts.Api;

namespace Jason.Contracts.Hosts;

/// <summary>
/// Whether this machine has the sandbox an agent host keeps a role in. Asked here alone and answered in one sentence, so
/// the claim that refuses the work and the <c>jason status</c> that says so beforehand cannot say two things.
/// </summary>
public static class HostSandbox
{
    /// <summary>
    /// Why <paramref name="kind"/> starts no role on this machine, as a sentence that says what the person does about it,
    /// or null where it has its sandbox or needs none.
    /// </summary>
    public static string? Problem(AgentHostKind kind) =>
        Problem(kind, OperatingSystem.IsWindows(), () => WindowsApiSet.IsPresent(WindowsApiSet.SecurityEnvironment));

    /// <summary>The same of a machine named rather than asked.</summary>
    /// <param name="kind">The host.</param>
    /// <param name="windows">Whether the machine runs Windows; <paramref name="present"/> is asked of no other.</param>
    /// <param name="present">Whether that Windows has the sandbox a Codex run names.</param>
    public static string? Problem(AgentHostKind kind, bool windows, Func<bool> present)
    {
        ArgumentNullException.ThrowIfNull(present);
        return kind == AgentHostKind.Codex && windows && !present()
            ? "codex keeps a role inside Microsoft eXecution Containers, a sandbox this Windows does not have. Windows 11 "
                + "brings it with its update of August 2026 (September 2026 for 26H2) and with every later one: install what "
                + "Windows Update offers, or put another host in the profile. Windows 10 and Windows Server do not get it: use "
                + "Windows 11, or put another host in the profile."
            : null;
    }
}
