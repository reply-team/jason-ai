using System.Globalization;
using System.Text;
using System.Text.Json.Nodes;
using Jason.Contracts.Plugins;
using Jason.Runtime.Plugins.Invocation;
using Jason.Runtime.Tests.Integration;
using Jason.Runtime.Tests.Plugins.Invocation;

namespace Jason.Runtime.Tests.Plugins.Gmail;

/// <summary>
/// What the Gmail package makes of a letter somebody else wrote, and of its own cursor: the package's modules, called one by one
/// inside the real plugin host, under the limits a plugin has when it asks for none.
/// </summary>
[Collection(ProcessEnvironmentCollection.Name)]
public sealed class GmailReadingTests
{
    private const string Id = "gmail-parts";
    private const string Mailbox = "ann.seller@gmail.example";
    private const string Campaign = "cmp_01JB6K8TQ2W9V4MZ0C3Y7H5NRE";
    private const string Contact = "cnt_01JB6K8TQ2W9V4MZ0C3Y7H5NRD";
    private const string Other = "cnt_01JB6K8TQ2W9V4MZ0C3Y7H5NRX";

    /// <summary>The Message-ID of a letter of this mailbox; the eight characters are the digest of its address.</summary>
    private const string Ours = "<wi_01JB6K8TQ2W9V4MZ0C3Y7H5NRF." + Campaign + "." + Contact + ".1636f913@gmail.example>";

    private const string OursToo = "<wi_01JB6K8TQ2W9V4MZ0C3Y7H5NRG." + Campaign + "." + Other + ".1636f913@gmail.example>";

    /// <summary>The same letter as another mailbox of the domain would name it.</summary>
    private const string Theirs = "<wi_01JB6K8TQ2W9V4MZ0C3Y7H5NRF." + Campaign + "." + Contact + ".9b0d9d18@gmail.example>";

    private const string Main = """
        import * as feed from "./modules/feed.js";
        import * as incoming from "./modules/incoming.js";
        import * as mark from "./modules/mark.js";

        const PARTS = { feed, incoming, mark };

        export function invoke(operation, input) {
          return { result: input.calls.map(([part, name, ...args]) => {
            const answer = PARTS[part][name](...args);
            return answer === undefined ? null : answer;
          }) };
        }
        """;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>A letter is an answer to one of this mailbox's own when a header names one, wherever in the thread it stands.</summary>
    [Fact]
    public async Task A_letter_that_names_one_of_ours_is_an_answer()
    {
        const string from = "From: \"Marta (work) <x@y.example>\" <Marta.Alvarez@puerto.example>\r\n";
        var old = string.Concat(Enumerable.Range(0, 3000).Select(at => string.Create(CultureInfo.InvariantCulture, $"\r\n <{at}@mail.example>")));

        var answers = await RunAsync(
            Answers(from + "In-Reply-To: " + Ours + "\r\nReferences: " + OursToo + "\r\n"),
            Answers(from + "REFERENCES : " + OursToo + "\r\n\t" + Ours + "\r\n <reply@puerto.example>\r\n\r\nReferences: " + OursToo),
            Answers(from + "In-Reply-To: <another@puerto.example>\r\nReferences: " + Ours + old + "\r\n"),
            Answers(from + "References: <a@b.example>\r\nReferences: " + Ours + "\r\nReferences: <c@d.example>\r\n"),
            Answers("In-Reply-To: Message of Monday from Ann " + Ours + " (sent)\n"),
            Answers("From: =?utf-8?B?broken <marta@\u0000puerto\r\nIn-Reply-To: " + Ours + "\r\nAuto-Submitted: auto-replied\r\n"),
            Answers("garbage with no colon\r\n: empty\r\n" + from + "\u0007Bad\u0001: x\r\nIn-Reply-To:\r\n " + Ours));

        Assert.All(answers, answer => Assert.Equal((Ours, Contact, Campaign), ((string?)answer!["mark"]!["id"], (string?)answer["mark"]!["contact"], (string?)answer["mark"]!["campaign"])));

        // The second to the fourth only stand under one of ours, so whether they are an answer rests on who wrote them.
        Assert.Equal([true, false, false, false, true, true, true], answers.Select(answer => (bool)answer!["sure"]!));
        Assert.Equal("marta.alvarez@puerto.example", (string?)answers[1]!["from"]);
    }

