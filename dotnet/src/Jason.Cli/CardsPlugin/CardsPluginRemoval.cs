using Jason.Contracts.Discovery;

namespace Jason.Cli.CardsPlugin;

/// <summary>What <c>jason uninstall</c> will do with Claude Code's plugin jason, read before anything is removed.</summary>
/// <param name="Folder">Its folder in the data directory, which goes, the data kept or not.</param>
/// <param name="Registered">
/// Whether the record says Claude Code holds a registration this installation made, as last known; null where there is no
/// record that can be read. The program is asked either way: ownership is decided by what it lists.
/// </param>
/// <param name="EverRegistered">
/// Whether the record shows a registration of this installation's was ever made or seen; null where there is no record
/// that can be read. Where the program cannot be asked, the lines that take one off are named unless this is false.
/// </param>
/// <param name="TookOver">Whose registration this installation took the place of, while its own stands; else null.</param>
public sealed record CardsPluginPlan(string Folder, bool? Registered, bool? EverRegistered, string? TookOver = null);

/// <summary>
/// Claude Code's plugin jason taken off by <c>jason uninstall</c> and by a rollback to a version with no cards: whatever the
/// record says, Claude Code's own program is asked what it lists; the registration goes only where it reads from this
/// installation's folder, and the marketplace only where the program shows it names that folder. A registration or a
/// marketplace of another installation's, or one whose folder Claude Code could not read, is named and never touched.
/// </summary>
internal static class CardsPluginRemoval
{
    /// <summary>The first version whose executable has the mode the registration starts.</summary>
    public static readonly Jason.Contracts.Update.SemanticVersion FirstWithCards = new(0, 52, 0, null);

    /// <summary>Whether <paramref name="version"/> has cards: 0.52 or later, its candidates and development builds included.</summary>
    public static bool HasCards(Jason.Contracts.Update.SemanticVersion version) =>
        (version.Major, version.Minor) is var (major, minor) && (major > FirstWithCards.Major || (major == FirstWithCards.Major && minor >= FirstWithCards.Minor));

    /// <summary>The plan, or null where no folder of Jason's for the plugin is here.</summary>
    public static CardsPluginPlan? Read(JasonPaths paths)
    {
        var folder = CardsPluginFolder.Of(paths);
        if (!Directory.Exists(folder) || !CardsPluginFolder.IsJasons(folder))
        {
            return null;
        }

        try
        {
            return CardsPluginRecord.Read(paths) is { } record
                ? new CardsPluginPlan(folder, record.Registered, record.EverRegistered, record.Registered ? record.TakenOver?.Named() : null)
                : new CardsPluginPlan(folder, null, null);
        }
        catch (CardsPluginRecordUnreadable)
        {
            // A record that cannot be read is no proof of a registration's absence.
            return new CardsPluginPlan(folder, null, null);
        }
    }

    /// <summary>What the plan says, as a line of the plan a person reads before anything is removed.</summary>
    public static string Described(CardsPluginPlan plan) =>
        $"  Claude Code's plugin jason, where Claude Code's program lists it reading from this installation's folder, through Claude Code's own program ({CardsPluginDelivery.TakeOffByHand}), then its folder {plan.Folder}";

    /// <summary>
    /// The step: what was done, kept and refused, said into the uninstall's own three lists. With
    /// <paramref name="keepTheirWord"/>, a rollback's, the record stays where it holds the word that the plugin is off, written
    /// already or read now from the program (this installation's registration gone from its list, or listed turned off), and
    /// everything else of the folder goes; an uninstall removes it all.
    /// </summary>
    /// <returns>False where the folder stays because a registration may still read from it; true otherwise.</returns>
    public static async Task<bool> RemoveAsync(CliEnvironment env, CardsPluginPlan plan, List<string> done, List<string> kept, List<string> problems, CancellationToken cancellationToken, bool keepTheirWord = false)
    {
        ArgumentNullException.ThrowIfNull(env);
        ArgumentNullException.ThrowIfNull(plan);

        if (CardsPluginDelivery.StandsDown(env) is { } why)
        {
            kept.Add($"Claude Code's plugin jason was neither taken off nor its folder {plan.Folder} removed: {why}, which never changes Claude Code's configuration. {CardsPluginDelivery.TakeOffByHand} take its registration off.");
            return false;
        }

        var (taken, theirWord) = await TakeOffAsync(env, plan, done, kept, problems, cancellationToken).ConfigureAwait(false);
        if (!taken)
        {
            // A registration still standing would have Claude Code start a program from a folder that is gone: kept with it.
            kept.Add($"Kept {plan.Folder}, the folder of Claude Code's plugin jason, while its registration stands.");
            return false;
        }

        try
        {
            if (keepTheirWord && Kept(env.Paths, theirWord) is { } record)
            {
                CardsPluginFolder.RemoveAllButRecord(plan.Folder);
                (record with { State = CardsPluginStates.Off, Registered = false, TakenOver = null, Unconfirmed = false }).Write(env.Paths);
                done.Add($"Removed the files of Claude Code's plugin jason from {plan.Folder}, keeping its record that the plugin was taken off or turned off in Claude Code, so no later update registers it again.");
                return true;
            }

            CardsPluginFolder.Remove(plan.Folder);
            done.Add($"Removed {plan.Folder}, the folder of Claude Code's plugin jason.");
        }
        catch (Exception refused) when (refused is IOException or UnauthorizedAccessException)
        {
            problems.Add($"{plan.Folder}, the folder of Claude Code's plugin jason, could not be removed ({refused.Message}): delete it by hand.");
        }

        return true;
    }

