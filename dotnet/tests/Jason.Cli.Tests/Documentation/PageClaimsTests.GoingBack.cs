using System.Text.RegularExpressions;
using Jason.Runtime.Tests;

namespace Jason.Cli.Tests.Documentation;

/// <summary>
/// The way back from 0.49 that the update page gives, "### Going back from 0.49": take Jason off keeping the data
/// directory, install 0.48.7 by its pinned line, put back what the uninstall took. Each row holds one of its claims to
/// what makes it true, so the section goes red the day the claim stops being so.
/// </summary>
[Pages]
public partial class PageClaimsTests
{
    /// <summary>The release the section goes back to.</summary>
    private const string GoingBackTo = "0.48.7";

    /// <summary>
    /// The newest migration 0.48.7 shipped, which is also 0.49's newest: 0.49 adds none, so a database 0.49 opened is one
    /// 0.48.7 opens as it is.
    /// </summary>
    private const string GoingBackToNewestMigration = "20261116053811_DecisionThread";

    /// <summary>
    /// The migrations the tree holds after <see cref="GoingBackToNewestMigration"/>, in order: each is newer than 0.49, and
    /// a migration added in 0.50 or later is appended here. Where there is one, data a release after 0.49 opened is data the section's
    /// steps do not take back, and the section says so.
    /// </summary>
    private static readonly string[] MigrationsAfter049 =
    [
        "20261122055316_WorkItemEntry",
        "20261122065647_LaunchLimitLifts",
        "20261122075940_DeepReviewGrid",
        "20261124042822_DeferredSendReads",
        "20261124072351_SendProbeIndex",
    ];

    /// <summary>
    /// The newest line of each package's digest list at v0.48.7, the version and the digest of the package that release
    /// published, for every package but Reply's. A plugin 0.49 placed is one 0.48.7 runs as it is while it is the same
    /// package. Reply's is the one that moves in 0.49: its line is the newest of the tree, the 0.19.0 this release opened,
    /// which 0.48.7 reads as it is because it adds no manifest key, and the section says so. Its digest is rewritten with
    /// the package until the release ships, and this line with it.
    /// </summary>
    private static readonly (string Plugin, string Line)[] GoingBackToPackages =
    [
        ("journal-forwarder", "1.7.0 sha256:81e778ca4083860bbf6b203348963f5fa3f4745cc47dcafd93fd94962b73fae8"),
        ("ntfy", "1.0.3 sha256:d50982cc87d84c724eab1ae6bc216daed0d11055b0bd5e4592a88e8870f5d87f"),
        ("reply", "0.19.0 sha256:c1e8d3f3b4c6df785547e2d002f2bee102ee2207e727df8bb0d09ecc3a75d5e7"),
        ("slack", "1.0.0 sha256:cba4bc14aa70fd27feceb24ebdb608149fe4648ff35fde4940927c2133e448c9"),
        ("telegram", "1.0.0 sha256:808fcbbd7cc58860ed128a6ed98d348ad2dbf1b6c11d5e89fcba6a12376cdaa9"),
    ];

