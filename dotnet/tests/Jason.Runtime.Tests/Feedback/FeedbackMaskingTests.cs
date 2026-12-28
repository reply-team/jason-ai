using System.Text.Json;
using System.Text.Json.Nodes;
using Jason.Runtime.Feedback.Masking;
using Jason.Runtime.Persistence;

namespace Jason.Runtime.Tests.Feedback;

/// <summary>
/// The masking of a feedback item over whatever text arrives: Jason's contacts, anybody else's ways to be reached, and
/// what names the machine, each replaced by its mark, and the preview's check that finds what is left. Every person,
/// company, address and number here is made up, and every key only has a real one's shape.
/// </summary>
public sealed class FeedbackMaskingTests
{
    private static readonly MachineNames Nobody = new(string.Empty, string.Empty, null, null, string.Empty, string.Empty, null);

    private static readonly MaskedContact[] Contacts =
    [
        new("Mateo", "Ruiz", "Soluna", [new("email", "mateo@soluna.example"), new("linkedin", "https://www.linkedin.com/in/mateo-ruiz-example"), new("phone", "+525512345678")]),
        new("Ines", "Okafor", "Brightline Capital", [new("email", "ines@brightline.example")]),
    ];

    private static readonly MachineNames Mac = new("/Users/rilo", "/Users/rilo/.jason", null, null, "rilo", "Rilos-MacBook-Pro.local", null);

    private static readonly MachineNames Linux = new("/home/rilo", "/home/rilo/.jason", null, null, "rilo", "rilo-laptop", null);

    private static FeedbackMasking Masking(params MaskedContact[] contacts) => new(Nobody, contacts);

    private static string Mask(string text) => Mask(new FeedbackMasking(Nobody, Contacts), text);

    private static string Mask(FeedbackMasking masking, string text) => masking.Mask(text, new MaskingScope());

    private static MaskedContact Person(string first, string last, string? company = null) => new(first, last, company, []);

    private static MaskedContact Channel(string channel, string value) => new(string.Empty, string.Empty, string.Empty, [new(channel, value)]);

    /// <summary>What the check finds in a text no masking wrote: anything counted means no mark is given.</summary>
    private static int Found(FeedbackMasking masking, string text) => masking.StillFound(text, new HashSet<string>()).Values.Sum();

    /// <summary>Masks the text and holds the result to the check: what masking writes, the check never refuses.</summary>
    private static string MaskedAndClean(FeedbackMasking masking, string text)
    {
        var scope = new MaskingScope();
        var masked = masking.Mask(text, scope);
        Assert.Empty(masking.StillFound(masked, scope.Written));
        return masked;
    }

    /// <summary>
    /// Catches a contact's name, company or way to be reached reaching the team, a way to be reached that holds what JSON
    /// would read as an escape among them, such a way under four letters erasing a word wherever it stands, and a person
    /// numbered twice.
    /// </summary>
    [Fact]
    public void A_contact_s_name_company_and_ways_to_reach_them_are_numbered_in_reading_order()
    {
        var masked = MaskedAndClean(
            new FeedbackMasking(Nobody, Contacts),
            "Add Mateo Ruiz (mateo@soluna.example, +525512345678) from Soluna; see https://www.linkedin.com/in/mateo-ruiz-example. Then Ines at Brightline Capital.");

        Assert.Equal("Add Contact-1 ([Contact-1 email], [Contact-1 phone]) from Company-1; see [Contact-1 linkedin]. Then Contact-2 at Company-2.", masked);
        Assert.Equal("Contact-1 said hi to Contact-1", Mask("Mateo said hi to Mateo"));
        Assert.Equal("[Contact-1 email] wrote before Contact-2 and Contact-1", Mask("ines@brightline.example wrote before Mateo and Ines"));

        // A value listed with what JSON would read as an escape, as a JSON export pasted into the list leaves it, is found as
        // it is typed and as JSON writes it.
        var typed = Masking(new MaskedContact("Juno", "Dale", null, [new("skype", @"CORP\ubeef"), new("twitter", @"@x\u00e9_y")]));
        var text = @"ping CORP\ubeef or @x\u00e9_y now";
        var reached = "ping [Contact-1 skype] or [Contact-1 twitter] now";
        Assert.Equal(reached, MaskedAndClean(typed, text));
        Assert.Equal(JsonSerializer.Serialize(new { text = reached }), MaskedAndClean(typed, JsonSerializer.Serialize(new { text })));

        // Its length is that of the letters it stands for: a way to be reached under four letters is not looked for, so a
        // Skype name listed as \u00E9t\u00E9, été, is not every "été" of a text, as it is not when listed in letters.
        foreach (var skype in new[] { "été", @"\u00E9t\u00E9" })
        {
            Assert.Equal("à l'été prochain", MaskedAndClean(Masking(new MaskedContact("Juno", "Dale", null, [new("skype", skype)])), "à l'été prochain"));
        }
    }

    /// <summary>Catches the numbers restarting between an item's title, text and quote, so one person reads as two.</summary>
    [Fact]
    public void One_scope_numbers_the_same_person_alike_across_an_item_s_parts()
    {
        var masking = new FeedbackMasking(Nobody, Contacts);
        var scope = new MaskingScope();

        Assert.Equal("Contact-1 is stuck", masking.Mask("Ines is stuck", scope));
        Assert.Equal("Contact-2 and Contact-1 at Company-1", masking.Mask("Mateo and Ines at Brightline", scope));
        Assert.Equal(3, scope.Counts[MaskKind.Contact]);
        Assert.Equal(1, scope.Counts[MaskKind.Company]);
        Assert.Equal(["Company-1", "Contact-1", "Contact-2"], scope.Written.Order(StringComparer.Ordinal));
    }

    /// <summary>
    /// Catches an address passing because it was pasted with characters nobody sees: it reads as the address, and a
    /// contact's is held without them, so it is masked whole wherever they stand, a contact's as the contact's.
    /// </summary>
    [Theory]
    [InlineData("ask ines\u200B@brightline.example, twice", "ask [Contact-1 email], twice")]
    [InlineData("\uFEFFines@bright\u00ADline.example\u2060 said", "\uFEFF[Contact-1 email]\u2060 said")]
    [InlineData("in\u200Des%40brightline.exam\uDB40\uDD00ple", "[Contact-1 email]")]
    [InlineData("bob\uFE0F@acme.example wrote", "[email] wrote")]
    public void An_address_pasted_with_characters_nobody_sees_is_masked_whole(string text, string masked) =>
        Assert.Equal(masked, MaskedAndClean(new FeedbackMasking(Nobody, Contacts), text));

    /// <summary>
    /// Catches the second of two addresses passing in part where nothing but a character nobody sees stands between them, as
    /// a page puts one where a line may break: without it the two run into one, whose end is not where either ends. Both go
    /// whole, whichever of them is a contact's, and so does the text beside an address that such a character cuts in two.
    /// </summary>
    [Theory]
    [InlineData("\u200B")]
    [InlineData("\u2800")]
    [InlineData("\u3164")]
    [InlineData("\uFEFF")]
    [InlineData("\u2060")]
    [InlineData("\u0085")]
    [InlineData("\u200D")]
    public void Two_addresses_with_nothing_but_a_character_nobody_sees_between_them_are_both_masked_whole(string between)
    {
        var masking = new FeedbackMasking(Nobody, Contacts);

        Assert.Equal("to [email], twice", MaskedAndClean(masking, $"to x@acme.example{between}ines@brightline.example, twice"));
        Assert.Equal("to [email], twice", MaskedAndClean(masking, $"to ines@brightline.example{between}x@acme.example, twice"));
        Assert.Equal("to [email], twice", MaskedAndClean(masking, $"to i{between}nes@brightline.example{between}x@acme.example{between}y@acme.example, twice"));
    }

