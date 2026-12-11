using System.Runtime.InteropServices;

namespace Jason.Runtime.Execution.Hosts;

/// <summary>
/// Whether this Windows has a set of functions, by the set's name: Windows's own answer to whether a program may use what
/// an update brought, where a build number says only which update it was.
/// </summary>
public static class WindowsApiSet
{
    /// <summary>
    /// The set of functions a process is put into a sandbox with, Microsoft eXecution Containers. Codex asks for it by
    /// this name before it uses that sandbox (the <c>mxc-sdk</c> its source at <c>rust-v0.177.1</c> names).
    /// </summary>
    public const string SecurityEnvironment = "api-win-appmodel-processmodel~securityenvironment";

    /// <summary>Whether this Windows has the set; a Windows too old to be asked has none of them.</summary>
    public static bool IsPresent(string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        try
        {
            return IsApiSetImplemented(name);
        }
        catch (Exception exception) when (exception is DllNotFoundException or EntryPointNotFoundException)
        {
            return false;
        }
    }

    [DllImport("api-ms-win-core-apiquery-l2-1-0.dll", CharSet = CharSet.Ansi, BestFitMapping = false, ThrowOnUnmappableChar = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsApiSetImplemented(string contract);
}