    /// <summary>
    /// Any other letter is nothing: one that names no letter of ours, or something that only looks like one, one that another
    /// mailbox of the domain sent, one this mailbox sent itself, and a mail server's notice of a letter it could not deliver.
    /// </summary>
    [Fact]
    public async Task Any_other_letter_is_nothing()
    {
        const string from = "From: Marta <marta@puerto.example>\r\nReferences: ";
        var item = Ours[1..30];

        var answers = await RunAsync(
            Answers(string.Empty),
            Answers(from + "<a@b.example>\r\n"),
            Answers("From: Marta <marta@puerto.example>\r\nSubject: about " + Ours + "\r\nX-Note: " + Ours + "\r\n\r\nReferences: " + Ours),
            Answers(from + Theirs),
            Answers(from + Ours.ToLowerInvariant()),
            Answers(from + Ours.Replace("gmail.example", "gmail.example.org", StringComparison.Ordinal)),
            Answers(from + Ours.Replace("1636f913", "1636f91", StringComparison.Ordinal)),
            Answers(from + Ours.Replace(item, item + "0", StringComparison.Ordinal)),
            Answers(from + Ours.Replace("cnt_", "cmp_", StringComparison.Ordinal)),
            Answers(from + Ours.Replace("NRD", "NRI", StringComparison.Ordinal)),
            Answers(from + Ours.Trim('<', '>')),
            Answers(from + "<prefix" + Ours[1..]),
            Answers("From: Ann <ANN.Seller@gmail.example>\r\nReferences: " + Ours),
            Answers("From: \"other@puerto.example\" (<a@b.example>) <ann.seller@gmail.example>\r\nReferences: " + Ours),
            Answers("From: Mail Delivery Subsystem <mailer-daemon@googlemail.example>\r\nReferences: " + Ours),
            Answers("From: postmaster@puerto.example\r\nIn-Reply-To: " + Ours),
            Answers(from + Ours + "\r\nX-Failed-Recipients: marta@puerto.example"));

        Assert.All(answers, Assert.Null);
    }

    /// <summary>
    /// At Gmail an address is one mailbox however its dots and its "+" are written, and nowhere else: the owner's own letter is known by any
    /// spelling, and so is a Message-ID made under another.
    /// </summary>
    [Fact]
    public async Task A_mailbox_is_one_however_it_is_spelled()
    {
        const string made = "wi_01JB6K8TQ2W9V4MZ0C3Y7H5NRF";
        var read = await RunAsync(
            Call("mark", "make", made, Campaign, Contact, "Ann.Seller+jason@gmail.com"),
            Call("mark", "make", made, Campaign, Contact, "annseller@googlemail.com"),
            Call("mark", "make", made, Campaign, Contact, "annseller@gmail.example"));
        var id = (string)read[0]!;

        var answers = await RunAsync(
            Call("incoming", "answers", "From: annseller@gmail.com\r\nIn-Reply-To: " + id, "ann.seller@gmail.com"),
            Call("incoming", "answers", "From: annseller@gmail.org\r\nIn-Reply-To: " + id, "ann.seller@gmail.com"));

        Assert.Equal(id, (string?)read[1]);
        Assert.NotEqual(Ours, (string?)read[2]);
        Assert.Null(answers[0]);
        Assert.Equal(id, (string?)answers[1]!["mark"]!["id"]);
    }