    /// <summary>
    /// The lines each package's digest list holds after the one 0.49 published, in order, each a version a release after
    /// 0.49 places: the journal forwarder's 1.8.0, which 0.50 places for the kinds of a person's line it writes, and its
    /// 1.9.0, which the release after 0.50 places for a send that did not go, and Reply's 0.19.1, which 0.50 places for a
    /// reply's text written as the person it reaches reads it, and its 0.20.0, which the release after 0.50 places for a
    /// message sent into the thread of the email it follows, and its 0.20.1, which the release after 0.51.1 places for the
    /// CLI's own sentence in a refusal's trace and the reply-cli 0.25.0 it needs; and then, in the order the lines were
    /// appended, every version the release after 0.52.4 records: each version of the six plugins it first publishes,
    /// packages 0.48.7 never had (Discord, HubSpot, Pushover, Microsoft Teams, the Resend email plugin and Pipedrive), and
    /// each later version of a package an earlier release published (ntfy's 1.0.4 and Telegram's 1.0.1 first, for a topic
    /// or a chat id written in the settings file), then a version of every one of the eleven, for the settings each
    /// manifest declares under <c>config</c>, then a words-only version of seven of them (Telegram, Pushover, Discord,
    /// Microsoft Teams, the Resend email plugin, HubSpot and Pipedrive), for what is asked of a variable that stands in for
    /// a setting, and for the two CRM plugins the read family and the chain they share, then the forwarder's 1.12.0, for
    /// <c>plugin_config_updated</c>, then its 1.12.1, for the chain it shares with the CRM plugins, then a words-only version of every one of the eleven (Slack and ntfy 1.1.1, the journal forwarder 1.12.2, Reply 0.21.1 and the other seven 1.1.2), for the commands the READMEs give before a settings block, the words that the block holds keys to add, and when the first notification comes, then a words-only 1.1.3 of five of them (Discord, Pushover, the Resend email plugin, HubSpot and Pipedrive), for README openings that say what the real service or a real account has proven, then a words-only 1.1.4 of the two CRM plugins, for a setting's help and a README that say a message of any channel creates the record at the person's email address, and a step 2 that gives the token by the Plugins page or set-config first, then a words-only 1.1.5 of the same two, for READMEs that say when a message Jason sent gets its note, then Reply's 0.22.0, which the release after 0.52.5 places for a person's feedback on Jason, then Reply's 0.22.1, which reads Reply's code for a feedback request never made so only at the status it comes with, and last the 1.0.0 of Hunter, of Attio, of Notion, of People Data Labs, of Matrix, of Salesforce, of Apollo and of Gmail, which 0.54.0 first publishes. Then the journal forwarder's 1.12.3, for its n8n and Google Sheets recipes, with a words-only 1.1.6 of the two CRM plugins, for the order of a shared chain, and then a words-only 1.12.4 of the one and 1.1.7 of the other two, for a line that one plugin's failure no longer keeps from the others, and then a words-only 0.22.2 of Reply's, for when an account whose events were refused is asked for them again. A package a later release placed is data in the data directory that no
    /// release after 0.49 has opened, as the section's steps say of every such data, and a package that moves in a later
    /// release, or that a later release first publishes, is appended here.
    /// </summary>
    private static readonly (string Plugin, string Line)[] PackagesAfter049 =
    [
        ("journal-forwarder", "1.8.0 sha256:1af0e45e1a40781bc011a2968317a9bae1320cd4b6bb4a86d1567807bd86000e"),
        ("journal-forwarder", "1.9.0 sha256:51db65380756347c600f018304c558c3b81152b415df51da10424cec46708a01"),
        ("reply", "0.19.1 sha256:3d462c58f6826657cfa331c2522d40c29c5ef3dfa8e1ca81acbd12820fc11491"),
        ("reply", "0.20.0 sha256:89579c646fef5f4f9b18818347fc3a9625337beae89c1a35cd8600dbaf2c926c"),
        ("reply", "0.20.1 sha256:60de4aba54afdbab2d7f6d20228d7964b6c5216e74141a6afbfc9816ff569630"),
        ("discord", "1.0.0 sha256:d2f244002c831e8f92b03cbdb50fd36351670e080fb34b9e126ea72ba766f343"),
        ("discord", "1.0.1 sha256:fe23ce4b5e08059f60003e5887ad2eeed303837459ef00ccea44024b70ea4cff"),
        ("hubspot", "1.0.0 sha256:cd43c18984e33e2cb7daf34d5b841d04b1c18612584112f0f9953fb73a8e08b5"),
        ("hubspot", "1.0.1 sha256:d793b30dc136656e323409e2cbda1b46a973639dc4722fc60b9e8e416041c277"),
        ("hubspot", "1.0.2 sha256:4f59cc784d19701c6412d25c050405981712371a045793ae771be4db784e0cbb"),
        ("pushover", "1.0.0 sha256:b17111b556c88edc9905912bc5b2b71d4590bc97d0cdc0ca2851051d156b8aae"),
        ("teams", "1.0.0 sha256:786609800a162930b94d4ab943e238a0e48f6973c1255872463457283d4899a9"),
        ("ntfy", "1.0.4 sha256:14e8ba97b88ebe1dcc478fcc3f8589ec63ca0ac73736cd7c41990b73b9f0c3b9"),
        ("telegram", "1.0.1 sha256:b3c4973cdc5421be188bd11295190ee317fc5fd4e120c2e1f9d1a71d92616555"),
        ("resend-email", "1.0.0 sha256:68f8e695b5482205d98022b279233d6672c9b43e91487cc803af064e752dcf17"),
        ("pipedrive", "1.0.0 sha256:25920dd00ff91050507c077678ec5d00ae00929acdd14b9ad1328402312bf8b4"),
        ("discord", "1.0.2 sha256:7ec4b67d2750313ae7ffe7a278fbccb7eaf79f67755f92d32649f52c2c5012ce"),
        ("discord", "1.0.3 sha256:3f39e815f11a5b6df3374e6d88c7f57a099fe528d476397ac71c2a5854c33672"),
        ("pushover", "1.0.1 sha256:19c79943dccec8d9cead55ac7ccba254acb832cfaf28265498577c5cd312baad"),
        ("pushover", "1.0.2 sha256:827d6d622d376fc5ef751b02a3182de921bfa42b578c2193041c55ca2b5ccbda"),
        ("teams", "1.0.1 sha256:24605e171a173599dd6304039eadbc7c3d28ec2a3e87eb68792311eb6ca9c6e9"),
        ("teams", "1.0.2 sha256:74132fba5de42b63405e4a35cf7c9413e10daecd24aeab599c196c9e297f0a9c"),
        ("telegram", "1.0.2 sha256:9d3e2df2beb98642542c0241e39ba6521eecf6e66714b8b5e17f6bf6b6ff371f"),
        ("resend-email", "1.0.1 sha256:6a01a092d7cef950bbd0c3fa2a754174529dcb46e7f1e3decb9b13821481039e"),
        ("ntfy", "1.0.5 sha256:6264726d1f024b6cdc05418c6627a69e735b3f2018f1e42054bc9840df86a51d"),
        ("pipedrive", "1.0.1 sha256:236b86b39b04b375e0e2360dbf3b25061ffbac2dcc0624d8d118f94c78a39055"),
        ("pipedrive", "1.0.2 sha256:cc012841be5d438f365839c644881e0dc6b8dbe917677de96f5aebdf7130b233"),
        ("hubspot", "1.0.3 sha256:10f42ad78c256a15f547fe9d2a651f42641d42554dff2b24891b414743361eb8"),
        ("pipedrive", "1.0.3 sha256:506a080a81e3004f440abcd3e40651561216cc9e08dcd233a4ed00c76daa99ae"),
        ("teams", "1.0.3 sha256:429c4bbe00d2307be6716d0016f54791e549de642cf6973c073261e0395c634f"),
        ("slack", "1.0.1 sha256:0d670c3ea85495cb8c441a377e39b07607a1913f71bb4089929b8ad59fcb2b01"),
        ("discord", "1.0.4 sha256:9c48f50124ccd8b19a5924093684a000edccce64ffdc837032cf9b274cc7b96d"),
        ("pushover", "1.0.3 sha256:6d4f9806a2197d6f28ecf45216e25a799b8f93ad17ef504c99b9c1710c8c4c9f"),
        ("telegram", "1.0.3 sha256:e9146d9361583ffb2af30a6c7c5f4a10bdecfa76c0c45299faed929421ac793a"),
        ("ntfy", "1.0.6 sha256:95948f60aa683503c0eeab9e22efd86929aa96ff9c1dd98769a94d5db7e1cc84"),
        ("resend-email", "1.0.2 sha256:6f2bfedc7e065aaf89e43e11808043b42f52c825b533b22ed80823f75696aa5c"),
        ("journal-forwarder", "1.10.0 sha256:5d31056df65b03bd0c08e5c1b458117302485891761135c35611e40e67db9dc4"),
        ("slack", "1.1.0 sha256:d8dd0933158badefc5fbfbdc036dc7425d18ff3de5538fa98bcf7e1bc5027bd8"),
        ("telegram", "1.1.0 sha256:8c75a4ab9da970584e957f5d5d78eafdf9870120d4e4dd39f017f9eaeec5c950"),
        ("ntfy", "1.1.0 sha256:16dc99d1512b96c442869dce32a05bc7888459b116b58d25a8090b32507115ef"),
        ("pushover", "1.1.0 sha256:6ca72643a1f9cf68026bc4264d36f6ea5a79e5d565852689753699d886ca2ac9"),
        ("discord", "1.1.0 sha256:7ef1f4b0e78b868eb7dd60beb26edc6c8a8f7310f4b82c66c4eb8dba3523c9f6"),
        ("teams", "1.1.0 sha256:f8068226b5576e83db7d65cd99964b606acb6e386f32b8763b7997bde72369f7"),
        ("resend-email", "1.1.0 sha256:de20a82ba4bc08bd06a8424b38c999739c3c6a1ca734aa95e4613d9de6d2f837"),
        ("journal-forwarder", "1.11.0 sha256:dbfc9a4e5f3685746491acbe253ddfc5cf027b81d777030b6d20169bb5cc3b4c"),
        ("hubspot", "1.1.0 sha256:d1713c767ddf7c947caf1eb245431b373d265da9a219f0e6592ac0c2b2610a5c"),
        ("pipedrive", "1.1.0 sha256:7023b7aa0a2818346cb2755b6d1e7ff68da5bfaedd7beb8c0fe5f47e797b185e"),
        ("reply", "0.21.0 sha256:727a5ae2f01ac4b339cc104c8f118ab639805f6694eb7fac4a1a67799c7172ca"),
        ("telegram", "1.1.1 sha256:3e969c7b2b75cdca91da1c9852d9a7fbc99a7a4785f83a2c964bd4eab07d5ee1"),
        ("pushover", "1.1.1 sha256:2015313ce8d09c0d473d49e3b9053f83972abca454876fa511a7a7f3110849e7"),
        ("discord", "1.1.1 sha256:d972b671881fd6fda5ac69231231ef0a154e0ec172ef99f303d5be355e3ee381"),
        ("teams", "1.1.1 sha256:6af7de27e3fd628ad2ced1eb229be9f337ad537790bb5fa707cfcb77eaa715ad"),
        ("resend-email", "1.1.1 sha256:14fcc502207a84a0e670a87f3981ae5f0f0bd0e56b85d3b1a0117832f897a6d9"),
        ("hubspot", "1.1.1 sha256:829d238960cb79cfc83ce780b015b6dba694948580fc5804f3a385d3839e4679"),
        ("pipedrive", "1.1.1 sha256:9573635df7393d576f338298979d70be15ed091e91515ce2b6601bbb5c28c504"),
        ("journal-forwarder", "1.12.0 sha256:0d48362b9d05d59310f4e406802ad01fd87256b778c0a7ddbfaa0c922de7ef08"),
        ("journal-forwarder", "1.12.1 sha256:54d005ecb026ef7195867046f11785e728d64140c162546cddc07b33f9c11b43"),
        ("telegram", "1.1.2 sha256:3f8c360a54a8e55ce1dee883115cdfc9f8a85d43f7e9b7615af0c53291565a3e"),
        ("pushover", "1.1.2 sha256:b5effc09eba7ffc2a6e030ee6b0330a2cc1394f21e553131444b7deff68acec5"),
        ("discord", "1.1.2 sha256:27f2d86572e96d46e5f759b8171904808b91912871d14cc7546d6f79469de065"),
        ("teams", "1.1.2 sha256:cbe82c651d384d3bbe9aac10a58c6befe3b8cc3a7f406a68b0fb612af882defa"),
        ("resend-email", "1.1.2 sha256:15763c3f722592442fc112b6c32a7b64ef4ad147dea327e5dcc0890ff3f300a3"),
        ("hubspot", "1.1.2 sha256:96050fc727d11dcbf20de61a445fdac51ace6914ae078314f0c32e570801ab63"),
        ("pipedrive", "1.1.2 sha256:b4c349135d2b0f1c27f74904797691e14556ea83cb04356c47fc3e03901aa620"),
        ("slack", "1.1.1 sha256:791486b2811342cec6fc48d116ee5961260889c2ef301c680154888381692813"),
        ("ntfy", "1.1.1 sha256:185222e6d382c30468c2d59c0d39bb8a5585cb68180b3e9722a27e4e452d6604"),
        ("journal-forwarder", "1.12.2 sha256:639c9c3dbe965c5630f5b7debeb84ce0ae05e96a67f993a3d0fc70821aa1bdca"),
        ("reply", "0.21.1 sha256:c737fe8312c9bb120a5c6241db8ba86811919ad9634e340a64816c01020de0c1"),
        ("discord", "1.1.3 sha256:c4fbc70c918328a0a82b9f14037ea883cb7a539f1a0525580f931123022381bd"),
        ("pushover", "1.1.3 sha256:379e67490a341f24d192ded3ff6fddbf3a168913f290659c53a100135184c7a0"),
        ("resend-email", "1.1.3 sha256:cf166bcc7a0031a79e9f5dc51b1a00e54bf7ca7b2199fd0c670b30328d1e6553"),
        ("hubspot", "1.1.3 sha256:8a5320de9d806277e7ea8d3c1709efb28d00463371a1ba67f8c8b49505c44bbf"),
        ("pipedrive", "1.1.3 sha256:365359be4e3be6bb46fa6c09ed1912ae95a504e4a5dbae6acfc63cfaa41a0378"),
        ("hubspot", "1.1.4 sha256:bb0f930b19bef0e8b33703652ee8dab63a0709944f38917daefddad404c531c4"),
        ("pipedrive", "1.1.4 sha256:394f7264636a74a6148685c21e49f5a53895bf6a0b0af97a5fd5a1755d3a6049"),
        ("hubspot", "1.1.5 sha256:215eb4bc4c7d5b14c59a7e395b5580e579c00cec3708f5cbbcc86c6e5d96401b"),
        ("pipedrive", "1.1.5 sha256:e7cc2a2821ca14cfe84880efe5d34c555c9385a746a129687d7d5a4e04ccbf4b"),
        ("reply", "0.22.0 sha256:adb0614ccb78bb3b6c1033bf28ef1a2985de2e91f81312ef360327d128e6c741"),
        ("reply", "0.22.1 sha256:118ff91cf566d148cc9aff9507c4aed5776a4bc3fce9104ee1b52d0709a5ae9e"),
        ("hunter", "1.0.0 sha256:cc4ab371d671f5b115259eab8863b5800dddd94e29ff118b92ad915415cb9b64"),
        ("attio", "1.0.0 sha256:7ae0e18066f0d1efe6b4b81257858f4050d79aceafe64afd41fcb20dd809f907"),
        ("journal-forwarder", "1.12.3 sha256:417927b145ce66e56b6d3d2c129256ea7c0fa5b7bfaeff0ac27b71cf9af0d370"),
        ("hubspot", "1.1.6 sha256:400f3996ca78d86acbc7b1bef6522d30b16fc15593257cae010fc00248a805c7"),
        ("pipedrive", "1.1.6 sha256:0f5828563721d528e39685765ee97cfff31513546b104c9745dc7e5b8da0f892"),
        ("notion", "1.0.0 sha256:8ce614138098681fe786e14e3243caaaf8973480e54cafaeddd8bf8bc80fb7ef"),
        ("people-data-labs", "1.0.0 sha256:efa7014b8aaa8e20b72fb7c72a8420ec5fa723f3d4c10d5cdbe903dc8d5d8637"),
        ("matrix", "1.0.0 sha256:c76bcc3893cd0d1c46b4bbafa31f17a9badf0c1d0fa9b1d5936a777a376dff93"),
        ("salesforce", "1.0.0 sha256:180664c5328d75bef31012891ba0b84c7b8ea072c8ba3fed7d913f5c40d68ed8"),
        ("apollo", "1.0.0 sha256:d4ea13d44375715c75aefd439cd0afc12e538e9075afd1f03aa533e4811f7485"),
        ("gmail", "1.0.0 sha256:3081790692d90fe7d6612d7a10893161917adea218607ef51fa8bfd4bd7aff6a"),
        ("journal-forwarder", "1.12.4 sha256:ea7aef86801ecd5cfd6d5a1802280756fb6176c6da590d4e38d22dfd6dd25783"),
        ("hubspot", "1.1.7 sha256:7c3c572091b7b122cd2d8e5a97ca0cb97d96dd3650460191789ffd498655ed08"),
        ("pipedrive", "1.1.7 sha256:0761c2479734fe2931be3067e428f4975a580f5e10f7d59e6590c0370ad23613"),
        ("reply", "0.22.2 sha256:d6f84aa2b405ef82805124f08b189378b9da5a1376379e2edb474fdb2004f5d2"),
        ("hunter", "1.0.1 sha256:f26febaa1c5faa01a86750045ee79c51c92970c667b753213af1f05c3bfedbbb"),
        ("attio", "1.0.1 sha256:baf43a4e0920985af2bc7262429a9e87e5ebbc7a4719e070c9e2f84baa049b38"),
        ("notion", "1.0.1 sha256:ff346b29af6b180e71fe0e1107dfb896e30835b7c59fa369a1a2146e683dc1f5"),
        ("people-data-labs", "1.0.1 sha256:e619026b736e1dfcc442406719384419f89d4e9e4cf92691508e3e4e1a933c9e"),
        ("salesforce", "1.0.1 sha256:89b5cdb1d65f4cbaaeed6742d2d8eb6c58ff3a0f7beed44b2e9f2fb1ccbc55e9"),
        ("apollo", "1.0.1 sha256:6381bfc1f70fe5c28544d433f2b460fa4f0ff6da57a4e759cd81d9c2a3055901"),
        ("gmail", "1.0.1 sha256:d1487cb691a5ca13eea035e6a58fa536fafc6fd5a3b6eb6f66bb790df5b37856"),
        ("hunter", "1.0.2 sha256:89cc0fc29d404aed5740b97608b48a1de1cce4e10ad871c3d67af6602c42c4cd"),
        ("attio", "1.0.2 sha256:a26005bdd55562286e00709cb38fc5aaa529d060d0efe4cb5817912a78d6eb7e"),
        ("notion", "1.0.2 sha256:15f196b78ba4b9311d68806cbf7a135d44b32f25ec8545815d8086ab52ef46ea"),
        ("people-data-labs", "1.0.2 sha256:2374c959d277fd8c44afe32515f10df943df4b63f9624f91ec5dc978493785fb"),
        ("salesforce", "1.0.2 sha256:66238c5b8311a37dbc855944a4a4d2cb733f7fc00c3214d67e0046411111c2a5"),
        ("apollo", "1.0.2 sha256:17f74f68f7e0f60ac4ff2aedc0cc31a4ed1ac8e3ace99fd58aa85020d9c96292"),
        ("gmail", "1.0.2 sha256:4e2b5acc76b386993c17dd51cb41edae43a3ba0decf23f1cf8a884be0c5cfd6f"),
    ];

