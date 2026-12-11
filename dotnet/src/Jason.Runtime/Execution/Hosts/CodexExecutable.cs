namespace Jason.Runtime.Execution.Hosts;

/// <summary>
/// Which file the Codex CLI itself is on Linux, from the file that starts it. Codex's Linux sandbox starts Codex's own
/// executable again inside itself, before any command, by the path the system knows it by, with every link followed; so
/// a sandbox that cannot read that file starts no command at all.
/// <para>
/// Only an executable image named <c>codex</c> is Codex's own file; every layout of Codex ends so (npm's
/// <c>vendor/&lt;triple&gt;/bin/codex</c>, the archive's and the standalone installer's <c>bin/codex</c>, Homebrew's and
/// Nix's). The <c>codex</c> that pnpm or asdf places is a shell script, and mise's or Volta's a link to the manager's own
/// image (<c>mise</c>, <c>volta-shim</c>): the file such a program comes to is the script or the manager, and one a
/// sandbox has no use for reading, which a person's own script may hold a key in.
/// </para>
/// </summary>
public static class CodexExecutable
{
    /// <summary>
    /// The executable <paramref name="program"/> is, through every link on its path, or the one the npm package's script
    /// starts; null where there is no such file, where what it comes to is no executable image named <c>codex</c>, or
    /// where its links lead nowhere within a bound.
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

            var links = 0;
            if (Real(program, ref links) is not { } file)
            {
                return null;
            }

            var own = file.EndsWith(".js", StringComparison.Ordinal) ? StartedBy(file, arm) : file;
            return own is not null && Path.GetFileName(own) == "codex" && IsImage(own) ? own : null;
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
        var links = 0;
        return candidates.FirstOrDefault(File.Exists) is { } found ? Real(found, ref links) : null;
    }

    /// <summary>Whether the file begins as an executable image of a Linux system does (<c>ELF</c>).</summary>
    private static bool IsImage(string file)
    {
        Span<byte> magic = stackalloc byte[4];
        using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        return stream.ReadAtLeast(magic, 4, throwOnEndOfStream: false) == 4 && magic.SequenceEqual(ElfMagic);
    }

    private static ReadOnlySpan<byte> ElfMagic => [0x7F, (byte)'E', (byte)'L', (byte)'F'];

    /// <summary>The most links one path may lead through, as many as Linux follows before it says a path has too many.</summary>
    private const int MaxLinks = 40;

    /// <summary>
    /// The path with every link on it followed; null where the links followed, counted in <paramref name="links"/> across
    /// the whole path, pass <see cref="MaxLinks"/>, which is where a link that leads to itself ends.
    /// </summary>
    private static string? Real(string path, ref int links)
    {
        var full = Path.GetFullPath(path);
        if (Path.GetDirectoryName(full) is not { } parent)
        {
            return full;
        }

        if (Real(parent, ref links) is not { } folder)
        {
            return null;
        }

        var here = Path.Combine(folder, Path.GetFileName(full));
        if (new FileInfo(here).LinkTarget is not { } target)
        {
            return here;
        }

        return ++links > MaxLinks ? null : Real(Path.Combine(folder, target), ref links);
    }
}