    /// <summary>
    /// Headers are read to a bound in size and in number, a long value by its start and its end, and what is over is left out. A
    /// letter of nothing but headers, brackets or boundaries ends inside the limits a plugin has.
    /// </summary>
    [Fact]
    public async Task A_hostile_letter_is_read_to_a_bound()
    {
        var many = string.Concat(Enumerable.Range(0, 5000).Select(at => string.Create(CultureInfo.InvariantCulture, $"X-{at}: y\r\n")));
        var nested = string.Concat(Enumerable.Range(0, 60).Select(at =>
            string.Create(CultureInfo.InvariantCulture, $"Content-Type: multipart/mixed; boundary=b{at}\r\n\r\n--b{at}\r\n")));

        // Each in an invocation of its own, as each letter's read is.
        JsonArray[] calls =
        [
            Call("incoming", "fields", many),
            Call("incoming", "fields", "References: " + Ours + new string('x', 200_000)),
            Call("incoming", "fields", "A: " + new string('a', 40_000) + "z"),
            Answers(many + "References: " + Ours),
            Answers("From: " + new string('<', 60_000) + "\r\nReferences: " + new string('<', 60_000)),
            Call("incoming", "text", nested + "Content-Type: text/plain\r\n\r\ntoo deep"),
            Call("incoming", "text", "Content-Type: multipart/mixed; boundary=b\r\n\r\n" + string.Concat(Enumerable.Repeat("--b\r\n", 40_000))),
            Call("incoming", "text", "Content-Type: multipart/mixed; boundary=\"\"\r\n\r\n--\r\n\r\nx"),
            Call("incoming", "text", new string('\n', 100_000)),
            Call("incoming", "text", "Content-Transfer-Encoding: base64\r\n\r\n" + new string('Q', 250_000)),
        ];
        var read = new List<JsonNode?>();
        foreach (var call in calls)
        {
            read.Add((await RunAsync(call))[0]);
        }

        Assert.Equal(200, read[0]!.AsArray().Count);
        Assert.Equal(Ours, ((string)read[1]![0]![1]!)[..Ours.Length]);
        Assert.Equal(32_769, ((string)read[2]![0]![1]!).Length);
        Assert.EndsWith("az", (string)read[2]![0]![1]!, StringComparison.Ordinal);
        Assert.Null(read[3]);
        Assert.Null(read[4]);
        Assert.Null(read[5]);
        Assert.Null(read[7]);
        Assert.Equal(65_536, ((string)read[9]!["text"]!).Length);
    }

    /// <summary>The text of a letter is its first plain part, or its first HTML one, decoded from its encoding and its charset.</summary>
    [Fact]
    public async Task The_text_of_a_letter_is_read_from_its_bytes()
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        const string words = "Вітаю, Ґалю! Привет — «ок» №1";
        var rows = new (string Source, string? Text, bool Html)[]
        {
            ("Subject: x\r\n\r\nplain", "plain", false),
            ("Subject: x\r\n\r\nуже UTF-8", "уже UTF-8", false),
            (Encoded("utf-8", Encoding.UTF8, words + " 🙂\r\né"), words + " 🙂\r\né", false),
            (Encoded("\"Windows-1251\"", Encoding.GetEncoding(1251), words), words, false),
            (Encoded("KOI8-U", Encoding.GetEncoding(21866), "Вітаю, Ґалю! Привет"), "Вітаю, Ґалю! Привет", false),
            (Encoded("iso-8859-1", Encoding.Latin1, "Größe £5"), "Größe £5", false),
            (Encoded("x-unknown", Encoding.UTF8, "abc é"), "abc ��", false),
            ("Content-Type: text/plain; charset=utf-8\r\nContent-Transfer-Encoding: Quoted-Printable\r\n\r\nGr=C3=B6=C3=9Fe =\r\nund mehr = x=3D1 =ZZ", "Größe und mehr = x=1 =ZZ", false),
            ("Content-Type: text/plain; charset=utf-8\r\nContent-Transfer-Encoding: base64\r\n\r\n////QUJD4oI=", "���ABC�", false),
            ("Content-Type: text/plain; charset=utf-8\r\nContent-Transfer-Encoding: base64\r\n\r\n7aCA8J+Zgg==", "�🙂", false),
            (Multipart("alternative", "b", "Content-Type: text/html\r\n\r\n<p>hi</p>", "Content-Type: text/plain\r\n\r\nhi\r\n--bb is no boundary"), "hi\r\n--bb is no boundary", false),
            (Multipart("mixed", "b", "Content-Type: application/pdf\r\n\r\nx", "Content-Type: text/plain\r\nContent-Disposition: attachment; filename=a.txt\r\n\r\nattached", "Content-Type: text/html\r\n\r\n<p>hi</p>"), "<p>hi</p>", true),
            (Multipart("mixed", "out", Multipart("alternative", "outer", "Content-Type: text/plain\r\n\r\ninner"), "Content-Type: text/plain\r\n\r\nsecond"), "inner", false),
            ("Content-Type: multipart/mixed; boundary=b\r\n\r\npreamble\r\n--b\r\n\r\ncut before its en", "cut before its en", false),
            ("Content-Type: multipart/mixed\r\n\r\n--b\r\n\r\nno boundary", null, false),
            ("Content-Type: image/png\r\n\r\nx", null, false),
        };