    /// <summary>
    /// Catches anybody else's address, number or LinkedIn page, or a key, passing because they are not a contact, or
    /// because of how an address or JSON writes them: a number's groups parted otherwise than by a space, a hyphen or a
    /// dot, or its digits of another script, a plus sign as <c>\u002B</c>, in a number or an address, an apostrophe, an
    /// ampersand or a backtick in an address, as it stands or as JSON writes it, JSON inside JSON among them, a
    /// contact's address then losing its own mark, a number right after an escape JSON writes, a short one or one in
    /// four digits, JSON inside JSON's too, an address right after an angle bracket's or a quote's escape taking the
    /// escape's end into its mark and leaving a backslash, a contact's then losing its own mark, an at sign as
    /// <c>%40</c>, a page of LinkedIn's Sales Navigator or Recruiter, a company's page, or its short address; two
    /// addresses that touch leaving one of them out; and a quote round an address, JSON inside JSON among them, taken
    /// into its mark.
    /// </summary>
    [Fact]
    public void Anybody_else_s_address_number_and_linkedin_page_and_a_key_go_by_their_shape()
    {
        var masking = new FeedbackMasking(Nobody, Contacts);

        Assert.Equal(
            "mail [email] or [phone], key [secret], token: [secret], [linkedin]",
            MaskedAndClean(masking, "mail bob@acme.example or +1 (415) 555-0101, key sk" + "-abcdefghijklmnopqrstuv, token: abcdef0123456789xyz, https://linkedin.com/in/someone-else"));
        Assert.Equal("see [linkedin]", Mask("see linkedin.com/in/someone-else"));
        Assert.Equal("see [linkedin]", Mask("see www.linkedin.com/company/acme"));
        Assert.Equal(
            "see [linkedin] and [Contact-1 linkedin]",
            MaskedAndClean(Masking(new MaskedContact("Juno", "Dale", null, [new("linkedin", "https://www.linkedin.com/company/dale-pottery-example")])), "see linkedin.com/company/acme-labs-example and https://www.linkedin.com/company/dale-pottery-example"));
        Assert.Equal("mail [email] today", MaskedAndClean(masking, "mail bob@acme.example-ines@brightline.example today"));
        Assert.Equal("call [phone]", Mask("call 415-555-0101"));
        Assert.Equal("call [phone]", Mask("call 415 555 0101"));
        Assert.Equal("call [phone]", Mask("call +1\u00A0415\u00A0555\u00A00101"));
        Assert.Equal("call [phone]", Mask("call 415\u202F555\u202F0101"));
        Assert.Equal("{\"phone\":\"[phone]\"}", MaskedAndClean(masking, JsonSerializer.Serialize(new { phone = "+44 20 7946 0123" })));

        // With the separators and digits a contact's number is found with: another dash, a slash, an ideographic space, the
        // digits of another script; the last group is never left beside the mark.
        foreach (var number in new[]
        {
            "+44 20 7946\u20130958",
            "+49 30/1234567",
            "+\uFF14\uFF19\u3000\uFF13\uFF10\u3000\uFF11\uFF12\uFF13\uFF14\uFF15\uFF16\uFF17",
            "(415) 555\u20130101",
            "415\u2013555\u20130101",
        })
        {
            Assert.Equal("call [phone] today", MaskedAndClean(masking, $"call {number} today"));
        }

        // Right after an escape JSON writes, a short one, a line break's, a carriage return's, a tab's, a backspace's or a
        // form feed's, or a character's in four digits, a number begins as after a space, and JSON inside JSON's too,
        // whose escape before it and whose plus sign each hold two backslashes; a letter glued to it still makes it a word.
        foreach (var escape in new[] { "\\n", "\\r", "\\t", "\\b", "\\f", "\\u003E", "\\u003e", "\\\\n" })
        {
            foreach (var number in new[] { "+44 20 7946 0958", "415-555-0101" })
            {
                Assert.Equal($"{{\"body\":\"Thanks{escape}[phone]\"}}", MaskedAndClean(masking, $"{{\"body\":\"Thanks{escape}{number}\"}}"));
            }
        }

        Assert.Equal(JsonSerializer.Serialize(new { body = "Thanks\n[phone]" }), MaskedAndClean(masking, JsonSerializer.Serialize(new { body = "Thanks\n+44 20 7946 0958" })));
        Assert.Equal(
            JsonSerializer.Serialize(new { log = JsonSerializer.Serialize(new { body = "Thanks\n[phone]" }) }),
            MaskedAndClean(masking, JsonSerializer.Serialize(new { log = JsonSerializer.Serialize(new { body = "Thanks\n+44 20 7946 0958" }) })));
        foreach (var glued in new[] { "Thanksn+44 20 7946 0958", "Thanksxn415-555-0101" })
        {
            Assert.Equal(glued, Mask(masking, glued));
        }

        Assert.Equal("mail [email] or [Contact-1 email]", MaskedAndClean(masking, "mail bob%40acme.example or ines%40brightline.example"));
        var plus = Masking(new MaskedContact("Juno", "Dale", null, [new("email", "jdoe+crm@example.com")]));
        Assert.Equal("mail [email] or [Contact-1 email]", MaskedAndClean(plus, "mail bob\\u002Bx@acme.example or jdoe\\u002bcrm@example.com"));
        Assert.Equal("{\"to\":\"[Contact-1 email]\"}", MaskedAndClean(plus, JsonSerializer.Serialize(new { to = "jdoe+crm@example.com" })));

        // An apostrophe, an ampersand or a backtick inside a local part, as it stands or as JSON's default encoder writes it;
        // before the local part one is the text's own, a quote round the address or a code span.
        foreach (var address in new[] { "jane.o'neil@example.com", "jane.o\\u0027neil@example.com", "tom&jerry@example.com", "tom\\u0026jerry@example.com", "jo`e@example.com", "jo\\u0060e@example.com" })
        {
            Assert.Equal("mail [email] today", MaskedAndClean(masking, $"mail {address} today"));
        }

        foreach (var (text, masked) in new[]
        {
            ("mail 'jane@example.com'", "mail '[email]'"),
            ("it's jane@example.com", "it's [email]"),
            ("see `jane@example.com`", "see `[email]`"),
            (JsonSerializer.Serialize(new { to = "'jane@example.com'" }), "{\"to\":\"\\u0027[email]\\u0027\"}"),
            ("mail \\u0027@example.com", "mail [email]"),
        })
        {
            Assert.Equal(masked, MaskedAndClean(masking, text));
        }

        // The same in JSON inside JSON, which doubles the escape's backslash, an inner character ending the local part too,
        // and a quote round the address the text's own.
        Func<string, string>[] nested =
        [
            value => JsonSerializer.Serialize(new { log = JsonSerializer.Serialize(new { to = value }) }),
            value => JsonSerializer.Serialize(new { log = JsonSerializer.Serialize(new { log = JsonSerializer.Serialize(new { to = value }) }) }),
        ];
        foreach (var deeper in nested)
        {
            foreach (var address in new[] { "jane'@example.com", "jane.o'neil@example.com", "tom&@example.com" })
            {
                Assert.Equal(deeper("mail [email]"), MaskedAndClean(masking, deeper($"mail {address}")));
            }

            Assert.Equal(deeper("mail '[email]'"), MaskedAndClean(masking, deeper("mail 'jane@example.com'")));
        }

        var apostrophe = Masking(new MaskedContact("Juno", "Dale", null, [new("email", "jane.o'neil@example.com")]));
        Assert.Equal("mail [Contact-1 email]", MaskedAndClean(apostrophe, "mail jane.o'neil@example.com"));
        Assert.Equal("{\"to\":\"[Contact-1 email]\"}", MaskedAndClean(apostrophe, JsonSerializer.Serialize(new { to = "jane.o'neil@example.com" })));

        // Right after a value, with only an inner character between them, an address the walk back takes from inside that
        // value takes the whole value into its mark: a contact's name, a contact's number or anybody's, and a value that
        // stands against the one it takes, as a contact's Skype name against a number.
        var jose = Masking(new MaskedContact("José", "García", null, [new("phone", "+49 30 1234567"), new("email", "jane@example.com")]));
        var skype = Masking(Channel("skype", "live:doe.415"));
        foreach (var (contact, text, masked) in new[]
        {
            (jose, "ask José García&jane@example.com", "ask [email]"),
            (jose, "José García'jane@example.com'", "[email]'"),
            (jose, "García-jane.o`neil@example.com", "[email]"),
            (jose, "030 1234567&jane@example.com", "[email]"),
            (jose, "030/1234567&jane@example.com", "[email]"),
            (jose, "call (415) 555-0101'bob@acme.example'", "call [email]'"),
            (skype, "live:doe.415 555 0101&bob@acme.example", "[email]"),
        })
        {
            Assert.Equal(masked, MaskedAndClean(contact, text));
        }

        // An address in angle brackets, as the runtime's own JSON writes one, or in quotes, as JSON inside JSON writes
        // a value, begins after the bracket's or the quote's escape, which stays whole, a contact's as the contact's;
        // such an escape directly before the at sign stays in the mark, which leaves no address without it, and so does
        // a quote of the text's own between the escape and the address.
        var jane = Masking(new MaskedContact("Juno", "Dale", null, [new("email", "jane@example.com")]));
        foreach (var (address, contact) in new[] { (masking, "[email]"), (jane, "[Contact-1 email]") })
        {
            foreach (var (text, masked) in new[]
            {
                (JsonSerializer.Serialize(new { to = "<jane@example.com>" }), $"{{\"to\":\"\\u003C{contact}\\u003E\"}}"),
                ("{\"to\":\"\\u003cjane@example.com\\u003e\"}", $"{{\"to\":\"\\u003c{contact}\\u003e\"}}"),
                (JsonSerializer.Serialize(new { log = JsonSerializer.Serialize(new { to = "jane@example.com" }) }), JsonSerializer.Serialize(new { log = JsonSerializer.Serialize(new { to = contact }) })),
            })
            {
                Assert.Equal(masked, MaskedAndClean(address, text));
            }
        }

        Assert.Equal("mail \\[email]", MaskedAndClean(masking, "mail \\u0022@example.com"));
        Assert.Equal("mail \\u0022[email]'", MaskedAndClean(masking, "mail \\u0022'jane@example.com'"));
        foreach (var page in new[]
        {
            "https://www.linkedin.com/sales/lead/ACwAAA1b2C3d4E5,NAME_SEARCH,x9Yz",
            "https://www.linkedin.com/sales/people/ACwAAA1b2C3d4E5",
            "https://www.linkedin.com/talent/profile/AEMAAA1b2C3d4E5",
            "linkedin.com/recruiter/profile/123456789",
            "https://lnkd.in/dQ4w9WgX",
        })
        {
            Assert.Equal("see [linkedin].", MaskedAndClean(masking, $"see {page}."));
        }
    }

    /// <summary>Catches the masking eating what the team needs to reproduce a problem: ids, versions, moments, exit codes.</summary>
    [Theory]
    [InlineData("2026-11-02T14:21:07Z cmp_01K9ZZZZZZZZZZZZZZZZZZZZZZ jason 0.24.0+6b7d136 exit 1")]
    [InlineData("jason 0.32.0+9bced8f0f6c7d2c6765bd7964a20d1a28569cd2c, token authentication failed at 14:02:11")]
    [InlineData("contact cnt_01M71XGWZVFYCS0AZ93RDRTNDT, attempt att_01K9ZZZZZZZZZZZZZZZZZZZZZZ")]
    [InlineData("skills v0.33.0 (6201450), commit 9bced8f0f6c7d2c6765bd7964a20d1a28569cd2c")]
    [InlineData("jason journal list --key approvals --limit 50")]
    [InlineData("jason preference set key tone_of_voice")]
    [InlineData("the token: expired")]
    [InlineData("the token: expired\nv0.53.0 retried it")]
    [InlineData("export REPLY_API_KEY=$REPLY_API_KEY")]
    [InlineData("TOKEN=${GITHUB_TOKEN}")]
    [InlineData("the secret sauce of a good campaign")]
    [InlineData("monkey=bananas")]
    [InlineData("author: someone")]
    [InlineData("task-runner and desk-7")]
    [InlineData("PASS: test_secrets (12 tests)")]
    [InlineData("DATA_TOKEN = re.compile(r\"x\")")]
    [InlineData("token = m.group(0).strip()")]
    [InlineData("{\"api_key\": \"value\"}")]
    [InlineData("scheme://user:password@host")]
    [InlineData("API_KEY=xxxxxxxx")]
    [InlineData("error code feedback_limit_reached, retry with jason feedback send fbk_01K9ZZZZZZZZZZZZZZZZZZZZZZ")]
    [InlineData("line 123456:cmp_01JB6K8TQ2W9V4MZ0C3Y7H5NRD")]
    [InlineData("event cursor 1733140800:evt_01JB6K8TQ2W9V4MZ0C3Y7H5NRDXX")]
    [InlineData("sha 1234567:9bced8f0f6c7d2c6765bd7964a20d1a28569cd2c")]
    public void What_the_team_needs_to_reproduce_a_problem_is_kept(string text)
    {
        var masking = new FeedbackMasking(Nobody, Contacts);

        Assert.Equal(text, Mask(masking, text));
        Assert.Equal(0, Found(masking, text));
    }

