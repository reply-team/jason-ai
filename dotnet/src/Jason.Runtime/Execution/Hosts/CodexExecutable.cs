namespace Jason.Runtime.Execution.Hosts;

/// <summary>
/// Which file the Codex CLI itself is on Linux, from the file that starts it. Codex's Linux sandbox starts Codex's own
/// executable again inside itself, before any command, by the path the system knows it by, with every link followed; so
/// a sandbox that cannot read that file starts no command at all.
/// </summary>
public static class CodexExecutable
{
    /// <summary>
    /// The executable <paramref name="program"/> is, through every link on its path, or the one the npm package's script
    /// starts; null where there is no such file.
    /// </summary>
    /// <param name="program">The file that starts Codex: the executable, a link to it, or the npm package's script.</param>
    /// <param name="arm">Whether this machine's processor is an ARM one.</param>
    public static string? Of(string program, bool arm)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(program);
        try
        {
            if (!File.Exists(program))
            {
                return null;
            }

            var file = Real(program);
            return file.EndsWith(".js", StringComparison.Ordinal) ? StartedBy(file, arm) : file;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>
    /// What the npm package's script starts, as the script finds it in <c>codex-cli/bin/codex.js</c> at the tag this host
    /// is built from: the executable of the package for this machine, looked for as Node looks for any package, in the
    /// <c>node_modules</c> of each folder above the script; and where there is none, the one in the script's own package.
    /// </summary>
    private static string? StartedBy(string script, bool arm)
    {
        var executable = Path.Combine("vendor", arm ? "aarch64-unknown-linux-musl" : "x86_64-unknown-linux-musl", "bin", "codex");
        var package = Path.Combine("node_modules", "@openai", arm ? "codex-linux-arm64" : "codex-linux-x64", executable);
        var candidates = new List<string>();
        for (var folder = Path.GetDirectoryName(script); folder is not null; folder = Path.GetDirectoryName(folder))
        {
            candidates.Add(Path.Combine(folder, package));
        }

        candidates.Add(Path.Combine(Path.GetDirectoryName(script)!, "..", executable));
        return candidates.FirstOrDefault(File.Exists) is { } found ? Real(found) : null;
    }

    /// <summary>The path with every link on it followed. Called of a file that is there, so no link on it leads to itself.</summary>
    private static string Real(string path)
    {
        var full = Path.GetFullPath(path);
        if (Path.GetDirectoryName(full) is not { } parent)
        {
            return full;
        }

        var folder = Real(parent);
        var here = Path.Combine(folder, Path.GetFileName(full));
        return new FileInfo(here).LinkTarget is { } target ? Real(Path.Combine(folder, target)) : here;
    }
}