    /// <summary>
    /// The section's commands, in their order: the uninstall, the two pinned install lines, and what is put back. The
    /// two install lines are the install scripts' own pinned forms, read from the scripts, with the release this tree
    /// builds replaced by 0.48.7, and nothing added: an option that keeps the PATH unchanged would leave the new
    /// terminal of step 2 without <c>jason</c>.
    /// </summary>
    [Fact]
    [Critical(Family.D3, "a page says what the tree has outgrown")]
    public void Going_back_from_0_49_installs_0_48_7_by_the_scripts_own_pinned_lines()
    {
        var section = GoingBack();
        var builds = TreeVersion.Prefix();

        var windows = PinnedLine(Page("install", "install.ps1"), $"releases/download/v{builds}/install.ps1");
        var mac = PinnedLine(Page("install", "install.sh"), $"releases/download/v{builds}/install.sh");
        Assert.StartsWith("& ([scriptblock]::Create((irm ", windows, StringComparison.Ordinal);
        Assert.StartsWith("curl -fsSL ", mac, StringComparison.Ordinal);

        string[] expected =
        [
            "jason uninstall",
            windows.Replace(builds, GoingBackTo, StringComparison.Ordinal),
            mac.Replace(builds, GoingBackTo, StringComparison.Ordinal),
            "jason skills install",
            "jason ui install",
            "jason runtime start",
        ];
        Assert.Equal(expected, FencedLines(section).Select(line => line.Trim()));
        Assert.DoesNotContain("-NoModifyPath", section, StringComparison.Ordinal);
        Assert.DoesNotContain("--no-modify-path", section, StringComparison.Ordinal);
        Assert.Contains(
            "and `jason runtime autostart enable` where the runtime started at logon before.", Flat(section), StringComparison.Ordinal);
        Assert.Contains($"[0.48.7's release page](https://get.jasonharness.ai/releases/tag/v{GoingBackTo})", Flat(section), StringComparison.Ordinal);
    }

