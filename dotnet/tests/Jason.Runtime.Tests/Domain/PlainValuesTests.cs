using System.Text.Json.Nodes;
using Jason.Contracts.Api;
using Jason.Contracts.Channels;
using Jason.Contracts.Journal;
using Jason.Contracts.Operations;
using Jason.Runtime.Domain;
using Jason.Runtime.Journal;
using Jason.Runtime.Tests.Documentation;

namespace Jason.Runtime.Tests.Domain;

/// <summary>
/// The form a run is answered a message, an address and a name in, one table for each: a message is named by its moment,
/// an address stands where it is ASCII letters, digits and <c>. _ - + @</c> alone and begins with neither <c>@</c> nor
/// <c>-</c>, a name, composed, where it is letters, spaces, hyphens and dots alone. What is given in is left as it was, and
/// what comes out satisfies the contract it was read under.
/// </summary>
public class PlainValuesTests
{
    [Theory]
    [InlineData("2026-10-03T08:14:00.000Z", "at-2026-10-03T08:14:00.000Z")]
    [InlineData("2026-10-03T08:14:00Z", "at-2026-10-03T08:14:00Z")]
    [InlineData("2026-10-03T08:14:00.1234567Z", "at-2026-10-03T08:14:00.1234567Z")]
    [InlineData("2026-10-03t08:14:00z", "at-2026-10-03t08:14:00z")]
    [InlineData("2026-10-03T10:14:00+02:00", "at-2026-10-03T10:14:00+02:00")]
    [InlineData("2016-12-31T23:59:60Z", "at-2016-12-31T23:59:60Z")]
    [InlineData(null, null)]
    [InlineData("", null)]
    [InlineData("yesterday", null)]
    [InlineData("2026-10-03T08:14:00Z and later", null)]
    [InlineData("2026-10-03 08:14:00Z", null)]
    public void A_message_is_named_by_its_moment_exactly_as_it_is_stored(string? sentAt, string? name) =>
        Assert.Equal(name, MessageName.Of(sentAt));

    [Theory]
    [InlineData("marta@example.com")]
    [InlineData("marta.alvarez@example.com")]
    [InlineData("marta_alvarez+q3-pilot@mail.example.co.uk")]
    [InlineData("M4RTA@EXAMPLE.COM")]
    [InlineData("+14155550100")]
    [InlineData("marta@localhost")]
    [InlineData("marta")]
    [InlineData("")]
    public void An_address_of_letters_digits_and_five_signs_is_given_as_it_is(string address) =>
        Assert.Equal(address, PlainValues.Address(address));

    /// <summary>
    /// Every other sign an address may hold: the rest of what a local part takes unquoted, a quoted local part, letters
    /// outside ASCII on either side, a bracketed host and a name beside the address.
    /// </summary>
    public static TheoryData<string> OtherAddresses =>
    [
        .. "!#$%&'*/=?^`{|}~".Select(sign => $"marta{sign}alvarez@example.com"),
        "\"marta alvarez\"@example.com",
        "\"marta;alvarez\"@example.com",
        "\"marta<alvarez>\"@example.com",
        "marta(sales)@example.com",
        "marta@[192.0.2.7]",
        "marta:alvarez@example.com",
        "marta\\alvarez@example.com",
        "marta,alvarez@example.com",
        "m\u00E4rta@example.com",
        "\u043C\u0430\u0440\u0442\u0430@example.com",
        "marta@b\u00FCcher.example",
        "marta\uFF20example.com",
        "marta\u200B@example.com",
        "marta @example.com",
        " marta@example.com",
        "marta@example.com\n",
        "marta\t@example.com",
        "marta\0@example.com",
        "Marta Alvarez",
        "Marta Alvarez <marta@example.com>",
        "\uD83D\uDE80@example.com",
        "@marta",
        "@marta@example.com",
        "-marta@example.com",
        "-",
        "@",
    ];

