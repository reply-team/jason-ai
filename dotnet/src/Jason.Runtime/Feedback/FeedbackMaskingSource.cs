using Jason.Contracts.Discovery;
using Jason.Runtime.Domain;
using Jason.Runtime.Feedback.Masking;
using Jason.Runtime.Harness;
using Jason.Runtime.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Jason.Runtime.Feedback;

/// <summary>
/// The masking as things stand now: this machine's names and directories, and every contact the installation holds,
/// archived ones too, by their names, companies and channels. Read afresh for a preview and again for its send, so a
/// contact added in between is masked, or keeps the item from going.
/// </summary>
public sealed class FeedbackMaskingSource(JasonDbContext db, HarnessHome home, JasonPaths paths, HarnessFolders folders)
{
    public async Task<FeedbackMasking> CreateAsync(CancellationToken cancellationToken)
    {
        var contacts = await db.Contacts
            .AsNoTracking()
            .OrderBy(contact => contact.Id)
            .Select(contact => new
            {
                contact.FirstName,
                contact.LastName,
                contact.Company,
                Channels = contact.Channels.Select(channel => new { channel.Channel, channel.Value }).ToList(),
            })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return new FeedbackMasking(
            MachineNames.Current(home.Directory, paths.Root, HarnessRoot()),
            [.. contacts.Select(contact => new MaskedContact(
                contact.FirstName,
                contact.LastName,
                contact.Company,
                [.. contact.Channels.Select(channel => new MaskedChannel(channel.Channel, channel.Value))]))]);
    }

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
