namespace Jason.Runtime.Plugins.Registry;

/// <summary>
/// Which plugins one snapshot holds otherwise than the one before it: another configuration, other grants, another package
/// or another status, and a plugin the one before did not hold. Compared by value, part by part: every load makes its lists
/// and dictionaries anew, and a record that holds one is never equal to another load's.
/// </summary>
public static class PluginChanges
{
    /// <summary>The ids of the plugins of <paramref name="after"/> that differ from <paramref name="before"/>; one that is gone is not among them.</summary>
    public static IReadOnlyList<string> Between(PluginSnapshot before, PluginSnapshot after)
    {
        ArgumentNullException.ThrowIfNull(before);
        ArgumentNullException.ThrowIfNull(after);
        return [.. after.Plugins.Where(plugin => before.Find(plugin.Manifest.Id) is not { } held || !Same(held, plugin)).Select(plugin => plugin.Manifest.Id)];
    }

    private static bool Same(LoadedPlugin before, LoadedPlugin after) =>
        before.Status == after.Status
        && string.Equals(before.Digest, after.Digest, StringComparison.Ordinal)
        && Same(before.Config, after.Config)
        && Same(before.Grants, after.Grants);

    /// <summary>The same texts under the same keys, the keys matched as the configuration matches them.</summary>
    private static bool Same(IReadOnlyDictionary<string, string> before, IReadOnlyDictionary<string, string> after) =>
        before.Count == after.Count
        && before.All(entry => after.TryGetValue(entry.Key, out var text) && string.Equals(entry.Value, text, StringComparison.Ordinal));

    /// <summary>The same grants of every capability. The warnings are no grant, and the operations are read off the API families.</summary>
    private static bool Same(ResolvedGrants before, ResolvedGrants after) =>
        before.Exec.SequenceEqual(after.Exec, StringComparer.Ordinal)
        && before.Http.SequenceEqual(after.Http, StringComparer.Ordinal)
        && before.Env.SequenceEqual(after.Env, StringComparer.Ordinal)
        && before.Api.SequenceEqual(after.Api, StringComparer.Ordinal)
        && before.Subscriptions.SequenceEqual(after.Subscriptions, StringComparer.Ordinal)
        && before.Files.SequenceEqual(after.Files, StringComparer.Ordinal)
        && before.FileDirectories.SequenceEqual(after.FileDirectories);
}