    [Theory]
    [MemberData(nameof(OtherAddresses))]
    public void An_address_with_any_other_sign_or_another_beginning_is_not_given(string address) =>
        Assert.Null(PlainValues.Address(address));

    [Theory]
    [InlineData("Marta Alvarez")]
    [InlineData("marta")]
    [InlineData("Jean-Luc P. Marais")]
    [InlineData("J. R. Okafor")]
    [InlineData("Dr. Ada Lovelace-Byron")]
    [InlineData("Jos\u00E9 \u00C1ngel N\u00FA\u00F1ez")]
    [InlineData("\u0141ukasz \u017B\u00F3\u0142\u0107")]
    [InlineData("Nguy\u1EC5n V\u0103n An")]
    [InlineData("\u041E\u043B\u0435\u043D\u0430 \u0407\u0436\u0430\u043A")]
    [InlineData("\u0393\u03B9\u03CE\u03C1\u03B3\u03BF\u03C2 \u0391\u03BB\u03B5\u03BE\u03AF\u03BF\u03C5")]
    [InlineData("\u0531\u0580\u0574\u0565\u0576")]
    [InlineData("\u10DC\u10D8\u10DC\u10DD")]
    [InlineData("\u05E9\u05E8\u05D4 \u05DB\u05D4\u05DF")]
    [InlineData("\u0645\u062D\u0645\u062F \u0639\u0644\u064A")]
    [InlineData("\u05D9\u05E2\u05E7\u05D1 \u05DC\u05D5\u05D9")]
    [InlineData("Tr\u1EA7n Th\u1ECB Ng\u1ECDc \u00C1nh")]
    [InlineData("\u0905\u0928\u093F\u0924\u093E \u0936\u0930\u094D\u092E\u093E")]
    [InlineData("\u092A\u094D\u0930\u093F\u092F\u0902\u0915\u093E")]
    [InlineData("\u09B0\u09AC\u09C0\u09A8\u09CD\u09A6\u09CD\u09B0")]
    [InlineData("\u0BAE\u0BC0\u0BA9\u0BBE")]
    [InlineData("\u0E2A\u0E21\u0E0A\u0E32\u0E22 \u0E43\u0E08\u0E14\u0E35")]
    [InlineData("\u0E01\u0E34\u0E48\u0E07\u0E41\u0E01\u0E49\u0E27")]
    [InlineData("\u674E\u5C0F\u9F8D")]
    [InlineData("\u4F50\u3005\u6728 \u592A\u90CE")]
    [InlineData("\u30B1\u30EA\u30FC")]
    [InlineData("\uFF94\uFF8F\uFF80\uFF9E")]
    [InlineData("\uAE40\uBBFC\uC218")]
    [InlineData("\uD840\uDC0B\uD840\uDC0C")]
    [InlineData("")]
    public void A_name_of_letters_spaces_hyphens_and_dots_is_given_as_it_is_in_any_script(string name) =>
        Assert.Equal(name, PlainValues.Name(name));

    /// <summary>A letter and the marks written after it are answered as the one letter they are, where there is one.</summary>
    [Theory]
    [InlineData("Jose\u0301 Nun\u0303ez", "Jos\u00E9 Nu\u00F1ez")]
    [InlineData("Nguye\u0302\u0303n Va\u0306n An", "Nguy\u1EC5n V\u0103n An")]
    [InlineData("Tra\u0302\u0300n Thi\u0323", "Tr\u1EA7n Th\u1ECB")]
    [InlineData("\u0418\u0306\u043E\u0432\u0430\u043D", "\u0419\u043E\u0432\u0430\u043D")]
    [InlineData("\u095B\u093E\u0915\u093F\u0930", "\u091C\u093C\u093E\u0915\u093F\u0930")]
    [InlineData("\uFB2A\u05E8\u05D4", "\u05E9\u05C1\u05E8\u05D4")]
    [InlineData("\u1112\u1161\u11AB", "\uD55C")]
    public void A_name_is_given_composed(string name, string composed) =>
        Assert.Equal(composed, PlainValues.Name(name));

