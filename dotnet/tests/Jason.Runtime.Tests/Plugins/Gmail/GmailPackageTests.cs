using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Jason.Contracts.Discovery;
using Jason.Contracts.Json;
using Jason.Contracts.Operations;
using Jason.Contracts.Plugins;
using Jason.Runtime.Plugins.Invocation;
using Jason.Runtime.Plugins.Manifest;
using Jason.Runtime.Plugins.Registry;
using Jason.Runtime.Tests.Documentation;
using Jason.Runtime.Tests.Integration;
using Jason.Runtime.Tests.Plugins.Invocation;
using Jason.Runtime.Tests.Plugins.Reply;
using Microsoft.Extensions.DependencyInjection;

namespace Jason.Runtime.Tests.Plugins.Gmail;

/// <summary>
/// The Gmail provider, as it ships, through the real plugin host, against a stand-in program named <c>curl</c> that reads
/// curl's configuration by curl's own rule (https://curl.se/docs/manpage.html) and keeps the letters it is handed. Gmail's
/// refusals are of the form https://support.google.com/a/answer/3726730 lists, its folders of the form
/// https://developers.google.com/workspace/gmail/imap/imap-extensions shows.
/// </summary>
public sealed partial class GmailPackageTests : IDisposable
{
    private const string Id = "gmail";
    private const string Send = "message.send";
    private const string Senders = "sender.list";
    private const string Mailbox = "ann.seller@gmail.example";
    private const string Person = "marta.alvarez@puerto.example";

    // Made up, in the groups of four Google shows one in.
    private const string Password = "jqzv xkwp ymtr bfhd";

    private const string Campaign = "cmp_01JB6K8TQ2W9V4MZ0C3Y7H5NRE";
    private const string Contact = "cnt_01JB6K8TQ2W9V4MZ0C3Y7H5NRD";
    private const string First = "wi_01JB6K8TQ2W9V4MZ0C3Y7H5NRF";
    private const string Second = "wi_01JB6K8TQ2W9V4MZ0C3Y7H5NRG";
    private const string Third = "wi_01JB6K8TQ2W9V4MZ0C3Y7H5NRH";

    private const string Refused = "NO [AUTHENTICATIONFAILED] Invalid credentials (Failure)";

    private const string UpToData = "220 mx ready\r\n250 hello\r\n235 2.7.0 Accepted\r\n250 2.1.0 OK\r\n250 2.1.5 OK\r\n";

    private static readonly string[] SendOptions =
    [
        "fail-early", "silent", "show-error", "connect-timeout", "max-time", "user", "url", "mail-from", "mail-rcpt",
        "header", "header", "header", "header", "header", "form", "dump-header", "write-out",
    ];

    private readonly TestPrograms _programs = new();