    /// <summary>
    /// Catches a key, a token or a password passing because of how it was written down, a password after a user's name or
    /// an address in the same slot among them, and one in a slot written inside another, as YAML, JSON or options nest
    /// them; the rest of one left beside the mark of a value the installation holds inside it; such a value missed where it
    /// holds what JSON would read as an escape; and an item masked right refused because a word follows the mark, which the
    /// check must not read as the value.
    /// </summary>
    [Theory]
    [InlineData("REPLY_API_KEY=rk9Q2mXv7LpA3sTq", "rk9Q2mXv7LpA3sTq")]
    [InlineData("export REPLY_API_KEY=rk9Q2mXv7LpA3sTq", "rk9Q2mXv7LpA3sTq")]
    [InlineData("set API_TOKEN=abc123def whatever comes next", "abc123def", "set API_TOKEN=[secret] whatever comes next")]
    [InlineData("export API_KEY=sk" + "-abcdefghijklmnop12345 then run", "sk" + "-abcdefghijklmnop12345", "export API_KEY=[secret] then run")]
    [InlineData("JASON_RUN_TOKEN=tKn5Vb8Wc2Xd4Ye6", "tKn5Vb8Wc2Xd4Ye6")]
    [InlineData("client_secret=cs_9f8e7d6c5b4a", "cs_9f8e7d6c5b4a")]
    [InlineData("github" + "_pat_11ABCDEFG0123456789_abcdefghijklmnopqrstuvwxyz", "github" + "_pat_11ABCDEFG0123456789_abcdefghijklmnopqrstuvwxyz")]
    [InlineData("sk" + "_live_51Hx9yZ2aBcDeFgHiJkL", "sk" + "_live_51Hx9yZ2aBcDeFgHiJkL")]
    [InlineData("gh" + "p_abcdefghijklmnopqrstuvwxyz0123456789", "gh" + "p_abcdefghijklmnopqrstuvwxyz0123456789")]
    [InlineData("key sk" + "-ant-api03-abcdefghijklmnop", "sk" + "-ant-api03-abcdefghijklmnop")]
    [InlineData("xo" + "xb-1234567890-abcdefghij", "xo" + "xb-1234567890-abcdefghij")]
    [InlineData("AK" + "IAABCDEFGHIJKLMNOP", "AK" + "IAABCDEFGHIJKLMNOP")]
    [InlineData("AI" + "zaSyA1234567890abcdefghijklmnopqrstuv", "AI" + "zaSyA1234567890abcdefghijklmnopqrstuv")]
    [InlineData("gl" + "pat-abcdefghij0123456789", "gl" + "pat-abcdefghij0123456789")]
    [InlineData("jwt eyJhbGciOiJIUzI1NiJ9" + ".eyJzdWIiOiIxMjM0NTY3ODkwIn0.dozjgNryP4J3jVmNHl0w5N_XgL0n3I9PlFUP0THsR8U", "eyJhbGciOiJIUzI1NiJ9" + ".eyJzdWIiOiIxMjM0NTY3ODkwIn0.dozjgNryP4J3jVmNHl0w5N_XgL0n3I9PlFUP0THsR8U")]
    [InlineData("{\"api_key\": \"abc123def456\"}", "abc123def456")]
    [InlineData("{\"password\": \"hunterhunter\"}", "hunterhunter")]
    [InlineData("X-Api-Key: 9a8b7c6d5e4f", "9a8b7c6d5e4f")]
    [InlineData("Authorization: Bearer abcdefghijklmnop123", "abcdefghijklmnop123")]
    [InlineData("curl -H 'Authorization: token ghx0123456789abcdefghij'", "ghx0123456789abcdefghij")]
    [InlineData("jason plugin login --token tok9876543210ab", "tok9876543210ab")]
    [InlineData("--api-key=abcd1234efgh", "abcd1234efgh")]
    [InlineData("set X_TOKEN=~/key.json then ran it", "~/key.json", "set X_TOKEN=[secret] then ran it")]
    [InlineData("api_key=~/keys/k1 done", "~/keys/k1", "api_key=[secret] done")]
    [InlineData("https://api.example/v1?access_token=at0123456789&x=1", "at0123456789")]
    [InlineData("git clone https://deploy:s3cretPassw0rd@git.example/repo.git", "s3cretPassw0rd")]
    [InlineData("password: hunter2hunter2", "hunter2hunter2")]
    [InlineData("DB_PASSWORD='Tr0ub4dor&3 x'", "Tr0ub4dor&3 x")]
    [InlineData("DB_PASS=\"a b;c&d\" jason status", "a b;c&d")]
    [InlineData("API key: 4f3a9c2b1d8e7f6a5b4c3d2e", "4f3a9c2b1d8e7f6a5b4c3d2e")]
    [InlineData("Secret key: 9d8c7b6a5f4e3d2c1b0a", "9d8c7b6a5f4e3d2c1b0a")]
    [InlineData("API key = 4f3a9c2b1d8e7f6a5b4c3d2e", "4f3a9c2b1d8e7f6a5b4c3d2e")]
    [InlineData("API key = 4f3a9c2b1d8e7f6a next", "4f3a9c2b1d8e7f6a", "API key = [secret] next")]
    [InlineData("the bot's token is 7012345678" + ":AAFq3Zt8Lm2Np5Rs0Tu7Vw4Yx1Bc9De6Fgh", "7012345678" + ":AAFq3Zt8Lm2Np5Rs0Tu7Vw4Yx1Bc9De6Fgh")]
    [InlineData("curl https://api.telegram.org/bot7012345678" + ":AAFq3Zt8Lm2Np5Rs0Tu7Vw4Yx1Bc9De6Fgh/getUpdates", "7012345678" + ":AAFq3Zt8Lm2Np5Rs0Tu7Vw4Yx1Bc9De6Fgh")]
    [InlineData("DB_PASSWORD=mira.k.dev2024!", "mira.k.dev2024!", "DB_PASSWORD=[secret]", "mira.k.dev")]
    [InlineData("DB_PASS=\"abcd1234efgh rest of it\"", "abcd1234efgh rest of it", "DB_PASS=\"[secret]\"", "abcd1234efgh")]
    [InlineData("OPENAI_API_KEY=sk" + "-abcdefghXYZ12345ijklmnop", "sk" + "-abcdefghXYZ12345ijklmnop", "OPENAI_API_KEY=[secret]", "XYZ12345")]
    [InlineData("postgres://reporting_user:Hunter2pass@localhost:5432/crm", "Hunter2pass", "postgres://[secret]:[secret]@localhost:5432/crm", "reporting_user")]
    [InlineData("see pass\\u0041word9 here", "pass\\u0041word9", "see [secret] here", "pass\\u0041word9")]
    [InlineData("OAuth: mateo@soluna.example ya29.a0AfH6SMBx3kqZ9pQ", "ya29.a0AfH6SMBx3kqZ9pQ", "OAuth: [Contact-1 email] [secret]")]
    [InlineData("auth: jane@acme.example Winter2024!", "Winter2024!", "auth: [email] [secret]")]
    [InlineData("auth: jane@acme.example, Winter2024!", "Winter2024!", "auth: [email], [secret]")]
    [InlineData("auth: janedoe Winter2024!", "Winter2024!", "auth: janedoe [secret]")]
    [InlineData("credentials: bob Hunter2pass99", "Hunter2pass99", "credentials: bob [secret]")]
    [InlineData("OAuth: someone ya29.a0AfH6SMBx3kqZ9pQ", "ya29.a0AfH6SMBx3kqZ9pQ", "OAuth: someone [secret]")]
    [InlineData("jason plugin login --token mybox Hunter2pass99", "Hunter2pass99", "jason plugin login --token mybox [secret]")]
    [InlineData("credentials: robert Hunter2pass99", "Hunter2pass99", "credentials: robert [secret]")]
    [InlineData("auth: jane Winter2024! then restart", "Winter2024!", "auth: jane [secret] then restart")]
    [InlineData("auth: jane \"Winter2024!\"", "Winter2024!", "auth: jane \"[secret]\"")]
    [InlineData("auth: pwd: \"Hunter2pass99\"", "Hunter2pass99", "auth: pwd: \"[secret]\"")]
    [InlineData("auth:\n  pwd: \"Hunter2pass99\"", "Hunter2pass99", "auth:\n  pwd: \"[secret]\"")]
    [InlineData("credentials:\n  auth: \"Zm9vOmJhcjEyMw==\"", "Zm9vOmJhcjEyMw==", "credentials:\n  auth: \"[secret]\"")]
    [InlineData("auth: {pwd: \"Hunter2pass99\"}", "Hunter2pass99", "auth: {pwd: \"[secret]\"}")]
    [InlineData("auth:{pwd:\"Hunter2pass99\"}", "Hunter2pass99", "auth:{pwd:\"[secret]\"}")]
    [InlineData("{auth: {pwd: 'Hunter2pass99'}}", "Hunter2pass99", "{auth: {pwd: '[secret]'}}")]
    [InlineData("auth: pwd: 'Hunter2pass99'", "Hunter2pass99", "auth: pwd: '[secret]'")]
    [InlineData("auth: pwd: Hunter2pass99", "Hunter2pass99", "auth: pwd: [secret]")]
    [InlineData("token: pwd:\nHunter2pass99", "Hunter2pass99", "token: pwd:\n[secret]")]
    [InlineData("token: auth: \"Hunter2pass99\"", "Hunter2pass99", "token: auth: \"[secret]\"")]
    [InlineData("token: (pwd: \"Hunter2pass99\")", "Hunter2pass99", "token: (pwd: \"[secret]\")")]
    [InlineData("{\"msg\":\"auth: pwd: \\\"Hunter2pass99\\\"\"}", "Hunter2pass99", "{\"msg\":\"auth: pwd: \\\"[secret]\\\"\"}")]
    [InlineData("token:  \\u0022pwd: \\u0022Hunter2pass99\\u0022", "Hunter2pass99", "token:  \\u0022pwd: \\u0022[secret]\\u0022")]
    [InlineData("--auth --pwd Hunter2pass99", "Hunter2pass99", "--auth --pwd [secret]")]
    [InlineData("--token -pwd Hunter2pass99", "Hunter2pass99", "--token -pwd [secret]")]
    [InlineData("auth:\n  password: \"Hunter2pass99\"", "Hunter2pass99", "auth:\n  password: \"[secret]\"")]
    [InlineData("credentials:\n  token: \"ghx0123456789abcdefghij\"", "ghx0123456789abcdefghij", "credentials:\n  token: \"[secret]\"")]
    [InlineData("--token --password Hunter2p", "Hunter2p", "--token --password [secret]")]
    [InlineData("token: abc123def456: invalid", "abc123def456", "token: [secret] invalid")]
    [InlineData("{\"error\":\"token: abc123def456: expired\"}", "abc123def456", "{\"error\":\"token: [secret] expired\"}")]
    [InlineData("password: \"Secr3t99x:\"", "Secr3t99x", "password: \"[secret]\"")]
    public void A_secret_is_masked_by_its_shape_or_its_name_and_found_while_it_is_there(string text, string secret, string? masked = null, string? held = null)
    {
        var masking = new FeedbackMasking(Nobody, Contacts, held is null ? null : [held]);

        Assert.True(Found(masking, text) > 0, "the check must refuse the raw text");
        var result = MaskedAndClean(masking, text);
        Assert.DoesNotContain(secret, result, StringComparison.Ordinal);
        Assert.Contains("[secret]", result, StringComparison.Ordinal);
        if (masked is not null)
        {
            Assert.Equal(masked, result);
        }
    }

    /// <summary>
    /// Catches masking that breaks the JSON a person pasted, or misses a secret inside JSON inside JSON, whether its quotes
    /// are escaped with a backslash or, as Jason's own answers write them, as <c>\u0022</c>.
    /// </summary>
    [Fact]
    public void A_secret_inside_json_and_json_inside_json_is_masked_and_the_json_stays_json()
    {
        var masking = new FeedbackMasking(Nobody, Contacts);
        var token = "gh" + "p_abcdefghijklmnopqrstuvwxyz0123456789";
        var once = JsonSerializer.Serialize(new { command = "export REPLY_API_KEY=rk9Q2mXv7LpA3sTq\n" + token });
        var twice = JsonSerializer.Serialize(new { output = JsonSerializer.Serialize(new { client_secret = "cs_9f8e7d6c5b4a" }) });

        const string escapedQuotes = "{\"output\": \"{\\\"client_secret\\\": \\\"cs_9f8e7d6c5b4a\\\"}\"}";
        var quotedValue = JsonSerializer.Serialize(new { command = "DB_PASS=\"a b;c&d\" jason status" });
        foreach (var text in new[] { once, twice, escapedQuotes, quotedValue, quotedValue.Replace("\\u0022", "\\\"", StringComparison.Ordinal) })
        {
            var masked = MaskedAndClean(masking, text);
            foreach (var secret in new[] { "rk9Q2mXv7LpA3sTq", token, "cs_9f8e7d6c5b4a", "a b;c&d" })
            {
                Assert.DoesNotContain(secret, masked, StringComparison.Ordinal);
            }

            Assert.NotNull(JsonNode.Parse(masked));
        }
    }

    /// <summary>Catches a private key passing because it was cut short or came through JSON.</summary>
    [Fact]
    public void A_private_key_is_masked_whole_cut_short_and_escaped()
    {
        const string body = "MIIEvQIBADANBgkqhkiG9w0BAQEFAASCBKcwggSjAgEAAoIBAQC7";
        var whole = "-----BEGIN " + "PRIVATE KEY-----\n" + body + "\n-----END " + "PRIVATE KEY-----\nnext line";
        var masking = new FeedbackMasking(Nobody, Contacts);

        Assert.Equal("[secret]\nnext line", MaskedAndClean(masking, whole));
        Assert.Equal("cat key.pem\n[secret]", MaskedAndClean(masking, "cat key.pem\n-----BEGIN RSA " + "PRIVATE KEY-----\n" + body + "\n" + body));
        var escaped = MaskedAndClean(masking, JsonSerializer.Serialize(new { output = whole }));
        Assert.DoesNotContain(body, escaped, StringComparison.Ordinal);
        Assert.Contains("next line", escaped, StringComparison.Ordinal);
    }

    /// <summary>
    /// Catches a name that is an everyday word, or of two letters, erasing the word wherever it stands, listed as JSON
    /// writes it among them, and the name passing in the case it was stored in, or, where it is an everyday word only
    /// without its accents, with them or capitalised without them.
    /// </summary>
    [Fact]
    public void A_name_that_is_an_everyday_word_or_of_two_letters_is_found_only_as_spelled_and_capitalised()
    {
        var willLong = Masking(Person("Will", "Long"));
        Assert.Equal("this will take long", Mask(willLong, "this will take long"));
        Assert.Equal("Contact-1 replied", Mask(willLong, "Will Long replied"));

        foreach (var stored in new[] { "grant", "GRANT", "Grant" })
        {
            var grant = Masking(Person(stored, "Holt"));
            Assert.Equal("Contact-1 replied", Mask(grant, "Grant replied"));
            Assert.Equal(1, Found(grant, "Grant replied"));
        }

        // Spelled in lower case on the contact list, the lower-case word is the name too. An accent does not make an
        // everyday word another name.
        var capitalised = Masking(Person("Grant", "Holt"), Person("Grânt", "Wyke"));
        Assert.Equal("grant access", Mask(capitalised, "grant access"));
        Assert.Equal(0, Found(capitalised, "grant access"));
        Assert.Equal("Contact-1 access", Mask(Masking(Person("grant", "Holt")), "grant access"));

        // A name that is an everyday word only once its accents are dropped is found with them in any case, and as that
        // word only as spelled and capitalised: beside Saïd, "Said" is the name and "said" a word.
        var accented = Masking(Person("Saïd", "Tazrout"));
        foreach (var written in new[] { "SAÏD", "saïd", "Said" })
        {
            Assert.Equal("Contact-1 wrote", MaskedAndClean(accented, $"{written} wrote"));
        }

        Assert.Equal("he said so", Mask(accented, "he said so"));
        Assert.Equal(0, Found(accented, "he said so"));

        // A name of two letters is every "to", "an", "do" or "so" too, and a company of two letters every "hp" a text
        // holds, listed as JSON writes it too, T\u00F4 for Tô. A name of several words is found whole in any case, as any
        // name is.
        var twoLetters = Masking(Person("To", "Nguyen"), Person("An", "Do"), Person("Mi", "So"), Person("Lena", "Holt", "HP"), Person(@"T\u00F4", "Kiêm"));
        foreach (var kept in new[] { "how to export so it can do an import", "TO DO: an export", "the hp printer" })
        {
            Assert.Equal(kept, Mask(twoLetters, kept));
            Assert.Equal(0, Found(twoLetters, kept));
        }

        Assert.Equal("Contact-1 replied", MaskedAndClean(twoLetters, "Tô replied"));

        // Listed as JSON writes it, a name is the letters it stands for, found by their rules alone: the escape written
        // as typed is found capitalised and stays in lower case, as beside the name listed in letters.
        Assert.Equal("Contact-1 wrote", MaskedAndClean(twoLetters, @"T\u00F4 wrote"));
        Assert.Equal(@"t\u00f4 wrote", MaskedAndClean(twoLetters, @"t\u00f4 wrote"));
        Assert.Equal("Contact-1 said so; Contact-2 and Contact-3 replied", MaskedAndClean(twoLetters, "To said so; An Do and Mi So replied"));
        Assert.Equal("Contact-1 replied, then Contact-1", MaskedAndClean(twoLetters, "an do replied, then AN DO"));
        Assert.Equal("sold by Company-1", MaskedAndClean(twoLetters, "sold by HP"));
    }

