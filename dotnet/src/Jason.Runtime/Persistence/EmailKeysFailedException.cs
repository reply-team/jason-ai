namespace Jason.Runtime.Persistence;

/// <summary>
/// The email addresses an earlier version stored could not be given their key while the runtime was starting, so it has not
/// started (<see cref="StoredEmailKeys"/>). They are keyed in one transaction, so the database is exactly as the start found
/// it. The start is refused rather than run on them, because an address is stored under its key from now on: a person who
/// asked not to be written to, and whose do-not-contact entry stands under the text it was stored with before, would be
/// written to as soon as their address was stored again.
/// </summary>
/// <remarks>
/// Its own type for the reason <see cref="MigrationFailedException"/> has one: a runtime started in the background has no
/// console by then, so the reason it would not start reaches whoever started it only as a refusal. A start that migrated
/// first is refused with that one instead, since it puts the migrations back together with this step.
/// </remarks>
/// <param name="cause">What failed.</param>
/// <param name="copiedInto">
/// The folder of copies, where it was the copy taken first that failed; null where the addresses themselves could not be read
/// or written. Said, because the cause alone reads as a fault of the database: "unable to open database file" is the copy's.
/// </param>
public sealed class EmailKeysFailedException(Exception cause, string? copiedInto = null) : Exception(
    (copiedInto is null
        ? $"The runtime did not start: it could not bring the email addresses stored before to the form it compares them in ({cause?.Message}). "
        : $"The runtime did not start: before it brings the email addresses stored before to the form it compares them in it copies the database into {copiedInto}, and it could not make that copy ({cause?.Message}). ")
    + "It does not run without that, because a do-not-contact entry stored in the earlier form might not hold for the person it names. "
    + "Nothing was changed, and the version that ran on this data before still runs on it. Start the runtime again once the cause is gone.",
    cause);