    /// <summary>
    /// Step 1 says the uninstall keeps the data directory and the harness root. That is what §9 says the verb does without
    /// <c>--purge-data</c>, and what the verb's own help says, so the step, the section and the verb are one claim.
    /// </summary>
    [Fact]
    [Critical(Family.D3, "a page says what the tree has outgrown")]
    public async Task Going_back_from_0_49_keeps_what_the_uninstall_keeps()
    {
        var section = Flat(GoingBack());
        Assert.Contains("It removes Jason Desktop, the terminal command, the logon registration and the skills it deployed (§9), and keeps `~/.jason` and the harness root.", section, StringComparison.Ordinal);
        Assert.DoesNotContain("--purge-data", section, StringComparison.Ordinal);

        var off = Flat(Section(Page("docs", "release-and-update.md"), "## 9. "));
        Assert.Contains("**The data directory is kept** — §10 below says what is in it — unless `--purge-data` says otherwise", off, StringComparison.Ordinal);
        Assert.Contains("and the harness root with every folder and file in it, the person's memory files and every project's and campaign's folder ([projects](projects.md) §8), `--purge-data` included.", off, StringComparison.Ordinal);

        using var dir = new TempPaths();
        var output = new StringWriter();
        await CliApp.RunAsync(["uninstall", "--help"], new CliEnvironment(output, new StringWriter(), dir.Paths), TestContext.Current.CancellationToken);
        var help = Flat(output.ToString());
        Assert.Contains("Kept unless --purge-data: the data directory", help, StringComparison.Ordinal);
        Assert.Contains("the data directory kept unless --purge-data, the harness root never", help, StringComparison.Ordinal);
    }