    /// <summary>
    /// Catches a name passing because of its case, a line break inside it, or another of its ordinary spellings: with
    /// or without its accents, whichever the contact list holds, a letter of its own written plainly (ł, ø, đ, ð, ı, ß,
    /// þ, æ, œ) among them, with or without the points Hebrew, Arabic and Syriac write or leave out and the nukta of
    /// Devanagari and Gurmukhi, with another apostrophe, decomposed where the contact list holds it composed, with a
    /// mark no letter composes with, Greek's final sigma, the lower case of its capital as the plain sigma is, and in a
    /// script written without spaces, joined in either order and touched by the next word, or as JSON writes it; and a
    /// fold taking what is no accent for one: a letter written as two.
    /// </summary>
    [Fact]
    public void A_name_or_a_company_is_found_in_any_case_and_across_white_space()
    {
        Assert.Equal("told Contact-1 about Company-1", Mask("told mateo about soluna"));
        Assert.Equal("Contact-1 replied", Mask("MATEO RUIZ replied"));
        Assert.Equal("Contact-1 replied", Mask("MATEO\nRUIZ replied"));
        var masking = new FeedbackMasking(Nobody, Contacts);
        Assert.Equal(1, Found(masking, "oops mateo ruiz"));
        Assert.Equal(1, Found(masking, "at SOLUNA"));
        Assert.Equal(1, Found(masking, "oops MATEO@SOLUNA.EXAMPLE"));

        var spelled = Masking(Person("José", "García"), Person("Seán", "O'Brien"), Person("Aoife", "O’Hara"));
        foreach (var (text, masked) in new[]
        {
            ("Jose Garcia never got it", "Contact-1 never got it"),
            ("GARCIA and garcía", "Contact-1 and Contact-1"),
            ("José García never got it", "Contact-1 never got it"),
            ("Seán O’Brien replied, then O‘Brien and Sean OʼBrien", "Contact-1 replied, then Contact-1 and Contact-1"),
            ("Aoife O'Hara and O’Hara", "Contact-1 and Contact-1"),
            (JsonSerializer.Serialize(new { name = "Seán O’Brien" }), "{\"name\":\"Contact-1\"}"),
        })
        {
            Assert.Equal(masked, MaskedAndClean(spelled, text));
            Assert.True(Found(spelled, text) > 0, text);
        }

        // Case and accents fold alike in the list and in the text, so either may hold them, and so do the points Hebrew,
        // Arabic and Syriac write or leave out and the nukta of Devanagari and Gurmukhi; what follows the name keeps its
        // place, ß being two letters, and a mark no letter composes with goes with the letter it is on.
        foreach (var (listed, text) in new[]
        {
            (Person("Jose", "Garcia"), "José García"),
            (Person("Jose", "Garcia"), "JOSÉ GARCÍA"),
            (Person("Łukasz", "Wąsik"), "Lukasz Wasik"),
            (Person("Lukasz", "Wasik"), "ŁUKASZ WĄSIK"),
            (Person("Søren", "Holt"), "Soren"),
            (Person("Soren", "Holt"), "Søren"),
            (Person("Sırma", "Yılmaz"), "YILMAZ"),
            (Person("Sırma", "Yılmaz"), "Yilmaz"),
            (Person("Sirma", "Yilmaz"), "Yılmaz"),
            (Person("Đorđe", "Vukić"), "Dorde Vukic"),
            (Person("Dorde", "Vukic"), "Đorđe Vukić"),
            (Person("Wiebke", "Strauß"), "STRAUSS"),
            (Person("Wiebke", "Strauß"), "Strauss"),
            (Person("Wiebke", "Strauss"), "Strauß"),
            (Person("Guðrún", "Þórsdóttir"), "Gudrun Thorsdottir"),
            (Person("Gudrun", "Thorsdottir"), "Guðrún Þórsdóttir"),
            (Person("Frode", "Bækgaard"), "Frode Baekgaard"),
            (Person("Frode", "Baekgaard"), "FRODE BÆKGAARD"),
            (Person("Mette", "Kjær"), "Mette Kjaer"),
            (Person("Mette", "Kjaer"), "Mette Kjær"),
            (Person("Noémie", "Sœurin"), "Noemie Soeurin"),
            (Person("Noemie", "Soeurin"), "Noémie Sœurin"),
            (Person("Jose", "Garcia"), "Jose Garcia\u0331"),
            (Person("سَلْمَى", "قَاسِم"), "سلمى قاسم"),
            (Person("سلمى", "قاسم"), "سَلْمَى قَاسِم"),
            (Person("אֶלְדָּד", "כַּרְמֶלִי"), "אלדד כרמלי"),
            (Person("אלדד", "כרמלי"), "אֶלְדָּד כַּרְמֶלִי"),
            (Person("ग़ज़ल", "खुराना"), "गजल खुराना"),
            (Person("गजल", "खुराना"), "ग़ज़ल खुराना"),
            (Person("ܡܰܠܟܳܐ", "ܐܰܕܰܝ"), "ܡܠܟܐ ܐܕܝ"),
            (Person("ܡܠܟܐ", "ܐܕܝ"), "ܡܰܠܟܳܐ ܐܰܕܰܝ"),
            (Person("ਖ਼ੁਸ਼ਵੀਰ", "ਜ਼ੀਰਾਵਾਲ"), "ਖੁਸਵੀਰ ਜੀਰਾਵਾਲ"),
            (Person("ਖੁਸਵੀਰ", "ਜੀਰਾਵਾਲ"), "ਖ਼ੁਸ਼ਵੀਰ ਜ਼ੀਰਾਵਾਲ"),
            (Person("Αλκίνοος", "Παπαδόπουλος"), "ΠΑΠΑΔΟΠΟΥΛΟΣ"),
            (Person("ΑΛΚΙΝΟΟΣ", "ΠΑΠΑΔΟΠΟΥΛΟΣ"), "Παπαδόπουλος"),
        })
        {
            Assert.Equal("told Contact-1, who never got it", MaskedAndClean(Masking(listed), $"told {text}, who never got it"));
        }

        Assert.Equal("Company-1 never got it", MaskedAndClean(Masking(Person("Ada", "Lindqvist", "Cafe Rouge")), "CAFÉ ROUGE never got it"));

        // A letter reads as the contact search reads it: every letter the search spells in plain letters, ł as l or þ as
        // th, the masking's fold spells the same.
        for (var code = char.MinValue; code < char.MaxValue; code++)
        {
            var letter = code.ToString();
            if (char.IsLetter(code) && TextFold.Text(letter) is var searched && searched.All(char.IsAsciiLetterLower))
            {
                Assert.Equal(searched, LetterFold.Fold(letter));
            }
        }

        // Left as it is: ue for ü is a letter written as two, no accent.
        Assert.Equal("Mueller never got it", Mask(Masking(Person("Ortrun", "Müller")), "Mueller never got it"));

        // A name whose every word is under three letters is found only as the list spells it, whole or a part: Tô folded is
        // every "to", and Tô Ân folded every "to an". A name with a longer word is folded whole, short words and all.
        var shortPart = Masking(Person("Kiêm", "Tô"));
        Assert.Equal("I want to run my campaign", Mask(shortPart, "I want to run my campaign"));
        Assert.Equal("Contact-1 replied", MaskedAndClean(shortPart, "Kiem To replied"));
        Assert.Equal("Contact-1 replied", MaskedAndClean(Masking(Person("Văn An", "Nguyễn")), "Van An Nguyen replied"));
        var shortParts = Masking(Person("Tô", "Ân"), Person("Hà", "Mỹ"));
        Assert.Equal("go to an office and ha my god", Mask(shortParts, "go to an office and ha my god"));
        Assert.Equal("Contact-1 and Contact-2 replied", MaskedAndClean(shortParts, "Tô Ân and Hà Mỹ replied"));

        // A name no normal form can hold, a lone surrogate in it, is taken as it is, and the contact is still found.
        Assert.Equal("Contact-1 replied", Mask(Masking(Person("Ab\uD800c", "Okafor")), "Okafor replied"));

        var joined = Masking(Person("小明", "王"), Person("太郎", "山田"), Person("민준", "김"));
        Assert.Equal("Contact-1说他没收到邮件", MaskedAndClean(joined, "王小明说他没收到邮件"));
        Assert.Equal("Contact-1は返事がない", MaskedAndClean(joined, "小明王は返事がない"));
        Assert.Equal("Contact-1さんから返事がない", MaskedAndClean(joined, "山田太郎さんから返事がない"));
        Assert.Equal("Contact-1이 답장을 안 했어요", MaskedAndClean(joined, "김민준이 답장을 안 했어요"));
        Assert.Equal(JsonSerializer.Serialize(new { body = "Contact-1说他没收到邮件" }), MaskedAndClean(joined, JsonSerializer.Serialize(new { body = "王小明说他没收到邮件" })));
        Assert.Equal("田太", Mask(joined, "田太"));
    }

    /// <summary>
    /// Catches a company passing under its whole name in any case, or under one word of it as the contact list spells it;
    /// a word of it written otherwise taken out of the person's text, a command of Jason's they ran among them; and the
    /// words that only say what kind of company it is being eaten. What masking writes passes the check on each row.
    /// </summary>
    [Theory]
    [InlineData("the whole name, in any case", "{\"q\": \"bramblewood tiles\", \"q2\": \"BRAMBLEWOOD TILES\"} the campaign monitor import", "{\"q\": \"Company-1\", \"q2\": \"Company-1\"} the Company-2 import")]
    [InlineData("a word alone as the list spells it", "{\"query\": \"Bramblewood\"} Acme said hi, the Campaign team too", "{\"query\": \"Company-1\"} Company-2 said hi, the Company-3 team too")]
    [InlineData("a word alone written otherwise is the person's", "{\"q3\": \"BRAMBLEWOOD\"} talked to monitor yesterday", "{\"q3\": \"BRAMBLEWOOD\"} talked to monitor yesterday")]
    [InlineData("a command of Jason's the person ran stays", "jason campaign list hangs; jason status says not ready", "jason campaign list hangs; jason status says not ready")]
    [InlineData("a sentence that begins with a word of the name loses it, the price of the rule", "Campaign list hangs since Monday", "Company-1 list hangs since Monday")]
    [InlineData("a company of one word beside its legal form is that word, in any case", "the stripe webhook failed; the google calendar sync failed", "the Company-1 webhook failed; the Company-2 calendar sync failed")]
    [InlineData("a word that says what kind of company it is still counts, so the other word alone is the person's", "acme is down again", "acme is down again")]
    [InlineData("a word that only says what kind of company it is stays", "the group said inc., llc and the labs", "the group said inc., llc and the labs")]
    [InlineData("the whole name without its accents or with another apostrophe, in any case", "cafe rouge, ZURICH INSURANCE and o’reilly media", "Company-1, Company-2 and Company-3")]
    [InlineData("a company of one hyphenated word beside its legal form is that word, in any case", "the coca-cola order, COCA-COLA too", "the Company-1 order, Company-1 too")]
    [InlineData("a company of one word with an apostrophe beside its legal form is that word, any apostrophe and case", "o'neil said, O’NEIL too", "Company-1 said, Company-1 too")]
    [InlineData("a company of one word with a dot beside its legal form is that word, in any case", "brightpath.io and BRIGHTPATH.IO", "Company-1 and Company-1")]
    [InlineData("a company of a word that says what kind it is and its legal form is found only whole", "the group said; Group Inc replied", "the group said; Company-1 replied")]
    [InlineData("a legal form of two letters is one too", "the halden order failed", "the Company-1 order failed")]
    [InlineData("so are two legal forms", "PINECREST replied", "Company-1 replied")]
    [InlineData("a legal form is one with its dots too", "vellum said so", "Company-1 said so")]
    [InlineData("a word of the name that is a rarer legal form is still found alone as spelled", "the SAS export failed", "the Company-1 export failed")]
    public void A_company_is_found_whole_in_any_case_and_a_word_of_it_alone_only_as_spelled_and_capitalised(string row, string text, string masked)
    {
        var masking = Masking(
            Person("Rosalind", "Thackery", "Bramblewood Tiles"),
            Person("Oriel", "Quist", "Acme Labs"),
            Person("Mara", "Vence", "Campaign Monitor"),
            Person("Ines", "Okafor", "Status Labs"),
            Person("Tomas", "Brandt", "Stripe, Inc."),
            Person("Dana", "Fell", "Google LLC"),
            Person("Ada", "Lindqvist", "Café Rouge"),
            Person("Bo", "Lund", "Zürich Insurance"),
            Person("Cleo", "Marsh", "O'Reilly Media"),
            Person("Pia", "Holm", "Coca-Cola Ltd"),
            Person("Rafe", "Dunn", "O'Neil LLC"),
            Person("Sol", "Arden", "Brightpath.io Inc"),
            Person("Vik", "Sorel", "Group Inc"),
            Person("Noor", "Kell", "Halden AG"),
            Person("Juno", "Tarn", "Pinecrest Pty Ltd"),
            Person("Wyn", "Ollis", "Vellum S.A."),
            Person("Lev", "Moss", "SAS Fieldwork"));

        var written = MaskedAndClean(masking, text);
        Assert.True(written == masked, $"{row}: '{text}' is masked as '{written}', not '{masked}'.");
    }