    /// <summary>
    /// The record a rollback keeps: where it holds the word that the plugin is off, or where the program has just shown it
    /// (<paramref name="theirWord"/>); null otherwise, or where it cannot be read.
    /// </summary>
    private static CardsPluginRecord? Kept(JasonPaths paths, bool theirWord)
    {
        try
        {
            return CardsPluginRecord.Read(paths) is { } record && (record.Off || theirWord) ? record : null;
        }
        catch (CardsPluginRecordUnreadable)
        {
            return null;
        }
    }

    /// <summary>
    /// Whatever Claude Code lists of the plugin and its marketplace taken off where it is this installation's. Taken is false
    /// where one of this installation's still stands, so the folder it reads from must stay; TheirWord is whether the program
    /// showed the plugin off by the person's hand: this installation's registration gone from the list where the record said
    /// it stood, or listed turned off.
    /// </summary>
    private static async Task<(bool Taken, bool TheirWord)> TakeOffAsync(CliEnvironment env, CardsPluginPlan plan, List<string> done, List<string> kept, List<string> problems, CancellationToken cancellationToken)
    {
        var byHand = $"{CardsPluginDelivery.TakeOffByHand} take it off";

        // Nothing on this machine would start the plugin without the program, so what is left is named and is no problem; and
        // nothing is named where this installation's record shows it never registered one.
        var name = plan.EverRegistered != false;
        if (env.ClaudeCode is not { } program)
        {
            if (name)
            {
                kept.Add($"The registration of Claude Code's plugin jason was left: this environment runs no program of Claude Code's. {byHand}.");
            }

            return (true, false);
        }

        var (found, notFound) = program.Find(env.SearchPath);
        if (found is null)
        {
            if (name)
            {
                kept.Add($"The registration of Claude Code's plugin jason was left: {notFound} {byHand}.");
            }

            return (true, false);
        }

        var lines = new CardsPluginDelivery.Lines(program, found, env.Error, cancellationToken);
        var listing = await lines.ListAsync().ConfigureAwait(false);
        if (listing.Refusal is { } unlisted)
        {
            problems.Add($"The registration of Claude Code's plugin jason could not be read, so it was not taken off: {unlisted} {byHand}.");
            return (false, false);
        }

        // The marketplace list decides whether a marketplace is this installation's to remove; read first where the plugin is
        // listed with no folder Claude Code could read, since its marketplace naming this folder makes the registration this
        // installation's, and after the plugin otherwise.
        (bool Read, string? Folder, string? Why)? marketplaceListed = null;
        if (listing.Jason is { Folder: null })
        {
            marketplaceListed = await lines.MarketplaceAsync().ConfigureAwait(false);
        }

        var ours = CardsPluginFolder.PluginOf(plan.Folder);
        var tookOurs = false;
        var theirWord = false;
        switch (listing.Jason)
        {
            case { Folder: { } from } when CardsPluginDelivery.Same(from, ours):
            case { Folder: null } when marketplaceListed is (true, { } named, _) && CardsPluginDelivery.Same(named, plan.Folder):
                var listed = listing.Jason!;
                theirWord = !listed.Enabled;
                if (await lines.RunAsync(CardsPluginDelivery.UninstallLine).ConfigureAwait(false) is { } refused)
                {
                    problems.Add($"Claude Code's plugin jason was not taken off: {refused} {byHand}.");
                    return (false, false);
                }

                done.Add(listed.Folder is null
                    ? "Took Claude Code's plugin jason off through Claude Code's own program: Claude Code could not read its folder, and its marketplace names this installation's."
                    : "Took Claude Code's plugin jason off through Claude Code's own program.");
                tookOurs = true;
                break;

            case { Folder: { } other }:
                kept.Add($"Kept the registration of Claude Code's plugin jason that names {CardsPluginFolder.InstallationNamedIn(other).Named()}: it may be another installation's.");
                break;

            case { }:
                kept.Add($"Kept the registration of Claude Code's plugin jason whose folder Claude Code could not read: it is not known to be this installation's. {byHand} where it is.");
                break;

            case null:
                // Gone from the list where the record said this installation's stood: taken off by hand, and a rollback keeps that word.
                theirWord = plan.Registered == true;
                break;
        }

        // The marketplace goes only where the program shows it names this installation's folder.
        var (read, marketplace, why) = marketplaceListed ?? await lines.MarketplaceAsync().ConfigureAwait(false);
        var marketplaceIsOurs = read && marketplace is not null && CardsPluginDelivery.Same(marketplace, plan.Folder);
        var removeByHand = CardsPluginDelivery.Shown([.. CardsPluginDelivery.RemoveLine.SkipLast(1)]);
        if (!read)
        {
            kept.Add($"The marketplace {CardsPluginFolder.Marketplace} was left: {why} '{removeByHand}' takes it off where it names {plan.Folder}.");
        }
        else if (marketplaceIsOurs)
        {
            if (await lines.RunAsync(CardsPluginDelivery.RemoveLine).ConfigureAwait(false) is { } unremoved)
            {
                problems.Add($"The marketplace {CardsPluginFolder.Marketplace}, which names {plan.Folder}, was not taken off: {unremoved} '{removeByHand}' takes it off.");
                return (false, theirWord);
            }

            done.Add($"Took the marketplace {CardsPluginFolder.Marketplace} off through Claude Code's own program.");
        }
        else if (marketplace is not null)
        {
            kept.Add($"Kept the marketplace {CardsPluginFolder.Marketplace}, which names {marketplace}: it may be another installation's.");
        }

        if (tookOurs && plan.TookOver is { } whose)
        {
            kept.Add($"This installation had registered Claude Code's plugin jason in the place of another installation's registration, which named {whose}; nothing was registered for that one here: 'jason skills install' run from that installation registers it again.");
        }

        return (true, theirWord);
    }
}