    /// <summary>
    /// "0.49 adds no migration": the newest migration 0.48.7 shipped is in the tree, and every one after it is a migration
    /// a later release adds, named in <see cref="MigrationsAfter049"/>. While the tree holds one, the section scopes its
    /// steps to data no release after 0.49 opened and says what 0.49 and 0.48.7 make of data 0.50 has opened.
    /// </summary>
    [Fact]
    [Critical(Family.D3, "a page says what the tree has outgrown")]
    public void Going_back_from_0_49_holds_for_data_no_later_release_has_opened()
    {
        var section = Flat(GoingBack());
        Assert.Contains("0.49 adds no migration to the database and keeps the layout 0.48.7 runs, so 0.48.7 opens the same data as it is, and there is no backup to put back.", section, StringComparison.Ordinal);

        var migrations = Directory.GetFiles(Path.Combine(Root(), "dotnet", "src", "Jason.Runtime", "Persistence", "Migrations"), "*.Designer.cs")
            .Select(file => MigrationId().Match(File.ReadAllText(file)))
            .Where(match => match.Success)
            .Select(match => match.Groups["id"].Value)
            .Order(StringComparer.Ordinal)
            .ToList();
        var at = migrations.IndexOf(GoingBackToNewestMigration);
        Assert.True(at >= 0, $"The tree no longer holds {GoingBackToNewestMigration}, the newest migration 0.48.7 shipped.");
        Assert.Equal(MigrationsAfter049, migrations[(at + 1)..]);

        if (MigrationsAfter049.Length > 0)
        {
            Assert.Contains("These steps, and that there is no backup to put back, hold for data that no release after 0.49 has opened.", section, StringComparison.Ordinal);
            Assert.Contains(
                "0.50 migrates the database. From 0.49.0 on, a runtime refuses a database holding a migration it does not know (`data_newer`, \"Going back\" above), so 0.49.x refuses data that 0.50 has opened; a version before 0.49.0, 0.48.7 among them, has no such check and runs its own model over the newer schema.",
                section,
                StringComparison.Ordinal);
            Assert.Contains(
                "\"Going back\" above says when `jason update rollback` restores the backup that migration took, which is only while the chronicle stands where it stood at `healthy`, and what the rollback of an update a carried `jason` handed to Jason Desktop puts back. Wherever the rollback leaves the database as it stands, and for the deb, whose `jason` refuses a rollback with `update_managed_by_package_manager`, \"Restoring a database by hand\" above is how you put that backup back yourself.",
                section,
                StringComparison.Ordinal);

            // It points at no section that touches no database.
            Assert.DoesNotContain("Applying an older release", section, StringComparison.Ordinal);

            // The sections it points at say what it says they say, each read on its own.
            var page = Page("docs", "release-and-update.md");
            var back = Flat(Section(page, "### Going back\n"));
            Assert.Contains("it also restores the backup that migration took", back, StringComparison.Ordinal);
            Assert.Contains("**The database is restored only while it is certain that nothing has happened since.** That is decided from the chronicle:", back, StringComparison.Ordinal);
            Assert.Contains("and the database, only while the chronicle stands where it stood at `healthy`.", back, StringComparison.Ordinal);
            Assert.Contains("All three answers are the same answer: the executable goes back, the database is left exactly as it stands, and the message names the backup file.", back, StringComparison.Ordinal);
            Assert.Contains("The `jason` the deb carries refuses a rollback with `update_managed_by_package_manager`", back, StringComparison.Ordinal);
            Assert.Contains("From 0.49.0 on, a runtime whose database holds a migration its build does not know refuses to start, with `data_newer`", back, StringComparison.Ordinal);
            Assert.Contains("A version before 0.49.0 has no such check, and EF Core passes over the history rows it has no migration for, so it runs its own model over the newer schema.", back, StringComparison.Ordinal);
            Assert.Contains("Every start that migrates writes a backup under `~/.jason/state/backups/` first", Flat(Section(page, "### Restoring a database by hand\n")), StringComparison.Ordinal);
        }
    }