    [Theory]
    [InlineData("Siobhan O'Brien")]
    [InlineData("Siobhan O\u2019Brien")]
    [InlineData("Siobhan O\u2018Brien")]
    [InlineData("Siobhan O\u02BCBrien")]
    [InlineData("Ka\u02BBiulani")]
    [InlineData("Ka\u02BFiulani")]
    [InlineData("Mar\u02B9ya")]
    [InlineData("Mar\u02BAya")]
    [InlineData("Ts\uA78Cib")]
    [InlineData("\u0149ka")]
    [InlineData("Anahit\u055A")]
    [InlineData("Anahit\u0559")]
    [InlineData("\u05D2\u05F3\u05D5\u05E8\u05D2")]
    [InlineData("Marta\uFF07s")]
    [InlineData("Marta \"Mar\" Alvarez")]
    [InlineData("Marta \u201CMar\u201D Alvarez")]
    [InlineData("Marta \u00ABMar\u00BB Alvarez")]
    [InlineData("Marta `Mar` Alvarez")]
    [InlineData("Marta \u00B4Mar\u00B4 Alvarez")]
    [InlineData("Alvarez, Marta")]
    [InlineData("Marta Alvarez (Example)")]
    [InlineData("Marta Alvarez | Example")]
    [InlineData("Marta & Ada")]
    [InlineData("Marta; Ada")]
    [InlineData("Marta/Ada")]
    [InlineData("Marta_Alvarez")]
    [InlineData("marta@example.com")]
    [InlineData("Marta 2")]
    [InlineData("Marta \u0662")]
    [InlineData("Marta\u00A0Alvarez")]
    [InlineData("Marta\u3000Alvarez")]
    [InlineData("Marta\u2013Alvarez")]
    [InlineData("Marta\u2011Alvarez")]
    [InlineData("Marta\u00B7Alvarez")]
    [InlineData("Marta\tAlvarez")]
    [InlineData("Marta\r\nAlvarez")]
    [InlineData("Marta\0")]
    [InlineData("Marta\u200BAlvarez")]
    [InlineData("\u0639\u0644\u06CC\u200C\u0631\u0636\u0627")]
    [InlineData("\u202Eatram")]
    [InlineData("Marta\u00AD")]
    [InlineData("Marta\uFEFF")]
    [InlineData("\u3164")]
    [InlineData("Marta\u034F")]
    [InlineData("Marta\uFE0F")]
    [InlineData("\u0301Marta")]
    [InlineData("Marta \u0301Alvarez")]
    [InlineData("Marta\u20DD")]
    [InlineData("\uD83D\uDE80 Marta")]
    [InlineData("Marta\uD800")]
    [InlineData("-Marta")]
    [InlineData("M\u0302arta")]
    [InlineData("Mart\u0300")]
    [InlineData("Jose\u0301\u0301")]
    [InlineData("\u0915\u0301")]
    [InlineData("\u01C0Marta")]
    [InlineData("Mar\u01C1ta")]
    [InlineData("\u01C2Marta")]
    [InlineData("Marta\u01C3")]
    [InlineData("\u1E9Aba")]
    [InlineData("\u03B1\u0374")]
    [InlineData("\u07CA\u07F4")]
    [InlineData("\u07CA\u07F5")]
    [InlineData("Mar\uA788ta")]
    [InlineData("Mar\uA78Bta")]
    public void A_name_with_any_other_sign_is_not_given(string name) =>
        Assert.Null(PlainValues.Name(name));

    [Fact]
    public void Where_there_is_no_address_and_no_name_none_is_given() =>
        Assert.Equal((null, null), (PlainValues.Address(null), PlainValues.Name(null)));

