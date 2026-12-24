using Jason.Runtime.Persistence;

namespace Jason.Runtime.Tests.Persistence;

/// <summary>
/// Rows as a version up to 0.53.0 stored them, an email address with the characters nobody sees it was pasted with, and
/// the start of this version on them, for a test of what comes after.
/// </summary>
internal static class StoredBefore
{
    /// <summary>A zero-width space, as a list copied from a page carries one.</summary>
    public const string Mark = "\u200B";

    /// <summary>The runtime's start on the database: the stored addresses given their key, as <see cref="DatabaseMigrator"/> has it done.</summary>
    public static void Start(TestDatabase database)
    {
        using var db = database.Open();
        StoredEmailKeys.Read(db).Write(db);
    }
}
