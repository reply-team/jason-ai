using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Jason.Contracts.Api;
using Jason.Contracts.Channels;
using Jason.Runtime.Contacts;
using Jason.Runtime.Journal;
using Jason.Runtime.Persistence;
using Jason.Runtime.Routing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Jason.Runtime.Tests.Persistence;

/// <summary>
/// Versions up to 0.53.0 stored an email address with the characters nobody sees that it was pasted with. Every start gives
/// what they stored the key the rule gives the address now, the register's entries and the contacts' addresses together,
/// because the claim asks the register about a contact's stored value as it stands. Nothing is deleted; what the rule
/// refuses is left as it stands, and so is all but one of several rows that come to share a key. Each case writes a database
/// as such a version left it and starts on it.
/// </summary>
public partial class StoredEmailKeysTests
{
    /// <summary>A zero-width space, as a list copied from a page carries one.</summary>
    private const string Zw = "\u200B";

    /// <summary>A word joiner: another mark, so another text for the same address.</summary>
    private const string Wj = "\u2060";

    /// <summary>A variation selector, which Unicode files as a mark and not as a format character.</summary>
    private const string Vs = "\uFE0F";

    /// <summary>A name with a letter outside ASCII and no mark: its own key.</summary>
    private const string Letters = "j\u00F6rg";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>
    /// Every address becomes its key, on the register and at the contacts; an address without a mark, one outside ASCII
    /// among them, stands as it stood; a text that is no address once its marks are gone is left exactly as it was; and
    /// nothing but an email address is read.
    /// </summary>
    [Fact]
    [Critical(Family.S1, "addresses stored before are keyed on both sides")]
    public void Stored_addresses_become_their_keys_and_what_the_rule_refuses_is_left_as_it_stands()
    {
        using var dir = Stored(
            $"""
            INSERT INTO suppressions (public_id, channel, value, reason, created_at) VALUES
              ('sup_marked', 'email', 'ana{Zw}@example.com', 'said stop', '2026-01-05 09:00:00'),
              ('sup_edges', 'email', '{Wj}ola@exam{Vs}ple.com{Zw}', NULL, '2026-01-05 09:00:00'),
              ('sup_clean', 'email', 'eva@example.com', NULL, '2026-01-05 09:00:00'),
              ('sup_letters', 'email', '{Letters}@example.com', NULL, '2026-01-05 09:00:00'),
              ('sup_refused', 'email', '{Zw}@example.com', NULL, '2026-01-05 09:00:00'),
              ('sup_dots', 'email', 'b.{Zw}.c@example.com', NULL, '2026-01-05 09:00:00'),
              ('sup_telegram', 'telegram', '@ana{Zw}', NULL, '2026-01-05 09:00:00'),
              ('sup_linkedin', 'linkedin', 'https://www.linkedin.com/in/ana-sample', NULL, '2026-01-05 09:00:00');
            INSERT INTO contacts (public_id, custom_json, created_at, updated_at) VALUES
              ('cnt_marked', '{Empty}', '2026-01-01', '2026-01-01'),
              ('cnt_refused', '{Empty}', '2026-01-01', '2026-01-01'),
              ('cnt_archived', '{Empty}', '2026-01-01', '2026-01-01');
            UPDATE contacts SET archived_at = '2026-02-01' WHERE public_id = 'cnt_archived';
            INSERT INTO contact_channels (contact_id, channel, value, label, is_primary, data_json) VALUES
              (1, 'email', 'ana{Vs}@example.com', 'work', 1, '{Seen}'),
              (1, 'telegram', '@ana{Zw}', NULL, 1, NULL),
              (2, 'email', '{Zw}@example.com', NULL, 1, NULL),
              (3, 'email', 'ola{Zw}@example.com', NULL, 1, NULL);
            """);

        var report = Start(dir);

        Assert.Equal(
            new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["sup_marked"] = "ana@example.com|said stop",
                ["sup_edges"] = "ola@example.com|",
                ["sup_clean"] = "eva@example.com|",
                ["sup_letters"] = $"{Letters}@example.com|",
                ["sup_refused"] = $"{Zw}@example.com|",
                ["sup_dots"] = $"b.{Zw}.c@example.com|",
                ["sup_telegram"] = $"@ana{Zw}|",
                ["sup_linkedin"] = "https://www.linkedin.com/in/ana-sample|",
            },
            Rows(dir, "SELECT public_id, value || '|' || coalesce(reason, '') FROM suppressions"));
        Assert.Equal(
            new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["1"] = $"1|email|ana@example.com|work|1|{Seen}",
                ["2"] = $"1|telegram|@ana{Zw}||1|",
                ["3"] = $"2|email|{Zw}@example.com||1|",
                ["4"] = "3|email|ola@example.com||1|",
            },
            Rows(dir, Channels));
        Assert.Equal(0, Count(dir, "SELECT count(*) FROM journal"));
        Assert.Equal(new EmailKeyCounts(Entries: 2, Addresses: 2, Primaries: 0, LeftBeside: 0, Refused: 3, SharedKeys: 0), report.EmailKeys);
    }

    /// <summary>
    /// Entries of the register that come to share a key: one holds it, the one already equal to it, else the earliest, and
    /// the others are left as they stood, with their identifiers and reasons. Nothing is deleted, so no stop is lost:
    /// whichever entry holds the key covers the person.
    /// </summary>
    [Fact]
    [Critical(Family.S1, "entries that share a key keep one holding it")]
    public void Entries_that_share_a_key_leave_one_holding_it_and_the_others_as_they_stood()
    {
        using var dir = Stored(
            $"""
            INSERT INTO suppressions (public_id, channel, value, reason, created_at) VALUES
              ('sup_marked', 'email', 'ana{Zw}@example.com', 'said stop', '2026-01-05 09:00:00'),
              ('sup_clean_later', 'email', 'ana@example.com', 'asked again', '2026-02-05 09:00:00'),
              ('sup_ola_later', 'email', 'ola{Zw}@example.com', 'second', '2026-03-05 09:00:00'),
              ('sup_ola_first', 'email', 'ola{Wj}@example.com', 'first', '2026-01-05 09:00:00'),
              ('sup_tie_one', 'email', 'eva{Wj}@example.com', 'tie, written first', '2026-01-05 09:00:00'),
              ('sup_tie_two', 'email', 'eva{Zw}@example.com', 'tie, written second', '2026-01-05 09:00:00');
            """);

        var report = Start(dir);

        Assert.Equal(
            new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["sup_marked"] = $"ana{Zw}@example.com|said stop",
                ["sup_clean_later"] = "ana@example.com|asked again",
                ["sup_ola_later"] = $"ola{Zw}@example.com|second",
                ["sup_ola_first"] = "ola@example.com|first",
                ["sup_tie_one"] = "eva@example.com|tie, written first",
                ["sup_tie_two"] = $"eva{Zw}@example.com|tie, written second",
            },
            Rows(dir, "SELECT public_id, value || '|' || coalesce(reason, '') FROM suppressions"));
        Assert.Equal(new EmailKeyCounts(Entries: 2, Addresses: 0, Primaries: 0, LeftBeside: 3, Refused: 0, SharedKeys: 0), report.EmailKeys);
    }

    /// <summary>
    /// A contact's rows that come to share a key: the one already equal to it holds it, else the one the claim reads, the
    /// primary, then the lowest id, and the others are left as they stood, labels and data with them.
    /// </summary>
    [Fact]
    public void A_contact_s_rows_that_share_a_key_leave_one_holding_it_and_the_others_as_they_stood()
    {
        using var dir = Stored(
            $"""
            INSERT INTO contacts (public_id, custom_json, created_at, updated_at) VALUES
              ('cnt_primary', '{Empty}', '2026-01-01', '2026-01-01'),
              ('cnt_lowest', '{Empty}', '2026-01-01', '2026-01-01'),
              ('cnt_apart', '{Empty}', '2026-01-01', '2026-01-01');
            INSERT INTO contact_channels (contact_id, channel, value, label, is_primary) VALUES
              (1, 'email', 'ana{Wj}@example.com', 'work', 0),
              (1, 'email', 'ana{Zw}@example.com', 'home', 1),
              (2, 'email', 'ola{Zw}@example.com', 'first', 0),
              (2, 'email', 'ola{Wj}@example.com', 'second', 0),
              (3, 'email', 'eva{Zw}@example.com', 'one', 1),
              (3, 'email', 'eva.two{Zw}@example.com', 'two', 0);
            """);

        var report = Start(dir);

        Assert.Equal(
            new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["1"] = $"1|email|ana{Wj}@example.com|work|0|",
                ["2"] = "1|email|ana@example.com|home|1|",
                ["3"] = "2|email|ola@example.com|first|0|",
                ["4"] = $"2|email|ola{Wj}@example.com|second|0|",
                ["5"] = "3|email|eva@example.com|one|1|",
                ["6"] = "3|email|eva.two@example.com|two|0|",
            },
            Rows(dir, Channels));
        Assert.Equal(new EmailKeyCounts(Entries: 0, Addresses: 4, Primaries: 0, LeftBeside: 2, Refused: 0, SharedKeys: 0), report.EmailKeys);
    }

    /// <summary>
    /// The case the claim decides: the row it reads for a contact is left beside another that already holds the key. The
    /// claim asks the register about the row it reads, so the primary moves to the holder, demoted and then promoted, never
    /// two at once, and the row left keeps its value, label and data. Where the contact had no primary, the claim read the
    /// lowest id, so the holder is made the primary. A primary the rule refuses holds no key, so it stays where it is.
    /// </summary>
    [Fact]
    [Critical(Family.S1, "the claim reads the row that holds the key")]
    public void The_primary_moves_to_the_row_holding_the_key_so_the_claim_reads_the_key()
    {
        using var dir = Stored(
            $"""
            INSERT INTO contacts (public_id, custom_json, created_at, updated_at) VALUES
              ('cnt_moved', '{Empty}', '2026-01-01', '2026-01-01'),
              ('cnt_none', '{Empty}', '2026-01-01', '2026-01-01'),
              ('cnt_other', '{Empty}', '2026-01-01', '2026-01-01'),
              ('cnt_refused', '{Empty}', '2026-01-01', '2026-01-01');
            INSERT INTO contact_channels (contact_id, channel, value, label, is_primary, data_json) VALUES
              (1, 'email', 'ana{Zw}@example.com', 'old', 1, '{Seen}'),
              (1, 'email', 'ana@example.com', 'key', 0, NULL),
              (2, 'email', 'ola{Zw}@example.com', 'lowest', 0, NULL),
              (2, 'email', 'ola@example.com', 'key', 0, NULL),
              (3, 'email', 'eva@example.com', 'read', 1, NULL),
              (3, 'email', 'eva.two{Zw}@example.com', 'marked', 0, NULL),
              (3, 'email', 'eva.two@example.com', 'key', 0, NULL),
              (4, 'email', '{Zw}@example.com', 'refused', 1, NULL),
              (4, 'email', 'ida{Zw}@example.com', 'marked', 0, NULL),
              (4, 'email', 'ida@example.com', 'key', 0, NULL);
            """);

        var report = Start(dir);

        Assert.Equal(
            new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["1"] = $"1|email|ana{Zw}@example.com|old|0|{Seen}",
                ["2"] = "1|email|ana@example.com|key|1|",
                ["3"] = $"2|email|ola{Zw}@example.com|lowest|0|",
                ["4"] = "2|email|ola@example.com|key|1|",
                ["5"] = "3|email|eva@example.com|read|1|",
                ["6"] = $"3|email|eva.two{Zw}@example.com|marked|0|",
                ["7"] = "3|email|eva.two@example.com|key|0|",
                ["8"] = $"4|email|{Zw}@example.com|refused|1|",
                ["9"] = $"4|email|ida{Zw}@example.com|marked|0|",
                ["10"] = "4|email|ida@example.com|key|0|",
            },
            Rows(dir, Channels));
        Assert.Equal(new EmailKeyCounts(Entries: 0, Addresses: 0, Primaries: 2, LeftBeside: 4, Refused: 1, SharedKeys: 0), report.EmailKeys);
    }

    /// <summary>
    /// Two contacts holding one address, one of them with a mark, both take its key: contacts are not merged here, a stop
    /// covers both, and a listing by the address shows both, so a person can find the pair.
    /// </summary>
    [Fact]
    public async Task Two_contacts_holding_one_address_both_take_its_key_and_are_found_and_stopped_by_it()
    {
        using var dir = Stored(
            $"""
            INSERT INTO contacts (public_id, custom_json, created_at, updated_at) VALUES
              ('cnt_marked', '{Empty}', '2026-01-01', '2026-01-01'),
              ('cnt_clean', '{Empty}', '2026-01-01', '2026-01-01'),
              ('cnt_other', '{Empty}', '2026-01-01', '2026-01-01');
            INSERT INTO contact_channels (contact_id, channel, value, is_primary) VALUES
              (1, 'email', 'ana{Zw}@example.com', 1),
              (2, 'email', 'ana@example.com', 1),
              (3, 'email', 'ola{Zw}@example.com', 1);
            INSERT INTO suppressions (public_id, channel, value, reason, created_at) VALUES
              ('sup_marked', 'email', 'ana{Wj}@example.com', 'said stop', '2026-01-05 09:00:00');
            """);

        var report = Start(dir);

        Assert.Equal(new EmailKeyCounts(Entries: 1, Addresses: 2, Primaries: 0, LeftBeside: 0, Refused: 0, SharedKeys: 1), report.EmailKeys);
        await using var db = Open(dir);
        var listed = await Contacts(db).ListAsync(new ContactListRequest("email", "ana@example.com", null, null, null), Ct);
        Assert.Equal(["cnt_clean", "cnt_marked"], listed.Items.Select(contact => contact.Id).Order(StringComparer.Ordinal));
        Assert.Equal(["cnt_clean", "cnt_marked"], await StoppedAsync(db));
    }

    /// <summary>
    /// The claim's one question, asked after the start for every contact: is the value it is reached at on the register? It
    /// is, for every contact whose stop was recorded under any spelling of its address, or under exactly the text the rule
    /// refuses; and for the contact whose claimed row was left beside the key, because the primary moved to it.
    /// </summary>
    [Fact]
    [Critical(Family.S1, "the register holds after the start")]
    public async Task After_the_start_the_register_refuses_every_contact_whose_stop_names_its_address()
    {
        using var dir = Stored(
            $"""
            INSERT INTO contacts (public_id, custom_json, created_at, updated_at) VALUES
              ('cnt_both_marked', '{Empty}', '2026-01-01', '2026-01-01'),
              ('cnt_marked', '{Empty}', '2026-01-01', '2026-01-01'),
              ('cnt_entry_marked', '{Empty}', '2026-01-01', '2026-01-01'),
              ('cnt_other_mark', '{Empty}', '2026-01-01', '2026-01-01'),
              ('cnt_moved', '{Empty}', '2026-01-01', '2026-01-01'),
              ('cnt_refused', '{Empty}', '2026-01-01', '2026-01-01');
            INSERT INTO contact_channels (contact_id, channel, value, is_primary) VALUES
              (1, 'email', 'one{Zw}@example.com', 1),
              (2, 'email', 'two{Zw}@example.com', 1),
              (3, 'email', 'three@example.com', 1),
              (4, 'email', 'four{Zw}@example.com', 1),
              (5, 'email', 'five{Zw}@example.com', 1),
              (5, 'email', 'five@example.com', 0),
              (6, 'email', '{Zw}@example.com', 1);
            INSERT INTO suppressions (public_id, channel, value, reason, created_at) VALUES
              ('sup_one', 'email', 'one{Zw}@example.com', NULL, '2026-01-05 09:00:00'),
              ('sup_two', 'email', 'two@example.com', NULL, '2026-01-05 09:00:00'),
              ('sup_three', 'email', 'three{Zw}@example.com', NULL, '2026-01-05 09:00:00'),
              ('sup_four', 'email', 'four{Wj}@example.com', NULL, '2026-01-05 09:00:00'),
              ('sup_five', 'email', 'five{Zw}@example.com', NULL, '2026-01-05 09:00:00'),
              ('sup_refused', 'email', '{Zw}@example.com', NULL, '2026-01-05 09:00:00');
            """);

        Start(dir);

        await using var db = Open(dir);
        Assert.Equal(["cnt_both_marked", "cnt_entry_marked", "cnt_marked", "cnt_moved", "cnt_other_mark", "cnt_refused"], await StoppedAsync(db));
    }

    /// <summary>
    /// The writing is the rule, and not a second one: a stored address with any character of Unicode in it stands after the
    /// start as the rule keys it, or exactly as it stood where the rule refuses it or changes nothing. So the pattern that
    /// spares the rule the addresses it changes nothing in passes over none that it does.
    /// </summary>
    [Fact]
    public void Whatever_character_a_stored_address_holds_it_stands_after_the_start_as_the_rule_keys_it()
    {
        // One of each kind of character, and every one the rule takes out: the rest of a kind is read no differently.
        var characters = Enumerable.Range(1, 0x10FFFE).Where(Rune.IsValid).Select(value => new Rune(value))
            .Where(rune => rune.Value < 0x3000 || Jason.Contracts.HiddenText.IsAllOf(rune.ToString()) || rune.Value is 0x4E2D or 0xAC00 or 0x1F680)
            .Where(rune => Rune.GetUnicodeCategory(rune) != UnicodeCategory.OtherNotAssigned)
            .ToList();
        using var dir = Stored(string.Empty);
        using (var connection = Connect(dir))
        using (var transaction = connection.BeginTransaction())
        {
            foreach (var rune in characters)
            {
                using var insert = connection.CreateCommand();
                insert.Transaction = transaction;
                insert.CommandText = "INSERT INTO suppressions (public_id, channel, value, created_at) VALUES ($id, 'email', $value, '2026-01-05 09:00:00')";
                insert.Parameters.AddWithValue("$id", "sup_" + rune.Value.ToString("X6", CultureInfo.InvariantCulture));
                insert.Parameters.AddWithValue("$value", With(rune));
                insert.ExecuteNonQuery();
            }

            transaction.Commit();
        }

        var report = Start(dir);

        var stands = Rows(dir, "SELECT public_id, value FROM suppressions");
        var wrong = characters
            .Where(rune => stands["sup_" + rune.Value.ToString("X6", CultureInfo.InvariantCulture)] != (ChannelRules.KeyOfStored(ChannelRules.Email, With(rune)) ?? With(rune)))
            .Select(rune => $"U+{rune.Value:X4}")
            .ToList();
        Assert.True(wrong.Count == 0, $"{wrong.Count} address(es) do not stand as the rule keys them, with: {string.Join(' ', wrong.Take(20))}");
        Assert.True(characters.Count > 5000 && report.EmailKeys!.Entries > 400, $"The start proves little: {characters.Count} characters, {report.EmailKeys?.Entries} entries keyed.");

        // Its number before the at sign, so no two of these addresses are one once the character is gone.
        static string With(Rune rune) => string.Create(CultureInfo.InvariantCulture, $"b{rune}x{rune.Value}@example.com");
    }

    /// <summary>
    /// The second start finds nothing: it writes nothing, takes no copy and says nothing, beside entries left as they stood
    /// and texts the rule refuses, which the next start reads again.
    /// </summary>
    [Fact]
    [Critical(Family.S1, "a second start has nothing to do")]
    public void A_second_start_writes_nothing_takes_no_copy_and_says_nothing()
    {
        using var dir = Stored(EveryCase);
        var first = Start(dir);
        var stood = Everything(dir);
        var copies = Copies(dir);

        var second = Start(dir);

        Assert.NotNull(first.EmailKeys);
        Assert.Null(second.EmailKeys);
        Assert.Null(second.EmailKeysCopy);
        Assert.Equal(stood, Everything(dir));
        Assert.Equal(copies, Copies(dir));
    }

    /// <summary>
    /// The first start that has something to write takes a copy of the database first, by the routine a migration takes one
    /// by: it holds the addresses as they stood. It is not named as a migration's is, which an update that is taken back
    /// looks for by that name to tell whether the version before can start on the database: it can, here. An installation
    /// with nothing to write, and one this start made, takes none.
    /// </summary>
    [Fact]
    [Critical(Family.P2, "a copy precedes the keys, and an update's rollback does not take it for a migration's")]
    public void The_start_that_writes_takes_a_copy_first_under_a_name_that_is_no_migration_s()
    {
        using var dir = Stored(EveryCase);
        var before = Everything(dir);

        var report = Start(dir);

        var copy = Assert.Single(Copies(dir));
        Assert.Equal(copy, report.EmailKeysCopy);
        Assert.Matches("^jason-[0-9]{8}T[0-9]{6}Z-email-keys[.]db$", Path.GetFileName(copy));
        Assert.Empty(Directory.GetFiles(dir.Paths.BackupsDirectory, "jason-*-before-*.db"));
        Assert.Null(report.BackupFile);
        Assert.Empty(report.NewlyApplied);
        Assert.NotEqual(before, Everything(dir));
        Assert.Equal(before, Everything(copy));

        using var clean = Stored("INSERT INTO suppressions (public_id, channel, value, created_at) VALUES ('sup_a', 'email', 'ana@example.com', '2026-01-05 09:00:00');");
        Assert.Null(Start(clean).EmailKeys);
        using var made = new TempDataDir();
        Assert.Null(Start(made).EmailKeys);
        Assert.False(Directory.Exists(clean.Paths.BackupsDirectory) || Directory.Exists(made.Paths.BackupsDirectory), "A start with nothing to write took a copy.");
    }

    /// <summary>
    /// A person goes back to the version before: it starts on this database, since nothing here is a migration, stores
    /// addresses with their marks again, and is updated once more. That start keys what is new and leaves the rest, under a
    /// copy of its own that takes the older one's place, and that of a journal a start ended part way through its copy left
    /// beside it; a migration's copy is not touched.
    /// </summary>
    [Fact]
    [Critical(Family.S1, "what the earlier version stored after going back is keyed at the next update")]
    public async Task What_the_version_before_stored_after_going_back_is_keyed_at_the_next_start()
    {
        using var dir = Stored(EveryCase);
        var first = Start(dir);
        var migrated = Path.Combine(dir.Paths.BackupsDirectory, "jason-20260101T000000Z-before-20260101000000_Old.db");
        File.WriteAllText(migrated, "a migration's copy");
        var older = Path.Combine(dir.Paths.BackupsDirectory, "jason-20260102T000000Z-email-keys.db");
        File.Move(first.EmailKeysCopy!, older);
        File.WriteAllText(older + "-journal", "a journal");
        Execute(
            dir,
            $"""
            INSERT INTO suppressions (public_id, channel, value, reason, created_at) VALUES
              ('sup_new', 'email', 'new{Zw}@example.com', 'said stop', '2026-12-05 09:00:00'),
              ('sup_again', 'email', 'one{Zw}@example.com', 'said stop again', '2026-12-05 09:00:00');
            INSERT INTO contacts (id, public_id, custom_json, created_at, updated_at) VALUES (90, 'cnt_new', '{Empty}', '2026-12-05', '2026-12-05'), (91, 'cnt_again', '{Empty}', '2026-12-05', '2026-12-05');
            INSERT INTO contact_channels (contact_id, channel, value, is_primary) VALUES (90, 'email', 'new{Zw}@example.com', 1), (91, 'email', 'one{Zw}@example.com', 1);
            """);

        var again = Start(dir);

        Assert.Equal(new EmailKeyCounts(Entries: 1, Addresses: 2, Primaries: 0, LeftBeside: 3, Refused: 2, SharedKeys: 0), again.EmailKeys);
        await using var db = Open(dir);
        var stopped = await StoppedAsync(db);
        Assert.Contains("cnt_new", stopped);
        Assert.Contains("cnt_again", stopped);
        Assert.Equal(new[] { migrated, again.EmailKeysCopy! }.Order(StringComparer.Ordinal), Copies(dir));
    }

    /// <summary>
    /// A write that fails part way leaves the database exactly as it was, whichever table it had reached, and the start is
    /// refused: a runtime that ran on one table keyed and the other not would write to somebody who said stop. The copy is
    /// taken away again, since a start that is tried over and over would leave one of the whole database each time. Once the
    /// cause is gone the next start keys everything.
    /// </summary>
    [Theory]
    [InlineData("suppressions", "value", "new.public_id = 'sup_last'")]
    [InlineData("contact_channels", "value", "new.contact_id = 3")]
    [InlineData("contact_channels", "is_primary", "new.is_primary = 1")]
    [Critical(Family.S1, "a failure in the middle changes nothing and starts nothing")]
    public void A_write_that_fails_part_way_changes_nothing_and_refuses_the_start(string table, string column, string when)
    {
        using var dir = Stored(EveryCase);
        Execute(dir, $"CREATE TRIGGER stop_here BEFORE UPDATE OF {column} ON {table} WHEN {when} BEGIN SELECT RAISE(ABORT, 'stopped where the test stops it'); END;");
        var before = Everything(dir);

        var failed = Assert.Throws<EmailKeysFailedException>(() => Start(dir));

        Assert.Equal(before, Everything(dir));
        Assert.Empty(Copies(dir));
        foreach (var said in new[] { "The runtime did not start", "stopped where the test stops it", "Nothing was changed", "still runs on it", "Start the runtime again" })
        {
            Assert.True(failed.Message.Contains(said, StringComparison.Ordinal), $"The refusal does not say '{said}': {failed.Message}");
        }

        Assert.DoesNotContain("example.com", failed.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(dir.Paths.BackupsDirectory, failed.Message, StringComparison.Ordinal);

        Execute(dir, "DROP TRIGGER stop_here");
        Assert.NotNull(Start(dir).EmailKeys);
        Assert.NotEqual(before, Everything(dir));
    }

    /// <summary>
    /// A row that is no longer as it was read is written over by nobody: the write fails whole, and the database stands as
    /// the other writer left it. A key given to a text that was not read could be another person's.
    /// </summary>
    [Theory]
    [InlineData("UPDATE suppressions SET value = 'else@example.com' WHERE public_id = 'sup_last'")]
    [InlineData("UPDATE contact_channels SET value = 'else@example.com' WHERE contact_id = 3")]
    [InlineData("UPDATE contact_channels SET is_primary = 0 WHERE contact_id = 2")]
    [InlineData("DELETE FROM suppressions WHERE public_id = 'sup_last'")]
    public void A_row_changed_between_the_read_and_the_write_fails_the_whole(string change)
    {
        using var dir = Stored(EveryCase);
        using var db = Open(dir);
        var keys = StoredEmailKeys.Read(db);
        Execute(dir, change);
        var before = Everything(dir);

        var failed = Assert.Throws<InvalidOperationException>(() => keys.Write(db));

        Assert.Equal(before, Everything(dir));
        Assert.Contains("was no longer as it was read", failed.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("example.com", failed.Message, StringComparison.Ordinal);
    }

    /// <summary>
    /// A copy that fails part way, for want of room say, leaves nothing in the folder: neither half a database under the name
    /// of a copy nor the journal SQLite kept beside it. The refusal says that it was the copy, and into which folder. Once
    /// there is room the next start does it all.
    /// </summary>
    [Fact]
    public void A_copy_that_fails_part_way_leaves_nothing_and_the_refusal_names_its_folder()
    {
        using var dir = Stored(EveryCase);
        var before = Everything(dir);
        var stopped = new DatabaseMigrator(dir.Paths)
        {
            CopyInto = (source, destination) =>
            {
                source.BackupDatabase(destination);
                File.WriteAllText(destination.DataSource + "-journal", "what a copy cut short leaves beside it");
                throw new IOException("no room is left");
            },
        };

        var failed = Assert.Throws<EmailKeysFailedException>(() => stopped.Migrate());

        Assert.Empty(Copies(dir));
        Assert.Equal(before, Everything(dir));
        foreach (var said in new[] { "The runtime did not start", dir.Paths.BackupsDirectory, "no room is left", "Nothing was changed", "Start the runtime again" })
        {
            Assert.True(failed.Message.Contains(said, StringComparison.Ordinal), $"The refusal does not say '{said}': {failed.Message}");
        }

        Assert.NotNull(Start(dir).EmailKeys);
        Assert.Single(Copies(dir));
    }

    /// <summary>
    /// A copy that cannot be taken stops the step before it writes: the start is refused the same way, naming the folder,
    /// and the database is as it was.
    /// </summary>
    [Fact]
    public void A_copy_that_cannot_be_taken_refuses_the_start_before_anything_is_written()
    {
        using var dir = Stored(EveryCase);
        File.WriteAllText(dir.Paths.BackupsDirectory, "a file where the folder of copies goes");
        var before = Everything(dir);

        var failed = Assert.Throws<EmailKeysFailedException>(() => Start(dir));

        Assert.Contains(dir.Paths.BackupsDirectory, failed.Message, StringComparison.Ordinal);
        Assert.Equal(before, Everything(dir));
    }

    /// <summary>
    /// A start that migrates keys the addresses under the copy it took before it migrated, and takes no second one. Where
    /// the keys fail, that copy is put back, the migrations with it, so the version that ran before still starts on the
    /// database; and the refusal says so.
    /// </summary>
    [Fact]
    [Critical(Family.P2, BrokenUntouched.Migration)]
    public async Task A_start_that_migrates_keys_under_the_migration_s_copy_and_a_failure_puts_both_back()
    {
        using var dir = await OneMigrationBehindAsync();
        Execute(dir, "CREATE TRIGGER stop_here BEFORE UPDATE OF value ON contact_channels BEGIN SELECT RAISE(ABORT, 'stopped where the test stops it'); END;");
        var before = Everything(dir);
        var history = Count(dir, "SELECT count(*) FROM __EFMigrationsHistory");

        var failed = Assert.Throws<MigrationFailedException>(() => Start(dir));

        Assert.True(failed.Restored, failed.Message);
        Assert.Equal(StoredEmailKeys.Step, failed.Migration);
        Assert.Contains("still runs on it", failed.Message, StringComparison.Ordinal);
        Assert.Equal(before, Everything(dir));
        Assert.Equal(history, Count(dir, "SELECT count(*) FROM __EFMigrationsHistory"));

        Execute(dir, "DROP TRIGGER stop_here");
        var report = Start(dir);
        Assert.Single(report.NewlyApplied);
        Assert.NotNull(report.EmailKeys);
        Assert.Null(report.EmailKeysCopy);
        Assert.Empty(Directory.GetFiles(dir.Paths.BackupsDirectory, "*email-keys*"));
        Assert.Contains("ana{0}", Everything(report.BackupFile!), StringComparison.Ordinal);
    }

    /// <summary>
    /// The step runs at every start, so on an installation of any size its reads go through an index: no step of any plan
    /// scans a table, and each write finds its row by identifier.
    /// </summary>
    [Fact]
    public void Every_statement_reads_through_an_index()
    {
        using var dir = Stored(string.Empty);
        using var connection = Connect(dir);
        string[] statements =
        [
            StoredEmailKeys.EntriesQuery, StoredEmailKeys.AddressesQuery, StoredEmailKeys.EntryOfKeyQuery, StoredEmailKeys.ContactsOfKeyQuery,
            StoredEmailKeys.Demote, StoredEmailKeys.Promote, StoredEmailKeys.KeyEntry, StoredEmailKeys.KeyAddress,
        ];
        foreach (var statement in statements)
        {
            using var command = connection.CreateCommand();
            command.CommandText = "EXPLAIN QUERY PLAN " + statement;
            foreach (var parameter in Parameters().Matches(statement).Select(match => match.Value).Distinct())
            {
                command.Parameters.AddWithValue(parameter, 1);
            }

            using var reader = command.ExecuteReader();
            var plan = new List<string>();
            while (reader.Read())
            {
                plan.Add(reader.GetString(3));
            }

            Assert.True(plan.Exists(step => step.StartsWith("SEARCH", StringComparison.Ordinal)), $"'{statement}' searches nothing: {string.Join("; ", plan)}");
            Assert.False(plan.Exists(step => step.StartsWith("SCAN", StringComparison.Ordinal) || step.Contains("AUTOMATIC", StringComparison.Ordinal)), $"'{statement}' scans: {string.Join("; ", plan)}");
        }
    }

    /// <summary>
    /// No trigger stands on either table, so what the step writes changes nothing beside it. A trigger added to one of them
    /// turns this red, for whoever adds it to read the step first.
    /// </summary>
    [Fact]
    public void No_trigger_stands_on_the_tables_the_step_writes()
    {
        using var dir = Stored(string.Empty);

        Assert.Empty(Rows(dir, "SELECT name, tbl_name FROM sqlite_master WHERE type = 'trigger' AND tbl_name IN ('suppressions', 'contact_channels')"));
    }

    private const string Empty = "{}";

    private const string Seen = """{"seen":1}""";

    private const string Channels =
        "SELECT id, contact_id || '|' || channel || '|' || value || '|' || coalesce(label, '') || '|' || is_primary || '|' || coalesce(data_json, '') FROM contact_channels";

    /// <summary>Entries and addresses of every kind the step tells apart: marked alone, beside their key, refused, and a primary to move.</summary>
    private static readonly string EveryCase =
        $"""
        INSERT INTO suppressions (public_id, channel, value, reason, created_at) VALUES
          ('sup_one', 'email', 'one{Zw}@example.com', 'said stop', '2026-01-05 09:00:00'),
          ('sup_beside', 'email', 'two{Zw}@example.com', 'said stop', '2026-01-05 09:00:00'),
          ('sup_key', 'email', 'two@example.com', 'said stop', '2026-01-06 09:00:00'),
          ('sup_refused', 'email', '{Zw}@example.com', 'said stop', '2026-01-05 09:00:00'),
          ('sup_last', 'email', 'zoe{Zw}@example.com', 'said stop', '2026-01-07 09:00:00');
        INSERT INTO contacts (public_id, custom_json, created_at, updated_at) VALUES
          ('cnt_ana', '{Empty}', '2026-01-01', '2026-01-01'),
          ('cnt_moved', '{Empty}', '2026-01-01', '2026-01-01'),
          ('cnt_last', '{Empty}', '2026-01-01', '2026-01-01'),
          ('cnt_refused', '{Empty}', '2026-01-01', '2026-01-01');
        INSERT INTO contact_channels (contact_id, channel, value, label, is_primary) VALUES
          (1, 'email', 'ana{Zw}@example.com', NULL, 1),
          (2, 'email', 'two{Zw}@example.com', 'old', 1),
          (2, 'email', 'two@example.com', 'key', 0),
          (3, 'email', 'zoe{Zw}@example.com', NULL, 1),
          (4, 'email', '{Zw}@example.com', NULL, 1);
        """;

    /// <summary>A parameter as a statement names it.</summary>
    [GeneratedRegex("[$][a-z]+")]
    private static partial Regex Parameters();

    /// <summary>A database at this version's schema with rows an earlier version of the rule stored.</summary>
    private static TempDataDir Stored(string sql)
    {
        var dir = new TempDataDir();
        Assert.Null(Start(dir).EmailKeys);
        if (sql.Length > 0)
        {
            Execute(dir, sql);
        }

        return dir;
    }

    /// <summary>The same rows in a database one migration short of this version, as a version before that migration left it.</summary>
    private static async Task<TempDataDir> OneMigrationBehindAsync()
    {
        var dir = new TempDataDir();
        Directory.CreateDirectory(dir.Paths.StateDirectory);
        await using (var db = Open(dir))
        {
            await db.GetService<IMigrator>().MigrateAsync(db.Database.GetMigrations().Reverse().Skip(1).First(), Ct);
        }

        Execute(dir, EveryCase);
        return dir;
    }

    private static MigrationReport Start(TempDataDir dir) => new DatabaseMigrator(dir.Paths).Migrate();

    private static JasonDbContext Open(TempDataDir dir) => new(JasonDbContext.CreateOptions(dir.Paths.DatabaseFile));

    /// <summary>The contacts the register refuses, asked as the claim asks: about the value each is reached at.</summary>
    private static async Task<IReadOnlyList<string>> StoppedAsync(JasonDbContext db)
    {
        var clock = new FixedClock(new DateTimeOffset(2026, 12, 23, 12, 0, 0, TimeSpan.Zero));
        var register = new SuppressionService(db, new JournalWriter(clock), clock);
        var stopped = new List<string>();
        foreach (var contact in await db.Contacts.Include(person => person.Channels).ToListAsync(Ct))
        {
            if (await register.IsSuppressedAsync(db, ChannelRules.Email, CanonicalInput.Reachable(contact, ChannelRules.Email)!.Value, Ct))
            {
                stopped.Add(contact.PublicId);
            }
        }

        return [.. stopped.Order(StringComparer.Ordinal)];
    }

    private static ContactService Contacts(JasonDbContext db)
    {
        var clock = new FixedClock(new DateTimeOffset(2026, 12, 23, 12, 0, 0, TimeSpan.Zero));
        return new ContactService(db, new JournalWriter(clock), clock, TestCanceller.New(clock));
    }

    private static List<string> Copies(TempDataDir dir) =>
        Directory.Exists(dir.Paths.BackupsDirectory) ? [.. Directory.GetFiles(dir.Paths.BackupsDirectory).Order(StringComparer.Ordinal)] : [];

    /// <summary>Every row of both tables, whole, with each mark written as {0}, so a failure's text shows it.</summary>
    private static string Everything(TempDataDir dir)
    {
        using var connection = Connect(dir);
        return Everything(connection);
    }

    private static string Everything(string file)
    {
        using var connection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = file, Pooling = false }.ToString());
        connection.Open();
        return Everything(connection);
    }

    private static string Everything(SqliteConnection connection)
    {
        var text = new StringBuilder();
        foreach (var table in new[] { "suppressions", "contact_channels" })
        {
            using var command = connection.CreateCommand();
            command.CommandText = $"SELECT * FROM {table} ORDER BY id";
            using var reader = command.ExecuteReader();
            while (reader.Read())
            {
                text.Append(table);
                for (var column = 0; column < reader.FieldCount; column++)
                {
                    text.Append('|').Append(Convert.ToString(reader.GetValue(column), CultureInfo.InvariantCulture));
                }

                text.AppendLine();
            }
        }

        return text.ToString().Replace(Zw, "{0}", StringComparison.Ordinal);
    }

    private static SqliteConnection Connect(TempDataDir dir)
    {
        var connection = new SqliteConnection(JasonDbContext.ConnectionString(dir.Paths.DatabaseFile));
        connection.Open();
        return connection;
    }

    private static void Execute(TempDataDir dir, string sql)
    {
        using var connection = Connect(dir);
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.ExecuteNonQuery();
    }

    /// <summary>The first column of every row as the key, the second as the value.</summary>
    private static Dictionary<string, string> Rows(TempDataDir dir, string sql)
    {
        using var connection = Connect(dir);
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        using var reader = command.ExecuteReader();
        var rows = new Dictionary<string, string>(StringComparer.Ordinal);
        while (reader.Read())
        {
            rows[Convert.ToString(reader.GetValue(0), CultureInfo.InvariantCulture)!] = reader.GetString(1);
        }

        return rows;
    }

    private static long Count(TempDataDir dir, string sql)
    {
        using var connection = Connect(dir);
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        return (long)command.ExecuteScalar()!;
    }
}