    [Theory]
    [InlineData(ChannelRules.Email, "marta@example.com", "marta@example.com")]
    [InlineData(ChannelRules.Email, "siobhan.o'brien@example.com", "not_shown")]
    [InlineData(ChannelRules.Email, "https://example.com/marta", "not_shown")]
    [InlineData(ChannelRules.Phone, "+14155550100", "+14155550100")]
    [InlineData(ChannelRules.WhatsApp, "+14155550100", "+14155550100")]
    [InlineData(ChannelRules.LinkedIn, "https://www.linkedin.com/in/marta-alvarez", "https://www.linkedin.com/in/marta-alvarez")]
    [InlineData(ChannelRules.LinkedIn, "https://www.linkedin.com/in/jos\u00E9-\u00E1ngel", "not_shown")]
    [InlineData(ChannelRules.LinkedIn, "https://www.linkedin.com/in/marta?trk=a&b=c", "not_shown")]
    [InlineData("signal", "marta_a.01", "marta_a.01")]
    [InlineData("signal", "@marta_a.01", "not_shown")]
    [InlineData(ChannelRules.Email, "-marta@example.com", "not_shown")]
    [InlineData("signal", "marta alvarez", "not_shown")]
    [InlineData("signal", "https://signal.example/marta", "not_shown")]
    public void A_value_of_the_register_stands_where_it_is_plain_on_its_channel_and_is_one_word_otherwise(string channel, string value, string shown) =>
        Assert.Equal(shown, PlainValues.Registered(channel, value));

    /// <summary>A LinkedIn profile takes two signs an address does not, and no other: one row for each that an address of the web may hold.</summary>
    public static TheoryData<string> OtherProfiles =>
    [
        .. "!\"#$%&'()*,;<=>?[\\]^`{|}~ ".Select(sign => $"https://www.linkedin.com/in/marta{sign}alvarez"),
        "-https://www.linkedin.com/in/marta",
        "@marta",
    ];

    [Theory]
    [MemberData(nameof(OtherProfiles))]
    public void A_profile_with_any_other_sign_or_another_beginning_is_not_shown(string profile) =>
        Assert.Equal("not_shown", PlainValues.Registered(ChannelRules.LinkedIn, profile));

    /// <summary>
    /// A thread as a provider may answer it, value by value: the messages are named by their moments, the addresses and the
    /// name stand where they are plain, a list keeps its plain entries in their order, and everything else is as it was.
    /// </summary>
    [Fact]
    public void A_conversation_read_names_each_message_by_its_moment_and_keeps_the_plain_addresses_and_name()
    {
        var read = Thread("Siobhan O'Brien",
            Message("<CAF1x@mail.example.com>", "2026-09-29T08:00:00.000Z", "sdr@vendor.example", Array("siobhan.o'brien@example.com", "marta@example.com"), Array("ada@example.com", "\"first last\"@example.com"), new JsonArray()),
            Message(null, "2026-10-03T07:41:09Z", "siobhan.o'brien@example.com", null, Array("a&b@example.com"), null),
            Message("9", null, "Siobhan O'Brien", Array("marta@example.com"), null, null));
        var before = read.DeepClone();

        var answered = PlainValues.Result("conversation.get", read)!;

        var expected = Thread(null,
            Message("at-2026-09-29T08:00:00.000Z", "2026-09-29T08:00:00.000Z", "sdr@vendor.example", Array("marta@example.com"), Array("ada@example.com"), new JsonArray()),
            Message("at-2026-10-03T07:41:09Z", "2026-10-03T07:41:09Z", null, null, new JsonArray(), null),
            Message(null, null, null, Array("marta@example.com"), null, null));
        Assert.Equal(expected.ToJsonString(), answered.ToJsonString());
        Assert.Equal(before.ToJsonString(), read.ToJsonString());
        Assert.Empty(OutcomeContract.CheckResult(OperationCatalog.Find("conversation.get")!, answered));
    }