    /// <summary>
    /// "plugins and their grants are data 0.48.7 reads as it is": each package's newest version and digest is the one
    /// v0.48.7 published, Reply's aside, which the section names as the newer one 0.49.2 placed and 0.48.7 still reads as
    /// it is, and a package 0.48.7 did not have is one a later release first publishes, every line of its list among
    /// <see cref="PackagesAfter049"/>. Any other package that moves in 0.49 turns this red, and so does a Reply package that
    /// moves without this list and the section.
    /// </summary>
    [Fact]
    [Critical(Family.D3, "a page says what the tree has outgrown")]
    public void Going_back_from_0_49_holds_while_every_package_is_the_one_0_48_7_shipped()
    {
        Assert.Contains("Nothing in the data directory is lost: campaigns, the journal, settings, plugins and their grants are data 0.48.7 reads as it is.", Flat(GoingBack()), StringComparison.Ordinal);
        Assert.Contains("The Reply package 0.49.2 or later placed differs from the one 0.48.7 shipped: it stays the newer one, 0.19.0, which 0.48.7 still reads as it is, since it adds no manifest key, and which needs reply-cli 0.22.0 or newer, the same reply-cli 0.49.2 needs.", Flat(GoingBack()), StringComparison.Ordinal);

        var lists = Directory.GetFiles(Path.Combine(Root(), "plugins"), "*.digests")
            .Select(file => (Plugin: Path.GetFileNameWithoutExtension(file), Lines: File.ReadAllLines(file).Where(line => line.Length > 0 && !line.StartsWith('#')).Select(line => line.Trim()).ToList()))
            .OrderBy(package => package.Plugin, StringComparer.Ordinal)
            .ToArray();

        // A line a release after 0.49 appended stands at the end of its list, in the order declared, and the newest line
        // before them is the one 0.48.7 shipped; a list that holds only such lines is a package 0.48.7 never had.
        var newest = lists.Select(list =>
        {
            var later = PackagesAfter049.Where(package => package.Plugin == list.Plugin).Select(package => package.Line).ToList();
            Assert.Equal(later, list.Lines.TakeLast(later.Count));
            return (list.Plugin, Line: later.Count == list.Lines.Count ? null : list.Lines[^(later.Count + 1)]);
        }).Where(package => package.Line is not null).Select(package => (package.Plugin, Line: package.Line!)).ToArray();
        Assert.Equal(GoingBackToPackages, newest);
        if (PackagesAfter049.Length > 0)
        {
            Assert.Contains("These steps, and that there is no backup to put back, hold for data that no release after 0.49 has opened.", Flat(GoingBack()), StringComparison.Ordinal);
        }
    }