        var read = await RunAsync([.. rows.Select(row => Call("incoming", "text", row.Source))]);

        Assert.Equal(rows.Select(row => row.Text), read.Select(each => (string?)each?["text"]));
        Assert.Equal(rows.Select(row => row.Html), read.Select(each => (bool?)each?["html"] ?? false));
    }

    /// <summary>Encoded words read as a mail reader shows them, and one that cannot be read stays as it stands.</summary>
    [Fact]
    public async Task Encoded_words_are_read()
    {
        var rows = new (string Value, string Read)[]
        {
            ("Re: =?UTF-8?B?0J/RgNC4?= =?utf-8?b?0LLRltGC?= there", "Re: Привіт there"),
            ("=?iso-8859-1?Q?Gr=F6=DFe_5?=", "Größe 5"),
            ("=?utf-8*en?q?a=20b?=", "a b"),
            ("=?x-none?Q?abc?= =?utf-8?X?abc?= =?utf-8?B?", "=?x-none?Q?abc?= =?utf-8?X?abc?= =?utf-8?B?"),
            ("=?utf-8?B?/w==?=", "�"),
        };

        var read = await RunAsync([.. rows.Select(row => Call("incoming", "words", row.Value))]);

        Assert.Equal(rows.Select(row => row.Read), read.Select(each => (string?)each));
    }

    /// <summary>A cursor reads back as it was written, and any other text is a cursor not known.</summary>
    [Fact]
    public async Task A_cursor_reads_back_as_written()
    {
        string[] unknown =
        [
            string.Empty, "1.7", "2.7.42", "1.07.42", "1.7.42 ", "1.7.-1", "1.0.42", "1.7.4294967296", "1.4294967296.1", "1.7.42.5", "1.7.42.5.0.0", "1.7.42.5.x", "INBOX",
        ];

        var read = await RunAsync(
        [
            Call("feed", "write", Place(7, 42)),
            Call("feed", "write", Place(4294967295, 0, 1_800_000_000_000)),
            Call("feed", "write", Place(7, 42, 1_800_000_000_000, 1_800_000_500_000)),
            Call("feed", "read", "1.7.42.1800000000000.0"),
            Call("feed", "read", "1.7.42"),
            .. unknown.Select(cursor => Call("feed", "read", cursor)),
        ]);

        Assert.Equal(["1.7.42", "1.4294967295.0.1800000000000.0", "1.7.42.1800000000000.1800000500000"], read.Take(3).Select(each => (string?)each));
        Assert.Equal("""{"validity":7,"uid":42,"since":1800000000000,"until":null}""", read[3]!.ToJsonString());
        Assert.Equal("""{"validity":7,"uid":42,"since":null,"until":null}""", read[4]!.ToJsonString());
        Assert.All(read.Skip(5), Assert.Null);
    }

    /// <summary>The moment a letter reached the mailbox, in UTC, and the span a read by date is of.</summary>
    [Fact]
    public async Task A_moment_is_read_in_utc()
    {
        string[] none = ["27-Dec-2026", "32-Dec-2026 10:00:00 +0000", "31-Jun-2026 10:00:00 +0000", "27-Dex-2026 10:00:00 +0000", "27-Dec-2026 24:00:00 +0000", "2026-12-27T10:00:00Z"];

        var read = await RunAsync(
        [
            Call("feed", "moment", "27-Dec-2026 10:00:00 +0200"),
            Call("feed", "moment", " 1-Jan-2027 00:30:15 -0130"),
            Call("feed", "moment", "31-Dec-2026 23:59:60 +0000"),
            Call("feed", "within", Place(1, 1, 100, 200), 100),
            Call("feed", "within", Place(1, 1, 100, 200), 99),
            Call("feed", "within", Place(1, 1, 100, 200), 200),
            Call("feed", "within", Place(1, 1), 5),
            .. none.Select(text => Call("feed", "moment", text)),
        ]);

        Assert.Equal(
            ["2026-12-27T08:00:00Z", "2027-01-01T02:00:15Z", "2026-12-31T23:59:59Z"],
            read.Take(3).Select(each => DateTimeOffset.FromUnixTimeMilliseconds((long)(double)each!).ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture)));
        Assert.Equal([true, false, false, true], read.Skip(3).Take(4).Select(each => (bool)each!));
        Assert.All(read.Skip(7), Assert.Null);
    }

    private static JsonArray Call(string part, string name, params JsonNode?[] args) => new([part, name, .. args]);

    private static JsonArray Answers(string block) => Call("incoming", "answers", block, Mailbox);

    private static JsonObject Place(long validity, long uid, long? since = null, long? until = null) =>
        new() { ["validity"] = validity, ["uid"] = uid, ["since"] = since, ["until"] = until };

    private static string Encoded(string charset, Encoding encoding, string text) =>
        $"Content-Type: text/plain; format=flowed; charset={charset}\r\nContent-Transfer-Encoding: base64\r\n\r\n"
        + Convert.ToBase64String(encoding.GetBytes(text), Base64FormattingOptions.InsertLineBreaks);

    private static string Multipart(string kind, string boundary, params string[] parts) =>
        $"Content-Type: multipart/{kind};\r\n boundary=\"{boundary}\"\r\n\r\n"
        + string.Concat(parts.Select(part => $"--{boundary}\r\n{part}\r\n")) + $"--{boundary}--\r\nepilogue";

    /// <summary>Runs the calls in one invocation of a package that holds the shipped modules, and answers what each returned.</summary>
    private static async Task<JsonArray> RunAsync(params JsonArray[] calls)
    {
        await using var api = await PluginInvokerTests.StartAsync(paths =>
        {
            var shipped = Path.Combine(AppContext.BaseDirectory, "Fixtures", "plugins", "gmail", "modules");
            TestPlugins.Write(
                paths,
                Id,
                $"manifest_version: 1\nid: {Id}\nversion: 1.0.0\nkind: provider\ncontracts:\n  protocol: [1]\n  operations: [1]\noperations: [parts.run]\n",
                Main,
                Directory.EnumerateFiles(shipped).ToDictionary(file => "modules/" + Path.GetFileName(file), File.ReadAllText));
        });
        var result = await PluginInvokerTests.InvokeAsync(
            api, new PluginInvocationRequest(Id, "parts.run", new JsonObject { ["calls"] = new JsonArray([.. calls]) }, null, CorrelationId: "att_01K0GMAILPARTS"), Ct);
        Assert.True(result.Outcome is InvocationOutcome.Succeeded, result.Outcome is InvocationOutcome.Failed failed ? failed.Error.Code + " " + failed.Error.Message + failed.Error.Details : result.Outcome.ToString());
        return ((InvocationOutcome.Succeeded)result.Outcome).Result!.AsArray();
    }
}