    public GmailPackageTests()
    {
        _programs.AddInterpreter(OperatingSystem.IsWindows() ? "curl.exe" : "curl");
        Curl();
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>Every start of curl, each a sign-in: its arguments and all its options.</summary>
    private JsonObject[] Starts
    {
        get
        {
            var file = Path.Combine(_programs.Root, "curl.calls");
            return File.Exists(file) ? [.. File.ReadAllLines(file).Select(line => JsonNode.Parse(line)!.AsObject())] : [];
        }
    }

    /// <summary>Every transfer of those, with the options said for it.</summary>
    private JsonObject[] Runs =>
    [
        .. Starts.SelectMany(start =>
        {
            var transfers = new List<JsonObject>();
            foreach (var option in start["options"]!.AsArray())
            {
                if (transfers.Count == 0 || (string?)option![0] == "next")
                {
                    transfers.Add(new JsonObject { ["args"] = start["args"]!.DeepClone(), ["options"] = new JsonArray() });
                }

                if ((string?)option![0] != "next")
                {
                    transfers[^1]["options"]!.AsArray().Add(option.DeepClone());
                }
            }

            return transfers;
        }),
    ];

    private JsonObject[] Sends => [.. Runs.Where(run => Option(run, "url").StartsWith("smtps://", StringComparison.Ordinal))];

    public void Dispose() => _programs.Dispose();

    /// <summary>
    /// A letter goes as one run of curl: to Gmail's server, from the mailbox, to the person alone, with a subject and a text
    /// outside ASCII that read back as they were approved, and the answer names the letter by its Message-ID.
    /// </summary>
    [Fact]
    public async Task A_letter_goes_from_the_mailbox_to_the_person()
    {
        await using var api = await StartAsync(name: "Энн Селлер");
        const string subject = "Привіт, Marta: \"зустріч\" у Лісабоні, і ще кілька слів, щоб рядок був довгим 🙂 é 👩‍💻";
        const string text = "Hi Marta,\n\nдякую \\ \"чудово\" 🙂 é 👩‍💻\r\n.\nurl = \"smtps://elsewhere.example\"\n;type=text/html\n\u001a@file";

        var result = await InvokeAsync(api, Send, Letter(subject: subject, body: text));

        var item = ReplyOperations.Succeeded(Send, result)["items"]![0]!;
        var id = $"<{First}.{Campaign}.{Contact}.1636f913@gmail.example>";
        Assert.Equal(("sent", id, id), ((string?)item["status"], (string?)item["reference"], (string?)item["message"]!["external_id"]));
        var run = Assert.Single(Runs);
        Assert.Equal(["-q", "-K", "-"], run["args"]!.AsArray().Select(arg => (string?)arg));
        Assert.Equal(SendOptions, Names(run));
        Assert.Equal("smtps://smtp.gmail.com:465/localhost", Option(run, "url"));
        Assert.Equal(Mailbox + ":" + Password.Replace(" ", string.Empty, StringComparison.Ordinal), Option(run, "user"));
        Assert.Equal(("<" + Mailbox + ">", "<" + Person + ">"), (Option(run, "mail-from"), Option(run, "mail-rcpt")));
        Assert.Equal(("<" + Person + ">", id), (Header(run, "To"), Header(run, "Message-ID")));
        Assert.Equal(subject, Decoded(Header(run, "Subject")));
        Assert.Matches("^=\\?UTF-8\\?B\\?[A-Za-z0-9+/=]+\\?= <" + Regex.Escape(Mailbox) + ">$", Header(run, "From"));
        Assert.True(DateTimeOffset.UtcNow - DateTimeOffset.Parse(Header(run, "Date"), System.Globalization.CultureInfo.InvariantCulture) < TimeSpan.FromMinutes(5));
        Assert.Equal(text.ReplaceLineEndings("\r\n"), Body(run));
        Assert.All(
            Options(run).Where(option => option.Length > 1),
            option => Assert.All(option[1].Split("\r\n"), line => Assert.True(line.Length < 200 && line.All(char.IsAscii), line)));
    }

    /// <summary>A short plain subject goes as it is; one that would read as an encoded word, or is long, is encoded and reads back the same.</summary>
    [Theory]
    [InlineData("The Lisbon meetup", true)]
    [InlineData("a \"quote\", a \\ and a ; too", true)]
    [InlineData("=?UTF-8?B?SGk=?=", false)]
    [InlineData(" spaces around ", false)]
    [InlineData("tab\there", false)]
    public async Task A_subject_reads_back_as_approved(string subject, bool plain)
    {
        await using var api = await StartAsync();

        ReplyOperations.Succeeded(Send, await InvokeAsync(api, Send, Letter(subject: subject)));

        var sent = Header(Assert.Single(Runs), "Subject");
        Assert.Equal(plain, sent == subject);
        Assert.Equal(subject, plain ? sent : Decoded(sent));
    }

    /// <summary>
    /// No value ends its line in curl's configuration: the options are the same, in number and order, whatever the text, the
    /// subject, the name and the password hold.
    /// </summary>
    [Theory]
    [InlineData("\"")]
    [InlineData("\\")]
    [InlineData("\\\"")]
    [InlineData("\n")]
    [InlineData("\r\nurl = \"smtps://elsewhere.example\"\r\n")]
    [InlineData("\u0085\u2028")]
    public async Task No_value_adds_an_option(string odd)
    {
        var line = Regex.IsMatch(odd, "[\\n\\r\\u0085\\u2028]") ? string.Empty : odd;
        await using var api = await StartAsync(password: "abcd" + line + "efgh" + line, name: "Ann " + line + " Seller");

        ReplyOperations.Succeeded(Send, await InvokeAsync(api, Send, Letter(subject: "a" + line + "b", body: odd + "x" + odd)));

        var run = Assert.Single(Runs);
        Assert.Equal(SendOptions, Names(run));
        Assert.Equal(Mailbox + ":abcd" + line + "efgh" + line, Option(run, "user"));
        Assert.Equal((odd + "x" + odd).Replace("\r\n", "\n", StringComparison.Ordinal).Replace("\n", "\r\n", StringComparison.Ordinal), Body(run));
    }

    /// <summary>An address that is not one plain address is refused before curl starts, and so is a NUL in the letter.</summary>
    [Theory]
    [InlineData("marta@puerto.example\r\nBcc: other@example.com", "x", "invalid_channel_value")]
    [InlineData("marta\"@puerto.example", "x", "invalid_channel_value")]
    [InlineData("marta\\@puerto.example", "x", "invalid_channel_value")]
    [InlineData("marta@puerto.example>,<other@example.com", "x", "invalid_channel_value")]
    [InlineData("marta@puerto.example\u0000", "x", "invalid_channel_value")]
    [InlineData("марта@puerto.example", "x", "invalid_channel_value")]
    [InlineData(Person, "a\u0000b", "message_invalid")]
    public async Task What_cannot_be_sent_as_it_is_is_refused(string to, string text, string code)
    {
        await using var api = await StartAsync();

        var error = ReplyOperations.Failed(Send, await InvokeAsync(api, Send, Letter(body: text, to: to)));

        Assert.Equal((code, FailureClass.Validation), (error.Code, error.Class));
        Assert.Empty(Runs);
    }

    /// <summary>Settings that name no mailbox, or could not stand in a header or a sign-in, are refused before curl starts.</summary>
    [Theory]
    [InlineData(null, Password, null, "unauthorized")]
    [InlineData(Mailbox, null, null, "unauthorized")]
    [InlineData("ann\n@gmail.example", Password, null, "provider_call_failed")]
    [InlineData(Mailbox, "abcd\u0007efgh", null, "provider_call_failed")]
    [InlineData(Mailbox, "abcd\u0000efgh", null, "provider_call_failed")]
    [InlineData(Mailbox, Password, "Ann\r\nBcc: other@example.com", "provider_call_failed")]
    public async Task Settings_that_cannot_be_used_are_refused(string? address, string? password, string? name, string code)
    {
        await using var api = await StartAsync(address, password, name);

        Assert.Equal(code, ReplyOperations.Failed(Send, await InvokeAsync(api, Send, Letter())).Code);
        Assert.Equal(code, ReplyOperations.Failed(Senders, await InvokeAsync(api, Senders, Listing())).Code);
        Assert.Empty(Runs);
    }

    /// <summary>An app password is taken however it was copied: the spaces in it, no-break ones among them, are not part of it.</summary>
    [Fact]
    public async Task The_spaces_of_an_app_password_are_not_part_of_it()
    {
        await using var api = await StartAsync(password: "jqzv\u00a0xkwp\u202fymtr\tbfhd ");

        ReplyOperations.Succeeded(Send, await InvokeAsync(api, Send, Letter()));

        Assert.Equal(Mailbox + ":jqzvxkwpymtrbfhd", Option(Assert.Single(Runs), "user"));
    }

    /// <summary>The sender a person approved is the mailbox the plugin is set to, or nothing goes.</summary>
    [Theory]
    [InlineData("mailbox", "Ann.Seller@gmail.example", null)]
    [InlineData("12", Mailbox, "sender_not_found")]
    [InlineData("mailbox", "other@gmail.example", "sender_mismatch")]
    [InlineData("mailbox", null, "sender_mismatch")]
    public async Task The_sender_is_the_mailbox(string sender, string? address, string? code)
    {
        await using var api = await StartAsync();
        var input = Letter();
        input["args"]!["sender"] = new JsonObject { ["external_id"] = sender, ["address"] = address };

        var result = await InvokeAsync(api, Send, input);

        if (code is null)
        {
            ReplyOperations.Succeeded(Send, result);
            return;
        }

        Assert.Equal(code, ReplyOperations.Failed(Send, result).Code);
        Assert.Empty(Runs);
    }

    /// <summary>A follow-up goes into the thread of the letter it follows: under its subject, naming it and what it followed.</summary>
    [Theory]
    [InlineData("The Lisbon meetup")]
    [InlineData("Привіт, це дуже довга тема листа, яка не вміщується в один рядок заголовка")]
    public async Task A_follow_up_goes_into_the_thread(string subject)
    {
        await using var api = await StartAsync();
        var first = Reference(await InvokeAsync(api, Send, Letter(subject: subject)));
        var second = Reference(await InvokeAsync(api, Send, Letter(Second, "Another subject", follows: first)));

        Reference(await InvokeAsync(api, Send, Letter(Third, "A third", follows: second)));

        var sends = Sends;
        Assert.Equal(3, sends.Length);
        Assert.Equal((first, first), (Header(sends[1], "In-Reply-To"), Header(sends[1], "References")));
        Assert.Equal((second, first + "\r\n " + second), (Header(sends[2], "In-Reply-To"), Header(sends[2], "References")));
        Assert.All(sends[1..], send => Assert.Equal("Re: " + subject, Decoded(Header(send, "Subject"))));
        Assert.Contains(Runs, run =>
            Option(run, "url").StartsWith("imaps://imap.gmail.com/%5BGmail%5D%2FUsa%20%26BB8-/;UID=1/;SECTION=HEADER.FIELDS%20", StringComparison.Ordinal));
        Assert.All(Runs, run => Assert.Equal(["-q", "-K", "-"], run["args"]!.AsArray().Select(arg => (string?)arg)));
    }

    /// <summary>A letter that is not in the mailbox, went to another address or was another person's is not followed, and nothing goes.</summary>
    [Fact]
    public async Task A_letter_that_cannot_be_followed_sends_nothing()
    {
        await using var api = await StartAsync();
        var first = Reference(await InvokeAsync(api, Send, Letter()));
        var rows = new[]
        {
            Letter(Second, follows: first.Replace(First, Third, StringComparison.Ordinal)),
            Letter(Second, follows: first, to: "marta@elsewhere.example"),
            Letter(Second, follows: first.Replace(Contact, "cnt_01JB6K8TQ2W9V4MZ0C3Y7H5NRX", StringComparison.Ordinal)),
            Letter(Second, follows: "email-1001\" OR ALL"),
        };

        foreach (var input in rows)
        {
            var error = ReplyOperations.Failed(Send, await InvokeAsync(api, Send, input));
            Assert.Equal(("follows_not_found", FailureClass.Permanent), (error.Code, error.Class));
        }

        Assert.Single(Sends);
    }

    /// <summary>
    /// An answer lost after the server asked for the text may have sent, whichever way it was lost; the repeat finds the
    /// letter by its Message-ID, answers with the same reference and sends nothing.
    /// </summary>
    [Theory]
    [InlineData(56, UpToData + "354 Go ahead\r\n\n354")]
    [InlineData(28, UpToData + "354 Go ahead\r\n\n354")]
    [InlineData(28, "\n250")]
    public async Task A_repeat_after_a_lost_answer_finds_the_letter(int exit, string said)
    {
        await using var api = await StartAsync();
        Curl(smtp: Answer(exit, said, keeps: true));

        var lost = ReplyOperations.Failed(Send, await InvokeAsync(api, Send, Letter()));
        Curl();
        var repeat = await InvokeAsync(api, Send, Letter(), attempt: 2, unsettledSince: DateTimeOffset.UtcNow);

        Assert.Equal(("provider_answer_lost", FailureClass.Ambiguous), (lost.Code, lost.Class));
        Assert.Equal($"<{First}.{Campaign}.{Contact}.1636f913@gmail.example>", Reference(repeat));
        Assert.Single(Sends);
    }

    /// <summary>
    /// A letter the mailbox does not hold is sent by the repeat, under the same Message-ID, but not in the first minute, when it
    /// may still appear; and where IMAP shows no folder to look in, nothing goes.
    /// </summary>
    [Fact]
    public async Task A_repeat_sends_only_what_the_mailbox_does_not_hold()
    {
        await using var api = await StartAsync();

        var early = ReplyOperations.Failed(Send, await InvokeAsync(api, Send, Letter(), attempt: 2, unsettledSince: DateTimeOffset.UtcNow));
        Assert.Empty(Sends);
        var later = await InvokeAsync(api, Send, Letter(), attempt: 3, unsettledSince: DateTimeOffset.UtcNow.AddMinutes(-2));
        Curl(folders: ["(\\HasNoChildren) \"/\" \"INBOX\""]);
        var blind = ReplyOperations.Failed(Send, await InvokeAsync(api, Send, Letter(Second), attempt: 2, unsettledSince: DateTimeOffset.UtcNow.AddMinutes(-2)));

        Assert.Equal(("provider_unavailable", FailureClass.Transient), (early.Code, early.Class));
        Assert.Equal(Reference(later), Header(Assert.Single(Sends), "Message-ID"));
        Assert.Equal(("send_not_settled", FailureClass.Permanent), (blind.Code, blind.Class));
    }

    /// <summary>
    /// Each way a send can fail with nothing sent, in the contract's code. None of the server's words, which may quote an
    /// address, reaches the message.
    /// </summary>
    [Theory]
    [InlineData(67, "220 mx\r\n535 5.7.8 Username and Password not accepted\r\n\n535", "provider_blocked", FailureClass.Blocked, """{"scope":"account","reason":"credential","link":"https://myaccount.google.com/apppasswords"}""")]
    [InlineData(67, "220 mx\r\n454 4.7.0 Too many sign-in attempts\r\n\n454", "rate_limited", FailureClass.Transient, null)]
    [InlineData(55, UpToData + "550 5.4.5 Daily user sending limit exceeded\r\n221 bye\r\n\n550", "provider_blocked", FailureClass.Blocked, """{"scope":"sender","sender_external_id":"mailbox","channel":"email","reason":"limit"}""")]
    [InlineData(8, UpToData + "354 Go ahead\r\n550-5.4.5 Daily user sending limit exceeded\r\n550 5.4.5 more\r\n\n550", "provider_blocked", FailureClass.Blocked, """{"scope":"sender","sender_external_id":"mailbox","channel":"email","reason":"limit"}""")]
    [InlineData(8, UpToData + "354 Go ahead\r\n421 4.7.28 marta.alvarez@puerto.example\r\n\n421", "rate_limited", FailureClass.Transient, null)]
    [InlineData(55, UpToData + "553 5.1.3 marta.alvarez@puerto.example\r\n\n553", "provider_call_failed", FailureClass.Permanent, null)]
    [InlineData(56, UpToData + "\n250", "provider_unavailable", FailureClass.Transient, null)]
    [InlineData(6, "\n000", "provider_unavailable", FailureClass.Transient, null)]
    [InlineData(28, "\n000", "provider_unavailable", FailureClass.Transient, null)]
    [InlineData(60, "\n000", "provider_call_failed", FailureClass.Permanent, null)]
    [InlineData(1, "\n000", "provider_call_failed", FailureClass.Permanent, null)]
    public async Task A_refusal_is_the_contract_s(int exit, string said, string code, FailureClass failure, string? block)
    {
        await using var api = await StartAsync();
        Curl(smtp: Answer(exit, said));

        var error = ReplyOperations.Failed(Send, await InvokeAsync(api, Send, Letter()));

        Assert.Equal((code, failure), (error.Code, error.Class));
        Assert.DoesNotContain("marta", error.Message, StringComparison.OrdinalIgnoreCase);
        if (exit == 1)
        {
            Assert.Contains("install the full curl package", error.Message, StringComparison.Ordinal);
        }

        if (block is not null)
        {
            Assert.Equal(block, ReplyOperations.Blocked(error));
        }
    }

    /// <summary>The one mailbox, active where Gmail takes the sign-in and disconnected where it does not.</summary>
    [Fact]
    public async Task The_one_mailbox_is_listed()
    {
        await using var api = await StartAsync(name: "Ann Seller");

        var listed = ReplyOperations.Succeeded(Senders, await InvokeAsync(api, Senders, Listing()));
        var next = ReplyOperations.Succeeded(Senders, await InvokeAsync(api, Senders, Listing("email", 1)));
        var linkedin = ReplyOperations.Failed(Senders, await InvokeAsync(api, Senders, Listing("linkedin")));
        Curl(login: Refused);
        var refused = ReplyOperations.Succeeded(Senders, await InvokeAsync(api, Senders, Listing()));
        Curl(login: "NO [ALERT] Too many simultaneous connections. (Failure)");
        Assert.Equal("provider_unavailable", ReplyOperations.Failed(Senders, await InvokeAsync(api, Senders, Listing())).Code);
        Curl(imap: Answer(7, string.Empty));
        var away = ReplyOperations.Failed(Senders, await InvokeAsync(api, Senders, Listing()));

        var item = Assert.Single(listed["items"]!.AsArray())!;
        Assert.Equal(
            ("mailbox", "Ann Seller", Mailbox, "active", "own"),
            ((string?)item["external_id"], (string?)item["name"], (string?)item["address"], (string?)item["status"], (string?)item["owner"]));
        Assert.Equal("""{"email":"listed","linkedin":"not_included"}""", listed["channels"]!.ToJsonString());
        Assert.Empty(next["items"]!.AsArray());
        Assert.Equal("feature_unavailable", linkedin.Code);
        Assert.Equal("disconnected", (string?)refused["items"]![0]!["status"]);
        Assert.Equal("provider_unavailable", away.Code);
    }

    /// <summary>
    /// The password, the addresses, the name, the subject and the text reach no file a run writes, on a send, a follow-up, a
    /// refusal and a program that fails with them in its own words; curl's own lines are there, each with the same arguments.
    /// </summary>
    [Fact]
    public async Task No_password_and_nothing_of_a_letter_reaches_a_log()
    {
        await using var api = await StartAsync(name: "Ann Seller");
        var first = Reference(await InvokeAsync(api, Send, Letter(subject: "Lisbon meetup", body: "Thanks for the chat")));
        Reference(await InvokeAsync(api, Send, Letter(Second, "Lisbon again", "Thanks once more", follows: first)));
        const string said = Person + " Lisbon meetup Thanks for the chat jqzvxkwpymtrbfhd";
        Curl(smtp: Answer(55, UpToData + "553 5.1.3 " + said + "\r\n\n553", stderr: said));
        ReplyOperations.Failed(Send, await InvokeAsync(api, Send, Letter(Third)));

        var written = Files(api.Resolve<JasonPaths>().PluginWorkDirectory);
        Assert.Contains("""args":["-q","-K","-"]""", written, StringComparison.Ordinal);
        var logs = Files(api.Paths.LogsDirectory);
        Assert.NotEmpty(logs);
        foreach (var text in new[] { written, logs })
        {
            foreach (var secret in new[] { Password, "jqzv", "ann.seller", "Ann Seller", "marta", "puerto", "Lisbon", "Thanks", "smtps:" })
            {
                Assert.DoesNotContain(secret, text, StringComparison.OrdinalIgnoreCase);
            }
        }
    }

    /// <summary>
    /// A package's version is its content: the digest of the shipped package has one line on the list beside it, for the
    /// version its manifest names, and that line is the last. The list starts at 1.0.0, the package's first version.
    /// </summary>
    [Fact]
    [Critical(Family.R1, "a package's version is its content")]
    public void The_package_is_the_digest_its_version_has_on_the_list()
    {
        var root = RepositoryTree.Root();
        var package = Path.Combine(root, "plugins", Id);
        var version = YamlToJson.Convert(File.ReadAllText(Path.Combine(package, "plugin.yaml")))!["version"]!.GetValue<string>();
        var line = $"{version} {PackageDigest.Compute(package).Digest}";

        var listed = File.ReadAllLines(Path.Combine(root, "plugins", Id + ".digests"))
            .Where(entry => entry.Length > 0 && !entry.StartsWith('#'))
            .ToList();

        Assert.All(listed, entry => Assert.Matches(new Regex("^[0-9]+\\.[0-9]+\\.[0-9]+ sha256:[0-9a-f]{64}$"), entry));
        Assert.StartsWith("1.0.0 sha256:", listed[0], StringComparison.Ordinal);
        Assert.Equal(listed.Count, listed.Select(entry => entry.Split(' ')[0]).Distinct(StringComparer.Ordinal).Count());
        Assert.True(listed[^1] == line, $"Append this line to plugins/{Id}.digests, after the last edit to the package:{Environment.NewLine}{line}");
    }

    private Task<RuntimeApiFixture> StartAsync(
        string? address = Mailbox, string? password = Password, string? name = null, Action<JasonPaths>? prepare = null, TimeProvider? clock = null) => RuntimeApiFixture.StartAsync(
        Ct,
        clock: clock,
        prepare: paths =>
        {
            File.WriteAllText(paths.UserSettingsFile, RuntimeApiFixture.DispatcherOff);
            TestPlugins.Copy(Path.Combine(AppContext.BaseDirectory, "Fixtures", "plugins", Id), paths.PluginPackageDirectory(Id));
            TestPlugins.Grant(paths, Id, exec: ["curl"]);
            var settings = JsonNode.Parse(File.ReadAllText(paths.UserSettingsFile))!.AsObject();
            var configuration = new JsonObject();
            foreach (var (key, value) in new[] { ("address", address), ("app_password", password), ("name", name) })
            {
                if (value is not null)
                {
                    configuration[key] = value;
                }
            }

            settings["Plugins"]!["Config"] = new JsonObject { [Id] = configuration };
            File.WriteAllText(paths.UserSettingsFile, settings.ToJsonString(JasonJson.Options), new UTF8Encoding(false));
            prepare?.Invoke(paths);
        },
        configureServices: services =>
        {
            services.AddSingleton<IPluginHostLocator>(new JasonDllLocator());
            services.AddSingleton<ISearchPath>(new TestSearchPath { Path = _programs.Root });
        });

    /// <summary>What the stand-in answers from now on; its folder of all letters has a name in another language.</summary>
    private void Curl(
        JsonObject? smtp = null, JsonObject? imap = null, string[]? folders = null, long validity = 7, string? login = null, int? line = null, string? literals = null, int? lost = null, bool chatty = false)
    {
        folders ??=
        [
            "(\\HasNoChildren) \"/\" \"INBOX\"",
            "(\\HasChildren \\Noselect) \"/\" \"[Gmail]\"",
            "(\\HasNoChildren \\Sent) \"/\" \"[Gmail]/&BB0-\"",
            "(\\All \\HasNoChildren) \"/\" \"[Gmail]/Usa &BB8-\"",
        ];
        _programs.Add("curl.json", new JsonObject
        {
            ["version"] = "8.16.0",
            ["validity"] = validity,
            ["folders"] = new JsonArray([.. folders.Select(folder => (JsonNode)folder)]),
            ["login"] = login,
            ["line"] = line,
            ["literals"] = literals,
            ["lost"] = lost,
            ["chatty"] = chatty,
            ["smtp"] = smtp,
            ["imap"] = imap,
        }.ToJsonString());
    }

    private static JsonObject Answer(int exit, string stdout, bool keeps = false, string stderr = "") =>
        new() { ["exit"] = exit, ["stdout"] = stdout, ["stderr"] = stderr, ["keeps"] = keeps };

    /// <summary>One invocation, its input held to the operation's document first, as the claim holds it.</summary>
    private static Task<PluginInvocationResult> InvokeAsync(
        RuntimeApiFixture api, string operation, JsonObject input, int attempt = 1, DateTimeOffset? unsettledSince = null)
    {
        Assert.Empty(OperationCatalog.Find(operation)!.CheckInput(input, PatternTiming.Default));
        return PluginInvokerTests.InvokeAsync(
            api,
            new PluginInvocationRequest(
                Id,
                operation,
                input,
                null,
                CorrelationId: "att_01K0GMAILEVERYOPERATION",
                AttemptId: "att_01K0GMAILEVERYOPERATION",
                AttemptNumber: attempt,
                WorkItemId: First,
                CampaignId: Campaign,
                Timeout: null,
                UnsettledSince: unsettledSince),
            Ct);
    }

    private static JsonObject Letter(
        string item = First, string subject = "The Lisbon meetup", string body = "Hi Marta", string? follows = null, string to = Person) => new()
    {
        ["args"] = new JsonObject
        {
            ["channel"] = "email",
            ["sender"] = new JsonObject { ["external_id"] = "mailbox", ["address"] = Mailbox },
            ["message"] = new JsonObject { ["format"] = "email", ["subject"] = subject, ["body"] = body },
        },
        ["contacts"] = new JsonArray(new JsonObject
        {
            ["id"] = Contact,
            ["first_name"] = "Marta",
            ["last_name"] = "Alvarez",
            ["channels"] = new JsonArray(new JsonObject { ["channel"] = "email", ["value"] = to, ["primary"] = true }),
            ["external_ids"] = new JsonObject(),
        }),
        ["campaign"] = CampaignFacts(),
        ["follows"] = new JsonObject
        {
            ["work_item"] = follows is null ? null : First,
            ["operation"] = follows is null ? null : Send,
            ["reference"] = follows,
            ["because"] = follows is null ? "no_earlier_letter" : "named",
        },
        ["idempotency_key"] = item,
    };

    private static JsonObject Listing(string? channel = null, int offset = 0)
    {
        var args = new JsonObject { ["owners"] = "own", ["limit"] = 10, ["offset"] = offset };
        if (channel is not null)
        {
            args["sender_channel"] = channel;
        }

        return new JsonObject { ["args"] = args, ["campaign"] = CampaignFacts() };
    }

    private static JsonObject CampaignFacts() => new()
    {
        ["id"] = Campaign,
        ["name"] = "Q3 founders",
        ["status"] = "active",
        ["external_ids"] = new JsonObject(),
    };

    private static string Reference(PluginInvocationResult result) =>
        (string)ReplyOperations.Succeeded(Send, result)["items"]![0]!["external_ids"]!["send"]!;

    private static string[][] Options(JsonObject run) =>
        [.. run["options"]!.AsArray().Select(option => option!.AsArray().Select(part => (string)part!).ToArray())];

    private static string[] Names(JsonObject run) => [.. Options(run).Select(option => option[0])];

    private static string Option(JsonObject run, string name) => Assert.Single(Options(run), option => option[0] == name)[1];

    private static string Header(JsonObject run, string name) =>
        Assert.Single(Options(run), option => option[0] == "header" && option[1].StartsWith(name + ": ", StringComparison.Ordinal))[1][(name.Length + 2)..];

    /// <summary>The text of the letter's one part, from the form curl was given.</summary>
    private static string Body(JsonObject run)
    {
        var form = Regex.Match(
            Option(run, "form"), "^=([A-Za-z0-9+/=\\r\\n]*);type=text/plain; charset=utf-8;headers=\"Content-Transfer-Encoding: base64\"$");
        Assert.True(form.Success);
        return Encoding.UTF8.GetString(Convert.FromBase64String(form.Groups[1].Value));
    }

    /// <summary>A header's text as a mail reader shows it: encoded words decoded, the breaks between two of them gone.</summary>
    private static string Decoded(string value) => Regex.Replace(
        Regex.Replace(value, "\\?=\\r\\n =\\?", "?==?"),
        "=\\?UTF-8\\?B\\?([A-Za-z0-9+/=]*?)\\?=",
        word => new UTF8Encoding(false, throwOnInvalidBytes: true).GetString(Convert.FromBase64String(word.Groups[1].Value)));

    private static string Files(string directory) =>
        Directory.Exists(directory)
            ? string.Concat(Directory.EnumerateFiles(directory, "*", SearchOption.AllDirectories).Select(FakeHostRuntime.ReadShared))
            : string.Empty;
}