    /// <summary>
    /// Catches a contact, a company or a value of a contact's other channel that is Jason, Claude or Reply, in any
    /// spelling, erasing the subject of an item; one that is Jason, Claude or Reply only without its accents passing, or,
    /// listed with its accent as JSON writes it, erasing every Jason; such a contact passing under their full name, their
    /// other name or their ways to be reached; and a company dropping its other words because one is Jason, Claude or
    /// Reply.
    /// </summary>
    [Fact]
    public void Jason_claude_and_reply_are_never_masked_alone_and_a_contact_so_named_is_masked_by_the_full_name()
    {
        foreach (var spelled in new Func<string, string>[] { name => name, name => name.ToLowerInvariant(), name => name.ToUpperInvariant(), name => name.Replace('o', 'ó').Replace('e', 'é').Replace('y', 'ý') })
        {
            var masking = Masking(
                new MaskedContact(spelled("Jason"), "Pike", "Pike Ceramics", [new("email", "jason@pike.example"), new("linkedin", "https://www.linkedin.com/in/jason-pike-example"), new("phone", "+44 20 7946 0958"), new("nickname", spelled("Jason"))]),
                Person(spelled("Claude"), "Martin", spelled("Reply")));

            foreach (var text in new[] { "Jason hangs", "jason campaign list", "JASON", "Claude replied", "Reply was empty", "reply api", "jason 0.24.0 on claude-opus-5-5, reply was empty" })
            {
                Assert.Equal(text, Mask(masking, text));
                Assert.Equal(0, Found(masking, text));
            }

            Assert.Equal("Contact-1 said", MaskedAndClean(masking, "Jason Pike said"));
            Assert.Equal("Contact-1 said", MaskedAndClean(masking, "Pike said"));
            Assert.Equal("Contact-1 replied", MaskedAndClean(masking, "Claude Martin replied"));
            Assert.Equal(
                "mail [Contact-1 email], see [Contact-1 linkedin], call [Contact-1 phone]",
                MaskedAndClean(masking, "mail jason@pike.example, see https://www.linkedin.com/in/jason-pike-example, call +44 20 7946 0958"));
        }

        // A name that is Jason, Claude or Reply only once its accents are dropped is a name of its own, found with them,
        // listed with its accent as a letter or as JSON writes it.
        foreach (var accented in new[] { Masking(Person("Jasón", "Pike", "Réply")), Masking(Person(@"Jas\u00F3n", "Pike", @"R\u00E9ply")) })
        {
            Assert.Equal(
                "Contact-1 wrote to Company-1; Jason hangs, reply was empty",
                MaskedAndClean(accented, "JASÓN wrote to Réply; Jason hangs, reply was empty"));
        }

        var company = Masking(Person("Ada", "Quist", "Reply Quarry"));
        Assert.Equal("Company-1 wrote; Reply stays, Company-1 does not", MaskedAndClean(company, "Reply Quarry wrote; Reply stays, Quarry does not"));
    }

    /// <summary>Catches a name hidden by an underscore or a digit next to it, as a file's name or a handle writes it.</summary>
    [Theory]
    [InlineData("Mateo_Ruiz_resume.pdf", "Contact-1_Contact-1_resume.pdf")]
    [InlineData("ruiz_mateo", "Contact-1_Contact-1")]
    [InlineData("contact_mateo", "contact_Contact-1")]
    [InlineData("mateo2", "Contact-12")]
    public void Underscores_and_digits_do_not_hide_a_name(string text, string masked) =>
        Assert.Equal(masked, Mask(text));

    /// <summary>
    /// Catches a contact's number passing under another spelling — written nationally, where the national number has
    /// fewer than ten digits, with the trunk 0 or none, or grouped with no-break spaces — and other numbers taken for it;
    /// and a separator that a run of digits in the text takes and a stored number's shape does not, or the other way, or
    /// that anybody else's number does not.
    /// </summary>
    [Fact]
    public void A_contact_s_number_is_found_by_its_digits_however_it_is_spelled()
    {
        var masking = Masking(Channel("phone", "+44 20 7946 0958"));

        Assert.Equal("call [Contact-1 phone] or [Contact-1 phone]", MaskedAndClean(masking, "call 020 7946 0958 or 44 20 7946 0958"));
        Assert.Equal("epoch 1793123456 on 2026-11-02", Mask(masking, "epoch 1793123456 on 2026-11-02"));
        Assert.Equal(1, Found(masking, "call 020 7946 0958"));
        Assert.Equal("[Contact-1 phone] [phone]", Mask(masking, "44 20 7946 0958 415-555-0101"));
        Assert.Equal("x+[Contact-1 phone]", Mask(masking, "x++442079460958"));
        Assert.Equal("tel_[Contact-1 phone]", Mask(masking, "tel_02079460958"));
        Assert.Equal("call [Contact-1 phone]", MaskedAndClean(masking, "call 020 7946 0958"));

        foreach (var (stored, written) in new[]
        {
            ("+61 412 345 678", "0412 345 678"),
            ("+61412345678", "0412 345 678"),
            ("+33 6 12 34 56 78", "06 12 34 56 78"),
            ("+34 612 34 56 78", "612 34 56 78"),
            ("+31 6 12345678", "06-12345678"),
            ("+65 9123 4567", "9123 4567"),
            ("0412 345 678", "+61 412 345 678"),
            ("0412 345 678", "+61412345678"),
            ("+33 6 12 34 56 78", "0033 6 12 34 56 78"),
        })
        {
            var national = Masking(Channel("phone", stored));
            Assert.Equal("the mobile [Contact-1 phone] rejects the step", MaskedAndClean(national, $"the mobile {written} rejects the step"));
        }

        var australian = Masking(Channel("phone", "+61 412 345 678"));
        foreach (var kept in new[] { "build 412345 of 2026", "ticket 2345678", "order 412-345 at 06:12", "the id 7412345678" })
        {
            Assert.Equal(kept, Mask(australian, kept));
        }

        // With a slash, another dash, or digits of another kind, as a word processor, a phone or another script writes them,
        // listed so too; anybody else's number written nationally is still left as it is written.
        foreach (var (stored, written) in new[]
        {
            ("+49 30 1234567", "030/1234567"),
            ("+49 30 1234567", "030\u20131234567"),
            ("+49 30 1234567", "030 \u2014 123 45 67"),
            ("+49 30 1234567", "030\u20111234567"),
            ("+49 30 1234567", "+49 30 123\u22124567"),
            ("+49 30 1234567", "\uFF10\uFF13\uFF10\uFF0D\uFF11\uFF12\uFF13\uFF14\uFF15\uFF16\uFF17"),
            ("+49 30 1234567", "+\uFF14\uFF19\u3000\uFF13\uFF10\u3000\uFF11\uFF12\uFF13\uFF14\uFF15\uFF16\uFF17"),
            ("+20 10 1234 5678", "\u0660\u0661\u0660 \u0661\u0662\u0663\u0664 \u0665\u0666\u0667\u0668"),
            ("+98 912 345 6789", "\u06F0\u06F9\u06F1\u06F2 \u06F3\u06F4\u06F5 \u06F6\u06F7\u06F8\u06F9"),
            ("030/1234567", "+49 30 1234567"),
            ("\uFF10\uFF13\uFF10\uFF0D\uFF11\uFF12\uFF13\uFF14\uFF15\uFF16\uFF17", "030 1234567"),
        })
        {
            Assert.Equal("call [Contact-1 phone] today", MaskedAndClean(Masking(Channel("phone", stored)), $"call {written} today"));
        }

        foreach (var kept in new[] { "call 030/1234567 or 030 1234567 today", "call 0412 345 678 today", "call 415/555/0101 today" })
        {
            Assert.Equal(kept, Mask(masking, kept));
        }

        // A run of digits in the text and a stored number's shape are two patterns that part a number's groups by one set:
        // each character one takes between two groups the other takes too, so a number stored with it and one written with
        // it are the contact's. Only a plus sign is the run's alone, which in a text does not hide the digits after it.
        var german = Masking(Channel("phone", "+49 30 1234567"));
        var others = Enumerable.Range(0, char.MaxValue + 1).Select(code => (char)code).Where(character => !char.IsDigit(character)).ToList();
        var inRuns = others.Where(character => ContactShapes.PhoneRun().Match($"030{character}1234567").Value == $"030{character}1234567").ToList();
        var inStored = others.Where(character => ContactShapes.WholePhone().IsMatch($"030{character}1234567")).ToList();
        Assert.Equal(inRuns.Where(character => character != '+'), inStored);

        // Anybody else's number parts its groups by the same set: in international form all of it; in North American form
        // written plainly all but the brackets, which stand round the area code, and the slash, which without a plus or
        // brackets parts a path or sizes (/api/v1/123/456/7890, 640/480/1080) more often than a number; with the area code
        // in brackets all but the brackets, and any white space too, a tab or a line break.
        Assert.Equal(inStored, others.Where(character => ContactShapes.Phone().Match($"+4930{character}1234567").Value == $"+4930{character}1234567"));
        Assert.Equal(inStored.Where(character => character is not ('(' or ')' or '/')), others.Where(character => ContactShapes.PlainPhone().Match($"415{character}555{character}0101").Value == $"415{character}555{character}0101"));
        Assert.Equal(
            others.Where(character => (inStored.Contains(character) && character is not ('(' or ')')) || char.IsWhiteSpace(character)),
            others.Where(character => ContactShapes.Phone().Match($"(415){character}555{character}0101").Value == $"(415){character}555{character}0101"));
        foreach (var separator in inStored)
        {
            Assert.Equal("call [Contact-1 phone] today", MaskedAndClean(Masking(Channel("phone", $"+49 30{separator}1234567")), "call 030 1234567 today"));
            Assert.Equal("call [Contact-1 phone] today", MaskedAndClean(german, $"call 030{separator}1234567 today"));
        }

        // Beside another number or a handle, a slash, a dash or a space between them, a run of digits joins the two: a
        // contact's number read from a digit inside the value before it takes that value into its mark whole, as it takes
        // a number after it that anybody's numbers read as one with it; a handle after it keeps its own mark. A number
        // written nationally with eight digits after its area code and a slash is the contact's whole.
        var reached = Masking(new MaskedContact(string.Empty, string.Empty, string.Empty, [new("telegram", "doe_4155"), new("phone", "+1 415 555 0101")]));
        var american = Masking(Channel("phone", "+1 212 555 0199"));
        var berlin = Masking(Channel("phone", "+49 30 12345678"));
        foreach (var (contact, text, masked) in new[]
        {
            (german, "tel 415-555-0101 / +49 30 1234567 today", "tel [Contact-1 phone] today"),
            (german, "tel (415) 555-0101\u2013+49 30 1234567 today", "tel [Contact-1 phone] today"),
            (american, "tel 415-555-0101 \u2014 212-555-0199 today", "tel [Contact-1 phone] today"),
            (reached, "reach doe_4155/+1 415 555 0101 now", "reach [Contact-1 phone] now"),
            (german, "tel 415-555-0101\u3000+49 30 1234567 today", "tel [Contact-1 phone] today"),
            (german, "tel 415-555-0101 / +49 30/1234567 today", "tel [Contact-1 phone] today"),
            (reached, "reach doe_4155/+1 415/555/0101 now", "reach [Contact-1 phone] now"),
            (berlin, "call 030/12345678 today", "call [Contact-1 phone] today"),
            (german, "tel +49 30 1234567 / 415-555-0101 today", "tel [Contact-1 phone] today"),
            (reached, "reach +1 415 555 0101\u2013doe_4155 now", "reach [Contact-1 phone]\u2013[Contact-1 telegram] now"),
        })
        {
            Assert.Equal(masked, MaskedAndClean(contact, text));
        }
    }

