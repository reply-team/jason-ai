using Jason.Contracts.Discovery;
using Jason.Runtime.Domain;
using Jason.Runtime.Feedback.Masking;
using Jason.Runtime.Harness;
using Jason.Runtime.Persistence;
using Jason.Runtime.Plugins.Registry;
using Microsoft.EntityFrameworkCore;

namespace Jason.Runtime.Feedback;

/// <summary>
/// The masking as things stand now: this machine's names and directories, every contact the installation holds,
/// archived ones too, by their names, companies and channels, and the secret values it holds for its plugins, the same the
/// plugin host's redactor is given: each plugin's configuration and the variables granted to it. Read afresh, whole, for
/// each preview, so a contact added since the last one is masked: a masking kept between reads would need to know every
/// way a contact changes, and one it missed would let a name through. A send reads none: it hands over what its preview
/// showed.
/// </summary>
public sealed class FeedbackMaskingSource(JasonDbContext db, HarnessHome home, JasonPaths paths, HarnessFolders folders, PluginRegistry plugins)
{
    public async Task<FeedbackMasking> CreateAsync(CancellationToken cancellationToken)
    {
        // Two flat reads joined here rather than one that nests each contact's channels: tens of thousands of contacts are
        // read at every preview, and the nested one costs as much again.
        var people = await db.Contacts
            .AsNoTracking()
            .OrderBy(contact => contact.Id)
            .Select(contact => new { contact.Id, contact.FirstName, contact.LastName, contact.Company })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        var channels = await db.ContactChannels
            .AsNoTracking()
            .OrderBy(channel => channel.ContactId)
            .ThenBy(channel => channel.Id)
            .Select(channel => new { channel.ContactId, channel.Channel, channel.Value })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        var contacts = new List<MaskedContact>(people.Count);
        var next = 0;
        foreach (var person in people)
        {
            while (next < channels.Count && channels[next].ContactId < person.Id)
            {
                next++;
            }

            var own = new List<MaskedChannel>();
            for (; next < channels.Count && channels[next].ContactId == person.Id; next++)
            {
                own.Add(new MaskedChannel(channels[next].Channel, channels[next].Value));
            }

            contacts.Add(new MaskedContact(person.FirstName, person.LastName, person.Company, own));
        }

        return new FeedbackMasking(MachineNames.Current(home.Directory, paths.Root, HarnessRoot()), contacts, Secrets());
    }

    private IEnumerable<string?> Secrets() =>
        plugins.Snapshot.Plugins.SelectMany(plugin => plugin.Config.Values.Concat(
            plugin.Manifest.Capabilities.Env is null ? [] : plugin.Grants.Env.Select(Environment.GetEnvironmentVariable)));

    private string? HarnessRoot()
    {
        try
        {
            return folders.Root;
        }
        catch (DomainException)
        {
            return null;
        }
    }
}
