using System.Data.Common;
using Jason.Contracts.Channels;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace Jason.Runtime.Persistence;

/// <summary>
/// What a start did to the email addresses an earlier version stored, by count: the do-not-contact entries and the contacts'
/// addresses it gave their key, the contacts whose primary moved to the address holding the key, and what it left as it
/// stood, beside the row or entry that holds the key or because the rule refuses the text. Counts, never an address: they
/// say that there is something to look at, and the register and the contacts say what.
/// </summary>
/// <param name="Entries">Do-not-contact entries now standing under their key.</param>
/// <param name="Addresses">Contacts' addresses now standing under their key.</param>
/// <param name="Primaries">Contacts whose primary address is now the one holding the key.</param>
/// <param name="LeftBeside">Entries and addresses left as they stood, since another holds their key.</param>
/// <param name="Refused">Entries and addresses left as they stood, since the rule refuses their text.</param>
/// <param name="SharedKeys">Of the keys written to contacts, those more than one contact now holds.</param>
public sealed record EmailKeyCounts(int Entries, int Addresses, int Primaries, int LeftBeside, int Refused, int SharedKeys);

/// <summary>
/// The email addresses stored under a text that is not their key, and what giving each its key comes to. Up to 0.53.0 an
/// address was stored with the characters nobody sees it was pasted with, so a person's address and the do-not-contact entry
/// for it could be two texts; the rule drops them now (<see cref="ChannelRules"/>), and an address given again is stored
/// without them. So the stored ones are keyed too, by the rule itself, the register's and the contacts' in one transaction:
/// the claim asks the register about a contact's stored value, and one side keyed alone would let a stop go.
/// </summary>
/// <remarks>
/// <para>
/// A step of every start (<see cref="DatabaseMigrator"/>), before the runtime listens or claims, and no migration, on
/// purpose. An earlier version refuses to start on a database that holds a migration it does not know, and has none to
/// refuse here: a person who goes back runs on the data as it is, and what that version then stores with such a character,
/// or an import brings, is keyed at the next start of this one. What is to be written is read whole before anything is, so a
/// start that finds nothing takes no copy of the database and opens no transaction.
/// </para>
/// <para>
/// Nothing is deleted and nothing is merged. A text the rule refuses is left as it stands, and still matches what is stored
/// under exactly that text. Where several rows of one contact, or several entries of the register, come to share a key, one
/// holds it and the others are left as they stand: the row already equal to it, else the one the claim reads — for a contact
/// the primary, then the lowest id; for the register the earliest entry. Where the claim reads a row that is left, the
/// primary moves to the holder, demoted first and then promoted, because the claim asks the register about that row. Two
/// contacts holding one address both take its key. The chronicle keeps every line it had, and nothing is written to it.
/// </para>
/// <para>
/// A row is written only where it still holds the text it was read with, and a write that finds it otherwise fails the
/// whole: the start is refused and the database is as it was. A key is its own key, so no row can stand under a key another
/// is given but its holder, and the unique indexes of both tables hold at every write.
/// </para>
/// </remarks>
internal sealed class StoredEmailKeys
{
    /// <summary>What a refused start says could not be done.</summary>
    public const string Step = "the keys of the stored email addresses";

    /// <summary>
    /// A text that may not be its own key, as SQLite's GLOB reads it: one with a character outside ASCII's printed ones, or a
    /// capital. In any other the rule changes nothing, so it is its own key or refused, and a start passes over it in the
    /// index alone, without asking the rule.
    /// </summary>
    internal const string MayDifferFromItsKey = "*[^!-@[-~]*";

    internal const string EntriesQuery =
        $"SELECT id, value FROM suppressions WHERE channel = 'email' AND value GLOB '{MayDifferFromItsKey}' ORDER BY created_at, id";

    /// <summary>Every email address of the contacts that hold such a text, each contact's in the order the claim picks one by.</summary>
    internal const string AddressesQuery =
        $"""
        SELECT id, contact_id, value, is_primary FROM contact_channels
        WHERE channel = 'email'
          AND contact_id IN (SELECT contact_id FROM contact_channels WHERE channel = 'email' AND value GLOB '{MayDifferFromItsKey}')
        ORDER BY contact_id, is_primary DESC, id
        """;

    internal const string EntryOfKeyQuery = "SELECT count(*) FROM suppressions WHERE channel = 'email' AND value = $key";

    internal const string ContactsOfKeyQuery = "SELECT count(DISTINCT contact_id) FROM contact_channels WHERE channel = 'email' AND value = $key";

    internal const string Demote = "UPDATE contact_channels SET is_primary = 0 WHERE id = $id AND is_primary = 1";

    internal const string Promote = "UPDATE contact_channels SET is_primary = 1 WHERE id = $id AND is_primary = 0";

    internal const string KeyEntry = "UPDATE suppressions SET value = $key WHERE id = $id AND value = $stored";

    internal const string KeyAddress = "UPDATE contact_channels SET value = $key WHERE id = $id AND value = $stored";

    private readonly List<Change> _entries = [];
    private readonly List<Change> _addresses = [];
    private readonly List<long> _demoted = [];
    private readonly List<long> _promoted = [];
    private int _leftBeside;
    private int _refused;

    private StoredEmailKeys()
    {
    }

    /// <summary>Whether every stored address stands as it is to stand: under its key, beside the one holding it, or refused.</summary>
    public bool NothingToWrite => _entries.Count == 0 && _addresses.Count == 0 && _promoted.Count == 0;