    /// <summary>Catches a short value of a contact's eating parts of longer words.</summary>
    [Fact]
    public void A_short_value_of_a_contact_s_is_found_as_a_whole_word_only()
    {
        var masking = Masking(Channel("note", "None"));

        Assert.Equal("nonexistent", Mask(masking, "nonexistent"));
        Assert.Equal("the value [Contact-1 note] here", Mask(masking, "the value None here"));
    }

    /// <summary>Catches an address passing because a letter or an underscore touches it.</summary>
    [Fact]
    public void An_address_is_found_with_an_underscore_after_it_and_a_longer_one_is_somebody_else_s()
    {
        Assert.Equal("[Contact-1 email]_x", Mask("ines@brightline.example_x"));
        Assert.Equal("[email]", Mask("x_ines@brightline.example"));
    }

    /// <summary>Catches masked text that the check would still refuse, which would make every item unsendable.</summary>
    [Fact]
    public void What_masking_writes_passes_the_check()
    {
        var masking = new FeedbackMasking(Nobody, Contacts);

        Assert.Equal(
            "Contact-1_[Contact-1 phone] [Contact-2 email], Contact-1, Company-1 [phone]",
            MaskedAndClean(masking, "mateo_5512345678 ines@brightline.example, MATEO RUIZ, soluna 415-555-0101"));
        Assert.Equal(
            "[email], [phone]",
            MaskedAndClean(masking, "stranger@elsewhere.example, +1 416 555 0199"));
        Assert.Equal(
            "OAuth: [Contact-1 email] [secret] token refreshed",
            MaskedAndClean(masking, "OAuth: mateo@soluna.example 2026-11-02T14:21:07Z token refreshed"));
        Assert.Equal(
            "see https://www.linkedin.com/in/[secret]",
            MaskedAndClean(new FeedbackMasking(Nobody, Contacts, ["john-doe-12345678"]), "see https://www.linkedin.com/in/john-doe-12345678"));
    }

    /// <summary>
    /// Catches the check passing a name an agent wrapped in brackets so it looks like a mark, and refusing the marks
    /// masking really wrote.
    /// </summary>
    [Fact]
    public void The_check_leaves_out_only_the_marks_masking_wrote()
    {
        var masking = new FeedbackMasking(Nobody, [.. Contacts, Channel("twitter", "@handle_one")]);
        var scope = new MaskingScope();
        var masked = masking.Mask("Mateo Ruiz at Soluna, ines@brightline.example, +525512345678, @handle_one, mateo@soluna.example", scope);

        Assert.Equal("Contact-1 at Company-1, [Contact-2 email], [Contact-1 phone], [Contact-3 twitter], [Contact-1 email]", masked);
        Assert.Empty(masking.StillFound(masked, scope.Written));
        Assert.Equal(1, masking.StillFound("[Contact-1 Mateo]", scope.Written).Values.Sum());
        Assert.Equal(1, masking.StillFound("[Contact-1 email Mateo Ruiz]", scope.Written).Values.Sum());
        Assert.Equal(2, masking.StillFound("[Company-2 Brightline Capital] and [Contact-9 Ines]", scope.Written).Values.Sum());
        Assert.Equal(1, masking.StillFound("Contact-9 wrote to mateo@soluna.example", scope.Written).Values.Sum());
    }

    /// <summary>Catches what the check finds by shape: anybody else's address, number or key written by the agent itself.</summary>
    [Fact]
    public void The_check_finds_anybody_s_address_number_and_key_by_their_shape()
    {
        var masking = new FeedbackMasking(Nobody, Contacts);

        Assert.Equal(new Dictionary<MaskKind, int> { [MaskKind.Email] = 1 }, masking.StillFound("mail stranger@elsewhere.example about it", new HashSet<string>()));
        Assert.Equal(new Dictionary<MaskKind, int> { [MaskKind.Phone] = 1 }, masking.StillFound("call +1 416 555 0199", new HashSet<string>()));
        Assert.Equal(new Dictionary<MaskKind, int> { [MaskKind.Secret] = 1 }, masking.StillFound("used key sk" + "-abcdefghijklmnop12345", new HashSet<string>()));
        Assert.Equal(new Dictionary<MaskKind, int> { [MaskKind.Secret] = 1 }, masking.StillFound("api_key=ab12cd34ef56gh78", new HashSet<string>()));
    }

    /// <summary>Catches a name pasted from a command's JSON output passing because an escape's letter touches it.</summary>
    [Fact]
    public void A_name_after_a_json_escape_is_found_and_a_plain_letter_still_joins_it_to_a_word()
    {
        var masking = new FeedbackMasking(Nobody, Contacts);

        Assert.Equal("{\"body\": \"Thanks, not now.\\n\\nContact-1\\nHead of Sales\"}", MaskedAndClean(masking, "{\"body\": \"Thanks, not now.\\n\\nMateo Ruiz\\nHead of Sales\"}"));
        Assert.Equal("{\"row\": \"id\\tContact-1\\tx\"}", MaskedAndClean(masking, "{\"row\": \"id\\tRuiz\\tx\"}"));
        foreach (var escape in new[] { "\\n", "\\r", "\\t", "\\b", "\\f", "\\u003c", "\\u000A" })
        {
            Assert.Equal("x" + escape + "Contact-1", Mask(masking, "x" + escape + "Mateo"));
            Assert.Equal(1, Found(masking, "x" + escape + "Mateo"));
        }

        foreach (var text in new[] { "xnMateo", "tMateo", "path\\xMateo", "Mateox", "x\\nMateox", "\\u00zzMateo" })
        {
            Assert.Equal(text, Mask(masking, text));
            Assert.Equal(0, Found(masking, text));
        }
    }

    /// <summary>
    /// Catches a name outside ASCII, or with a quote in it, passing in the spelling JSON gives it, a name listed without
    /// its accents passing where JSON writes them as escapes, nested JSON among them, a name listed with what JSON would
    /// read as an escape passing as it is typed or as JSON writes it, or judged as the escape's characters by a rule for
    /// a name, and a backslash that JSON wrote before an escape, a path's, taken into the name's mark or left with a stray
    /// one.
    /// </summary>
    [Fact]
    public void A_name_is_found_as_json_spells_it()
    {
        var masking = Masking(new MaskedContact("Inés", "Okafor", "Café Rouge", [new("note", "résumé draft")]));

        foreach (var value in new[] { "Inés", "Inés Okafor", "Café Rouge", "résumé draft", "INÉS OKAFOR" })
        {
            var escaped = $"{{\"v\": \"{JsonEncodedText.Encode(value).Value.Replace("\\u00E9", "\\u00e9", StringComparison.Ordinal).Replace("\\u00C9", "\\u00c9", StringComparison.Ordinal)}\"}}";
            Assert.Contains("\\u00", escaped, StringComparison.Ordinal);
            Assert.True(Found(masking, escaped) > 0, escaped);
            var masked = MaskedAndClean(masking, escaped);
            Assert.DoesNotContain("u00", masked, StringComparison.Ordinal);
            Assert.DoesNotContain("kafor", masked, StringComparison.OrdinalIgnoreCase);
        }

        Assert.Equal("{\"name\":\"Contact-1\"}", Mask(masking, JsonSerializer.Serialize(new { name = "Inés Okafor" })));
        Assert.Equal("{\"name\":\"Contact-1\"}", Mask(masking, JsonSerializer.Serialize(new { name = "INÉS" })));
        Assert.Equal("{\"co\":\"Company-1\"}", Mask(masking, JsonSerializer.Serialize(new { co = "Café Rouge" })));
        Assert.Equal("Contact-1 of Company-1", Mask(masking, "Inés Okafor of Café Rouge"));

        // A name listed without its accents is found where JSON writes them, an escape's digits and the name in either case,
        // and where JSON inside JSON doubled the escape's backslash; the mark takes each escape whole.
        var plain = Masking(Person("Jose", "Garcia"));
        foreach (var text in new[] { @"{""body"":""Hola, Jos\u00E9 Garc\u00EDa""}", @"{""body"":""Hola, Jos\u00e9 Garc\u00eda""}", @"{""body"":""Hola, JOS\u00C9 GARC\u00CDA""}" })
        {
            Assert.Equal(@"{""body"":""Hola, Contact-1""}", MaskedAndClean(plain, text));
        }

        Assert.Equal(
            JsonSerializer.Serialize(new { log = JsonSerializer.Serialize(new { body = "Hola, Contact-1" }) }),
            MaskedAndClean(plain, JsonSerializer.Serialize(new { log = JsonSerializer.Serialize(new { body = "Hola, José García" }) })));

        // A name listed with what JSON would read as an escape is found as it is typed and as JSON writes it, and is the
        // name every rule judges: an apostrophe of another spelling, a word of a company alone, a name written without
        // spaces joined.
        var typed = Masking(Person("Anna", @"M\u00FCller"));
        Assert.Equal("Contact-1 wrote", MaskedAndClean(typed, @"Anna M\u00FCller wrote"));
        Assert.Equal(JsonSerializer.Serialize(new { body = "Contact-1 wrote" }), MaskedAndClean(typed, JsonSerializer.Serialize(new { body = @"Anna M\u00FCller wrote" })));
        Assert.Equal("Contact-1 wrote", MaskedAndClean(Masking(Person("Sean", @"O\u2019Brien")), "O'Brien wrote"));
        Assert.Equal("Company-1 said", MaskedAndClean(Masking(Person("Ada", "Quist", @"Caf\u00E9 Rouge")), "Café said"));
        Assert.Equal("Contact-1说", MaskedAndClean(Masking(Person(@"\u5C0F\u660E", @"\u738B")), "王小明说"));

        // A backslash JSON wrote just before an escape is the text's own, in JSON nested up to four deep: a folder named
        // for a contact keeps its separators.
        var emile = Masking(Person("Émile", "Durand"));
        Func<object, string>[] depths =
        [
            value => JsonSerializer.Serialize(value),
            value => JsonSerializer.Serialize(new { log = JsonSerializer.Serialize(value) }),
            value => JsonSerializer.Serialize(new { log = JsonSerializer.Serialize(new { log = JsonSerializer.Serialize(value) }) }),
            value => JsonSerializer.Serialize(new { log = JsonSerializer.Serialize(new { log = JsonSerializer.Serialize(new { log = JsonSerializer.Serialize(value) }) }) }),
        ];
        foreach (var nested in depths)
        {
            Assert.Equal(nested(new { path = @"D:\Contact-1\notes" }), MaskedAndClean(emile, nested(new { path = @"D:\Émile Durand\notes" })));
            Assert.Equal(nested(new { path = @"D:\Clients\Contact-1\notes" }), MaskedAndClean(emile, nested(new { path = @"D:\Clients\Émile Durand\notes" })));
            Assert.Equal(nested(new { body = "Contact-1 wrote" }), MaskedAndClean(emile, nested(new { body = "Émile Durand wrote" })));
        }

        // A word of a company's name alone, and a name of two letters, are found as JSON spells them only where they are
        // spelled and capitalised as the contact list writes them, in either case of an escape's digits.
        var spelledOnly = Masking(new MaskedContact("Tô", "Kiêm", "Café Rouge", []));
        foreach (var (text, masked) in new[]
        {
            ("{\"v\": \"Caf\\u00e9\", \"w\": \"Caf\\u00E9\"}", "{\"v\": \"Company-1\", \"w\": \"Company-1\"}"),
            ("{\"v\": \"T\\u00f4\", \"w\": \"T\\u00F4\"}", "{\"v\": \"Contact-1\", \"w\": \"Contact-1\"}"),
            ("{\"v\": \"caf\\u00e9\", \"w\": \"CAF\\u00C9\", \"x\": \"t\\u00f4\", \"y\": \"T\\u00D4\"}", "{\"v\": \"caf\\u00e9\", \"w\": \"CAF\\u00C9\", \"x\": \"t\\u00f4\", \"y\": \"T\\u00D4\"}"),
        })
        {
            Assert.Equal(masked, MaskedAndClean(spelledOnly, text));
        }

        var quoted = Masking(new MaskedContact(string.Empty, string.Empty, "The \"Best\" Co", []));
        Assert.Equal("{\"co\": \"Company-1\"}", Mask(quoted, "{\"co\": \"The \\\"Best\\\" Co\"}"));
        Assert.Equal("{\"co\":\"Company-1\"}", Mask(quoted, JsonSerializer.Serialize(new { co = "The \"Best\" Co" })));
        Assert.Equal("Company-1", Mask(quoted, "The \"Best\" Co"));
    }

