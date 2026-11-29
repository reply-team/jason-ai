using Jason.Contracts.Discovery;

namespace Jason.Cli.CardsPlugin;

/// <summary>What <c>jason uninstall</c> will do with Claude Code's plugin jason, read before anything is removed.</summary>
/// <param name="Folder">Its folder in the data directory, which goes, the data kept or not.</param>
/// <param name="Registered">Whether the record says this installation registered it, so its registration is looked for.</param>
public sealed record CardsPluginPlan(string Folder, bool Registered);

/// <summary>
/// Claude Code's plugin jason taken off by <c>jason uninstall</c>: its registration through Claude Code's own program, only
/// where it names this installation's folder, then the folder. A registration naming another executable is never touched.
/// </summary>
internal static class CardsPluginRemoval
{
    /// <summary>The first version whose executable has the mode the registration starts.</summary>
    public static readonly Jason.Contracts.Update.SemanticVersion FirstWithCards = new(0, 52, 0, null);

    /// <summary>Whether <paramref name="version"/> has cards: 0.52 or later, its candidates and development builds included.</summary>
    public static bool HasCards(Jason.Contracts.Update.SemanticVersion version) =>
        (version.Major, version.Minor) is var (major, minor) && (major > FirstWithCards.Major || (major == FirstWithCards.Major && minor >= FirstWithCards.Minor));

    /// <summary>The plan, or null where no deployment placed the plugin here.</summary>
    public static CardsPluginPlan? Read(JasonPaths paths)
    {
        var folder = CardsPluginFolder.Of(paths);
        if (!Directory.Exists(folder))
        {
            return null;
        }

        bool registered;
        try
        {
            registered = CardsPluginRecord.Read(paths) is { } record && (record.Registered || record.State == CardsPluginStates.Off);
        }
        catch (CardsPluginRecordUnreadable)
        {
            // A record that cannot be read is no proof of a registration's absence: the program is asked.
            registered = true;
        }

        return new CardsPluginPlan(folder, registered);
    }

    /// <summary>What the plan says, as a line of the plan a person reads before anything is removed.</summary>
    public static string Described(CardsPluginPlan plan) =>
        plan.Registered
            ? $"  Claude Code's plugin jason, where its registration names this installation, through Claude Code's own program ({CardsPluginDelivery.TakeOffByHand}), then its folder {plan.Folder}"
            : $"  the folder of Claude Code's plugin jason, {plan.Folder}";

    /// <summary>The step: what was done, kept and refused, said into the uninstall's own three lists.</summary>
    public static async Task RemoveAsync(CliEnvironment env, CardsPluginPlan plan, List<string> done, List<string> kept, List<string> problems, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(env);
        ArgumentNullException.ThrowIfNull(plan);

        if (plan.Registered && !await TakeOffAsync(env, plan, done, kept, problems, cancellationToken).ConfigureAwait(false))
        {
            // A registration still standing would have Claude Code start a program from a folder that is gone: kept with it.
            kept.Add($"Kept {plan.Folder}, the folder of Claude Code's plugin jason, while its registration stands.");
            return;
        }

        try
        {
            CardsPluginFolder.Remove(plan.Folder);
            done.Add($"Removed {plan.Folder}, the folder of Claude Code's plugin jason.");
        }
        catch (Exception refused) when (refused is IOException or UnauthorizedAccessException)
        {
            problems.Add($"{plan.Folder}, the folder of Claude Code's plugin jason, could not be removed ({refused.Message}): delete it by hand.");
        }
    }

    /// <summary>The registration taken off where it names this folder; false where one of this installation's still stands.</summary>
    private static async Task<bool> TakeOffAsync(CliEnvironment env, CardsPluginPlan plan, List<string> done, List<string> kept, List<string> problems, CancellationToken cancellationToken)
    {
        var byHand = $"{CardsPluginDelivery.TakeOffByHand} take it off";
        if (env.ClaudeCode is not { } program)
        {
            kept.Add($"The registration of Claude Code's plugin jason was left: this environment runs no program of Claude Code's. {byHand}.");
            return true;
        }

        var (found, notFound) = program.Find(env.SearchPath);
        if (found is null)
        {
            // Nothing on this machine would start the plugin without the program, so what is left is named and is no problem.
            kept.Add($"The registration of Claude Code's plugin jason was left: {notFound} {byHand}.");
            return true;
        }

        var lines = new CardsPluginDelivery.Lines(program, found, env.Error, cancellationToken);
        var listing = await lines.ListAsync().ConfigureAwait(false);
        if (listing.Refusal is { } unlisted)
        {
            problems.Add($"The registration of Claude Code's plugin jason could not be read, so it was not taken off: {unlisted} {byHand}.");
            return false;
        }

        if (listing.Jason?.Folder is { } other && !Jason.Cli.Skills.HarnessLocators.SamePath.Equals(Path.GetFullPath(other), Path.GetFullPath(CardsPluginFolder.PluginOf(plan.Folder))))
        {
            kept.Add($"Kept the registration of Claude Code's plugin jason that names {CardsPluginFolder.ExecutableNamedIn(other) ?? other}: it may be another installation's.");
            return true;
        }

        if (listing.Jason is not null && await lines.RunAsync(CardsPluginDelivery.UninstallLine).ConfigureAwait(false) is { } refused)
        {
            problems.Add($"Claude Code's plugin jason was not taken off: {refused} {byHand}.");
            return false;
        }

        // The marketplace goes with it; one already gone answers with a refusal that is no problem.
        _ = await lines.RunAsync(CardsPluginDelivery.RemoveLine).ConfigureAwait(false);
        done.Add(listing.Jason is not null
            ? "Took Claude Code's plugin jason off through Claude Code's own program, and its marketplace with it."
            : "Claude Code listed no plugin jason any more; its marketplace was taken off through Claude Code's own program.");
        return true;
    }
}