    [Fact]
    public void A_conversation_read_that_names_its_person_plainly_keeps_the_name()
    {
        var read = Thread("Marta Alvarez", Message("1", "2026-09-29T08:00:00.000Z", "marta@example.com", null, null, null));

        Assert.Equal("Marta Alvarez", (string?)PlainValues.Result("conversation.get", read)!["thread"]!["contact"]!["name"]);
    }

    /// <summary>The person's identifier is the provider's word for them, an address at some: it stands where it is plain as an address is.</summary>
    [Theory]
    [InlineData("48211", "48211")]
    [InlineData("marta@example.com", "marta@example.com")]
    [InlineData("siobhan.o'brien@example.com", null)]
    [InlineData("@marta", null)]
    [InlineData(null, null)]
    public void The_person_s_identifier_stands_where_it_is_plain_and_the_thread_s_as_it_is(string? person, string? shown)
    {
        const string InThread = "<root;1@mail.example.com>";
        var (read, listed) = (Thread("Marta Alvarez"), Threads("Marta Alvarez"));
        foreach (var thread in new[] { read["thread"]!, listed["items"]![0]! })
        {
            thread["external_id"] = InThread;
            thread["contact"]!["external_id"] = person;
        }

        foreach (var (operation, thread) in new[] { ("conversation.get", PlainValues.Result("conversation.get", read)!["thread"]!), ("conversation.list", PlainValues.Result("conversation.list", listed)!["items"]![0]!) })
        {
            Assert.Equal((operation, InThread, shown), (operation, (string?)thread["external_id"], (string?)thread["contact"]!["external_id"]));
        }
    }

    /// <summary>The provider's word for how a message went stands where it is plain as an address is.</summary>
    [Theory]
    [InlineData("250", "250")]
    [InlineData("5.1.1", "5.1.1")]
    [InlineData("550 no such user", null)]
    [InlineData("<250>", null)]
    [InlineData("-250", null)]
    [InlineData(null, null)]
    public void A_message_s_status_code_stands_where_it_is_plain(string? code, string? shown)
    {
        var read = Thread("Ada", Message("1", "2026-09-29T08:00:00.000Z", "marta@example.com", null, null, null));
        read["messages"]![0]!["vendor"]!["status_code"] = code;

        var answered = PlainValues.Result("conversation.get", read)!;

        Assert.Equal(new JsonObject { ["state"] = "ok", ["status_code"] = shown, ["ai_sent_type"] = null }.ToJsonString(), answered["messages"]![0]!["vendor"]!.ToJsonString());
        Assert.Empty(OutcomeContract.CheckResult(OperationCatalog.Find("conversation.get")!, answered));
    }

    [Fact]
    public void A_list_of_conversations_keeps_the_plain_names_and_everything_else()
    {
        var listed = Threads("Marta Alvarez", "Siobhan O'Brien", null);
        listed["items"]!.AsArray().Add(Threads("Ada")["items"]![0]!.DeepClone());
        listed["items"]![3]!["contact"] = null;
        var before = listed.DeepClone();

        var answered = PlainValues.Result("conversation.list", listed)!;

        var expected = Threads("Marta Alvarez", null, null, "Ada");
        expected["items"]![3]!["contact"] = null;
        Assert.Equal(expected.ToJsonString(), answered.ToJsonString());
        Assert.Equal(before.ToJsonString(), listed.ToJsonString());
        Assert.Empty(OutcomeContract.CheckResult(OperationCatalog.Find("conversation.list")!, answered));
    }