    /// <summary>
    /// Catches a path that names the person reaching the team, on any system, through JSON, escaped as JSON writes what is
    /// outside ASCII, a part that begins with an escape among them, and percent-encoded in an address; and the account's name
    /// alone in those spellings.
    /// </summary>
    [Fact]
    public void The_home_directory_reads_as_a_tilde_wherever_it_stands()
    {
        Assert.Equal(
            "Target: 9 skills of jason-runtime-skills into ~/.jason/skills/roles / Written: 10 files",
            MaskedAndClean(new FeedbackMasking(Mac, []), "Target: 9 skills of jason-runtime-skills into /Users/rilo/.jason/skills/roles / Written: 10 files"));
        var linux = new FeedbackMasking(Linux, []);
        Assert.Equal("cd ~ && ls", Mask(linux, "cd /home/rilo && ls"));
        Assert.Equal("{\"cwd\":\"~/work\"}", Mask(linux, "{\"cwd\":\"/home/rilo/work\"}"));
        Assert.Equal("saved to ~.", Mask(linux, "saved to /home/rilo."));
        var windows = new FeedbackMasking(new MachineNames(@"C:\Users\rilo", @"C:\Users\rilo\.jason", null, null, "rilo", string.Empty, null), []);
        Assert.Equal(@"""~\\x""", Mask(windows, @"""C:\\Users\\rilo\\x"""));
        Assert.Equal("/home/rilowe/x", Mask(linux, "/home/rilowe/x"));
        Assert.Equal("/home/<user>-old/x", Mask(linux, "/home/rilo-old/x"));

        var spaced = new FeedbackMasking(new MachineNames(@"C:\Users\Ada Quist", @"C:\Users\Ada Quist\.jason", null, null, "Ada Quist", string.Empty, null), []);
        Assert.Equal("open file:///~/AppData/x.log", MaskedAndClean(spaced, "open file:///C:/Users/Ada%20Quist/AppData/x.log"));
        Assert.Equal("see file:///~/AppData/x.log", MaskedAndClean(spaced, "see file:///C%3A/Users/Ada%20Quist/AppData/x.log"));
        Assert.Equal("see file:///~/x.log", MaskedAndClean(spaced, "see file:///c%3A/Users/Ada%20Quist/x.log"));
        Assert.Equal("?user=<user>&page=2", MaskedAndClean(spaced, "?user=Ada%20Quist&page=2"));
        var accented = new FeedbackMasking(new MachineNames("/home/zoë", "/home/zoë/.jason", null, null, "zoë", "desk", null), []);
        Assert.Equal("open file:~/notes.txt", MaskedAndClean(accented, "open file:///home/zo%C3%AB/notes.txt"));
        Assert.Equal("open file:~/notes.txt", MaskedAndClean(accented, "open file:///home/zo%c3%ab/notes.txt"));
        var decomposed = new FeedbackMasking(new MachineNames("/Users/zoe\u0308", "/Users/zoe\u0308/.jason", null, null, "zoe\u0308", "desk", null), []);
        Assert.Equal("wrote ~/notes.txt", MaskedAndClean(decomposed, "wrote /Users/zoe\u0308/notes.txt"));

        // As Jason's JSON and its logs write a path and a name outside ASCII, or with a quote, an escape's digits in either
        // case: a log line pasted from Windows reads as the same line with plain letters does.
        var plain = new FeedbackMasking(new MachineNames(@"C:\Users\Zoe", @"C:\Users\Zoe\.jason", null, null, "Zoe", "desk", null), []);
        var json = MaskedAndClean(plain, @"{""path"":""C:\\Users\\Zoe\\.jason\\logs"",""user"":""Zoe""}");
        Assert.Equal(@"{""path"":""~\\.jason\\logs"",""user"":""<user>""}", json);
        var escaped = new FeedbackMasking(new MachineNames(@"C:\Users\Zoë", @"C:\Users\Zoë\.jason", null, null, "Zoë", "desk", null), []);
        foreach (var text in new[] { @"{""path"":""C:\\Users\\Zo\u00EB\\.jason\\logs"",""user"":""Zo\u00EB""}", @"{""path"":""C:\\Users\\Zo\u00eb\\.jason\\logs"",""user"":""Zo\u00eb""}" })
        {
            Assert.Equal(json, MaskedAndClean(escaped, text));
        }

        Assert.Equal(@"{""user"":""<user>""}", MaskedAndClean(escaped, @"{""user"":""ZO\u00CB""}"));
        Assert.Equal(@"{""user"":""<user>""}", MaskedAndClean(decomposed, @"{""user"":""zoe\u0308""}"));

        var quote = new FeedbackMasking(new MachineNames(@"C:\Users\o'brien", @"C:\Users\o'brien\.jason", null, null, "o'brien", "desk", null), []);
        Assert.Equal(@"""~\\x"" by <user>", MaskedAndClean(quote, @"""C:\\Users\\o\u0027brien\\x"" by o\u0027brien"));

        // A part that begins with an escape: the backslash that opens it stands right after the separators. A part that
        // only begins with u and four hexadecimal digits is a plain part.
        var initial = new FeedbackMasking(new MachineNames(@"C:\Users\Émile", @"C:\Users\Émile\.jason", null, null, "Émile", "desk", null), []);
        var initialLinux = new FeedbackMasking(new MachineNames("/home/émile", "/home/émile/.jason", null, null, "émile", "desk", null), []);
        foreach (var (capital, small) in new[] { ("C9", "E9"), ("c9", "e9") })
        {
            Assert.Equal(@"""~\\notes""", MaskedAndClean(initial, $@"""C:\\Users\\\u00{capital}mile\\notes"""));
            Assert.Equal("~/x", MaskedAndClean(initialLinux, $@"/home/\u00{small}mile/x"));
        }

        Assert.Equal(@"""~\\notes""", MaskedAndClean(new FeedbackMasking(new MachineNames(@"C:\Users\ubeef", @"C:\Users\ubeef\.jason", null, null, "ubeef", "desk", null), []), @"""C:\\Users\\ubeef\\notes"""));
    }

    /// <summary>
    /// Catches the account's or the machine's name passing as a word, words that only begin like them being eaten, an
    /// address that holds the account's, the machine's or the domain's name cut by that name's mark, the rest of it
    /// sent, and such a name that crosses an address's edge sent in part beside the address's mark; a contact's name,
    /// company, handle or site cut the same way, or cutting a longer name that begins inside it; the machine's mark
    /// lost where it holds that value whole; and a path that runs into a contact's name kept apart from it.
    /// </summary>
    [Fact]
    public void The_account_s_and_the_machine_s_names_are_found_as_whole_words_in_any_case()
    {
        var mac = new FeedbackMasking(Mac, []);
        var linux = new FeedbackMasking(Linux, []);

        Assert.Equal("<user> ran it on <machine>", Mask(mac, "Rilo ran it on Rilos-MacBook-Pro.local"));
        Assert.Equal("host <machine> said no", Mask(mac, "host Rilos-MacBook-Pro said no"));
        Assert.Equal("<user>@<machine>:~$ jason status", MaskedAndClean(linux, "rilo@rilo-laptop:~$ jason status"));
        Assert.Equal("Rilowe and rilos stay", Mask(linux, "Rilowe and rilos stay"));
        Assert.Equal("line\\n<user> said", Mask(linux, "line\\nrilo said"));
        Assert.Equal(2, Found(mac, "in /Users/rilo/x, Rilo said"));
        Assert.Equal("<domain>\\<user> signed in", Mask(new FeedbackMasking(Linux with { Domain = "CORPNET" }, []), "CORPNET\\rilo signed in"));

        // The secrets go first: a database user named like the account must not hide the password after it, a secret that
        // holds a name of the machine is masked whole, and one that ends inside the home's path takes the whole path, so no
        // part of the account's name is left after it.
        var mira = new FeedbackMasking(new MachineNames("/home/mira", "/home/mira/.jason", null, null, "mira", "mira-desk", null), []);
        Assert.Equal("postgres://<user>:[secret]@localhost:5432/crm", MaskedAndClean(mira, "postgres://mira:Hunter2pass@localhost:5432/crm"));
        Assert.Equal("DB_PASSWORD=[secret] then ~/x", MaskedAndClean(linux, "DB_PASSWORD=rilo2024 then ~/x"));
        Assert.Equal("token=[secret] whatever", MaskedAndClean(linux, "token=rilo-laptop whatever"));
        var spaced = new FeedbackMasking(new MachineNames(@"C:\Users\Ada Quist", @"C:\Users\Ada Quist\.jason", null, null, "Ada Quist", string.Empty, null), []);
        Assert.Equal("set GOOGLE_APPLICATION_CREDENTIALS=[secret]/key.json and ran it", MaskedAndClean(spaced, "set GOOGLE_APPLICATION_CREDENTIALS=C:/Users/Ada Quist/key.json and ran it"));
        Assert.Equal("{\"private_key\":\"[secret]/.ssh/id\"}", MaskedAndClean(spaced, "{\"private_key\":\"C:/Users/Ada Quist/.ssh/id\"}"));

        // Where the home or the account's name stands first in a secret's slot and is no secret, the word after it is
        // taken if it looks like one, a password or, the price, a version or a file's name; the check, which does not
        // read what follows a mark as the value of the name before it, passes what is left.
        Assert.Equal("credentials: <user> [secret]", MaskedAndClean(linux, "credentials: rilo Hunter2pass99"));
        Assert.Equal("jason plugin login --token <machine> [secret]", MaskedAndClean(linux, "jason plugin login --token rilo-laptop Hunter2pass99"));
        Assert.Equal("token: <user> [secret]", MaskedAndClean(linux, "token: rilo v0.53.0"));
        Assert.Equal("private key: [secret]", MaskedAndClean(spaced, "private key: C:/Users/Ada Quist/.ssh/id_ed25519"));
        Assert.Equal("GOOGLE_APPLICATION_CREDENTIALS: [secret]", MaskedAndClean(spaced, "GOOGLE_APPLICATION_CREDENTIALS: C:/Users/Ada Quist/creds2.json"));
        Assert.Equal("jason plugin login --token [secret]", MaskedAndClean(spaced, "jason plugin login --token C:/Users/Ada Quist/tok3n.txt"));
        Assert.Equal("private key: ~ 2026-11-02T14:21:07Z", MaskedAndClean(spaced, "private key: C:/Users/Ada Quist 2026-11-02T14:21:07Z"));

        // The addresses go before the machine's names: an email or a LinkedIn address that holds the account's, the
        // machine's or the domain's name, in any case and in any part of it, is masked whole by an address's mark, a
        // contact's by the contact's, and the name outside an address as before. Cut by the name's mark, the rest of the
        // address would be sent while the preview looked masked.
        var contoso = new FeedbackMasking(
            new MachineNames(@"C:\Users\john", @"C:\Users\john\.jason", null, null, "john", "DESK-0423", "CONTOSO"),
            [new MaskedContact("Ines", "Okafor", null, [new("email", "ines@contoso.example"), new("linkedin", "https://www.linkedin.com/in/ines-okafor-contoso")])]);
        foreach (var (text, masked) in new[]
        {
            ("mail bob.smith@contoso.com", "mail [email]"),
            ("mail smith.john@example.com", "mail [email]"),
            ("see linkedin.com/in/john-smith-example", "see [linkedin]"),
            ("mail john@example.com", "mail [email]"),
            ("mail John.Smith@Contoso.com", "mail [email]"),
            ("mail ops@desk-0423.example", "mail [email]"),
            ("open ?to=smith.john%40example.com&x=1", "open ?to=[email]&x=1"),
            ("see https://www.linkedin.com/in/john-smith-example.", "see [linkedin]."),
            ("mail john\u200B@example.com", "mail [email]"),
            ("mail ines@contoso.example, see https://www.linkedin.com/in/ines-okafor-contoso", "mail [Contact-1 email], see [Contact-1 linkedin]"),
            ("john on DESK-0423 in CONTOSO\\john wrote to bob.smith@contoso.com", "<user> on <machine> in <domain>\\<user> wrote to [email]"),
        })
        {
            Assert.Equal(masked, MaskedAndClean(contoso, text));
        }

        // A folder named after an address, as a Mac names the one a cloud drive syncs into, is the address inside home.
        Assert.Equal("~/Library/CloudStorage/[email]/My Drive/x", MaskedAndClean(mac, "/Users/rilo/Library/CloudStorage/GoogleDrive-rilo@mail.example/My Drive/x"));

        // A name or a directory of the machine that crosses an address's edge goes into the address's mark whole, as it
        // goes into a secret's, rather than leave its rest beside the mark: an account's name with a space no local part
        // holds, a machine's name that runs on past the domain's end, a home that holds an address.
        Assert.Equal("mail [email]", MaskedAndClean(spaced, "mail Ada Quist@acme.example"));
        Assert.Equal("see [linkedin]", MaskedAndClean(spaced, "see linkedin.com/in/Ada Quist"));
        Assert.Equal("mail [email]", MaskedAndClean(new FeedbackMasking(Linux with { Machine = "example-desk" }, []), "mail bob@mail.example-desk"));
        var addressedHome = new FeedbackMasking(new MachineNames("/home/john@contoso.example", "/home/john@contoso.example/.jason", null, null, "john@contoso.example", "desk-0423", null), []);
        Assert.Equal("wrote [email]/notes.txt", MaskedAndClean(addressedHome, "wrote /home/john@contoso.example/notes.txt"));

        // A contact's other way to be reached, a handle or a site, is taken whole by the contact's mark where a name or a
        // directory of the machine lies in it or crosses its edge, in any case, as an address is; the name outside it
        // keeps its own mark. Cut by the name's mark, the rest of the handle would be sent while the preview looked masked.
        var sam = new FeedbackMasking(
            new MachineNames("/home/sam", "/home/sam/.jason", null, null, "sam", "desk-0423", "CONTOSO"),
            [new MaskedContact("Ines", "Okafor", null, [new("twitter", "@sam_doe_acme"), new("website", "events.contoso.example/ines")])]);
        foreach (var (text, masked) in new[]
        {
            ("ping @sam_doe_acme", "ping [Contact-1 twitter]"),
            ("ping @Sam_Doe_Acme", "ping [Contact-1 twitter]"),
            ("see events.contoso.example/ines today", "see [Contact-1 website] today"),
            ("sam pinged @sam_doe_acme from ~/x", "<user> pinged [Contact-1 twitter] from ~/x"),
        })
        {
            Assert.Equal(masked, MaskedAndClean(sam, text));
        }

        var crossed = new FeedbackMasking(new MachineNames(@"C:\Users\Ada Quist", @"C:\Users\Ada Quist\.jason", null, null, "Ada Quist", string.Empty, null), [new MaskedContact("Juno", "Dale", null, [new("twitter", "Quist_Studio")])]);
        Assert.Equal("ping [Contact-1 twitter] now", MaskedAndClean(crossed, "ping Ada Quist_Studio now"));
        var deskSite = new FeedbackMasking(Linux with { Machine = "example-desk" }, [new MaskedContact("Juno", "Dale", null, [new("website", "bob.example")])]);
        Assert.Equal("see [Contact-1 website]", MaskedAndClean(deskSite, "see bob.example-desk"));

        // A contact's name or company goes the same way, whole by its own mark, in any spelling the contact list finds.
        MachineNames Account(string user) => new($"/home/{user}", $"/home/{user}/.jason", null, null, user, "desk", null);
        var acme = new FeedbackMasking(Account("acme"), [Person("Juno", "Dale", "Acme Robotics")]);
        Assert.Equal("Company-1 wrote", MaskedAndClean(acme, "acme robotics wrote"));
        Assert.Equal("Company-1 wrote", MaskedAndClean(acme, "ACME ROBOTICS wrote"));
        var ada = new FeedbackMasking(Account("ada"), [Person("Ada-Marie", "Quist")]);
        Assert.Equal("Contact-1 wrote", MaskedAndClean(ada, "Ada-Marie Quist wrote"));
        Assert.Equal("Contact-1 wrote", MaskedAndClean(ada, "ada-marie wrote"));
        var quist = new FeedbackMasking(Account("quist"), [Person("Ines", "Quist-Okafor")]);
        Assert.Equal("Contact-1 wrote", MaskedAndClean(quist, "Ines Quist-Okafor wrote"));
        Assert.Equal("Contact-1 wrote", MaskedAndClean(quist, "quist-okafor wrote"));
        var pharma = new FeedbackMasking(new MachineNames("/home/juno", "/home/juno/.jason", null, null, "juno", "desk", "CONTOSO"), [Person("Ines", "Okafor", "Contoso Pharma")]);
        Assert.Equal("Company-1 said", MaskedAndClean(pharma, "contoso pharma said"));

        // A longer name that begins inside such a value goes into its mark too, as beside the machine's mark it was found
        // on its own: cut by the value kept whole, the rest of it would be sent.
        var pottery = new FeedbackMasking(Account("juno"), [Person("Juno", "Dale", "Dale Pottery")]);
        Assert.Equal("Contact-1 called", MaskedAndClean(pottery, "juno dale pottery called"));
        var marie = new FeedbackMasking(Account("ada"), [Person("Ada", "Marie"), Person("Marie", "Grant")]);
        Assert.Equal("Contact-1 asked", MaskedAndClean(marie, "ada marie grant asked"));
        Assert.Equal("v0.53.1\nNotes Contact-1", MaskedAndClean(marie, "v0.53.1\nNotes /home/ada marie grant"));
        var opsHandle = new FeedbackMasking(Account("sam"), [new MaskedContact("Ines", "Okafor", null, [new("twitter", "@sam_doe"), new("telegram", "doe_acme_ops")])]);
        Assert.Equal("ping [Contact-1 twitter] now", MaskedAndClean(opsHandle, "ping @sam_doe_acme_ops now"));

        // Where the machine's name or directory holds the contact's value whole, the machine's mark stays.
        var same = new FeedbackMasking(new MachineNames("/home/samdoe", "/home/samdoe/.jason", null, null, "samdoe", "desk", null), [new MaskedContact("Juno", "Dale", null, [new("twitter", "samdoe")])]);
        Assert.Equal("ping <user> at ~/x", MaskedAndClean(same, "ping samdoe at /home/samdoe/x"));
        var studio = new FeedbackMasking(Linux with { DataDirectory = "/srv/acme-studio" }, [new MaskedContact("Juno", "Dale", null, [new("website", "acme-studio")])]);
        Assert.Equal("db at <data>/runtime.db", MaskedAndClean(studio, "db at /srv/acme-studio/runtime.db"));
        Assert.Equal("<user> wrote", MaskedAndClean(new FeedbackMasking(Account("sam"), [Person("Sam", "Okafor")]), "Sam wrote"));
        var adaQuist = new FeedbackMasking(new MachineNames(@"C:\Users\Ada Quist", @"C:\Users\Ada Quist\.jason", null, null, "Ada Quist", string.Empty, null), [Person("Ada", "Quist")]);
        Assert.Equal(@"~\notes, <user> wrote", MaskedAndClean(adaQuist, @"C:\Users\Ada Quist\notes, Ada Quist wrote"));

        // A path whose last part begins a contact's name that goes on after a space or a line break is taken into the
        // contact's mark, as a home that holds an address is taken into the address's: nothing of either is sent.
        Assert.Equal("cd Contact-1 said hi; Contact-1", MaskedAndClean(new FeedbackMasking(Linux, [Person("Rilo", "Vantreese")]), "cd /home/rilo\nVantreese said hi; /home/rilo Vantreese"));
    }

    /// <summary>
    /// Catches a folder the person chose — the data directory, the harness root, the executable's — naming them, as it is
    /// written and as JSON escapes it, a part that begins with an escape among them.
    /// </summary>
    [Fact]
    public void A_directory_of_the_installation_reads_as_its_own_mark()
    {
        Assert.Equal("db at <data>/runtime.db", Mask(new FeedbackMasking(Linux with { DataDirectory = "/srv/jason-data" }, []), "db at /srv/jason-data/runtime.db"));
        Assert.Equal("<data>/x and ~/y", Mask(new FeedbackMasking(Linux with { DataDirectory = "/home/rilo/work/jdata" }, []), "/home/rilo/work/jdata/x and /home/rilo/y"));
        Assert.Equal("~/.jason/logs", Mask(new FeedbackMasking(Linux, []), "/home/rilo/.jason/logs"));
        Assert.Equal("<harness_root>/campaigns/spring and ~/notes", Mask(new FeedbackMasking(Linux with { HarnessRoot = "/home/rilo/Jason" }, []), "/home/rilo/Jason/campaigns/spring and /home/rilo/notes"));
        Assert.Equal("<install_dir>/jason runs", Mask(new FeedbackMasking(Linux with { InstallDirectory = "/opt/rilo-tools/jason" }, []), "/opt/rilo-tools/jason/jason runs"));
        Assert.Equal("~/.local/share/jason/jason runs", Mask(new FeedbackMasking(Linux with { InstallDirectory = "/home/rilo/.local/share/jason" }, []), "/home/rilo/.local/share/jason/jason runs"));

        // As JSON writes a folder outside ASCII, an escape's digits in either case.
        var chosen = new FeedbackMasking(new MachineNames(@"C:\Users\Zoë", @"D:\Zoë data", @"C:\Users\Zoë\Jason", null, "Zoë", "desk", null), []);
        foreach (var text in new[] { @"D:\\Zo\u00EB data\\runtime.db and C:\\Users\\Zo\u00EB\\Jason\\campaigns", @"D:\\Zo\u00eb data\\runtime.db and C:\\Users\\Zo\u00eb\\Jason\\campaigns" })
        {
            Assert.Equal(@"<data>\\runtime.db and <harness_root>\\campaigns", MaskedAndClean(chosen, text));
        }

        // A part that begins with an escape, after the separators JSON doubles.
        var initial = new FeedbackMasking(new MachineNames(@"C:\Users\Zoë", @"D:\Équipe\data", @"D:\Équipe\Jason", null, "Zoë", "desk", null), []);
        foreach (var hex in new[] { "C9", "c9" })
        {
            Assert.Equal(@"""<harness_root>\\campaigns and <data>\\runtime.db""", MaskedAndClean(initial, $@"""D:\\\u00{hex}quipe\\Jason\\campaigns and D:\\\u00{hex}quipe\\data\\runtime.db"""));
        }

        Assert.Equal(@"{""db"":""<data>/runtime.db""}", MaskedAndClean(new FeedbackMasking(Linux with { DataDirectory = "/équipe/jason" }, []), @"{""db"":""/\u00e9quipe/jason/runtime.db""}"));

        // The account root: its name is inside the harness root's mark, which the check must not read again.
        var root = new FeedbackMasking(new MachineNames("/root", "/root/.jason", "/root/Jason", null, "root", "box", null), []);
        Assert.Equal("<harness_root>/campaigns and ~/x", MaskedAndClean(root, "/root/Jason/campaigns and /root/x"));
    }

    /// <summary>Catches an account called like a word of Jason's output erasing every command, and a short name eating letters.</summary>
    [Fact]
    public void An_account_named_like_a_word_jason_needs_or_shorter_than_three_letters_is_found_only_in_its_path()
    {
        Assert.Equal("jason status in ~/x", Mask(new FeedbackMasking(new MachineNames("/home/jason", string.Empty, null, null, "jason", "jason", null), []), "jason status in /home/jason/x"));
        Assert.Equal("<user> at ~/x", Mask(new FeedbackMasking(new MachineNames("/home/user", string.Empty, null, null, "user", string.Empty, null), []), "<user> at /home/user/x"));
        Assert.Equal("al at ~/x", Mask(new FeedbackMasking(new MachineNames("/home/al", string.Empty, null, null, "al", string.Empty, null), []), "al at /home/al/x"));
    }

    /// <summary>Catches a mark rewritten again on a second masking, and a contact's name winning over the account's path.</summary>
    [Fact]
    public void Marks_are_never_rewritten_and_the_path_wins_over_a_contact_of_the_same_name()
    {
        var desk = new FeedbackMasking(Linux with { Machine = "desk" }, []);
        var once = Mask(desk, "rilo on desk at /home/rilo");
        Assert.Equal("<user> on <machine> at ~", once);
        Assert.Equal(once, Mask(desk, once));
        Assert.Equal("/home/rilo rilo", Mask(new FeedbackMasking(Nobody, []), "/home/rilo rilo"));

        Assert.Equal("~/notes and Contact-1", Mask(new FeedbackMasking(Linux, [Person("Rilo", "Vantreese")]), "/home/rilo/notes and Rilo Vantreese"));
    }
}