    /// <summary>
    /// Before step 1, a folder of the person's own under a name Jason ships is moved out of the way of step 3. The section
    /// quotes the words <c>jason status</c> names such a folder with, in its harness_skills check, read from the record
    /// that step 1 takes away: the words in the section are the check's own, so the section goes red the day they change.
    /// </summary>
    [Fact]
    [Critical(Family.D3, "a page says what the tree has outgrown")]
    public void Going_back_from_0_49_moves_a_folder_of_yours_out_of_the_way_before_0_48_7_deploys()
    {
        var section = Flat(GoingBack());
        var said = section.IndexOf("Before step 1, run `jason status`.", StringComparison.Ordinal);
        Assert.True(said >= 0 && said < section.IndexOf("1. Quit Jason Desktop", StringComparison.Ordinal), "the section does not say, before step 1, to read jason status.");
        Assert.Contains(
            "Before step 1, run `jason status`. Where it names a folder in an agent's skills folder as one \"Jason did not deploy, under a name Jason ships, left as it is\", move that folder out of the skills folder before step 3 and put it back after step 3. 0.49 leaves such a folder as it is; 0.48.7's `jason skills install` deploys its own skill over a folder of the same name and records it as its own, and 0.48.7's uninstall removes what it recorded. A folder put back after step 3 differs from what 0.48.7 recorded, and 0.48.7 keeps a file it finds changed since it wrote it.",
            section,
            StringComparison.Ordinal);

        var checks = Page("dotnet", "src", "Jason.Cli", "Status", "StatusChecks.cs");
        Assert.Contains("? $\"{paths} is a {what} Jason did not deploy, under a name Jason ships, left as it is: ", checks, StringComparison.Ordinal);
        Assert.Contains("if (LeftAloneStanding(root, standing, HostsReading(root)) is { } said)", checks, StringComparison.Ordinal);
    }