    /// <summary>Every example of a read the contracts publish, answered to a run: still a result of its operation.</summary>
    [Theory]
    [InlineData("conversation.get")]
    [InlineData("conversation.list")]
    public void Every_published_example_of_a_read_still_satisfies_its_contract(string operation)
    {
        var contract = OperationCatalog.Find(operation)!;
        var read = 0;
        foreach (var file in Directory.EnumerateFiles(Path.Combine(RepositoryTree.Root(), "docs", "contracts", "fixtures", operation), "outcome-*.json"))
        {
            if (JsonNode.Parse(File.ReadAllText(file))!["outcome"]?["result"] is not { } result || OutcomeContract.CheckResult(contract, result).Count > 0)
            {
                continue;
            }

            var problems = OutcomeContract.CheckResult(contract, PlainValues.Result(operation, result));
            Assert.True(problems.Count == 0, $"{Path.GetFileName(file)}: {string.Join("; ", problems.Select(problem => problem.Pointer + " " + problem.Message))}");
            read++;
        }

        Assert.True(read >= 4, $"{operation} has {read} published result(s).");
    }

    /// <summary>A shape no contract publishes is answered as nothing where one of the values would stand, never as it is.</summary>
    [Theory]
    [InlineData("""["a&b@example.com"]""", "null")]
    [InlineData("""{"thread":"a&b","messages":"a&b"}""", """{"thread":null,"messages":null}""")]
    [InlineData("""{"thread":{"contact":"a&b"},"messages":["a&b"]}""", """{"thread":{"contact":null},"messages":[]}""")]
    [InlineData(
        """{"thread":{"contact":{"name":["a&b"]}},"messages":[{"external_id":"a&b","sent_at":7,"from":{"a":"&"},"to":"a&b","cc":[["a&b"],7,"b@example.com"]}]}""",
        """{"thread":{"contact":{"name":null}},"messages":[{"external_id":null,"sent_at":7,"from":null,"to":null,"cc":["b@example.com"]}]}""")]
    public void A_shape_no_contract_publishes_is_answered_as_nothing_where_a_value_would_stand(string stored, string answered) =>
        Assert.Equal(answered, PlainValues.Result("conversation.get", JsonNode.Parse(stored))?.ToJsonString() ?? "null");

    [Theory]
    [InlineData(null)]
    [InlineData("message.send")]
    [InlineData("sender.list")]
    public void Any_other_result_is_the_one_that_is_stored(string? operation)
    {
        var result = new JsonObject { ["messages"] = Array("a&b@example.com") };

        Assert.Same(result, PlainValues.Result(operation, result));
        Assert.Null(PlainValues.Result(operation, null));
    }

    [Fact]
    public void A_read_with_no_result_yet_has_none() =>
        Assert.Null(PlainValues.Result("conversation.get", null));

    [Theory]
    [InlineData(JournalKinds.SuppressionAdded, "email", "marta@example.com", "marta@example.com")]
    [InlineData(JournalKinds.SuppressionAdded, "email", "siobhan.o'brien@example.com", "not_shown")]
    [InlineData(JournalKinds.SuppressionRemoved, "email", "siobhan.o'brien@example.com", "not_shown")]
    [InlineData(JournalKinds.SuppressionRemoved, "linkedin", "https://www.linkedin.com/in/marta", "https://www.linkedin.com/in/marta")]
    public void A_line_about_the_register_shows_its_value_as_the_register_does(string kind, string channel, string value, string shown)
    {
        var line = Line(kind, channel, new JsonObject { ["channel"] = channel, ["value"] = value });

        var answered = PlainValues.Of(line);

        Assert.Equal(new JsonObject { ["channel"] = channel, ["value"] = shown }.ToJsonString(), answered.New!.ToJsonString());
        Assert.Equal(value, (string?)line.New!["value"]);
        AssertDocumented(answered);
    }