    /// <summary>What there is to write in this database, read and not written.</summary>
    public static StoredEmailKeys Read(JasonDbContext db)
    {
        ArgumentNullException.ThrowIfNull(db);
        var keys = new StoredEmailKeys();
        db.Database.OpenConnection();
        try
        {
            keys.ReadEntries(db.Database.GetDbConnection());
            keys.ReadAddresses(db.Database.GetDbConnection());
        }
        finally
        {
            db.Database.CloseConnection();
        }

        return keys;
    }

    /// <summary>Everything <see cref="Read"/> found to write, in one transaction: all of it, or none and the failure.</summary>
    public EmailKeyCounts Write(JasonDbContext db)
    {
        ArgumentNullException.ThrowIfNull(db);
        using var transaction = db.Database.BeginTransaction();
        var held = transaction.GetDbTransaction();

        // The flag first, and taken off before it is given: one contact never has two primary addresses, not for a moment.
        WriteEach(held, Demote, _demoted.Select(id => new Change(id)));
        WriteEach(held, Promote, _promoted.Select(id => new Change(id)));
        WriteEach(held, KeyEntry, _entries);
        WriteEach(held, KeyAddress, _addresses);
        var shared = CountShared(held);

        transaction.Commit();
        return new EmailKeyCounts(_entries.Count, _addresses.Count, _promoted.Count, _leftBeside, _refused, shared);
    }

    private void ReadEntries(DbConnection connection)
    {
        // The earliest entry of each key, in the order they were made.
        var first = new Dictionary<string, Change>(StringComparer.Ordinal);
        using (var read = connection.CreateCommand())
        {
            read.CommandText = EntriesQuery;
            using var rows = read.ExecuteReader();
            while (rows.Read())
            {
                var stored = rows.GetString(1);
                var key = KeyOf(stored);
                if (key is null)
                {
                    _refused++;
                }
                else if (key != stored && !first.TryAdd(key, new Change(rows.GetInt64(0), stored, key)))
                {
                    _leftBeside++;
                }
            }
        }

        using var holder = connection.CreateCommand();
        holder.CommandText = EntryOfKeyQuery;
        var asked = Parameter(holder, "$key");
        foreach (var (key, entry) in first)
        {
            asked.Value = key;
            if (Number(holder) == 0)
            {
                _entries.Add(entry);
            }
            else
            {
                _leftBeside++;
            }
        }
    }

    private void ReadAddresses(DbConnection connection)
    {
        using var read = connection.CreateCommand();
        read.CommandText = AddressesQuery;
        using var rows = read.ExecuteReader();
        var contact = new List<Address>();
        while (rows.Read())
        {
            var stored = rows.GetString(2);
            var address = new Address(rows.GetInt64(0), rows.GetInt64(1), stored, KeyOf(stored), rows.GetBoolean(3));
            if (contact.Count > 0 && contact[0].Contact != address.Contact)
            {
                ReadContact(contact);
                contact.Clear();
            }

            contact.Add(address);
        }

        ReadContact(contact);
    }

    /// <summary>One contact's email addresses, in the order the claim picks one by: the first is the one it reads.</summary>
    private void ReadContact(List<Address> contact)
    {
        _refused += contact.Count(address => address.Key is null);
        foreach (var shared in contact.Where(address => address.Key is not null).GroupBy(address => address.Key!, StringComparer.Ordinal))
        {
            var holder = shared.FirstOrDefault(address => address.Stored == shared.Key) ?? shared.First();
            _leftBeside += shared.Count(address => address != holder && address.Stored != shared.Key);
            if (holder.Stored != shared.Key)
            {
                _addresses.Add(new Change(holder.Id, holder.Stored, shared.Key));
            }

            if (holder != contact[0] && shared.Contains(contact[0]))
            {
                _promoted.Add(holder.Id);
                if (contact[0].Primary)
                {
                    _demoted.Add(contact[0].Id);
                }
            }
        }
    }

    /// <summary>How many of the keys written to contacts more than one contact holds, a marked and a clean contact of one person among them.</summary>
    private int CountShared(DbTransaction transaction)
    {
        using var count = transaction.Connection!.CreateCommand();
        count.Transaction = transaction;
        count.CommandText = ContactsOfKeyQuery;
        var asked = Parameter(count, "$key");
        return _addresses.Select(address => address.Key).Distinct(StringComparer.Ordinal).Count(key =>
        {
            asked.Value = key;
            return Number(count) > 1;
        });
    }

    private static void WriteEach(DbTransaction transaction, string statement, IEnumerable<Change> changes)
    {
        using var write = transaction.Connection!.CreateCommand();
        write.Transaction = transaction;
        write.CommandText = statement;
        var id = Parameter(write, "$id");
        var stored = Parameter(write, "$stored");
        var key = Parameter(write, "$key");
        foreach (var change in changes)
        {
            (id.Value, stored.Value, key.Value) = (change.Id, change.Stored, change.Key);
            if (write.ExecuteNonQuery() != 1)
            {
                // By the row's own number and never its text: this sentence is said where the start was asked for.
                throw new InvalidOperationException($"row {change.Id} was no longer as it was read");
            }
        }
    }

    private static DbParameter Parameter(DbCommand command, string name)
    {
        var parameter = command.CreateParameter();
        parameter.ParameterName = name;
        command.Parameters.Add(parameter);
        return parameter;
    }

    private static long Number(DbCommand command) => (long)command.ExecuteScalar()!;

    private static string? KeyOf(string stored) => ChannelRules.KeyOfStored(ChannelRules.Email, stored);

    /// <summary>One row to write: its text as it was read and the key it is given; for a flag, the row alone.</summary>
    private readonly record struct Change(long Id, string Stored = "", string Key = "");

    /// <summary>One of a contact's email addresses, with its key, or none where the rule refuses it.</summary>
    private sealed record Address(long Id, long Contact, string Stored, string? Key, bool Primary);
}