    /// <summary>
    /// "Under 0.48.7, `jason update apply` brings 0.49 back and moves the install into Jason Desktop again": the uninstall
    /// leaves the move's record, which says done, so the sentence holds only while a done record whose application is gone
    /// and whose install path holds a command-line executable again does not stand, and is a move to make again.
    /// </summary>
    [Fact]
    [Critical(Family.D3, "a page says what the tree has outgrown")]
    public void Going_back_from_0_49_leaves_a_done_move_record_that_no_longer_stands()
    {
        Assert.Contains("Under 0.48.7, `jason update apply` brings 0.49 back and moves the install into Jason Desktop again,", Flat(GoingBack()), StringComparison.Ordinal);

        using var dir = new TempPaths();
        var from = Path.Combine(dir.Paths.Root, "bin", "jason");
        var application = Path.Combine(dir.Paths.Root, "Applications", "Jason.app");
        Directory.CreateDirectory(Path.GetDirectoryName(from)!);
        File.WriteAllBytes(from, new byte[4096]);
        var record = new Jason.Cli.Update.MoveRecord("0.49.0", from, Jason.Cli.Update.MoveStates.Done, Jason.Cli.Update.MoveSteps.Started, null, application, null, null, DateTimeOffset.UnixEpoch);

        Assert.False(record.DoneAndStanding(windows: false));
    }

    /// <summary>The update page's "### Going back from 0.49", up to the next heading.</summary>
    private static string GoingBack()
    {
        const string Heading = "\n### Going back from 0.49\n";
        var page = Page("docs", "release-and-update.md");
        var heading = page.IndexOf(Heading, StringComparison.Ordinal);
        Assert.True(heading >= 0, "docs/release-and-update.md has no section for going back from 0.49.");

        var next = NextHeading().Match(page, heading + Heading.Length);
        return page[heading..(next.Success ? next.Index : page.Length)];
    }

    /// <summary>The one line of a script that holds <paramref name="address"/>, as a comment or help line, without its indent or mark.</summary>
    private static string PinnedLine(string script, string address)
    {
        var line = Assert.Single(script.Split('\n'), candidate => candidate.Contains(address, StringComparison.Ordinal));
        return line.Trim().TrimStart('#').Trim();
    }

    [GeneratedRegex(@"\[Migration\(""(?<id>[0-9]{14}_[A-Za-z0-9]+)""\)\]")]
    private static partial Regex MigrationId();
}