    /// <summary>
    /// A verdict is kept under the name it was recorded with, a moment's or the provider's own, and is found by it: the line
    /// says that name where it is a moment's or plain as an address is, and the moment the reply came otherwise.
    /// </summary>
    [Theory]
    [InlineData("at-2026-10-03T08:14:00.000Z", "at-2026-10-03T08:14:00.000Z")]
    [InlineData("at-2026-10-03T08:14:00Z", "at-2026-10-03T08:14:00Z")]
    [InlineData("msg-77310", "msg-77310")]
    [InlineData("77310", "77310")]
    [InlineData("CAG7y.77_1+2@mail.example.com", "CAG7y.77_1+2@mail.example.com")]
    [InlineData("at-noon", "at-noon")]
    [InlineData("<CAG7y@mail.example.com>", "at-2026-10-03T08:14:00.123Z")]
    [InlineData("urn:message:77310", "at-2026-10-03T08:14:00.123Z")]
    [InlineData("msg 77310", "at-2026-10-03T08:14:00.123Z")]
    [InlineData("msg-\u0667\u0667", "at-2026-10-03T08:14:00.123Z")]
    [InlineData("at-2026-10-03T08:14:00Z&", "at-2026-10-03T08:14:00.123Z")]
    [InlineData("AT-2026-10-03T08:14:00Z", "at-2026-10-03T08:14:00.123Z")]
    [InlineData("at-2026-10-03 08:14:00Z", "at-2026-10-03T08:14:00.123Z")]
    [InlineData("-77310", "at-2026-10-03T08:14:00.123Z")]
    public void A_verdict_s_line_keeps_the_name_it_was_recorded_with_where_that_is_a_moment_or_plain(string messageId, string shown)
    {
        var (key, _, said) = Tests.Journal.DocumentedLines.Body(JournalKinds.ReplyClassified);
        said!["message_id"] = messageId;
        said["message_at"] = "2026-10-03T08:14:00.123Z";
        var line = Line(JournalKinds.ReplyClassified, key!, said.AsObject());
        var before = said.ToJsonString();

        var answered = PlainValues.Of(line);

        Assert.Equal(shown, (string?)answered.New!["message_id"]);
        Assert.Equal(before, line.New!.ToJsonString());
        var rest = answered.New.DeepClone();
        rest["message_id"] = messageId;
        Assert.Equal(before, rest.ToJsonString());
        AssertDocumented(answered);
    }

    [Fact]
    public void A_verdict_s_line_with_no_moment_and_no_plain_name_says_there_is_one()
    {
        var line = Line(JournalKinds.ReplyClassified, "key", new JsonObject { ["message_id"] = "<CAG7y@mail.example.com>", ["message_at"] = null });

        Assert.Equal("""{"message_id":"not_shown","message_at":null}""", PlainValues.Of(line).New!.ToJsonString());
    }

    /// <summary>
    /// The line of an edit of a reply's arguments holds them as they were and as they are: the message they answer is named
    /// where its identifier is plain, and nothing else in them changes.
    /// </summary>
    [Fact]
    public void The_line_of_an_edited_reply_names_the_message_it_answers_where_that_is_plain()
    {
        static JsonObject Input(string body, string? message) => message is null
            ? new() { ["body"] = body }
            : new() { ["body"] = body, ["reply_to_message"] = new JsonObject { ["external_id"] = message } };
        var line = Line(JournalKinds.WorkItemContextUpdated, "input", Input("Friday & Monday", "msg-77310")) with { Old = Input("Thursday", "<CAG7y@mail.example.com>") };
        var before = line.Old!.ToJsonString();

        var answered = PlainValues.Of(line);

        Assert.Equal(Input("Thursday", "not_shown").ToJsonString(), answered.Old!.ToJsonString());
        Assert.Equal(Input("Friday & Monday", "msg-77310").ToJsonString(), answered.New!.ToJsonString());
        Assert.Equal(before, line.Old!.ToJsonString());

        foreach (var other in new[] { line with { Key = "notes" }, line with { WorkItemOperation = "message.send" } })
        {
            Assert.Same(other, PlainValues.Of(other));
        }

        var never = line with { Old = null, New = Input("Thursday", null) };
        Assert.Equal(never, PlainValues.Of(never));
    }

    [Fact]
    public void Any_other_line_is_the_one_that_is_stored()
    {
        var line = Line("observation", "value", new JsonObject { ["value"] = "siobhan.o'brien@example.com" });

        Assert.Same(line, PlainValues.Of(line));
    }

    [Fact]
    public void An_entry_of_the_register_keeps_its_id_its_channel_its_reason_and_its_moment()
    {
        var entry = new SuppressionDto("sup_1", "email", "siobhan.o'brien@example.com", "asked by phone", DateTimeOffset.UnixEpoch);

        Assert.Equal(entry with { Value = "not_shown" }, PlainValues.Of(entry));
        Assert.Equal(new SuppressionRemovedDto("email", "not_shown", true), PlainValues.Of(new SuppressionRemovedDto("email", "siobhan.o'brien@example.com", true)));
    }

    private static JournalEntryDto Line(string kind, string key, JsonObject updated) =>
        new("jrn_1", DateTimeOffset.UnixEpoch, new ActorRef(ActorType.Human, "ada"), kind, null, null, null, key, null, updated, null);

    private static void AssertDocumented(JournalEntryDto line)
    {
        var problems = JournalKindCatalog.Find(line.Kind)!.CheckBody(line.Key, line.Old, line.New);
        Assert.True(problems.Count == 0, string.Join("; ", problems.Select(problem => problem.Pointer + " " + problem.Message)));
    }

    private static JsonArray Array(params string[] values) => [.. values.Select(value => (JsonNode?)JsonValue.Create(value))];

    private static JsonObject Thread(string? name, params JsonNode[] messages) => new()
    {
        ["thread"] = new JsonObject
        {
            ["external_id"] = "501",
            ["channel"] = "email",
            ["subject"] = "Re: Q3 & the \"pilot\"",
            ["contact"] = new JsonObject { ["external_id"] = "48211", ["name"] = name },
            ["campaign_external_id"] = "7714",
            ["unread"] = true,
            ["vendor"] = new JsonObject { ["category"] = new JsonObject { ["id"] = "3", ["name"] = "Interested" }, ["has_ai_draft"] = false },
        },
        ["messages"] = new JsonArray([.. messages]),
        ["has_more"] = false,
        ["vendor"] = new JsonObject { ["ordering"] = "oldest_first" },
    };

    private static JsonObject Message(string? id, string? sentAt, string? from, JsonArray? to, JsonArray? cc, JsonArray? bcc) => new()
    {
        ["external_id"] = id,
        ["direction"] = "inbound",
        ["sent_at"] = sentAt,
        ["from"] = from,
        ["to"] = to,
        ["cc"] = cc,
        ["bcc"] = bcc,
        ["subject"] = "Re: Q3 & the \"pilot\"",
        ["body"] = "<p>Thanks \u2014 could we talk on Thursday? siobhan.o'brien@example.com</p>",
        ["truncated"] = false,
        ["vendor"] = new JsonObject { ["state"] = "ok", ["status_code"] = null, ["ai_sent_type"] = null },
    };

    private static JsonObject Threads(params string?[] names) => new()
    {
        ["items"] = new JsonArray([.. names.Select(name => new JsonObject
        {
            ["external_id"] = "501",
            ["channel"] = "email",
            ["subject"] = "Re: Q3 & the \"pilot\"",
            ["preview"] = "Thanks & regards, siobhan.o'brien@example.com",
            ["last_activity_at"] = "2026-10-03T07:41:09Z",
            ["unread"] = true,
            ["contact"] = new JsonObject { ["external_id"] = "48211", ["name"] = name },
            ["campaign_external_id"] = null,
            ["has_meeting_intent"] = null,
            ["vendor"] = new JsonObject { ["is_last_message_planned"] = false, ["state"] = null, ["category"] = null },
        })]),
        ["has_more"] = false,
        ["vendor"] = new JsonObject { ["ordering"] = "last_activity_desc" },
    };
}
