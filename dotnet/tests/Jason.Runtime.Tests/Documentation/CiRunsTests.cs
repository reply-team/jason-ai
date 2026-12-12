using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using YamlDotNet.RepresentationModel;
using static Jason.Runtime.Tests.Documentation.Workflows;

namespace Jason.Runtime.Tests.Documentation;

/// <summary>
/// Which of CI's checks run on which push, decided by the branch a change lands on, and which report as skipped by rule. A
/// draft pull request's pushes run the Linux set, and so does a pull request into a release branch once it is ready, which
/// is all a release branch's ruleset requires. The release's pull request, from a release branch into <c>main</c>, runs
/// every check, macOS included, once it is ready; a push to it that changes nothing but documentation since the tree its
/// last run of every check tested runs the Linux set. The version pull request — one into <c>main</c>, not from a release
/// branch, that changes the version prefix's line and the pins the version guards hold to it and nothing else — runs
/// linux-x64 alone, testing the critical tier under the leg's own name. A ready pull request into <c>main</c> that changes
/// pages alone — Markdown that no release packs, outside <c>dotnet/</c>, <c>.github/</c> and <c>plugins/</c>, a plain file
/// before and after — runs the pages set: linux-x64 testing the tests that read a page, with no package, and the desktop's
/// page tests. Any other pull request into <c>main</c> runs the Linux set. All four report every other check
/// <c>main</c>'s ruleset requires as skipped by rule, under its own name. Every ready pull request's run but the pages
/// set's, and a push to <c>main</c> that runs every check, keeps a record named by the tree it tested, of the set it ran
/// and the ref it ran on. A push to <c>main</c> or to a release branch whose tree a run that
/// passed recorded, on any ref, runs the version alone, and <c>main</c> passes over the record of a pull request into a
/// release branch; a push to <c>main</c> with no such record whose one commit changes documentation alone against its
/// parent runs the version alone as well. Any other push to <c>main</c> runs every check, and any other push to a release
/// branch the Linux set. A run started by hand runs every check, and nothing runs nightly. A draft's push, a pull request
/// into a release branch and the version pull request test the critical tier, and on linux-x64 the pages beside it where the change names a path under docs/, the pages set the tests that carry the
/// Pages trait; every other run tests the whole suite, which runs once per release on the release's pull request. A hotfix's pull request — one into <c>main</c> from a
/// branch <c>hotfix/&lt;name&gt;</c> of this repository — is refused, draft or ready, when it changes what a hotfix may not
/// change; once it is ready it builds every platform and tests the critical tier on each, and <c>main</c> passes its
/// record over. Read out of ci.yml, and the steps that decide are run rather than read, so what these facts hold is what a
/// runner does.
/// </summary>
public class CiRunsTests
{
    private static readonly string[] Ci = [".github", "workflows", "ci.yml"];
    private static readonly string[] Release = [".github", "workflows", "release.yml"];
    private static readonly string[] Action = [".github", "actions", "package", "action.yml"];

    /// <summary>The condition a job carries when only a run of every check needs it.</summary>
    private const string Full = "needs.version.outputs.full == 'true'";

    /// <summary>The condition the platform legs carry: every set that builds anything needs them.</summary>
    private const string Build = "needs.version.outputs.build == 'true'";

    /// <summary>The condition a job carries when the Linux set needs it, as every set that builds anything but the version pull request's does.</summary>
    private const string Linux = "needs.version.outputs.linux == 'true'";

    /// <summary>The condition a step carries when it needs the macOS archive, which only a run that builds macOS has.</summary>
    private const string Macos = "needs.version.outputs.macos == 'true'";

    /// <summary>The condition of the job that packages each platform: every set that builds anything but the pages set.</summary>
    private const string Package = "needs.version.outputs.package == 'true'";

    /// <summary>The condition of the desktop's job: every set that runs the Linux set's other jobs, and the pages set.</summary>
    private const string Desktop = "needs.version.outputs.desktop == 'true'";

    /// <summary>The condition a step carries when only a run of the whole suite needs it.</summary>
    private const string Whole = "needs.version.outputs.whole == 'true'";

    /// <summary>The condition a step carries when only the pages set runs it, and when the pages set alone leaves it out.</summary>
    private const string OnPages = "needs.version.outputs.pages == 'true'";

    private const string NotOnPages = "needs.version.outputs.pages != 'true'";

    /// <summary>The set a ready pull request into <c>main</c> that changes pages alone runs.</summary>
    private const string PagesSet = "pages";

    /// <summary>What a test step of ci.yml adds to the script that runs the tests to test the pages group alone.</summary>
    private const string PagesSwitch = "-Pages";

    /// <summary>The condition of the job that reports the checks a rule skipped.</summary>
    private const string Skipping = "needs.version.outputs.skipping == 'true'";

    /// <summary>The job that reports a check a rule skipped, as a success under that check's own name.</summary>
    private const string StandIn = "skipped-by-rule";

    /// <summary>What the release workflow's test step adds to the whole suite's command to test the critical tier alone.</summary>
    private const string TierFilter = "-- --filter-trait \"Category=Critical\"";

    /// <summary>What a test step of ci.yml adds to the script that runs the tests to test the critical tier alone.</summary>
    private const string TierSwitch = "-Critical";

    /// <summary>
    /// What the tier's step hands the script after the tier's switch: the pages beside the tier, where the part's leg is told
    /// so, as the leg's <c>with_pages</c> word.
    /// </summary>
    private const string PagesBesideSwitch = "-Pages:($env:WITH_PAGES -ceq 'true')";

    /// <summary>What the whole suite's step hands the script for the file it writes what the part ran to.</summary>
    private const string RanSwitch = " -Ran (Join-Path $env:RUNNER_TEMP 'tests-ran' 'ran.json')";

    /// <summary>The script every test step of ci.yml runs the tests through.</summary>
    private static readonly string[] TestScript = [".github", "scripts", "Invoke-Tests.ps1"];

    /// <summary>The job whose legs test the suite, each a part of a platform's tests.</summary>
    private const string Testing = "tests";

    /// <summary>The job whose legs build and package each platform.</summary>
    private const string Packaging = "build-test-publish";

    /// <summary>The job whose legs report each platform's check under the name the rulesets require.</summary>
    private const string Platform = "platform";

    /// <summary>The condition of the job that reports a platform's check: it runs whatever its parts ended as.</summary>
    private const string Always = "always() && " + Build;

    /// <summary>What the linux-x64 leg is called when a draft's push tests the critical tier alone: not a name any ruleset requires.</summary>
    private const string TierLeg = "linux-x64 (critical tier)";

    /// <summary>The set the version pull request runs once it is ready.</summary>
    private const string VersionOnly = "version-only";

    /// <summary>
    /// Twelve of the thirteen checks the main branch's ruleset requires before a merge. The thirteenth, install.sh on
    /// macos, is named beside them by the rows that expect it, where a run reports it.
    /// </summary>
    private static readonly string[] Required =
    [
        "The version this tree carries",
        "The suite under a release's version",
        "win-x64",
        "linux-x64",
        "osx-arm64",
        "jason.exe on a Windows older than 24H2",
        "an update on win-x64",
        "an update on linux-x64",
        "install.sh on ubuntu",
        "install.ps1 on windows",
        "The UI on ubuntu",
        "The desktop on ubuntu",
    ];

    /// <summary>What the Linux set runs: a draft's push, and all a release branch's ruleset requires.</summary>
    private static readonly string[] TheLinuxSet =
    [
        "The version this tree carries", "linux-x64", "install.sh on ubuntu", "an update on linux-x64", "The UI on ubuntu",
        "The desktop on ubuntu",
    ];

    /// <summary>The commit, the tree and the pull request a run is about. Made up.</summary>
    private const string Sha = "c0ffee00000000000000000000000000000000a1";

    private const string AnotherSha = "c0ffee00000000000000000000000000000000b2";

    private const string Tree = "7ee0000000000000000000000000000000000a01";

    private const string AnotherTree = "7ee0000000000000000000000000000000000b02";

    private const string PullRequest = "7";

    private const int PullRequestNumber = 7;

    /// <summary>A release branch, and the branch any other pull request comes from. Made up.</summary>
    private const string ReleaseBranch = "release/0.15";

    private const string FeatureBranch = "feature/the-change";

    /// <summary>A hotfix's branch. Made up.</summary>
    private const string HotfixBranch = "hotfix/the-fix";

    /// <summary>The set a hotfix's pull request runs once it is ready.</summary>
    private const string Hotfix = "hotfix";

    /// <summary>What the hotfix set runs: every platform, testing the critical tier, and the Linux set's other jobs.</summary>
    private static readonly string[] TheHotfixSet =
    [
        "The version this tree carries", "linux-x64", "win-x64", "osx-arm64", "install.sh on ubuntu", "an update on linux-x64",
        "The UI on ubuntu", "The desktop on ubuntu",
    ];

    /// <summary>The repository the runs of these facts belong to, and a fork of it. Made up.</summary>
    private const string ThisRepository = "acme/jason";

    private const string AFork = "someone/jason";

    /// <summary>What the step says of a run whose head repository the API no longer names, as for a fork deleted after its run.</summary>
    private const string Gone = "a repository that is gone";

    /// <summary>A tree as <c>git ls-tree -r</c> lists it: what the last ready run tested. Made up.</summary>
    private static readonly string[] Tested =
    [
        "100644 blob 1111111111111111111111111111111111111111\tREADME.md",
        "100644 blob 2222222222222222222222222222222222222222\tdocs/plugins.md",
        "100644 blob 3333333333333333333333333333333333333333\tdotnet/src/Jason.App/Program.cs",
        "100755 blob 4444444444444444444444444444444444444444\tinstall/install.sh",
    ];

    /// <summary>The file that carries the version prefix, the first of the version pull request's paths.</summary>
    private const string VersionProps = "dotnet/Directory.Build.props";

    /// <summary>The four files whose pins of the version the version guards hold to the prefix.</summary>
    private static readonly string[] Pins = ["skills/runtime/README.md", "docs/INSTALL.md", "install/install.sh", "install/install.ps1"];

    /// <summary>
    /// The tree a version pull request's base holds, as <c>git ls-tree -r</c> lists it, but for the props file, whose entry
    /// names the object a test writes for it. Made up.
    /// </summary>
    private static readonly string[] AtTheBase =
    [
        .. Tested,
        "100644 blob 6666666666666666666666666666666666666666\tinstall/install.ps1",
        "100644 blob 7777777777777777777777777777777777777777\tdocs/INSTALL.md",
        "100644 blob 8888888888888888888888888888888888888888\tskills/runtime/README.md",
    ];

    /// <summary>The props file as the base holds it, a line a list. Made up.</summary>
    private static readonly string[] PropsLines =
    [
        "<Project>",
        "  <PropertyGroup>",
        "    <Deterministic>true</Deterministic>",
        "    <VersionPrefix>0.15.0</VersionPrefix>",
        "    <VersionSuffix Condition=\"'$(VersionSuffix)' == ''\">dev</VersionSuffix>",
        "  </PropertyGroup>",
        "</Project>",
    ];

    /// <summary>The props file as the base holds it, and as the version pull request leaves it: its prefix moved, and nothing else.</summary>
    private static readonly string PropsAtTheBase = Props();

    private static readonly string PropsMoved = Props(("0.15.0", "0.16.0"));

    /// <summary>
    /// A run as the deciding step is told about it: the event, what the step before it found — the tree an earlier ready run
    /// tested (none when nothing was found) and the set that run named in its record (none when the record names none, as one
    /// kept before records named their set does) — this run's own listing, the branch the change lands on and, for a pull
    /// request, the branch it comes from, the repository its head is in, the listing of its base and the props file's text
    /// on both sides.
    /// </summary>
    private sealed record Run(
        string Event, string Action = "", string Draft = "", string? TestedTree = null, string[]? Listing = null, string Target = "main", string Branch = FeatureBranch,
        string? TestedSet = null, string[]? Base = null, (string Before, string After)? Props = null, string HeadRepository = ThisRepository);

    /// <summary>A hotfix's pull request into <c>main</c>, from this repository, that changes <paramref name="paths"/> against its base, which it lists.</summary>
    private static Run AHotfix(string action = "ready_for_review", string draft = "false", string target = "main", string headRepository = ThisRepository, params string[] paths) =>
        new("pull_request", action, draft, Listing: ChangedAll(paths.Length > 0 ? paths : ["dotnet/src/Jason.App/Program.cs"]), Target: target, Branch: HotfixBranch, Base: Tested, HeadRepository: headRepository);

    /// <summary>A pull request into <c>main</c>, ready unless told otherwise, that changes <c>README.md</c> alone against its base, which it lists.</summary>
    private static Run APagesChange(string action = "ready_for_review", string draft = "false") =>
        new("pull_request", action, draft, Listing: Changed("README.md"), Base: Tested);

    /// <summary>A ready pull request into <c>main</c> that moves the version: its base, the four pins moved, and the props file's prefix line alone.</summary>
    private static Run TheVersionPullRequest(string action = "ready_for_review", string draft = "false") =>
        new("pull_request", action, draft, Listing: PinsMoved(), Base: AtTheBase, Props: (PropsAtTheBase, PropsMoved));

    /// <summary>Every kind of run, and the set it takes.</summary>
    private static readonly Dictionary<string, (Run Run, string Set)> Kinds = new(StringComparer.Ordinal)
    {
        ["a draft's push"] = (new Run("pull_request", "synchronize", "true", Target: ReleaseBranch), "linux"),
        ["a draft's push into main"] = (new Run("pull_request", "synchronize", "true"), "linux"),
        ["a push to the release's pull request while it is a draft"] = (new Run("pull_request", "synchronize", "true", Branch: ReleaseBranch), "linux"),
        ["marking a pull request into a release branch ready"] = (new Run("pull_request", "ready_for_review", "false", Target: ReleaseBranch), "linux"),
        ["a push after ready into a release branch"] = (new Run("pull_request", "synchronize", "false", AnotherTree, Changed("dotnet/src/Jason.App/Program.cs"), Target: ReleaseBranch), "linux"),
        ["marking a pull request into another pull request's branch ready"] = (new Run("pull_request", "ready_for_review", "false", Target: "feature/the-first"), "linux"),
        ["marking the release's pull request ready"] = (new Run("pull_request", "ready_for_review", "false", Branch: ReleaseBranch), "everything"),
        ["opening the release's pull request ready"] = (new Run("pull_request", "opened", "false", Branch: ReleaseBranch), "everything"),
        ["reopening the release's pull request"] = (new Run("pull_request", "reopened", "false", Branch: ReleaseBranch), "everything"),
        ["a push to the release's pull request that changes code"] = (new Run("pull_request", "synchronize", "false", AnotherTree, Changed("dotnet/src/Jason.App/Program.cs"), Branch: ReleaseBranch), "everything"),
        ["a push to the release's pull request that changes documentation only"] = (new Run("pull_request", "synchronize", "false", AnotherTree, Changed("docs/plugins.md"), Branch: ReleaseBranch), "documentation"),
        ["a push to the release's pull request that changes nothing"] = (new Run("pull_request", "synchronize", "false", Tree, Branch: ReleaseBranch), "documentation"),
        ["a push to the release's pull request with no record found"] = (new Run("pull_request", "synchronize", "false", Branch: ReleaseBranch), "everything"),
        ["marking another pull request into main ready"] = (new Run("pull_request", "ready_for_review", "false"), "not-the-release"),
        ["a push after ready to another pull request into main"] = (new Run("pull_request", "synchronize", "false", AnotherTree, Changed("dotnet/src/Jason.App/Program.cs")), "not-the-release"),
        ["marking a pull request into main that changes pages alone ready"] = (APagesChange(), PagesSet),
        ["opening a pull request into main that changes pages alone ready"] = (APagesChange("opened"), PagesSet),
        ["a push after ready to a pull request into main that changes pages alone"] = (APagesChange("synchronize"), PagesSet),
        ["marking a fork's pull request into main that changes pages alone ready"] = (APagesChange() with { HeadRepository = AFork }, PagesSet),
        ["a push to a pull request into main that changes pages alone while it is a draft"] = (APagesChange("synchronize", "true"), "linux"),
        ["marking a pull request into a release branch that changes pages alone ready"] = (APagesChange() with { Target = ReleaseBranch }, "linux"),
        ["marking a hotfix's pull request into main that changes pages alone ready"] = (AHotfix(paths: "README.md"), Hotfix),
        ["marking the release's pull request that changes pages alone ready"] = (APagesChange() with { Branch = ReleaseBranch }, "everything"),
        ["marking the version pull request ready"] = (TheVersionPullRequest(), VersionOnly),
        ["a push after ready to the version pull request"] = (TheVersionPullRequest("synchronize"), VersionOnly),
        ["a push to the version pull request while it is a draft"] = (TheVersionPullRequest("synchronize", "true"), "linux"),
        ["marking a hotfix's pull request into main ready"] = (AHotfix(), Hotfix),
        ["opening a hotfix's pull request into main ready"] = (AHotfix("opened"), Hotfix),
        ["a push after ready to a hotfix's pull request into main"] = (AHotfix("synchronize"), Hotfix),
        ["a push to a hotfix's pull request into main while it is a draft"] = (AHotfix("synchronize", "true"), "linux"),
        ["marking a pull request from a hotfix's branch into a release branch ready"] = (AHotfix(target: ReleaseBranch), "linux"),
        ["marking a fork's pull request from a branch named as a hotfix's ready"] = (AHotfix(headRepository: AFork), "not-the-release"),
        ["reopening a hotfix's pull request into main"] = (AHotfix("reopened"), Hotfix),
        ["marking a pull request into main from Hotfix/<name> ready"] = (AHotfix() with { Branch = "Hotfix/the-fix" }, "not-the-release"),
        ["marking a pull request into main from a branch named hotfix ready"] = (AHotfix() with { Branch = "hotfix" }, "not-the-release"),
        ["marking a pull request into main from release/hotfix/<name> ready"] = (AHotfix() with { Branch = "release/hotfix/the-fix" }, "everything"),
        ["marking a pull request into main from <name>/hotfix/<name> ready"] = (AHotfix() with { Branch = "feature/hotfix/the-fix" }, "not-the-release"),
        ["a run started by hand on a hotfix's branch"] = (new Run("workflow_dispatch", Target: HotfixBranch), "everything"),
        ["a push to a release branch of the tree a hotfix tested"] = (new Run("push", TestedTree: Tree, TestedSet: Hotfix, Target: ReleaseBranch), "none"),
        ["a push to main"] = (new Run("push", TestedTree: AnotherTree), "everything"),
        ["a push to main of a tree a run that passed recorded"] = (new Run("push", TestedTree: Tree), "tested"),
        ["a push to main of the tree another pull request into main tested when it was ready"] = (new Run("push", TestedTree: Tree, TestedSet: "not-the-release"), "tested"),
        ["a push to main of a tree other than the one another pull request into main tested"] = (new Run("push", TestedTree: AnotherTree, TestedSet: "not-the-release"), "everything"),
        ["a push to main with no record found and no parent listed"] = (new Run("push"), "everything"),
        ["a push to main with no record found whose one commit changes documentation alone"] = (new Run("push", Listing: Changed("docs/plugins.md"), Base: Tested), "tested"),
        ["a push to main with no record found whose one commit changes code"] = (new Run("push", Listing: Changed("dotnet/src/Jason.App/Program.cs"), Base: Tested), "everything"),
        ["a push to a release branch"] = (new Run("push", TestedTree: AnotherTree, Target: ReleaseBranch), "linux"),
        ["a push to a release branch of a tree a run that passed recorded"] = (new Run("push", TestedTree: Tree, Target: ReleaseBranch), "none"),
        ["a push to a release branch with no record found"] = (new Run("push", Target: ReleaseBranch), "linux"),
        ["a run started by hand"] = (new Run("workflow_dispatch"), "everything"),
    };

    /// <summary>What each set runs, and what it reports as skipped by rule.</summary>
    private static readonly Dictionary<string, (string[] Ran, string[] SkippedByRule)> Sets = new(StringComparer.Ordinal)
    {
        ["linux"] = (TheLinuxSet, []),
        ["documentation"] = (TheLinuxSet, ["win-x64", "osx-arm64", "an update on win-x64"]),
        ["not-the-release"] = (TheLinuxSet, ["win-x64", "osx-arm64", "an update on win-x64"]),
        [VersionOnly] = (["The version this tree carries", "linux-x64"], ["win-x64", "osx-arm64", "an update on linux-x64", "an update on win-x64"]),
        [PagesSet] = (["The version this tree carries", "linux-x64", "The desktop on ubuntu"], ["win-x64", "osx-arm64", "an update on linux-x64", "an update on win-x64"]),
        [Hotfix] = (TheHotfixSet, ["an update on win-x64"]),
        ["tested"] = (["The version this tree carries"], ["linux-x64", "win-x64", "osx-arm64", "an update on linux-x64", "an update on win-x64"]),
        ["everything"] = ([.. Required, "install.sh on macos"], []),
        ["none"] = (["The version this tree carries"], []),
    };

    public static TheoryData<string> KindsOfRun() => [.. Kinds.Keys];

    // Critical: the pipeline reports what the ruleset waits for.
    public static TheoryData<string> CriticalKindsOfRun() =>
        CriticalRows.Mark(KindsOfRun(), Family.B7, data => data is ["a draft's push"]);

    /// <summary>
    /// A pull request runs CI when it is opened, pushed to, reopened, and when it is marked ready for review; <c>main</c> and
    /// every release branch run it on every push, and somebody may start it by hand. Nothing runs it on a schedule.
    /// </summary>
    [Fact]
    public void Ci_runs_on_a_pull_request_on_pushes_to_main_and_to_a_release_branch_and_by_hand()
    {
        var on = Mapping(Parse(Read(Ci)), "on");

        var types = Assert.IsType<YamlSequenceNode>(Node(Mapping(on, "pull_request"), "types"));
        Assert.Equal(["opened", "synchronize", "reopened", "ready_for_review"], types.Children.Select(type => type.ToString()));

        var branches = Assert.IsType<YamlSequenceNode>(Node(Mapping(on, "push"), "branches"));
        Assert.Equal(["main", "release/**"], branches.Children.Select(branch => branch.ToString()));

        Assert.False(on.Children.ContainsKey(new YamlScalarNode("schedule")), "CI still runs on a schedule");

        Assert.True(on.Children.ContainsKey(new YamlScalarNode("workflow_dispatch")), "CI cannot be started by hand");
    }

    /// <summary>
    /// A run cancels the run of the same kind on the same ref, and no other: a run started by hand on <c>main</c> must not
    /// cancel the run a merge started, nor be cancelled by it.
    /// </summary>
    [Fact]
    public void A_run_cancels_only_a_run_of_its_own_kind_on_its_own_ref()
    {
        var concurrency = Mapping(Parse(Read(Ci)), "concurrency");
        Assert.Equal("ci-${{ github.event_name }}-${{ github.ref }}", Scalar(concurrency, "group"));
        Assert.Equal("true", Scalar(concurrency, "cancel-in-progress"));
    }

    /// <summary>
    /// The version job, which every other job needs, decides once, and hands on a word for each kind of job, the legs each
    /// matrix runs and the checks reported as skipped by rule. It may read runs and their artifacts, which is what deciding
    /// reads, and nothing more: a tested tree is found by its id, not through the pull request a commit merged.
    /// </summary>
    [Fact]
    public void The_version_job_hands_on_what_it_decided_and_may_read_what_deciding_reads()
    {
        var version = Mapping(Jobs(), "version");

        var outputs = Mapping(version, "outputs");
        foreach (var output in new[] { "full", "build", "linux", "macos", "tier", "pages", "whole", "package", "desktop", "platforms", "tests", "updates", "rids", "skipping", "skipped" })
        {
            Assert.Equal($"${{{{ steps.legs.outputs.{output} }}}}", Scalar(outputs, output));
        }

        var permissions = Mapping(version, "permissions");
        Assert.Equal(
            ["actions=read", "contents=read"],
            permissions.Children.Select(pair => $"{pair.Key}={pair.Value}").Order(StringComparer.Ordinal));
        Assert.Equal("read", Scalar(Mapping(Parse(Read(Ci)), "permissions"), "contents"));
    }

    /// <summary>
    /// Every job declares what its token may do, and holds only what its steps use; the workflow's own default stays
    /// <c>contents: read</c>. A job that checks the repository out reads its contents, the job that hands the token to a
    /// step asks the API about runs and their artifacts, and a job that does neither holds nothing. No job writes with
    /// its token: an artifact is uploaded and downloaded within its own run without one.
    /// </summary>
    [Fact]
    public void Every_job_declares_the_permissions_its_steps_use_and_none_writes()
    {
        Assert.Equal(["contents=read"], Grants(Mapping(Parse(Read(Ci)), "permissions")));

        foreach (var (key, node) in Jobs().Children)
        {
            var job = (YamlMappingNode)node;
            var declared = Node(job, "permissions") as YamlMappingNode;
            Assert.True(declared is not null, $"the job {key} does not declare its permissions, and so holds the workflow's default");

            var checksOut = Steps(job).Any(step => Scalar(step, "uses")?.StartsWith("actions/checkout@", StringComparison.Ordinal) == true);
            var handsOnTheToken = job.AllNodes.OfType<YamlScalarNode>().Any(scalar => scalar.Value?.Contains("github.token", StringComparison.Ordinal) == true);
            List<string> uses = [.. checksOut ? ["contents=read"] : Array.Empty<string>(), .. handsOnTheToken ? ["actions=read"] : Array.Empty<string>()];

            Assert.True(
                uses.Order(StringComparer.Ordinal).SequenceEqual(Grants(declared!)),
                $"the job {key} declares {string.Join(", ", Grants(declared!))} where its steps use {string.Join(", ", uses.Order(StringComparer.Ordinal))}");
        }
    }

    /// <summary>The steps that decide are told the event, and what the steps before them found, by these names.</summary>
    [Fact]
    public void The_steps_that_decide_are_told_the_event_and_what_was_found()
    {
        var listing = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["EVENT"] = "${{ github.event_name }}",
            ["TARGET"] = "${{ github.base_ref || github.ref_name }}",
            ["BEFORE"] = "${{ github.event.before }}",
        };
        Assert.Equal(listing.OrderBy(pair => pair.Key, StringComparer.Ordinal), Variables(Mapping(Step("tree"), "env")).OrderBy(pair => pair.Key, StringComparer.Ordinal));

        var looking = Mapping(Step("earlier"), "env");
        var said = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["GH_TOKEN"] = "${{ github.token }}",
            ["REPOSITORY"] = "${{ github.repository }}",
            ["EVENT"] = "${{ github.event_name }}",
            ["ACTION"] = "${{ github.event.action }}",
            ["DRAFT"] = "${{ github.event.pull_request.draft }}",
            ["PULL_REQUEST"] = "${{ github.event.pull_request.number }}",
            ["BRANCH"] = "${{ github.head_ref }}",
            ["TARGET"] = "${{ github.base_ref || github.ref_name }}",
            ["TREE"] = "${{ steps.tree.outputs.tree }}",
        };
        Assert.Equal(said.OrderBy(pair => pair.Key, StringComparer.Ordinal), Variables(looking).OrderBy(pair => pair.Key, StringComparer.Ordinal));

        var deciding = Mapping(Step("legs"), "env");
        var told = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["EVENT"] = "${{ github.event_name }}",
            ["ACTION"] = "${{ github.event.action }}",
            ["DRAFT"] = "${{ github.event.pull_request.draft }}",
            ["PULL_REQUEST"] = "${{ github.event.pull_request.number }}",
            ["SHA"] = "${{ github.sha }}",
            ["REF"] = "${{ github.ref }}",
            ["BRANCH"] = "${{ github.head_ref }}",
            ["TARGET"] = "${{ github.base_ref || github.ref_name }}",
            ["TREE"] = "${{ steps.tree.outputs.tree }}",
            ["LISTING"] = "${{ steps.tree.outputs.listing }}",
            ["BASE"] = "${{ steps.tree.outputs.base }}",
            ["RECORD"] = "${{ steps.earlier.outputs.record }}",
            ["FOUND"] = "${{ steps.earlier.outputs.found }}",
            ["REPOSITORY"] = "${{ github.repository }}",
            ["HEAD_REPOSITORY"] = "${{ github.event.pull_request.head.repo.full_name }}",
        };
        Assert.Equal(
            told.OrderBy(pair => pair.Key, StringComparer.Ordinal),
            Variables(deciding).Where(pair => pair.Key is not ("PLATFORMS" or "UPDATES" or "PARTS" or "OUTSIDE_A_HOTFIX")).OrderBy(pair => pair.Key, StringComparer.Ordinal));

        // In the order a runner needs them: the SDK the version is read with, the version, the tree, then what an earlier
        // run tested, then the decision.
        var ids = Steps(Mapping(Jobs(), "version")).Select(step => Scalar(step, "id")).OfType<string>().ToList();
        Assert.Equal(["dotnet", "version", "tree", "earlier", "legs"], ids);
    }

    /// <summary>
    /// The tree this run tests, as the step names it: <c>git rev-parse HEAD^{tree}</c> of the checkout — a pull request's
    /// merge with its base, which is the tree a squash of it puts on <c>main</c> — and the listing a later run compares with.
    /// Run in a repository of this test's own.
    /// </summary>
    [Fact]
    public void The_tree_step_names_the_checkout_s_tree_and_lists_it()
    {
        using var tree = new TempTree();
        var repository = Path.Combine(tree.Root, "repository");
        Directory.CreateDirectory(Path.Combine(repository, "docs"));
        Git(repository, "init", "--quiet");
        File.WriteAllText(Path.Combine(repository, "README.md"), "# Jason\n");
        File.WriteAllText(Path.Combine(repository, "docs", "plugins.md"), "# Plugins\n");
        Git(repository, "add", "-A");
        Git(repository, "commit", "--quiet", "-m", "A tree");

        var step = Step("tree");
        var script = Path.Combine(tree.Root, "tree.ps1");
        File.WriteAllText(script, Scalar(step, "run"));
        var output = Path.Combine(tree.Root, "output");
        File.WriteAllText(output, string.Empty);
        var ran = Pwsh(
            new Dictionary<string, string> { ["GITHUB_OUTPUT"] = output, ["RUNNER_TEMP"] = tree.Root, ["GIT_CONFIG_NOSYSTEM"] = "1" },
            "-Command",
            $"$ErrorActionPreference = 'Stop'; Set-Location -LiteralPath '{repository}'; & '{script}'");
        Assert.True(ran.Exit == 0, ran.Stderr);

        var said = Outputs(output);
        Assert.Equal(Git(repository, "rev-parse", "HEAD^{tree}").Trim(), said["tree"]);
        Assert.Equal(
            Git(repository, "ls-tree", "-r", "--full-tree", "HEAD").Split('\n', StringSplitOptions.RemoveEmptyEntries),
            File.ReadAllLines(said["listing"]));
    }

    /// <summary>
    /// The tree step lists the base a change is read against: for a pull request, the first parent of the merge the checkout
    /// is, which is the base branch's head; for a push to <c>main</c> of one commit, that commit's parent, which is where
    /// <c>main</c> was before the push. A push of a merge, of a commit with no parent, of more than one commit, and a push to
    /// a release branch list none. The checkout is two commits deep, which holds both parents of a merge. Run in a repository
    /// of this test's own: a base, a branch, the base moving on, the merge, and one commit after it.
    /// </summary>
    [Theory]
    [InlineData("pull_request", "main", "the merge", "", "the base moved on")]
    [InlineData("push", "main", "the merge", "the base moved on", null)]
    [InlineData("push", "main", "the commit after the merge", "the merge", "the merge")]
    [InlineData("push", "main", "the commit after the merge", "the base moved on", null)]
    [InlineData("push", "main", "the base", "", null)]
    [InlineData("push", ReleaseBranch, "the commit after the merge", "the merge", null)]
    public void The_tree_step_lists_the_base_a_change_is_read_against(string @event, string target, string head, string before, string? listed)
    {
        var checkout = Assert.Single(Steps(Mapping(Jobs(), "version")), step => Scalar(step, "uses")?.StartsWith("actions/checkout@", StringComparison.Ordinal) == true);
        Assert.Equal("2", Scalar(Mapping(checkout, "with"), "fetch-depth"));

        using var tree = new TempTree();
        var repository = Path.Combine(tree.Root, "repository");
        Directory.CreateDirectory(Path.Combine(repository, "docs"));
        Git(repository, "init", "--quiet");
        var commits = new Dictionary<string, string>(StringComparer.Ordinal);
        string Commit(string message)
        {
            Git(repository, "add", "-A");
            Git(repository, "commit", "--quiet", "-m", message);
            return commits[message] = Git(repository, "rev-parse", "HEAD").Trim();
        }

        File.WriteAllText(Path.Combine(repository, "README.md"), "# Jason\n");
        Commit("the base");
        Git(repository, "checkout", "--quiet", "-b", "feature/the-change");
        File.WriteAllText(Path.Combine(repository, "docs", "plugins.md"), "# Plugins\n");
        Commit("the change");
        Git(repository, "checkout", "--quiet", "main");
        Directory.CreateDirectory(Path.Combine(repository, "docs"));
        File.WriteAllText(Path.Combine(repository, "docs", "INSTALL.md"), "# Install\n");
        Commit("the base moved on");
        Git(repository, "merge", "--quiet", "--no-ff", "-m", "the merge", "feature/the-change");
        commits["the merge"] = Git(repository, "rev-parse", "HEAD").Trim();
        File.WriteAllText(Path.Combine(repository, "README.md"), "# Jason, once more\n");
        Commit("the commit after the merge");
        Git(repository, "checkout", "--quiet", "--detach", commits[head]);

        var step = Step("tree");
        var script = Path.Combine(tree.Root, "tree.ps1");
        File.WriteAllText(script, Scalar(step, "run"));
        var output = Path.Combine(tree.Root, "output");
        File.WriteAllText(output, string.Empty);
        var ran = Pwsh(
            new Dictionary<string, string>
            {
                ["EVENT"] = @event,
                ["TARGET"] = target,
                ["BEFORE"] = before.Length > 0 ? commits[before] : string.Empty,
                ["GITHUB_OUTPUT"] = output,
                ["RUNNER_TEMP"] = tree.Root,
                ["GIT_CONFIG_NOSYSTEM"] = "1",
            },
            "-Command",
            $"$ErrorActionPreference = 'Stop'; Set-Location -LiteralPath '{repository}'; & '{script}'");
        Assert.True(ran.Exit == 0, ran.Stderr);

        var said = Outputs(output);
        if (listed is not null)
        {
            Assert.Equal(
                Git(repository, "ls-tree", "-r", "--full-tree", commits[listed]).Split('\n', StringSplitOptions.RemoveEmptyEntries),
                File.ReadAllLines(said["base"]));
        }
        else
        {
            Assert.True(said["base"].Length == 0, $"a {@event} to {target} of {head}, main having been at {before}, listed a base: {ran.Stdout}");
        }
    }

    /// <summary>
    /// Each kind of run takes its set: what its jobs run, and what the job standing in reports as skipped by rule. On every
    /// run a merge into <c>main</c> or <c>main</c> itself relies on — all but a draft's push and a run into or on a release
    /// branch, whose ruleset requires the Linux set alone — every check <c>main</c>'s ruleset requires reports: by running, by a condition that skips it, which reports success, or by the stand-in. A
    /// matrix row that is absent never reports at all, and a matrix job a condition skips reports no leg's name. No check
    /// reports twice.
    /// </summary>
    [Theory]
    [MemberData(nameof(CriticalKindsOfRun))]
    public void Each_kind_of_run_runs_its_set_and_reports_every_check_a_merge_waits_for(string kind)
    {
        var (run, set) = Kinds[kind];
        var decided = Decide(run);
        Assert.True(decided.Outputs["set"] == set, $"{kind} took the set '{decided.Outputs["set"]}', not '{set}': {decided.Summary}");

        var (ran, byRule, byCondition) = Report(decided.Outputs);
        var (expectedRan, expectedByRule) = Sets[set];
        if (Kinds[kind].Run is { Event: "pull_request", Draft: "true" })
        {
            // A draft's leg tests the critical tier alone, and says so in its name.
            expectedRan = [.. expectedRan.Select(name => name == "linux-x64" ? TierLeg : name)];
        }

        Assert.Equal(expectedRan.Order(StringComparer.Ordinal), ran.Order(StringComparer.Ordinal));
        Assert.Equal(expectedByRule.Order(StringComparer.Ordinal), byRule.Order(StringComparer.Ordinal));

        var reported = ran.Concat(byRule).Concat(byCondition).ToList();
        var twice = reported.GroupBy(name => name, StringComparer.Ordinal).Where(group => group.Count() > 1).Select(group => group.Key).ToList();
        Assert.True(twice.Count == 0, $"{kind} reports {string.Join(", ", twice)} twice");

        if (set is not ("linux" or "none"))
        {
            var missing = Required.Except(reported, StringComparer.Ordinal).ToList();
            Assert.True(missing.Count == 0, $"{kind} never reports {string.Join(", ", missing)}, and the ruleset waits for it");
        }

        // A check reported as skipped says why, in the stand-in's own log.
        Assert.All(Legs(decided.Outputs["skipped"]), leg => Assert.False(string.IsNullOrWhiteSpace(leg["why"]), $"{leg["check"]} is skipped without a reason"));
    }

    /// <summary>
    /// The deciding step's words for each set — the jobs only a run of every check needs, the platform legs, the Linux set's
    /// other jobs, the steps that need the macOS archive, the pages set, the steps only the whole suite needs, the packages
    /// and the desktop's job — and the legs each matrix runs: every platform when every check runs, Linux alone on the Linux
    /// set, on the version pull request and on the pages set, neither of which runs an update, every platform on a hotfix's
    /// pull request, with the update on linux-x64 alone, none where the tree was tested already. And it says which case it took and why, in the run's summary.
    /// </summary>
    [Theory]
    [MemberData(nameof(KindsOfRun))]
    public void The_deciding_step_hands_on_its_words_and_the_legs_each_matrix_runs(string kind)
    {
        var (run, set) = Kinds[kind];
        var decided = Decide(run);
        var said = decided.Outputs;

        Assert.Equal(set is "everything" ? "true" : "false", said["full"]);
        Assert.Equal(set is "tested" or "none" ? "false" : "true", said["build"]);
        Assert.Equal(set is "tested" or "none" or VersionOnly or PagesSet ? "false" : "true", said["linux"]);
        Assert.Equal(set is "everything" ? "true" : "false", said["macos"]);
        Assert.Equal(set is PagesSet ? "true" : "false", said["pages"]);
        Assert.Equal(set is "tested" or "none" or PagesSet ? "false" : "true", said["package"]);
        Assert.Equal(set is "tested" or "none" or VersionOnly ? "false" : "true", said["desktop"]);
        Assert.Equal(set is "tested" or "none" or PagesSet || said["tier"] == "true" ? "false" : "true", said["whole"]);
        Assert.Equal(Sets[set].SkippedByRule.Length > 0 ? "true" : "false", said["skipping"]);

        string[] platforms = set switch
        {
            "everything" or Hotfix => ["linux-x64", "win-x64", "osx-arm64"],
            "linux" or "documentation" or "not-the-release" or VersionOnly or PagesSet => ["linux-x64"],
            _ => [],
        };
        Assert.Equal(platforms, Legs(said["platforms"]).Select(leg => leg["rid"]));
        Assert.Equal(
            platforms.Where(rid => rid != "osx-arm64" && set is not (VersionOnly or PagesSet) && (set != Hotfix || rid == "linux-x64")),
            Legs(said["updates"]).Select(leg => leg["rid"]));
        Assert.Equal(string.Join(',', platforms), said["rids"]);

        // Each leg keeps the runner it is built on.
        var runners = new Dictionary<string, string> { ["linux-x64"] = "ubuntu-latest", ["win-x64"] = "windows-latest", ["osx-arm64"] = "macos-latest" };
        Assert.All(Legs(said["platforms"]).Concat(Legs(said["updates"])), leg => Assert.Equal(runners[leg["rid"]], leg["os"]));

        Assert.Contains($"**{set}**", decided.Summary, StringComparison.Ordinal);
        Assert.Contains($"set -> {set}", decided.Stdout, StringComparison.Ordinal);
    }

    /// <summary>
    /// A push to the release's pull request after ready runs the Linux set only when every path it changes since the tree its
    /// last run of every check tested is documentation: Markdown outside <c>dotnet/</c>, <c>.github/</c> and <c>plugins/</c>, a plain file before and after,
    /// and not the wiring check's page, whose step 3 line a test runs through the program. Anything else runs every check,
    /// the licence every archive carries among it.
    /// </summary>
    [Theory]
    [InlineData("docs/plugins.md", "100644", false, true)]
    [InlineData("docs/routing.md", "100644", false, true)]
    [InlineData("README.md", "100644", false, true)]
    [InlineData("skills/runtime/operating-the-installation/SKILL.md", "100644", false, true)]
    [InlineData("ui/README.md", "100644", false, true)]
    [InlineData("docs/a-new-page.md", "100644", false, true)]
    [InlineData("RELEASE-NOTES.md", "100644", false, true)]
    [InlineData("docs/plugins.md", "100644", true, true)]
    [InlineData("docs/golden-path.md", "100644", false, false)]
    [InlineData("LICENSE", "100644", false, false)]
    [InlineData("dotnet/README.md", "100644", false, false)]
    [InlineData(".github/release-notes-template.md", "100644", false, false)]
    [InlineData("plugins/reply/README.md", "100644", false, false)]
    [InlineData("docs/contracts/operations/campaign.create.json", "100644", false, false)]
    [InlineData("docs/PLUGINS.MD", "100644", false, false)]
    [InlineData("docs/plugins.md", "100755", false, false)]
    [InlineData("docs/plugins.md", "120000", false, false)]
    [InlineData("install/install.sh", "100755", false, false)]
    public void A_push_to_the_release_s_pull_request_runs_the_linux_set_only_when_every_path_it_changes_is_documentation(string path, string mode, bool removed, bool documentation)
    {
        var decided = Decide(new Run("pull_request", "synchronize", "false", AnotherTree, Changed(path, mode, removed), Branch: ReleaseBranch));

        Assert.True(
            decided.Outputs["set"] == (documentation ? "documentation" : "everything"),
            $"a push that {(removed ? "removes" : "changes")} {path} ({mode}) took the set '{decided.Outputs["set"]}': {decided.Summary}");
    }

    /// <summary>One path that is not documentation among several that are runs every check.</summary>
    [Fact]
    public void A_push_to_the_release_s_pull_request_that_changes_documentation_and_code_runs_every_check()
    {
        var listing = Changed("docs/plugins.md").Where(line => !line.EndsWith("\tdotnet/src/Jason.App/Program.cs", StringComparison.Ordinal))
            .Append("100644 blob 6666666666666666666666666666666666666666\tdotnet/src/Jason.App/Program.cs")
            .ToArray();

        var decided = Decide(new Run("pull_request", "synchronize", "false", AnotherTree, listing, Branch: ReleaseBranch));

        Assert.True(decided.Outputs["set"] == "everything", $"a push changing documentation and code took the set '{decided.Outputs["set"]}': {decided.Summary}");
        Assert.Contains("dotnet/src/Jason.App/Program.cs", decided.Summary, StringComparison.Ordinal);
    }

    /// <summary>
    /// A record that cannot be read — not JSON, no listing, a listing that is not one, no tree, a file that is not there — is
    /// doubt, and doubt skips nothing the branch requires: every check on the release's pull request and on <c>main</c>, the
    /// Linux set on a release branch. A leg is skipped only on what was found.
    /// </summary>
    [Theory]
    [InlineData("pull_request", "main", "not json")]
    [InlineData("pull_request", "main", "{\"tree\":\"7ee0000000000000000000000000000000000b02\",\"pull_request\":7}")]
    [InlineData("pull_request", "main", "{\"tree\":\"7ee0000000000000000000000000000000000b02\",\"pull_request\":7,\"listing\":[]}")]
    [InlineData("pull_request", "main", "{\"tree\":\"7ee0000000000000000000000000000000000b02\",\"pull_request\":7,\"listing\":[\"not a line of git ls-tree\"]}")]
    [InlineData("pull_request", "main", null)]
    [InlineData("push", "main", "not json")]
    [InlineData("push", "main", "{\"pull_request\":7,\"listing\":[]}")]
    [InlineData("push", "main", null)]
    [InlineData("push", ReleaseBranch, "not json")]
    [InlineData("push", ReleaseBranch, "{\"pull_request\":7,\"listing\":[]}")]
    [InlineData("push", ReleaseBranch, null)]
    public void A_record_that_cannot_be_read_skips_nothing_the_branch_requires(string @event, string target, string? record)
    {
        var run = @event == "push" ? new Run("push", Target: target) : new Run("pull_request", "synchronize", "false", Branch: ReleaseBranch);

        var decided = Decide(run, record ?? string.Empty, recordIsThere: record is not null);

        var set = target == ReleaseBranch ? "linux" : "everything";
        Assert.True(
            decided.Outputs["set"] == set,
            $"a {@event} run into {target} given the record '{record}' took the set '{decided.Outputs["set"]}', not '{set}': {decided.Summary}");
    }

    /// <summary>
    /// The version pull request once it is ready — one into <c>main</c>, not from a release branch, whose changes against its
    /// base are the props file's VersionPrefix line and the four pins the version guards hold to it, and nothing else — runs
    /// the version and linux-x64, which tests the critical tier under the name the ruleset requires: for this pull request
    /// the tier is the ready run, by rule. Every other check reports as skipped by rule. It keeps a record of the tree it
    /// tested, naming its set, and its summary names the paths it saw.
    /// </summary>
    [Theory]
    [InlineData("ready_for_review")]
    [InlineData("opened")]
    [InlineData("reopened")]
    [InlineData("synchronize")]
    public void The_version_pull_request_tests_the_critical_tier_on_linux_x64_under_the_required_name_and_keeps_a_record(string action)
    {
        var decided = Decide(TheVersionPullRequest(action));

        Assert.True(decided.Outputs["set"] == VersionOnly, $"the version pull request ({action}) took the set '{decided.Outputs["set"]}': {decided.Summary}");
        Assert.Equal("true", decided.Outputs["tier"]);
        Assert.Equal(["linux-x64"], Legs(decided.Outputs["platforms"]).Select(leg => leg["name"]));

        var (ran, byRule, _) = Report(decided.Outputs);
        Assert.Equal(["The version this tree carries", "linux-x64"], ran.Order(StringComparer.Ordinal));
        Assert.Equal(["an update on linux-x64", "an update on win-x64", "osx-arm64", "win-x64"], byRule.Order(StringComparer.Ordinal));

        Assert.Equal(VersionOnly, (string?)decided.Record?["checks"]);
        foreach (var path in Pins.Prepend(VersionProps))
        {
            Assert.Contains(path, decided.Summary, StringComparison.Ordinal);
        }
    }

    /// <summary>
    /// A ready pull request into <c>main</c> is the version pull request only when it changes exactly the version pull
    /// request's paths and, in the props file, the VersionPrefix line alone. One more path, a pin left behind, a second line
    /// of the props file, a line added there, a mode changed, or a base that could not be listed: each runs the Linux set as
    /// any other pull request into <c>main</c> does, keeps its record under that set, and says why it is not the version
    /// pull request. A pin left behind is the case the guards that hold the pins catch, and they are in the whole suite.
    /// </summary>
    [Theory]
    [InlineData("one more path", "it changes docs/a-new-page.md as well")]
    [InlineData("a pin left behind", "it leaves docs/INSTALL.md as it was")]
    [InlineData("the props file left as it was", "it leaves dotnet/Directory.Build.props as it was")]
    [InlineData("a second line of the props file", "is not the VersionPrefix line alone")]
    [InlineData("another line of the props file instead", "is not the VersionPrefix line alone")]
    [InlineData("a line added to the props file", "adds or removes a line")]
    [InlineData("the props file made executable", "is not a plain file on both sides")]
    [InlineData("a base that could not be listed", "could not be read")]
    public void A_pull_request_into_main_is_the_version_pull_request_only_when_it_moves_the_prefix_line_and_its_pins_alone(string change, string because)
    {
        var version = TheVersionPullRequest();
        var deterministic = ("<Deterministic>true<", "<Deterministic>false<");
        var run = change switch
        {
            "one more path" => version with { Listing = PinsMoved(null, "docs/a-new-page.md") },
            "a pin left behind" => version with { Listing = PinsMoved([.. Pins.Where(pin => pin != "docs/INSTALL.md")]) },
            "the props file left as it was" => version with { Props = (PropsAtTheBase, PropsAtTheBase) },
            "a second line of the props file" => version with { Props = (PropsAtTheBase, Props(("0.15.0", "0.16.0"), deterministic)) },
            "another line of the props file instead" => version with { Props = (PropsAtTheBase, Props(deterministic)) },
            "a line added to the props file" => version with { Props = (PropsAtTheBase, Props(("0.15.0", "0.16.0"), ("  </PropertyGroup>", "    <Product>Jason</Product>\n  </PropertyGroup>"))) },
            "the props file made executable" => version with
            {
                Listing = [.. PinsMoved(), $"100755 blob aaaa000000000000000000000000000000000001\t{VersionProps}"],
                Base = [.. AtTheBase, $"100644 blob aaaa000000000000000000000000000000000001\t{VersionProps}"],
                Props = null,
            },
            "a base that could not be listed" => version with { Base = null, Props = null },
            _ => throw new ArgumentOutOfRangeException(nameof(change), change, "no such change"),
        };

        var decided = Decide(run);

        Assert.True(decided.Outputs["set"] == "not-the-release", $"a pull request with {change} took the set '{decided.Outputs["set"]}': {decided.Summary}");
        Assert.Contains(because, decided.Summary, StringComparison.Ordinal);
        Assert.Equal("false", decided.Outputs["tier"]);
        Assert.Equal("not-the-release", (string?)decided.Record?["checks"]);
    }

    /// <summary>
    /// A draft of the version pull request is a draft first: its push runs the Linux set, its leg tests the critical tier
    /// under the draft's name, which no ruleset requires, and it keeps no record of its tree.
    /// </summary>
    [Fact]
    public void A_draft_of_the_version_pull_request_tests_the_tier_under_the_draft_s_name_and_keeps_no_record()
    {
        var decided = Decide(TheVersionPullRequest("synchronize", "true"));

        Assert.True(decided.Outputs["set"] == "linux", $"a draft of the version pull request took the set '{decided.Outputs["set"]}': {decided.Summary}");
        Assert.Equal("true", decided.Outputs["tier"]);
        Assert.Equal([TierLeg], Legs(decided.Outputs["platforms"]).Select(leg => leg["name"]));
        Assert.Null(decided.Record);
    }

    /// <summary>
    /// A push to <c>main</c> whose tree a run that passed recorded runs the version alone, whichever set that run ran —
    /// another pull request's into <c>main</c>, the version pull request's, the release's, a push to <c>main</c>'s — and its
    /// reason names the run, the ref it ran on and the set the record came from; a record that names no set says that
    /// instead. A record of a pull request's into a release branch or of a hotfix's never reaches this step on <c>main</c>:
    /// the step that looks passes both over.
    /// </summary>
    [Theory]
    [InlineData("not-the-release")]
    [InlineData(VersionOnly)]
    [InlineData("everything")]
    [InlineData(null)]
    public void A_push_to_main_of_a_tree_a_run_that_passed_recorded_runs_the_version_alone_and_names_the_run_the_ref_and_the_set(string? checks)
    {
        var decided = Decide(new Run("push", TestedTree: Tree, TestedSet: checks));

        Assert.True(decided.Outputs["set"] == "tested", $"a push to main of a tree the set '{checks}' tested took the set '{decided.Outputs["set"]}': {decided.Summary}");
        Assert.Contains($"run 301 on {FoundRef} tested tree {Tree}", decided.Summary, StringComparison.Ordinal);
        Assert.Contains(checks is null ? "that run ran a set its record does not name" : $"that run ran the set {checks}", decided.Summary, StringComparison.Ordinal);
        var (ran, _, _) = Report(decided.Outputs);
        Assert.Equal(["The version this tree carries"], ran);
    }

    /// <summary>
    /// A push to <c>main</c> whose tree no run recorded is read against its one commit's parent: when every path that differs
    /// is documentation — Markdown outside <c>dotnet/</c>, <c>.github/</c> and <c>plugins/</c>, a plain file, and not the
    /// wiring check's page — it runs the version alone, its reason naming the paths, and the rest
    /// report as skipped by rule. One path that is not documentation runs every check, and so does a commit that changes
    /// nothing, which is a push made to run the checks again.
    /// </summary>
    [Theory]
    [InlineData("README.md docs/a-new-page.md", "tested")]
    [InlineData("README.md docs/a-new-page.md dotnet/src/Jason.Runtime/Dispatcher.cs", "everything")]
    [InlineData("README.md docs/golden-path.md", "everything")]
    [InlineData("", "everything")]
    public void A_push_to_main_with_no_record_runs_the_version_alone_when_its_commit_changes_documentation_alone(string paths, string set)
    {
        var changed = paths.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var listing = Tested.Where(line => !changed.Contains(line[(line.IndexOf('\t') + 1)..], StringComparer.Ordinal))
            .Concat(changed.Select(path => $"100644 blob 5555555555555555555555555555555555555555\t{path}"))
            .ToArray();

        var decided = Decide(new Run("push", Listing: listing, Base: Tested));

        Assert.True(decided.Outputs["set"] == set, $"a push to main changing '{paths}' took the set '{decided.Outputs["set"]}': {decided.Summary}");
        if (set == "tested")
        {
            Assert.Contains($"every path this push changes against its parent is documentation: {string.Join(", ", changed)}", decided.Summary, StringComparison.Ordinal);
            var (ran, byRule, _) = Report(decided.Outputs);
            Assert.Equal(["The version this tree carries"], ran);
            Assert.Equal(Sets["tested"].SkippedByRule.Order(StringComparer.Ordinal), byRule.Order(StringComparer.Ordinal));
            Assert.Null(decided.Record);
        }
        else
        {
            Assert.Contains(changed.Length == 0 ? "its commit changes nothing against its parent" : $"it changes {changed[^1]} against its parent", decided.Summary, StringComparison.Ordinal);
        }
    }

    /// <summary>A push to <c>main</c> whose base was not listed — a merge, several commits, a commit with no parent — runs every check.</summary>
    [Fact]
    public void A_push_to_main_whose_base_was_not_listed_runs_every_check()
    {
        var decided = Decide(new Run("push", Listing: Changed("docs/plugins.md")));

        Assert.True(decided.Outputs["set"] == "everything", $"a push to main with no base listed took the set '{decided.Outputs["set"]}': {decided.Summary}");
        Assert.Contains("what it changes against its parent was not listed", decided.Summary, StringComparison.Ordinal);
    }

    /// <summary>The record is asked first: a push to <c>main</c> whose tree a run that passed recorded is decided by that record, whatever its commit changes.</summary>
    [Fact]
    public void A_push_to_main_is_decided_by_the_record_of_its_tree_before_its_change_is_read()
    {
        var decided = Decide(new Run("push", TestedTree: Tree, TestedSet: "not-the-release", Listing: Changed("dotnet/src/Jason.App/Program.cs"), Base: Tested));

        Assert.True(decided.Outputs["set"] == "tested", $"a push to main of a recorded tree took the set '{decided.Outputs["set"]}': {decided.Summary}");
        Assert.Contains("that run ran the set not-the-release", decided.Summary, StringComparison.Ordinal);
        Assert.DoesNotContain("against its parent", decided.Summary, StringComparison.Ordinal);
    }

    /// <summary>A push to a release branch is never read against its parent: its set is the Linux set already, and no ruleset reads it.</summary>
    [Fact]
    public void A_push_to_a_release_branch_is_not_read_against_its_parent()
    {
        var decided = Decide(new Run("push", Target: ReleaseBranch, Listing: Changed("docs/plugins.md"), Base: Tested));

        Assert.True(decided.Outputs["set"] == "linux", $"a push of documentation to a release branch took the set '{decided.Outputs["set"]}': {decided.Summary}");
    }

    /// <summary>A push to <c>main</c> whose tree is not the one a ready run of another pull request into <c>main</c> tested runs every check.</summary>
    [Fact]
    public void A_push_to_main_of_another_tree_than_a_ready_run_tested_runs_every_check()
    {
        var decided = Decide(new Run("push", TestedTree: AnotherTree, TestedSet: "not-the-release"));

        Assert.True(decided.Outputs["set"] == "everything", $"a push to main of a tree no ready run tested took the set '{decided.Outputs["set"]}': {decided.Summary}");
        Assert.Contains($"this commit's tree is {Tree}", decided.Summary, StringComparison.Ordinal);
    }

    // --- a pull request into main that changes pages alone ---------------------------------------------------------

    /// <summary>
    /// A ready pull request into <c>main</c> that changes <c>README.md</c> alone, from a branch of this repository or from a
    /// fork, runs the pages set: the version, linux-x64 testing one part, the pages — the tests that read a page — with no
    /// package, and the desktop's job, which runs its page tests and the download address's. Every other check the ruleset
    /// requires reports, as skipped by rule or by its own condition: thirteen names, with install.sh on macos. The run keeps
    /// no record, and its summary says which case it took, why, and the paths it judged.
    /// </summary>
    [Theory]
    [InlineData(ThisRepository)]
    [InlineData(AFork)]
    [Critical(Family.B7, "a pull request that changes pages alone runs the tests that read a page and reports every check the ruleset requires")]
    public void A_ready_pull_request_into_main_that_changes_the_readme_alone_runs_the_pages_set(string headRepository)
    {
        var decided = Decide(APagesChange() with { HeadRepository = headRepository });
        var said = decided.Outputs;

        Assert.True(said["set"] == PagesSet, $"it took the set '{said["set"]}': {decided.Summary}");
        Assert.Equal(
            ["build=true", "desktop=true", "full=false", "linux=false", "macos=false", "package=false", "pages=true", "skipping=true", "tier=false", "whole=false"],
            new[] { "build", "desktop", "full", "linux", "macos", "package", "pages", "skipping", "tier", "whole" }.Select(word => $"{word}={said[word]}"));

        var leg = Assert.Single(Legs(said["tests"]));
        Assert.Equal(
            ["rid=linux-x64", "os=ubuntu-latest", "part=the pages", "projects=", "namespaces=", "classes=", "not_namespaces=", "not_classes=", "with_pages=false"],
            leg.Select(pair => $"{pair.Key}={pair.Value}"));
        Assert.Equal(["linux-x64"], Legs(said["platforms"]).Select(platform => platform["name"]));
        Assert.Empty(Legs(said["updates"]));
        Assert.Equal("linux-x64", said["rids"]);
        Assert.Equal(["linux-x64 tests: the pages"], PartsReported(said));

        var (ran, byRule, byCondition) = Report(said);
        Assert.Equal(["The desktop on ubuntu", "The version this tree carries", "linux-x64"], ran.Order(StringComparer.Ordinal));
        Assert.Equal(["an update on linux-x64", "an update on win-x64", "osx-arm64", "win-x64"], byRule.Order(StringComparer.Ordinal));
        Assert.Equal(
            ["The UI on ubuntu", "The suite under a release's version", "install.ps1 on windows", "install.sh on macos", "install.sh on ubuntu", "jason.exe on a Windows older than 24H2"],
            byCondition.Order(StringComparer.Ordinal));
        string[] thirteen = [.. Required, "install.sh on macos"];
        Assert.Equal(13, thirteen.Length);
        Assert.Equal(thirteen.Order(StringComparer.Ordinal), ran.Concat(byRule).Concat(byCondition).Order(StringComparer.Ordinal));

        var why = $"a pull request into main from {FeatureBranch} changes pages alone: it runs the tests that read a page, on linux-x64 and in the desktop's job, and reports every other check as skipped by rule; the push its squash makes changes documentation alone and tests nothing again";
        Assert.All(Legs(said["skipped"]), skipped => Assert.Equal(why, skipped["why"]));
        Assert.Contains($"**{PagesSet}**: {why}", decided.Summary, StringComparison.Ordinal);
        Assert.Contains(
            "platforms -> linux-x64; tests -> the pages; parts -> the pages; updates -> ; skipped by rule -> win-x64, osx-arm64, an update on linux-x64, an update on win-x64",
            decided.Stdout,
            StringComparison.Ordinal);
        Assert.Contains("changed against the base -> README.md", decided.Summary, StringComparison.Ordinal);

        Assert.Equal("", said["record"]);
        Assert.Null(decided.Record);
    }

    /// <summary>
    /// Changes that are pages alone: Markdown that no release packs, outside <c>dotnet/</c>, <c>.github/</c> and
    /// <c>plugins/</c>, a plain file before and after, the wiring check's page excepted — added, changed or removed, one or
    /// several, the install page and the release notes among them.
    /// </summary>
    public static TheoryData<string, string[]> PagesAlone() => new()
    {
        { "README.md", Changed("README.md") },
        { "a page added", Changed("docs/a-new-page.md") },
        { "a page removed", Changed("docs/plugins.md", removed: true) },
        { "several pages", ChangedAll("README.md", "docs/plugins.md", "CONTRIBUTING.md", "desktop/README.md", "examples/README.md") },
        { "docs/INSTALL.md alone", Changed("docs/INSTALL.md") },
        { "RELEASE-NOTES.md alone", Changed("RELEASE-NOTES.md") },
        { "docs/contracts/README.md alone", Changed("docs/contracts/README.md") },
        { "an operation's page alone", Changed("docs/contracts/operations/message.send.md") },
    };

    /// <summary>
    /// A ready pull request into <c>main</c> whose change is pages alone runs the pages set, and the push its squash makes
    /// to <c>main</c>, whose tree no run recorded, runs the version alone: a page is documentation, so the tests run once,
    /// on the pull request, for a fork's too, whose record <c>main</c> never believes.
    /// </summary>
    [Theory]
    [MemberData(nameof(PagesAlone))]
    public void A_pull_request_into_main_that_changes_pages_alone_runs_the_pages_set_and_the_push_its_squash_makes_runs_the_version_alone(string change, string[] listing)
    {
        var pull = Decide(APagesChange() with { Listing = listing });
        Assert.True(pull.Outputs["set"] == PagesSet, $"{change}: the pull request took the set '{pull.Outputs["set"]}': {pull.Summary}");
        Assert.Null(pull.Record);

        var squash = Decide(new Run("push", Listing: listing, Base: Tested));
        Assert.True(squash.Outputs["set"] == "tested", $"{change}: the push its squash makes took the set '{squash.Outputs["set"]}': {squash.Summary}");
        Assert.Contains("every path this push changes against its parent is documentation", squash.Summary, StringComparison.Ordinal);
    }

    /// <summary>
    /// Changes that are not pages alone: a page with code; a contract document that is not Markdown; the wiring check's page,
    /// which a test runs as code; Markdown a release packs — a skill's, the embedded plugin's, the chat's instructions, the
    /// desktop's shell's and resources'; Markdown under <c>ui/</c>, which the UI's format check reads and the pages set
    /// skips; Markdown under <c>plugins/</c>, <c>.github/</c> and <c>dotnet/</c>; any of those places named in other
    /// capitals, which a file system that ignores case takes for the place; text and pictures that are not Markdown; a
    /// page whose mode changes or that becomes a link; a name that ends in capitals; and no change at all.
    /// </summary>
    public static TheoryData<string, string[]> NotPagesAlone() => new()
    {
        { "a page and a file under dotnet/", ChangedAll("README.md", "dotnet/src/Jason.App/Program.cs") },
        { "a file under docs/contracts/ that is not Markdown", Changed("docs/contracts/operations/message.send.json") },
        { "the wiring check's page", Changed("docs/golden-path.md") },
        { "a skill's page", Changed("skills/runtime/roles/researcher/SKILL.md") },
        { "the embedded plugin's README", Changed("embedded/claude-code/README.md") },
        { "the chat's instructions", Changed("desktop/chat-instructions.md") },
        { "Markdown under the desktop's shell", Changed("desktop/shell/notes.md") },
        { "Markdown under the desktop's resources", Changed("desktop/resources/notes.md") },
        { "the UI's README, which the UI's format check reads", Changed("ui/README.md") },
        { "a skill's page in other capitals", Changed("Skills/x.md") },
        { "the embedded plugin's page in other capitals", Changed("Embedded/claude-code/x.md") },
        { "the chat's instructions in other capitals", Changed("Desktop/Chat-Instructions.md") },
        { "Markdown under plugins/ in other capitals", Changed("Plugins/reply/README.md") },
        { "the wiring check's page in other capitals", Changed("Docs/Golden-Path.md") },
        { "Markdown under ui/ in other capitals", Changed("UI/README.md") },
        { "Markdown under plugins/", Changed("plugins/reply/README.md") },
        { "Markdown under .github/", Changed(".github/release-notes-template.md") },
        { "Markdown under dotnet/", Changed("dotnet/tests/README.md") },
        { "llms.txt", Changed("llms.txt") },
        { "a picture under docs/", Changed("docs/pictures/console.png") },
        { "a page whose mode changes", Changed("README.md", "100755") },
        { "a page that becomes a link", Changed("README.md", "120000") },
        { "a page named in capitals", Changed("docs/NOTES.MD") },
        { "nothing", Tested },
    };

    /// <summary>A ready pull request into <c>main</c> whose change is anything but pages alone runs the Linux set, as before.</summary>
    [Theory]
    [MemberData(nameof(NotPagesAlone))]
    public void A_ready_pull_request_into_main_that_changes_more_than_pages_runs_the_linux_set(string change, string[] listing)
    {
        var decided = Decide(APagesChange() with { Listing = listing });
        Assert.True(decided.Outputs["set"] == "not-the-release", $"{change}: the pull request took the set '{decided.Outputs["set"]}': {decided.Summary}");
    }

    /// <summary>
    /// A pull request into <c>main</c> whose change against its base cannot be read — its base was not listed, or its listing
    /// is not one git wrote — is not judged to be pages alone, and runs the Linux set.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_pull_request_into_main_whose_change_cannot_be_read_runs_the_linux_set(bool listed)
    {
        var decided = Decide(APagesChange() with { Base = listed ? ["not a line of git ls-tree"] : null });
        Assert.True(decided.Outputs["set"] == "not-the-release", $"took the set '{decided.Outputs["set"]}': {decided.Summary}");
        Assert.Contains("what it changes against its base could not be read", decided.Summary, StringComparison.Ordinal);
    }

    /// <summary>
    /// The sets whose ready run keeps a record of the tree it tested are the ones they were: the pages set is not among them,
    /// so no later push, to <c>main</c> or to a release branch, leans on a tree only the pages' tests passed on. Read from
    /// the step, so a set added to the list is seen here.
    /// </summary>
    [Fact]
    [Critical(Family.B7, "no push leans on a tree only the pages' tests passed on")]
    public void The_sets_that_keep_a_record_are_the_ones_they_were_and_the_pages_set_is_not_among_them()
    {
        var script = Scalar(Step("legs"), "run")!;
        var keeping = Assert.Single(Regex.Matches(script, @"\$set -in ((?:'[a-z-]+'(?:, )?)+) -or \(\$set -eq 'linux' -and \$toRelease\)"));
        Assert.Equal("'everything', 'not-the-release', 'version-only', 'hotfix'", keeping.Groups[1].Value);
        Assert.Single(Regex.Matches(script, @"\(\$env:EVENT -eq 'push' -and -not \$toRelease -and \$set -eq 'everything'\)"));

        Assert.Null(Decide(APagesChange()).Record);
    }

    /// <summary>
    /// Every ready pull request's run keeps a record of the tree it tested, of the set it ran and of the ref it ran on, for
    /// the runs after it: the release's run of every check, for a push to it that changes documentation only and for the push
    /// to <c>main</c> its merge makes; a run of the Linux set into a release branch, for the push to the release branch its
    /// merge makes; and the run of any other pull request into <c>main</c>, the version pull request's and a hotfix's among
    /// them, for the push to <c>main</c> its squash makes, which passes a hotfix's over. So does a push to <c>main</c> that runs every check, for a release branch that
    /// takes <c>main</c> as it is; a push's record names no pull request. A draft's run keeps none, and neither does a push to
    /// the release's pull request that changes documentation only, whose next push compares with its last run of every check,
    /// nor a pull request into <c>main</c> that changes pages alone, whose tree only the pages' tests ran on.
    /// The record is trusted only from a run that passed, which the step that looks asks the run.
    /// </summary>
    [Theory]
    [MemberData(nameof(KindsOfRun))]
    public void Every_ready_run_and_a_push_to_main_that_runs_every_check_keep_a_record_of_their_tree_set_and_ref(string kind)
    {
        var (run, set) = Kinds[kind];
        var decided = Decide(run);

        var keeps = (run.Event == "pull_request" && run.Draft == "false" &&
            (set is "everything" or "not-the-release" or VersionOnly or Hotfix || (set == "linux" && run.Target.StartsWith("release/", StringComparison.Ordinal)))) ||
            (run is { Event: "push", Target: "main" } && set == "everything");
        Assert.True(keeps == decided.Record is not null, $"{kind} {(keeps ? "kept no record" : $"kept a record: {decided.Record}")}");
        if (decided.Record is { } record)
        {
            Assert.Equal(Tree, (string?)record["tree"]);
            Assert.Equal(Sha, (string?)record["commit"]);
            Assert.Equal(RefOf(run), (string?)record["ref"]);
            Assert.Equal(run.Event == "pull_request" ? PullRequestNumber : null, (int?)record["pull_request"]);
            Assert.Equal(set, (string?)record["checks"]);
            Assert.Equal(decided.Listing, record["listing"]!.AsArray().Select(line => (string)line!));
        }
    }

    // Critical: a draft's push tests the tier, and the release's pull request, the one run of the whole suite per release, the whole suite.
    public static TheoryData<string> CriticalKindsOfRunForTheTests() =>
        CriticalRows.Mark(KindsOfRun(), Family.B7, data => data is ["a draft's push"] or ["marking the release's pull request ready"]);

    /// <summary>
    /// A draft's push tests the critical tier, and the pages beside it where its change names a path under <c>docs/</c>,
    /// on linux-x64, the one platform its Linux set builds, and so do a pull
    /// request into a release branch and the version pull request once they are ready, for which the tier is the ready run
    /// by rule, and a hotfix's pull request on every platform: the whole suite runs once per release, on the release's pull request, and locally before ready for a change
    /// under <c>dotnet/</c>. A ready pull request into <c>main</c> that changes pages alone tests the pages group, the
    /// tests that read a page. Every other run that tests tests the whole suite. Of the test job's three test steps exactly
    /// one runs, by the words the version job hands on, and only the tier's and the pages' filter the suite.
    /// </summary>
    [Theory]
    [MemberData(nameof(CriticalKindsOfRunForTheTests))]
    public void A_draft_s_push_a_pull_request_into_a_release_branch_and_the_version_pull_request_test_the_critical_tier_and_every_other_run_the_whole_suite(string kind)
    {
        var (run, set) = Kinds[kind];
        var tier = (run.Event == "pull_request" && (run.Draft == "true" || run.Target.StartsWith("release/", StringComparison.Ordinal))) || set is VersionOnly or Hotfix;

        var decided = Decide(run);

        Assert.True(decided.Outputs["tier"] == (tier ? "true" : "false"), $"{kind} handed on tier '{decided.Outputs["tier"]}': {decided.Summary}");
        var running = TestSteps(Mapping(Jobs(), Testing)).Where(step => StepRuns(step, decided.Outputs)).ToList();
        if (set is "tested" or "none")
        {
            // No part is decided, so the job runs no leg, and none of its test steps would.
            Assert.Empty(running);
            Assert.Contains("tests -> none", decided.Stdout, StringComparison.Ordinal);
            return;
        }

        var testing = Assert.Single(running);
        var command = Scalar(testing, "run")!;
        Assert.True(
            Tiered(command) == tier,
            $"{kind} runs '{command}', and {(tier ? "it tests the critical tier alone" : "only a draft's push, a pull request into a release branch, the version pull request and a hotfix's test less than the whole suite, and a pull request into main that changes pages alone tests the pages")}");
        Assert.True(Paged(command) == (set == PagesSet), $"{kind} runs '{command}', and only the pages set tests the pages group alone");
        Assert.Contains(tier ? "tests -> the critical tier" : set == PagesSet ? "tests -> the pages" : "tests -> the whole suite", decided.Stdout, StringComparison.Ordinal);
    }

    /// <summary>
    /// Pull requests whose test is the critical tier, each with whether its change against its base names a path under
    /// <c>docs/</c>, and so whether the pages run beside the tier on linux-x64.
    /// </summary>
    private static readonly Dictionary<string, (Run Run, bool Pages)> TieredChanges = new(StringComparer.Ordinal)
    {
        ["a pull request into a release branch that changes a page under docs/"] = (new Run("pull_request", "ready_for_review", "false", Listing: Changed("docs/plugins.md"), Target: ReleaseBranch, Base: Tested), true),
        ["a push to a pull request into a release branch that adds a page under docs/"] = (new Run("pull_request", "synchronize", "false", Listing: Changed("docs/a-new-page.md"), Target: ReleaseBranch, Base: Tested), true),
        ["a pull request into a release branch that removes a page under docs/"] = (new Run("pull_request", "opened", "false", Listing: Changed("docs/plugins.md", removed: true), Target: ReleaseBranch, Base: Tested), true),
        ["a pull request into a release branch that changes a contract document under docs/"] = (new Run("pull_request", "ready_for_review", "false", Listing: Changed("docs/contracts/operations/message.send.json"), Target: ReleaseBranch, Base: Tested), true),
        ["a pull request into a release branch that changes the wiring check's page"] = (new Run("pull_request", "ready_for_review", "false", Listing: Changed("docs/golden-path.md"), Target: ReleaseBranch, Base: Tested), true),
        ["a pull request into a release branch that changes Docs/ in other capitals"] = (new Run("pull_request", "ready_for_review", "false", Listing: Changed("Docs/plugins.md"), Target: ReleaseBranch, Base: Tested), true),
        ["a pull request into a release branch that changes code and a page under docs/"] = (new Run("pull_request", "ready_for_review", "false", Listing: ChangedAll("dotnet/src/Jason.App/Program.cs", "docs/plugins.md"), Target: ReleaseBranch, Base: Tested), true),
        ["a pull request into a release branch whose base was not listed"] = (new Run("pull_request", "ready_for_review", "false", Listing: Changed("dotnet/src/Jason.App/Program.cs"), Target: ReleaseBranch), true),
        ["a pull request into a release branch that changes code alone"] = (new Run("pull_request", "ready_for_review", "false", Listing: Changed("dotnet/src/Jason.App/Program.cs"), Target: ReleaseBranch, Base: Tested), false),
        ["a pull request into a release branch that changes README.md alone"] = (new Run("pull_request", "ready_for_review", "false", Listing: Changed("README.md"), Target: ReleaseBranch, Base: Tested), false),
        ["a pull request into a release branch that changes a file named docs outside docs/"] = (new Run("pull_request", "ready_for_review", "false", Listing: Changed("ui/docs/notes.md"), Target: ReleaseBranch, Base: Tested), false),
        ["a pull request into a release branch that changes nothing"] = (new Run("pull_request", "ready_for_review", "false", Listing: Tested, Target: ReleaseBranch, Base: Tested), false),
        ["a draft's push into main that changes a page under docs/"] = (new Run("pull_request", "synchronize", "true", Listing: Changed("docs/plugins.md"), Base: Tested), true),
        ["a draft's push into main that changes code alone"] = (new Run("pull_request", "synchronize", "true", Listing: Changed("dotnet/src/Jason.App/Program.cs"), Base: Tested), false),
        ["the version pull request, which moves the install page's pin"] = (TheVersionPullRequest(), true),
        ["a hotfix's pull request that changes a page under docs/"] = (AHotfix(paths: ["dotnet/src/Jason.App/Program.cs", "docs/plugins.md"]), true),
        ["a hotfix's pull request that changes code alone"] = (AHotfix(), false),
    };

    public static TheoryData<string> TieredChangesForThePages() => [.. TieredChanges.Keys];

    // Critical: a pull request into a release branch that changes a page under docs/ runs the pages beside the tier, the one thing that keeps a page guard out of the tier's own list.
    public static TheoryData<string> CriticalTieredChangesForThePages() =>
        CriticalRows.Mark(TieredChangesForThePages(), Family.B7, data => data is ["a pull request into a release branch that changes a page under docs/"]);

    /// <summary>
    /// A pull request whose test is the critical tier — a draft's push, one into a release branch, the version pull request
    /// and a hotfix's — and whose change against its base names a path under <c>docs/</c>, in any capitals, runs the tests
    /// that carry the Pages trait beside the tier: the tier's own part on linux-x64 is told <c>with_pages</c>, and its step
    /// hands one <c>dotnet test</c> both traits' filters, so a page guard the change breaks is red on its own run, and a
    /// test that carries both traits runs once. A change that names no path under <c>docs/</c> runs the tier alone, as
    /// before, and so does every other platform's tier part. A change that cannot be read runs the pages too, since what
    /// cannot be read skips nothing. No part is added, so no check is.
    /// </summary>
    [Theory]
    [MemberData(nameof(CriticalTieredChangesForThePages))]
    public void A_pull_request_whose_test_is_the_tier_and_that_touches_docs_runs_the_pages_beside_the_tier_on_linux_x64(string change)
    {
        var (run, pages) = TieredChanges[change];

        var decided = Decide(run);

        Assert.True(decided.Outputs["tier"] == "true", $"{change} handed on tier '{decided.Outputs["tier"]}': {decided.Summary}");
        Assert.True(decided.Outputs["pages"] == "false", $"{change} handed on pages '{decided.Outputs["pages"]}': the pages set is a pull request into main that changes pages alone");
        var legs = Legs(decided.Outputs["tests"]);
        Assert.NotEmpty(legs);
        Assert.All(legs, leg => Assert.Equal("the critical tier", leg["part"]));
        Assert.Equal(legs.Select(leg => leg["rid"]), Legs(decided.Outputs["platforms"]).Select(platform => platform["rid"]));
        var step = Assert.Single(TestSteps(Mapping(Jobs(), Testing)), candidate => Scalar(candidate, "if") == "needs.version.outputs.tier == 'true'");
        foreach (var leg in legs)
        {
            var beside = pages && leg["rid"] == "linux-x64";
            Assert.True(
                leg["with_pages"] == (beside ? "true" : "false"),
                $"{change}: the tier's part on {leg["rid"]} is told with_pages '{leg["with_pages"]}': {decided.Stdout}");

            var tests = RunTests(step, [[]], environment: Told(leg));
            Assert.True(tests.Exit == 0, tests.Output);
            var call = Assert.Single(tests.Calls);
            var filters = beside ? "--filter-trait Category=Critical --filter-trait Category=Pages " : "--filter-trait Category=Critical ";
            Assert.Equal(
                $"test --solution dotnet/Jason.slnx --configuration Release --no-build -p:Version={TestedVersion} --results-directory <results>/1 -- {filters}--retry-failed-tests 2 --report-xunit-trx",
                call);
        }

        Assert.Contains(pages ? "tests -> the critical tier and, on linux-x64, the pages;" : "tests -> the critical tier;", decided.Stdout, StringComparison.Ordinal);
    }

    /// <summary>
    /// Only the critical tier's part on linux-x64 is ever told to run the pages beside it, and only on a run whose test is the
    /// tier: a run of the whole suite runs every test that carries the Pages trait already, in the part its project and
    /// namespace name, and the pages set runs them in its own part, so neither is told, and no test runs twice.
    /// </summary>
    [Theory]
    [MemberData(nameof(KindsOfRun))]
    public void Only_the_tier_s_part_on_linux_x64_is_ever_told_to_run_the_pages_beside_it(string kind)
    {
        var decided = Decide(Kinds[kind].Run);

        foreach (var leg in Legs(decided.Outputs["tests"]))
        {
            Assert.Contains(leg["with_pages"], new[] { "true", "false" });
            if (leg["with_pages"] == "true")
            {
                Assert.True(
                    decided.Outputs["tier"] == "true" && leg["rid"] == "linux-x64" && leg["part"] == "the critical tier",
                    $"{kind}: the part '{leg["part"]}' on {leg["rid"]} is told to run the pages beside it, with tier '{decided.Outputs["tier"]}'");
            }
        }
    }

    /// <summary>
    /// A draft's leg, which tests the critical tier alone, never reports under a name a ruleset requires: between a pull
    /// request being marked ready and its ready run creating its checks, a required <c>linux-x64</c> from a draft's push
    /// would read green for a tree only the tier tested. Every ready run's leg is exactly <c>linux-x64</c>, a pull request's
    /// into a release branch and the version pull request's included, whose tier is their ready run by rule.
    /// </summary>
    [Theory]
    [MemberData(nameof(KindsOfRun))]
    public void Only_a_ready_run_reports_the_leg_the_rulesets_require(string kind)
    {
        var (run, set) = Kinds[kind];
        var draft = run.Event == "pull_request" && run.Draft == "true";

        var decided = Decide(run);

        var (ran, _, _) = Report(decided.Outputs);
        var legs = Legs(decided.Outputs["platforms"]).Select(leg => leg["name"]).ToList();
        if (draft)
        {
            Assert.True(
                !ran.Intersect(Required, StringComparer.Ordinal).Contains("linux-x64") && ran.Contains(TierLeg),
                $"{kind} reports {string.Join(", ", ran)}, and a draft's tier-only leg must not be named as a ruleset requires");
            Assert.Equal([TierLeg], legs);
        }
        else if (set is not ("tested" or "none"))
        {
            Assert.True(ran.Contains("linux-x64") && !ran.Contains(TierLeg), $"{kind} reports {string.Join(", ", ran)}, and its ready run is the leg 'linux-x64'");
            Assert.All(Legs(decided.Outputs["platforms"]), leg => Assert.Equal(leg["rid"], leg["name"]));
        }
    }

    // Critical: main never skips its checks on a record of the critical tier alone, but the version pull request's.
    public static TheoryData<string> CriticalKindsOfRunForTheRecord() =>
        CriticalRows.Mark(KindsOfRun(), Family.B7, data => data is ["marking a pull request into a release branch ready"]);

    /// <summary>
    /// A run that keeps a record of the tree it tested ran the whole suite on it, but for the version pull request, whose
    /// ready run the critical tier is by rule, a pull request into a release branch, whose record is for the push to the
    /// release branch its merge makes, which no ruleset reads, and a hotfix's pull request, after whose squash <c>main</c>
    /// runs as though no run had tested its tree: a push to <c>main</c> passes those two records over, and a push to a
    /// release branch takes them. A later push skips its checks on a record, so a tree a draft's tier ran on is never
    /// recorded, and <c>main</c> takes no tree the tier alone tested but the version pull request's.
    /// </summary>
    [Theory]
    [MemberData(nameof(CriticalKindsOfRunForTheRecord))]
    public void A_record_main_takes_was_kept_by_a_run_of_the_whole_suite_or_by_the_version_pull_request(string kind)
    {
        var (run, _) = Kinds[kind];

        var decided = Decide(run);

        var tierAlone = decided.Record is not null && decided.Outputs["tier"] == "true" && decided.Outputs["set"] != VersionOnly;
        Assert.True(
            !tierAlone || (decided.Outputs["set"] == "linux" && run.Target.StartsWith("release/", StringComparison.Ordinal)) || decided.Outputs["set"] == Hotfix,
            $"{kind} keeps a record of tree {decided.Record?["tree"]} and tested the critical tier alone on it");
        if (tierAlone)
        {
            var record = decided.Record!.ToJsonString();
            var onMain = LookForTheRecord("main", record);
            Assert.True(onMain.Record is null, $"a push to main took the record {kind} kept: {onMain.Outputs["found"]}");
            var onTheReleaseBranch = LookForTheRecord(ReleaseBranch, record);
            Assert.True(onTheReleaseBranch.Record is not null, $"a push to a release branch passed over the record {kind} kept: {onTheReleaseBranch.Outputs["found"]}");
        }
    }

    /// <summary>
    /// A hotfix's pull request that changes, adds or removes a path of the list of what a hotfix may not change fails the
    /// version check, which <c>main</c>'s ruleset requires, draft or ready: one sentence names the path, its kind and the
    /// pattern it matched, and says that such a change goes through a release branch. Nothing of the run is handed on, so
    /// nothing else of it starts. One row a pattern, and files a kind holds that no pattern names by their own names.
    /// </summary>
    [Theory]
    [InlineData("dotnet/src/Jason.Runtime/Persistence/Migrations/20990101000000_ANewShape.cs", "the database's shape")]
    [InlineData("docs/contracts/operations/campaign.create.json", "the contract documents and the operation catalog")]
    [InlineData("docs/contracts/a-new-family/a-new-contract.json", "the contract documents and the operation catalog")]
    [InlineData("dotnet/src/Jason.Contracts/Api/Operations.cs", "the contract documents and the operation catalog")]
    [InlineData(".github/workflows/ci.yml", "CI and the release's machinery")]
    [InlineData(".github/scripts/Invoke-Tests.ps1", "CI and the release's machinery")]
    [InlineData("install/install.sh", "installing, updating and uninstalling")]
    [InlineData("install/feeds/schema-1/manifest.json", "installing, updating and uninstalling")]
    [InlineData("desktop/installer/uninstall.nsh", "installing, updating and uninstalling")]
    [InlineData("dotnet/src/Jason.Cli/Update/UpdateApplier.cs", "installing, updating and uninstalling")]
    [InlineData("dotnet/src/Jason.Cli/Installation/ANewStep.cs", "installing, updating and uninstalling")]
    [InlineData("dotnet/src/Jason.Cli/Uninstall/ANewStep.cs", "installing, updating and uninstalling")]
    [InlineData("dotnet/src/Jason.Contracts/Update/ANewField.cs", "installing, updating and uninstalling")]
    [InlineData("dotnet/src/Jason.Runtime/Update/ANewCheck.cs", "installing, updating and uninstalling")]
    [InlineData("desktop/src/updates.ts", "installing, updating and uninstalling")]
    [InlineData("desktop/src/update-feed.ts", "installing, updating and uninstalling")]
    [InlineData("desktop/src/uninstall.ts", "installing, updating and uninstalling")]
    [InlineData("desktop/src/uninstall-start.ts", "installing, updating and uninstalling")]
    [InlineData("desktop/src/rollback.ts", "installing, updating and uninstalling")]
    [InlineData("desktop/src/installation.ts", "installing, updating and uninstalling")]
    [InlineData("desktop/src/machine-setup.ts", "installing, updating and uninstalling")]
    [InlineData("desktop/src/carried-jason.ts", "installing, updating and uninstalling")]
    [InlineData("desktop/src/own-runtime.ts", "installing, updating and uninstalling")]
    [InlineData("desktop/src/path-command.ts", "installing, updating and uninstalling")]
    [InlineData("desktop/src/path-profile.ts", "installing, updating and uninstalling")]
    [InlineData("desktop/src/remove-placed.ts", "installing, updating and uninstalling")]
    [InlineData("desktop/src/bundle-copy.ts", "installing, updating and uninstalling")]
    [InlineData("desktop/src/linux-package.ts", "installing, updating and uninstalling")]
    [InlineData("desktop/src/login-item.ts", "installing, updating and uninstalling")]
    [InlineData("dotnet/src/Jason.Cli/Ui/UiInstaller.cs", "installing, updating and uninstalling")]
    [InlineData("dotnet/src/Jason.Cli/Skills/SkillsDeployer.cs", "installing, updating and uninstalling")]
    [InlineData("dotnet/src/Jason.Cli/Autostart/WindowsTasks.cs", "installing, updating and uninstalling")]
    [InlineData("dotnet/src/Jason.Cli/Plugins/PluginInstaller.cs", "installing, updating and uninstalling")]
    [InlineData("dotnet/src/Jason.App/Jason.App.csproj", "the build and what it depends on")]
    [InlineData("dotnet/tests/Jason.New.Tests/Jason.New.Tests.csproj", "the build and what it depends on")]
    [InlineData("dotnet/Directory.Packages.props", "the build and what it depends on")]
    [InlineData("dotnet/Directory.Build.props", "the build and what it depends on")]
    [InlineData("dotnet/src/Jason.App/Native.targets", "the build and what it depends on")]
    [InlineData("dotnet/Jason.slnx", "the build and what it depends on")]
    [InlineData("global.json", "the build and what it depends on")]
    [InlineData("dotnet/src/Jason.App/jason.manifest", "the build and what it depends on")]
    [InlineData("dotnet/src/Jason.App/jason.entitlements", "the build and what it depends on")]
    [InlineData("dotnet-tools.json", "the build and what it depends on")]
    [InlineData("ui/scripts/package.mjs", "the build and what it depends on")]
    [InlineData("ui/vite.config.ts", "the build and what it depends on")]
    [InlineData("ui/tsconfig.json", "the build and what it depends on")]
    [InlineData("desktop/tsconfig.json", "the build and what it depends on")]
    [InlineData("desktop/test/tsconfig.json", "the build and what it depends on")]
    [InlineData("ui/package.json", "the build and what it depends on")]
    [InlineData("get/package.json", "the build and what it depends on")]
    [InlineData("desktop/package-lock.json", "the build and what it depends on")]
    [InlineData("desktop/electron-builder.config.mjs", "the build and what it depends on")]
    [InlineData("desktop/electron-builder.config.d.mts", "the build and what it depends on")]
    [InlineData("desktop/scripts/prepare.mjs", "the build and what it depends on")]
    [InlineData("THIRD-PARTY-NOTICES", "the build and what it depends on")]
    [InlineData("desktop/THIRD-PARTY-NOTICES", "the build and what it depends on")]
    public void A_hotfix_that_changes_what_a_hotfix_may_not_change_fails_the_version_check_draft_or_ready(string path, string kind)
    {
        foreach (var (action, draft) in new[] { ("ready_for_review", "false"), ("synchronize", "false"), ("synchronize", "true") })
        {
            var decided = Decide(AHotfix(action, draft, paths: [path]), refused: true);

            var why = $"{(draft == "true" ? "a draft" : "a ready pull request")} ({action}) changing {path}";
            Assert.True(decided.Outputs.Count == 0, $"{why} handed on {string.Join(", ", decided.Outputs.Keys)}");
            Assert.True(decided.Record is null, $"{why} kept a record");
            Assert.Contains($"::error title=Not a hotfix::this hotfix changes {path}, which is {kind} (", decided.Stdout, StringComparison.Ordinal);
            Assert.Contains("), and such a change goes through a release branch, not a hotfix", decided.Stdout, StringComparison.Ordinal);
            Assert.Contains($"**refused**: this hotfix changes {path}, which is {kind}", decided.Summary, StringComparison.Ordinal);
        }
    }

    /// <summary>A hotfix that removes a path of the list is refused as one that changes it is.</summary>
    [Fact]
    public void A_hotfix_that_removes_what_a_hotfix_may_not_change_fails_the_version_check()
    {
        var decided = Decide(AHotfix() with { Listing = Changed("install/install.sh", removed: true) }, refused: true);

        Assert.Contains("this hotfix changes install/install.sh, which is installing, updating and uninstalling (install/**)", decided.Stdout, StringComparison.Ordinal);
    }

    /// <summary>
    /// A path renamed out of the list or into it is refused by the listed side, a file whose mode alone changed by its
    /// path, and a name git prints quoted — whatever it names — because it matches no pattern as it is printed.
    /// </summary>
    [Theory]
    [InlineData("a rename out of the list", "this hotfix changes install/install.sh, which is installing, updating and uninstalling (install/**)")]
    [InlineData("a rename into the list", "this hotfix changes dotnet/src/Jason.Cli/Update/Program.cs, which is installing, updating and uninstalling (dotnet/src/Jason.Cli/Update/**)")]
    [InlineData("a mode alone", "this hotfix changes install/install.sh, which is installing, updating and uninstalling (install/**)")]
    [InlineData("a quoted name under the contracts", "this hotfix changes \"docs/contracts/operations/\\303\\251.json\", a name git prints quoted, which cannot be judged against the list")]
    [InlineData("a quoted name anywhere", "this hotfix changes \"docs/caf\\303\\251.md\", a name git prints quoted, which cannot be judged against the list")]
    public void A_hotfix_that_renames_changes_a_mode_or_names_a_path_git_quotes_is_refused(string change, string said)
    {
        string Entry(string mode, string blob, string path) => $"{mode} blob {blob}\t{path}";
        var install = "4444444444444444444444444444444444444444";
        var program = "3333333333333333333333333333333333333333";
        string[] listing = change switch
        {
            "a rename out of the list" => [.. Tested.Where(line => !line.EndsWith("\tinstall/install.sh", StringComparison.Ordinal)), Entry("100755", install, "docs/install.sh")],
            "a rename into the list" => [.. Tested.Where(line => !line.EndsWith("\tdotnet/src/Jason.App/Program.cs", StringComparison.Ordinal)), Entry("100644", program, "dotnet/src/Jason.Cli/Update/Program.cs")],
            "a mode alone" => [.. Tested.Select(line => line.EndsWith("\tinstall/install.sh", StringComparison.Ordinal) ? Entry("100644", install, "install/install.sh") : line)],
            "a quoted name under the contracts" => [.. Tested, Entry("100644", "5555555555555555555555555555555555555555", "\"docs/contracts/operations/\\303\\251.json\"")],
            "a quoted name anywhere" => [.. Tested, Entry("100644", "5555555555555555555555555555555555555555", "\"docs/caf\\303\\251.md\"")],
            _ => throw new ArgumentOutOfRangeException(nameof(change), change, "no such change"),
        };

        var decided = Decide(AHotfix() with { Listing = listing }, refused: true);

        Assert.Contains(said, decided.Stdout, StringComparison.Ordinal);
        Assert.Contains("goes through a release branch, not a hotfix", decided.Stdout, StringComparison.Ordinal);
        Assert.Empty(decided.Outputs);
    }

    /// <summary>
    /// A hotfix cannot move the version: the version pull request's change from a hotfix's branch is refused by the version
    /// prefix's file, so the version pull request comes from a branch of another name, before the next hotfix.
    /// </summary>
    [Fact]
    public void The_version_pull_request_from_a_hotfix_s_branch_is_refused_by_the_version_prefix_s_file()
    {
        var decided = Decide(TheVersionPullRequest() with { Branch = HotfixBranch }, refused: true);

        Assert.Contains($"this hotfix changes {VersionProps}, which is the build and what it depends on (**/*.props)", decided.Stdout, StringComparison.Ordinal);
    }

    /// <summary>Of several paths on the list, the refusal names the first, in the order of their names, and no other.</summary>
    [Fact]
    public void A_hotfix_refused_for_several_paths_names_the_first()
    {
        var decided = Decide(AHotfix(paths: ["install/install.sh", "global.json", ".github/workflows/ci.yml"]), refused: true);

        Assert.Contains("this hotfix changes .github/workflows/ci.yml, which is CI and the release's machinery (.github/**)", decided.Stdout, StringComparison.Ordinal);
        Assert.DoesNotContain("changes global.json", decided.Stdout, StringComparison.Ordinal);
        Assert.DoesNotContain("changes install/install.sh", decided.Stdout, StringComparison.Ordinal);
    }

    /// <summary>
    /// A hotfix whose change against its base cannot be read cannot have its paths judged, and is refused, draft or ready:
    /// the gate does not open on doubt.
    /// </summary>
    [Theory]
    // Critical: a hotfix whose change against its base cannot be listed is refused, never let through on doubt.
    [InlineData("false", Traits = ["Category", "Critical", "CriticalFamily", nameof(Family.B7)])]
    [InlineData("true")]
    public void A_hotfix_whose_change_cannot_be_read_fails_the_version_check(string draft)
    {
        var decided = Decide(AHotfix("synchronize", draft) with { Base = null }, refused: true);

        Assert.Contains("what this hotfix changes against main could not be read (the tree step did not list this pull request's base)", decided.Stdout, StringComparison.Ordinal);
        Assert.Contains("goes through a release branch, not a hotfix", decided.Stdout, StringComparison.Ordinal);
        Assert.Empty(decided.Outputs);
    }

    /// <summary>
    /// What a hotfix may change runs the hotfix set: code outside the list, the release notes, the recorded exchanges of the
    /// API, a page, a skill, and files beside the listed ones whose names only resemble them. Its summary names what it
    /// changes against its base.
    /// </summary>
    [Fact]
    public void A_hotfix_that_changes_only_what_a_hotfix_may_change_runs_the_hotfix_set()
    {
        string[] paths =
        [
            "RELEASE-NOTES.md",
            "docs/api/fixtures/workitem.list/by-block.json",
            "dotnet/src/Jason.Runtime/Dispatch/Dispatcher.cs",
            "dotnet/src/Jason.Runtime/Persistence/JasonDbContext.cs",
            "dotnet/tests/Jason.Runtime.Tests/Dispatch/DispatcherTests.cs",
            "desktop/src/main.ts",
            "desktop/test/updates.test.ts",
            "docs/contracts.md",
            "skills/runtime/operating-the-installation/SKILL.md",
            "ui/src/screens/today/Today.tsx",
        ];

        var decided = Decide(AHotfix(paths: paths));

        Assert.True(decided.Outputs["set"] == Hotfix, $"a hotfix changing {string.Join(", ", paths)} took the set '{decided.Outputs["set"]}': {decided.Summary}");
        Assert.Contains("changed against the base -> ", decided.Summary, StringComparison.Ordinal);
        Assert.All(paths, path => Assert.Contains(path, decided.Summary, StringComparison.Ordinal));
        Assert.Equal(Hotfix, (string?)decided.Record?["checks"]);
    }

    /// <summary>
    /// A hotfix's pull request once it is ready builds every platform and tests the critical tier on each, under each
    /// platform's own name, which the ruleset requires; it runs the Linux set's other jobs, and reports the update on
    /// win-x64 as skipped by rule, saying why. The jobs only a run of every check needs report success by their condition.
    /// </summary>
    [Fact]
    public void A_ready_hotfix_tests_the_critical_tier_on_every_platform_under_the_platform_s_own_name()
    {
        var decided = Decide(AHotfix());

        Assert.Equal("true", decided.Outputs["tier"]);
        Assert.Equal("false", decided.Outputs["full"]);
        Assert.Equal(["linux-x64", "win-x64", "osx-arm64"], Legs(decided.Outputs["platforms"]).Select(leg => leg["name"]));
        Assert.Equal(["linux-x64"], Legs(decided.Outputs["updates"]).Select(leg => leg["rid"]));
        Assert.All(Legs(decided.Outputs["tests"]), leg => Assert.Equal("the critical tier", leg["part"]));
        Assert.Equal(["linux-x64", "win-x64", "osx-arm64"], Legs(decided.Outputs["tests"]).Select(leg => leg["rid"]));

        var (_, byRule, byCondition) = Report(decided.Outputs);
        Assert.Equal(["an update on win-x64"], byRule);
        Assert.Equal(
            ["The suite under a release's version", "install.ps1 on windows", "install.sh on macos", "jason.exe on a Windows older than 24H2"],
            byCondition.Order(StringComparer.Ordinal));
        Assert.Contains("is a hotfix's", Assert.Single(Legs(decided.Outputs["skipped"]))["why"], StringComparison.Ordinal);
    }

    /// <summary>
    /// Only a branch of this repository is a hotfix's: a fork's pull request runs here too, and its branch may carry any name.
    /// A fork's <c>hotfix/&lt;name&gt;</c> into <c>main</c> is any other pull request, and its paths are not judged, as is a
    /// pull request whose head repository is gone.
    /// </summary>
    [Theory]
    // Critical: a fork's branch named as a hotfix's never gets the hotfix set, and its paths are not judged.
    [InlineData(AFork, Traits = ["Category", "Critical", "CriticalFamily", nameof(Family.B7)])]
    [InlineData("")]
    public void A_fork_s_branch_named_as_a_hotfix_s_is_any_other_pull_request(string headRepository)
    {
        var ready = Decide(AHotfix(headRepository: headRepository, paths: [".github/workflows/ci.yml"]));
        Assert.True(ready.Outputs["set"] == "not-the-release", $"a fork's ready hotfix/ took the set '{ready.Outputs["set"]}': {ready.Summary}");
        Assert.Equal("false", ready.Outputs["tier"]);

        var draft = Decide(AHotfix("synchronize", "true", headRepository: headRepository, paths: [".github/workflows/ci.yml"]));
        Assert.True(draft.Outputs["set"] == "linux", $"a fork's draft hotfix/ took the set '{draft.Outputs["set"]}': {draft.Summary}");
    }

    /// <summary>
    /// <c>main</c> passes over the record of a hotfix's pull request, whose ready run tested the critical tier alone, as it
    /// passes over a pull request's into a release branch, and takes an older record of the same tree that a run of the
    /// whole suite kept, if there is one: with none, the push its squash makes is decided as one no run recorded. A release
    /// branch takes the hotfix's record as it takes any other.
    /// </summary>
    [Theory]
    [InlineData("main", true, "run 301 on refs/pull/9/merge tested tree ")]
    [InlineData("main", false, null)]
    [InlineData(ReleaseBranch, true, "run 302 on refs/pull/8/merge tested tree ")]
    public void Main_passes_over_the_record_of_a_hotfix_s_pull_request(string target, bool olderRecord, string? found)
    {
        var answers = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [OfTheTree] = olderRecord
                ? TreeArtifactsAnswer((302, "2026-10-22T11:00:00Z", false), (301, "2026-10-22T10:00:00Z", false))
                : TreeArtifactsAnswer((302, "2026-10-22T11:00:00Z", false)),
            ["api repos/acme/jason/actions/runs/302"] = RunAnswer("completed", "success"),
            ["api repos/acme/jason/actions/runs/301"] = RunAnswer("completed", "success"),
        };
        var records = new Dictionary<long, string>
        {
            [302] = RecordFor(8, Tree, Hotfix, "refs/pull/8/merge"),
            [301] = RecordFor(9, Tree, "not-the-release", "refs/pull/9/merge"),
        };

        var looked = Look(Facts("push", target: target), answers, records);

        if (found is null)
        {
            Assert.True(looked.Record is null, $"a record was found: {looked.Outputs["found"]}");
            Assert.Contains("run 302 on refs/pull/8/merge tested the critical tier alone, as a hotfix", looked.Outputs["found"], StringComparison.Ordinal);
        }
        else
        {
            Assert.True(looked.Record is not null, $"nothing was found: {looked.Outputs["found"]}");
            Assert.Equal(found + Tree, looked.Outputs["found"]);
        }
    }

    /// <summary>
    /// The list of what a hotfix may not change is kept in one place, the deciding step's, and the hotfix's section of
    /// DEVELOPMENT.md prints it, kind by kind and pattern by pattern, in the same order.
    /// </summary>
    [Fact]
    [Pages]
    public void The_page_prints_the_list_of_what_a_hotfix_may_not_change_that_the_workflow_reads()
    {
        var read = JsonNode.Parse(Scalar(Mapping(Step("legs"), "env"), "OUTSIDE_A_HOTFIX")!)!.AsArray()
            .Select(entry => $"{(string)entry!["kind"]!}: {string.Join(", ", ((string)entry["paths"]!).Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(path => $"`{path}`"))}")
            .ToList();
        Assert.Equal(5, read.Count);

        var page = Read(["DEVELOPMENT.md"]).Replace("\r\n", "\n", StringComparison.Ordinal);
        var section = page.IndexOf("**A hotfix.**", StringComparison.Ordinal);
        Assert.True(section >= 0, "DEVELOPMENT.md has no section on a hotfix");
        var printed = new List<string>();
        foreach (var line in page[section..].Split('\n').SkipWhile(line => !line.StartsWith("- ", StringComparison.Ordinal))
            .TakeWhile(line => line.StartsWith("- ", StringComparison.Ordinal) || line.StartsWith("  ", StringComparison.Ordinal)))
        {
            if (line.StartsWith("- ", StringComparison.Ordinal))
            {
                printed.Add(line[2..]);
            }
            else
            {
                printed[^1] += $" {line.Trim()}";
            }
        }

        Assert.Equal(read, printed);
    }

    /// <summary>
    /// DEVELOPMENT.md says what a pull request into <c>main</c> that changes pages alone runs, and what the push its squash
    /// makes runs, and its definition of a page names every place the deciding step's lists say a release packs or a check
    /// the pages set skips reads, so the page and the rule cannot drift apart.
    /// </summary>
    [Fact]
    [Pages]
    public void The_page_says_what_a_pull_request_that_changes_pages_alone_runs_and_names_every_place_a_release_packs()
    {
        var page = Regex.Replace(Read(["DEVELOPMENT.md"]), @"\s+", " ");
        Assert.Contains("A pull request into `main` that is neither the release's nor a hotfix's and changes pages alone runs the pages set once it is ready.", page, StringComparison.Ordinal);
        Assert.Contains("The pages set is the version check, linux-x64 testing the tests that carry the `Pages` trait, every test whose outcome can depend on a page (`--filter-trait \"Category=Pages\"`), with no package, and the desktop's job running its page tests and the download address's tests; every other check reports as skipped.", page, StringComparison.Ordinal);
        Assert.Contains("A page is documentation, so the push its squash makes to `main` gets the version check alone, and the tests run once.", page, StringComparison.Ordinal);

        const string Definition = "A page is Markdown that no release packs and no check the pages set skips reads: outside `dotnet/`, `.github/` and `plugins/`, and outside `ui/`, whose Markdown the UI's format check reads; not under `skills/`, `embedded/`, `desktop/shell/` or `desktop/resources/`; not the chat's instructions (`desktop/chat-instructions.md`) and not the wiring check's page (`docs/golden-path.md`); a plain file before and after. A path that names one of these places in other capitals is no page either.";
        Assert.Contains(Definition, page, StringComparison.Ordinal);
        var run = Scalar(Step("legs"), "run")!;
        Assert.Equal(["skills/", "embedded/", "desktop/chat-instructions.md", "desktop/shell/", "desktop/resources/"], Places(run, "packed"));
        Assert.Equal(["ui/"], Places(run, "checked"));
        Assert.All(Places(run, "packed").Concat(Places(run, "checked")), place => Assert.Contains($"`{place}`", Definition, StringComparison.Ordinal));
    }

    /// <summary>
    /// DEVELOPMENT.md says that a pull request whose test is the critical tier and that changes a path under <c>docs/</c>
    /// runs the tests that carry the Pages trait beside the tier, each test once, and the deciding step reads the same
    /// folder. The page and the deciding step's comment also say which page guards the tier carries itself: the claim-order,
    /// block-clear and canonical-reads guards that read code other than the operation catalog, or a file outside <c>docs/</c>,
    /// which a change can break while it names nothing under <c>docs/</c>, and that other page guards that read code are
    /// read first at the release's pull request.
    /// </summary>
    [Fact]
    [Pages]
    public void The_page_says_a_pull_request_whose_test_is_the_tier_runs_the_pages_beside_it_when_it_touches_docs()
    {
        var page = Regex.Replace(Read(["DEVELOPMENT.md"]), @"\s+", " ");
        Assert.Contains(
            "A pull request whose test is the critical tier — a draft's push, a pull request into a release branch, the version pull request and a hotfix's — and that changes a path under `docs/` runs the tests that carry the `Pages` trait beside the tier, in the tier's own part on linux-x64, each test once (`--filter-trait \"Category=Critical\" --filter-trait \"Category=Pages\"`), so a page guard its change breaks is red on its own run; a pull request that changes nothing under `docs/` runs the tier alone.",
            page,
            StringComparison.Ordinal);
        Assert.Contains(
            "Of the other tests that read a page, the claim-order, block-clear and canonical-reads guards that also read code other than the operation catalog, or a file outside `docs/`, are in the tier too, so a change to that side alone, which names nothing under `docs/`, is red on its own run; other page guards that read code are read first at the release's pull request.",
            page,
            StringComparison.Ordinal);
        var run = Scalar(Step("legs"), "run")!;
        Assert.Contains("'docs/'", run, StringComparison.Ordinal);
        Assert.Contains(
            "the claim-order, block-clear and canonical-reads guards among them that also read code other than the operation catalog, or a file outside docs/, are in the tier too, since a change to that side alone names nothing under docs/; other page guards that read code are read first at the release's pull request",
            Regex.Replace(Regex.Replace(run, @"\n\s*# ?", " "), @"\s+", " "),
            StringComparison.Ordinal);
    }

    /// <summary>The places one of the deciding step's lists names, as written: <c>$name = @('…', '…')</c>.</summary>
    private static List<string> Places(string run, string name)
    {
        var list = Regex.Match(run, $@"\${name} = @\(((?:'[^']+'(?:, )?)+)\)");
        Assert.True(list.Success, $"the deciding step names no list ${name}");
        return [.. Regex.Matches(list.Groups[1].Value, "'([^']+)'").Select(match => match.Groups[1].Value)];
    }

    /// <summary>
    /// The tests job ends with a step that fails a part for which the version job named none of the whole suite, the
    /// critical tier and the pages: every step that tests runs on one of those words, so a set that builds and names none
    /// of them would otherwise end green having run no test. Any one of them lets the part through.
    /// </summary>
    [Theory]
    [InlineData("false", "false", "false", false)]
    [InlineData("", "", "", false)]
    [InlineData("true", "false", "false", true)]
    [InlineData("false", "true", "false", true)]
    [InlineData("false", "false", "true", true)]
    public void The_tests_job_fails_a_part_for_which_the_version_job_named_no_group_of_tests(string whole, string tier, string pages, bool passes)
    {
        var closing = Steps(Mapping(Jobs(), Testing))[^1];
        Assert.Equal("The version job named a group of tests for this part", Scalar(closing, "name"));
        Assert.Null(Node(closing, "if"));
        var env = Mapping(closing, "env");
        Assert.Equal(
            ["${{ needs.version.outputs.whole }}", "${{ needs.version.outputs.tier }}", "${{ needs.version.outputs.pages }}"],
            new[] { "WHOLE", "TIER", "PAGES" }.Select(name => Scalar(env, name)));

        var ran = RunTests(closing, [], environment: new() { ["WHOLE"] = whole, ["TIER"] = tier, ["PAGES"] = pages });

        Assert.True(passes ? ran.Exit == 0 : ran.Exit != 0, $"whole '{whole}', tier '{tier}', pages '{pages}': the step exited {ran.Exit}: {ran.Output}");
        Assert.Empty(ran.Calls);
        if (!passes)
        {
            Assert.Contains("named none of the whole suite, the critical tier and the pages", ran.Output, StringComparison.Ordinal);

            // In one annotation line, as the workflow's other refusals say theirs: a thrown error's view is wrapped to the
            // console's width, which differs by runner, and would split the sentence.
            Assert.Contains("::error title=No tests::The version job named none of the whole suite, the critical tier and the pages for this part, so it ran no test.", ran.Output, StringComparison.Ordinal);
        }
    }

    /// <summary>
    /// Each platform's critical tier says on the run's summary how many minutes it took, under the leg's own title: on a
    /// hotfix's run that is one figure a platform, so a platform whose tier grows slow shows on every such run.
    /// </summary>
    [Fact]
    public void A_hotfix_s_tier_on_each_platform_says_its_minutes_on_the_summary()
    {
        var decided = Decide(AHotfix());
        var step = Assert.Single(TestSteps(Mapping(Jobs(), Testing)), candidate => Scalar(candidate, "if") == "needs.version.outputs.tier == 'true'");

        foreach (var leg in Legs(decided.Outputs["tests"]))
        {
            var tests = RunTests(step, [[]], environment: Told(leg));
            Assert.True(tests.Exit == 0, tests.Output);
            Assert.Matches(
                $@"### {Regex.Escape(leg["rid"])} tests: the critical tier\n\nTook [0-9]+\.[0-9] minutes\.\n",
                tests.Summary.Replace("\r\n", "\n", StringComparison.Ordinal));
        }
    }

    /// <summary>
    /// Two steps of ci.yml filter the suite by trait, each by its own: the test job's step a draft's push, a pull request
    /// into a release branch, the version pull request and a hotfix's run, which is the job's whole-suite step with the
    /// tier's switch after it and, on the word of the leg's <c>with_pages</c>, the pages' switch beside it, and the step the
    /// pages set runs, which is the same step with the pages' switch after it, so all three test the same build. The
    /// whole-suite step runs one part of it, by project and namespace, and the parts together are the
    /// whole suite, as the rows on the parts below hold. The release workflow's step is the only other one that filters,
    /// and it carries the tier's filter: the tag is the tree the release's pull request tested whole, so at the tag the
    /// critical tier runs under the tag's version. Every other test step — the job's whole-suite step and the suite under a
    /// release's version — runs the whole suite.
    /// </summary>
    [Fact]
    [Critical(Family.B7, "the filtered test steps are the tier's, the pages' and the release's tier at the tag, and every other step tests the whole suite")]
    public void Only_the_steps_that_test_the_critical_tier_and_the_pages_filter_the_suite_each_by_its_own_trait()
    {
        var jobs = Jobs();
        var steps = TestSteps(Mapping(jobs, Testing));
        var tier = Assert.Single(steps, step => Scalar(step, "if") == "needs.version.outputs.tier == 'true'");
        var pages = Assert.Single(steps, step => Scalar(step, "if") == OnPages);
        var whole = Assert.Single(steps, step => Scalar(step, "if") == Whole);
        Assert.Equal(3, steps.Count);
        Assert.Contains(RanSwitch, Scalar(whole, "run"), StringComparison.Ordinal);
        Assert.Equal($"{Scalar(whole, "run")!.Replace(RanSwitch, string.Empty, StringComparison.Ordinal)} {TierSwitch} {PagesBesideSwitch}", Scalar(tier, "run"));
        Assert.Equal("${{ matrix.with_pages }}", Scalar(Mapping(tier, "env"), "WITH_PAGES"));
        Assert.Equal($"{Scalar(whole, "run")!.Replace(RanSwitch, string.Empty, StringComparison.Ordinal)} {PagesSwitch}", Scalar(pages, "run"));
        Assert.False(Tiered(Scalar(whole, "run")!) || Paged(Scalar(whole, "run")!), "the whole suite's step tests a group alone");
        Assert.False(Paged(Scalar(tier, "run")!), "the tier's step tests the pages group");
        Assert.False(Tiered(Scalar(pages, "run")!), "the pages' step tests the critical tier");

        var atTheTag = Mapping(Parse(Read(Release)), "jobs").Children.Values.Cast<YamlMappingNode>().SelectMany(TestSteps)
            .Select(step => Scalar(step, "run")!)
            .ToList();
        var atTheTagCommand = Assert.Single(atTheTag);
        Assert.Contains(TierFilter, atTheTagCommand, StringComparison.Ordinal);

        var others = jobs.Children.Values.Cast<YamlMappingNode>().SelectMany(TestSteps)
            .Where(step => step != tier && step != pages)
            .Select(step => Scalar(step, "run")!)
            .ToList();
        Assert.True(others.Count >= 2, $"Only {others.Count} other test steps were found: {string.Join(" | ", others)}");
        Assert.All(others, command => Assert.False(command.Contains("filter", StringComparison.OrdinalIgnoreCase) || Tiered(command) || Paged(command), $"'{command}' filters the suite"));
    }

    /// <summary>
    /// The record is uploaded under the name of the tree it tested, when the deciding step wrote one, and kept fourteen days,
    /// as long as a pull request may wait for its merge: a record that has gone skips nothing. The step that looks asks for
    /// that name, or for any name of that kind a run of the release's pull request kept, and no other upload of this
    /// workflow takes a name of that kind.
    /// </summary>
    [Fact]
    public void The_record_is_kept_under_its_tree_s_name_long_enough_for_a_merge()
    {
        var keeping = Assert.Single(Steps(Mapping(Jobs(), "version")), step => Scalar(step, "uses")?.StartsWith("actions/upload-artifact@", StringComparison.Ordinal) == true);
        Assert.Equal("steps.legs.outputs.record != ''", Scalar(keeping, "if"));
        var with = Mapping(keeping, "with");
        Assert.Equal("tested-tree-${{ steps.tree.outputs.tree }}", Scalar(with, "name"));
        Assert.Equal("${{ steps.legs.outputs.record }}", Scalar(with, "path"));
        Assert.Equal("14", Scalar(with, "retention-days"));
        Assert.Equal("error", Scalar(with, "if-no-files-found"));

        var looking = Scalar(Step("earlier"), "run")!;
        Assert.Contains("actions/artifacts?name=tested-tree-$($env:TREE)&", looking, StringComparison.Ordinal);
        Assert.Contains("$named = 'tested-tree-*'", looking, StringComparison.Ordinal);

        var named = Jobs().Children.Values.Cast<YamlMappingNode>()
            .SelectMany(job => Node(job, "steps") is YamlSequenceNode steps ? steps.Children.Cast<YamlMappingNode>() : [])
            .Where(step => Node(step, "with") is YamlMappingNode stepWith && Scalar(stepWith, "name")?.StartsWith("tested-tree", StringComparison.Ordinal) == true)
            .ToList();
        Assert.Single(named);
    }

    /// <summary>
    /// A push to <c>main</c> or to a release branch finds the record of its own tree by the tree's id, whatever ref the run
    /// that kept it ran on: the artifacts named by the tree, newest first, each asked about the run that kept it. An artifact
    /// that has expired is passed over without asking, and so is a run still in progress; the record of the newest run that
    /// passed is the one downloaded. Then <c>main</c> runs the version alone, and a release branch that takes <c>main</c> as it
    /// is runs nothing more, the reason naming the run, the ref it ran on and its set.
    /// </summary>
    [Theory]
    [InlineData("main", "refs/pull/9/merge", "everything", "tested")]
    [InlineData("main", "refs/pull/9/merge", "not-the-release", "tested")]
    [InlineData("main", "refs/heads/main", "everything", "tested")]
    [InlineData(ReleaseBranch, "refs/heads/main", "everything", "none")]
    [InlineData(ReleaseBranch, "refs/pull/8/merge", "linux", "none")]
    public void A_push_finds_the_record_of_its_tree_that_the_newest_run_to_pass_kept_on_any_ref(string target, string @ref, string checks, string set)
    {
        int? number = @ref.StartsWith("refs/pull/", StringComparison.Ordinal) ? int.Parse(@ref.Split('/')[2], System.Globalization.CultureInfo.InvariantCulture) : null;
        var answers = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [OfTheTree] = TreeArtifactsAnswer((303, "2026-10-22T12:00:00Z", true), (301, "2026-10-22T10:00:00Z", false), (302, "2026-10-22T11:00:00Z", false)),
            ["api repos/acme/jason/actions/runs/302"] = RunAnswer("in_progress", null),
            ["api repos/acme/jason/actions/runs/301"] = RunAnswer("completed", "success"),
        };
        var records = new Dictionary<long, string> { [302] = RecordFor(number, Tree, checks, @ref), [301] = RecordFor(number, Tree, checks, @ref) };

        var looked = Look(Facts("push", target: target), answers, records);

        Assert.True(looked.Record is not null, $"nothing was found: {looked.Outputs["found"]}");
        Assert.Equal($"run 301 on {@ref} tested tree {Tree}", looked.Outputs["found"]);
        Assert.Contains(looked.Calls, call => call.StartsWith($"run download 301 --repo acme/jason --name tested-tree-{Tree} --dir ", StringComparison.Ordinal));
        Assert.Contains("api repos/acme/jason/actions/runs/302", looked.Calls);
        Assert.DoesNotContain(looked.Calls, call => call.StartsWith("run download 302", StringComparison.Ordinal));
        // The run is named by its number in the two forms a call takes; the number alone would also match a temporary
        // directory's random name, which a call carries after --dir.
        Assert.DoesNotContain(looked.Calls, call => call.Contains("actions/runs/303", StringComparison.Ordinal) || call.StartsWith("run download 303", StringComparison.Ordinal));

        var decided = Decide(new Run("push", Target: target), looked.Record, found: looked.Outputs["found"]);

        Assert.True(decided.Outputs["set"] == set, $"a push to {target} of a tree {@ref} recorded took the set '{decided.Outputs["set"]}': {decided.Summary}");
        Assert.Contains($"run 301 on {@ref} tested tree {Tree}, which is this commit's tree, and that run ran the set {checks}", decided.Summary, StringComparison.Ordinal);
    }

    /// <summary>
    /// A record is trusted only from a run that passed, and the step asks the run, since an artifact is there from the moment
    /// its run uploads it: a run still queued or in progress, cancelled or failed has recorded nothing, and its record is not
    /// downloaded. The step says what it passed over, and a push to <c>main</c> that finds nothing runs every check.
    /// </summary>
    [Theory]
    [InlineData("queued", null, "run 301 is queued")]
    [InlineData("in_progress", null, "run 301 is in_progress")]
    [InlineData("completed", "cancelled", "run 301 concluded cancelled")]
    [InlineData("completed", "failure", "run 301 concluded failure")]
    public void A_record_whose_run_has_not_passed_is_not_found(string status, string? conclusion, string passedOver)
    {
        var answers = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [OfTheTree] = TreeArtifactsAnswer((301, "2026-10-22T10:00:00Z", false)),
            ["api repos/acme/jason/actions/runs/301"] = RunAnswer(status, conclusion),
        };

        var looked = Look(Facts("push"), answers, new Dictionary<long, string> { [301] = RecordFor(9, Tree, "everything", "refs/pull/9/merge") });

        Assert.True(looked.Record is null, $"a record was found: {looked.Outputs["found"]}");
        Assert.Contains(passedOver, looked.Outputs["found"], StringComparison.Ordinal);
        Assert.DoesNotContain(looked.Calls, call => call.StartsWith("run download", StringComparison.Ordinal));

        var decided = Decide(new Run("push"), found: looked.Outputs["found"]);
        Assert.True(decided.Outputs["set"] == "everything", $"a push to main whose tree only a run that did not pass recorded took the set '{decided.Outputs["set"]}': {decided.Summary}");
    }

    /// <summary>A push whose tree no run kept a record of finds nothing, and asks about no run.</summary>
    [Fact]
    public void A_push_whose_tree_no_run_kept_a_record_of_finds_nothing()
    {
        var answers = new Dictionary<string, string>(StringComparer.Ordinal) { [OfTheTree] = TreeArtifactsAnswer() };

        var looked = Look(Facts("push"), answers);

        Assert.True(looked.Record is null, $"a record was found: {looked.Outputs["found"]}");
        Assert.Equal([OfTheTree], looked.Calls);
        Assert.Equal($"no run that passed kept a record of tree {Tree}", looked.Outputs["found"]);
    }

    /// <summary>
    /// <c>main</c> passes over the record of a pull request into a release branch, whose ready run tested the critical tier
    /// alone, and takes an older record of the same tree that a run of the whole suite kept, if there is one; a release
    /// branch takes the newest record whatever set kept it.
    /// </summary>
    [Theory]
    [InlineData("main", true, "run 301 on refs/pull/9/merge tested tree ")]
    [InlineData("main", false, null)]
    [InlineData(ReleaseBranch, true, "run 302 on refs/pull/8/merge tested tree ")]
    public void Main_passes_over_the_record_of_a_pull_request_into_a_release_branch(string target, bool olderRecord, string? found)
    {
        var answers = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [OfTheTree] = olderRecord
                ? TreeArtifactsAnswer((302, "2026-10-22T11:00:00Z", false), (301, "2026-10-22T10:00:00Z", false))
                : TreeArtifactsAnswer((302, "2026-10-22T11:00:00Z", false)),
            ["api repos/acme/jason/actions/runs/302"] = RunAnswer("completed", "success"),
            ["api repos/acme/jason/actions/runs/301"] = RunAnswer("completed", "success"),
        };
        var records = new Dictionary<long, string>
        {
            [302] = RecordFor(8, Tree, "linux", "refs/pull/8/merge"),
            [301] = RecordFor(9, Tree, "not-the-release", "refs/pull/9/merge"),
        };

        var looked = Look(Facts("push", target: target), answers, records);

        if (found is null)
        {
            Assert.True(looked.Record is null, $"a record was found: {looked.Outputs["found"]}");
            Assert.Contains("run 302 on refs/pull/8/merge tested the critical tier alone, into a release branch", looked.Outputs["found"], StringComparison.Ordinal);
        }
        else
        {
            Assert.True(looked.Record is not null, $"nothing was found: {looked.Outputs["found"]}");
            Assert.Equal(found + Tree, looked.Outputs["found"]);
        }
    }

    /// <summary>
    /// A push to the release's pull request once it is ready finds the newest record its own runs on its branch kept: one
    /// another pull request kept on a branch of the same name is passed over, and so is an artifact that has expired.
    /// </summary>
    [Fact]
    public void A_push_to_the_release_s_pull_request_finds_its_own_newest_record()
    {
        var answers = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["api repos/acme/jason/actions/workflows/ci.yml/runs?event=pull_request&branch=release%2F0.15&status=success&per_page=20"] = RunsAnswer(403, 402, 401),
            ["api repos/acme/jason/actions/runs/403/artifacts?per_page=100"] = RunArtifactsAnswer(("linux-x64", false), ($"tested-tree-{AnotherTree}", false)),
            ["api repos/acme/jason/actions/runs/402/artifacts?per_page=100"] = RunArtifactsAnswer(($"tested-tree-{Tree}", true)),
            ["api repos/acme/jason/actions/runs/401/artifacts?per_page=100"] = RunArtifactsAnswer(("linux-x64", false), ($"tested-tree-{Tree}", false)),
        };
        var records = new Dictionary<long, string> { [403] = RecordFor(8, AnotherTree), [401] = RecordFor(7, Tree) };

        var looked = Look(Facts("pull_request", "synchronize", "false", branch: ReleaseBranch), answers, records);

        Assert.True(looked.Record is not null, $"nothing was found: {looked.Outputs["found"]}");
        Assert.Equal(7, (int?)JsonNode.Parse(looked.Record!)!["pull_request"]);
        Assert.Equal($"run 401 of pull request #7 tested tree {Tree}", looked.Outputs["found"]);
        Assert.Contains(looked.Calls, call => call.StartsWith($"run download 401 --repo acme/jason --name tested-tree-{Tree} --dir ", StringComparison.Ordinal));
        Assert.DoesNotContain(looked.Calls, call => call.StartsWith("run download 402", StringComparison.Ordinal));
    }

    /// <summary>
    /// A push takes a record only from a run of this repository. A pull request from a fork runs the fork's own workflow,
    /// which could keep a record claiming any tree under any tree's name; the run that kept it says where its head came
    /// from, and a run from anywhere else is passed over without its record being downloaded, and named in what the step
    /// says. An older record this repository's own run kept of the same tree is found as before. A run whose head
    /// repository is gone, as a fork's is once it is deleted, is no more believed than a fork's.
    /// </summary>
    [Theory]
    [InlineData(true, AFork)]
    [InlineData(false, AFork)]
    [InlineData(false, null)]
    public void A_push_passes_over_a_record_a_run_from_another_repository_kept(bool ownRecord, string? from)
    {
        var answers = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [OfTheTree] = ownRecord
                ? TreeArtifactsAnswer((302, "2026-10-22T11:00:00Z", false), (301, "2026-10-22T10:00:00Z", false))
                : TreeArtifactsAnswer((302, "2026-10-22T11:00:00Z", false)),
            ["api repos/acme/jason/actions/runs/302"] = RunAnswer("completed", "success", from),
            ["api repos/acme/jason/actions/runs/301"] = RunAnswer("completed", "success"),
        };
        var records = new Dictionary<long, string>
        {
            [302] = RecordFor(9, Tree, "everything", "refs/pull/9/merge"),
            [301] = RecordFor(8, Tree, "everything", "refs/pull/8/merge"),
        };

        var looked = Look(Facts("push"), answers, records);

        Assert.DoesNotContain(looked.Calls, call => call.StartsWith("run download 302", StringComparison.Ordinal));
        if (ownRecord)
        {
            Assert.True(looked.Record is not null, $"nothing was found: {looked.Outputs["found"]}");
            Assert.Equal($"run 301 on refs/pull/8/merge tested tree {Tree}", looked.Outputs["found"]);
            return;
        }

        Assert.True(looked.Record is null, $"a record was found: {looked.Outputs["found"]}");
        Assert.Contains($"run 302 ran from {from ?? Gone}, not from this repository", looked.Outputs["found"], StringComparison.Ordinal);
        var decided = Decide(new Run("push"), found: looked.Outputs["found"]);
        Assert.True(decided.Outputs["set"] == "everything", $"a push to main whose tree only a fork's run recorded took the set '{decided.Outputs["set"]}': {decided.Summary}");
    }

    /// <summary>
    /// A push to the release's pull request takes a record only from a run of this repository: a fork's branch may carry
    /// the release branch's name, and its run a record naming this pull request's number. Its run is passed over before
    /// its artifacts are asked about, and named in what the step says; this repository's own older record is found as
    /// before. A run whose head repository is gone, as a fork's is once it is deleted, is no more believed than a fork's.
    /// </summary>
    [Theory]
    [InlineData(true, AFork)]
    [InlineData(false, AFork)]
    [InlineData(false, null)]
    public void A_push_to_the_release_s_pull_request_passes_over_a_record_a_run_from_another_repository_kept(bool ownRecord, string? from)
    {
        var runs = "api repos/acme/jason/actions/workflows/ci.yml/runs?event=pull_request&branch=release%2F0.15&status=success&per_page=20";
        var answers = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [runs] = ownRecord ? RunsAnswerFrom((403, from), (401, ThisRepository)) : RunsAnswerFrom((403, from)),
            ["api repos/acme/jason/actions/runs/403/artifacts?per_page=100"] = RunArtifactsAnswer(($"tested-tree-{Tree}", false)),
            ["api repos/acme/jason/actions/runs/401/artifacts?per_page=100"] = RunArtifactsAnswer(($"tested-tree-{Tree}", false)),
        };
        var records = new Dictionary<long, string> { [403] = RecordFor(PullRequestNumber, Tree), [401] = RecordFor(PullRequestNumber, Tree) };

        var looked = Look(Facts("pull_request", "synchronize", "false", branch: ReleaseBranch), answers, records);

        Assert.DoesNotContain(looked.Calls, call => call.Contains("actions/runs/403", StringComparison.Ordinal) || call.StartsWith("run download 403", StringComparison.Ordinal));
        if (ownRecord)
        {
            Assert.True(looked.Record is not null, $"nothing was found: {looked.Outputs["found"]}");
            Assert.Equal($"run 401 of pull request #{PullRequest} tested tree {Tree}", looked.Outputs["found"]);
            return;
        }

        Assert.True(looked.Record is null, $"a record was found: {looked.Outputs["found"]}");
        Assert.Equal($"no passing run of pull request #{PullRequest} kept a record of its tree (run 403 ran from {from ?? Gone}, not from this repository)", looked.Outputs["found"]);
        var decided = Decide(new Run("pull_request", "synchronize", "false", Branch: ReleaseBranch), found: looked.Outputs["found"]);
        Assert.True(decided.Outputs["set"] == "everything", $"a push to the release's pull request whose tree only a run from elsewhere recorded took the set '{decided.Outputs["set"]}': {decided.Summary}");
    }

    /// <summary>
    /// Whatever goes wrong while looking — no answer, a download that fails — is an answer of nothing found, and the step still
    /// succeeds: the step after it skips nothing on nothing found, which is the failure that costs only minutes.
    /// </summary>
    [Theory]
    [InlineData("push", false)]
    [InlineData("push", true)]
    [InlineData("pull_request", false)]
    public void Any_failure_while_looking_is_an_answer_of_nothing_found(string @event, bool downloadFails)
    {
        var answers = new Dictionary<string, string>(StringComparer.Ordinal);
        if (downloadFails)
        {
            answers[OfTheTree] = TreeArtifactsAnswer((301, "2026-10-22T10:00:00Z", false));
            answers["api repos/acme/jason/actions/runs/301"] = RunAnswer("completed", "success");
        }

        var looked = Look(@event == "push" ? Facts("push") : Facts("pull_request", "synchronize", "false", branch: ReleaseBranch), answers);

        Assert.True(looked.Record is null, $"a record was found: {looked.Outputs["found"]}");
        Assert.False(string.IsNullOrWhiteSpace(looked.Outputs["found"]), "the step does not say what it found");
    }

    /// <summary>
    /// A draft's push, the ready flip, an opened or reopened pull request, a push to a ready pull request that is not the
    /// release's into <c>main</c>, and a run started by hand look for nothing: their set is the same whatever was found.
    /// </summary>
    [Theory]
    [InlineData("pull_request", "synchronize", "true", "main", ReleaseBranch)]
    [InlineData("pull_request", "ready_for_review", "false", "main", ReleaseBranch)]
    [InlineData("pull_request", "opened", "false", "main", ReleaseBranch)]
    [InlineData("pull_request", "reopened", "false", "main", ReleaseBranch)]
    [InlineData("pull_request", "synchronize", "false", "main", FeatureBranch)]
    [InlineData("pull_request", "synchronize", "false", ReleaseBranch, FeatureBranch)]
    [InlineData("workflow_dispatch", "", "", "main", "")]
    public void A_run_whose_set_no_earlier_run_can_change_looks_for_nothing(string @event, string action, string draft, string target, string branch)
    {
        var looked = Look(Facts(@event, action, draft, target, branch), new Dictionary<string, string>(StringComparer.Ordinal));

        Assert.True(looked.Calls.Count == 0, $"it asked: {string.Join(" | ", looked.Calls)}");
        Assert.Null(looked.Record);
    }

    /// <summary>
    /// The job standing in for a skipped check reports it under the check's own name, as a success whose one step says why. It
    /// checks out nothing and builds nothing, and it runs only when the version job hands it a check.
    /// </summary>
    [Fact]
    public void The_stand_in_reports_a_skipped_check_under_its_own_name_and_says_why()
    {
        var job = Mapping(Jobs(), StandIn);

        Assert.Equal("${{ matrix.check }}", Scalar(job, "name"));
        Assert.Equal("version", Scalar(job, "needs"));
        Assert.Equal(Skipping, Scalar(job, "if"));
        Assert.Equal("ubuntu-latest", Scalar(job, "runs-on"));
        Assert.Equal("${{ fromJSON(needs.version.outputs.skipped) }}", Scalar(Mapping(job, "strategy"), "matrix"));

        var step = Assert.Single(Steps(job));
        Assert.Null(Scalar(step, "uses"));
        Assert.Equal("${{ matrix.why }}", Scalar(Mapping(step, "env"), "WHY"));
        Assert.Contains("$WHY", Scalar(step, "run"), StringComparison.Ordinal);
    }

    /// <summary>
    /// Every job but the version job's runs on one of its words: the platform's tests and its check on <c>build</c>, its
    /// package on <c>package</c>, which the pages set leaves out, the Linux set's other jobs on <c>linux</c>, the desktop's
    /// on <c>desktop</c>, which the pages set runs too, the jobs only a run of every check needs on <c>full</c>, and the
    /// stand-in on <c>skipping</c>.
    /// </summary>
    [Fact]
    public void Every_job_runs_on_one_of_the_version_job_s_words()
    {
        var conditions = Jobs().Children.ToDictionary(pair => pair.Key.ToString(), pair => Scalar((YamlMappingNode)pair.Value, "if"), StringComparer.Ordinal);

        var expected = new Dictionary<string, string?>(StringComparer.Ordinal)
        {
            ["version"] = null,
            ["release-stamp"] = Full,
            [Packaging] = Package,
            [Testing] = Build,
            [Platform] = Always,
            ["older-windows"] = Full,
            ["update-end-to-end"] = Linux,
            ["install-sh"] = Linux,
            ["union-windows"] = Full,
            ["union-macos"] = Full,
            ["ui"] = Linux,
            ["desktop"] = Desktop,
            [StandIn] = Skipping,
        };
        Assert.Equal(expected.OrderBy(pair => pair.Key, StringComparer.Ordinal), conditions.OrderBy(pair => pair.Key, StringComparer.Ordinal));
    }

    /// <summary>
    /// The proof of the Codex host, a workflow of its own, reports under no name <c>main</c>'s ruleset waits for, so it is
    /// never taken for one of CI's checks, and DEVELOPMENT.md says that nothing requires it.
    /// </summary>
    [Fact]
    [Pages]
    public void The_proof_of_the_codex_host_is_no_check_a_merge_waits_for()
    {
        var names = Mapping(Parse(Read(CodexSandboxWorkflowTests.Workflow)), "jobs").Children.Values.Cast<YamlMappingNode>().Select(job => Scalar(job, "name")).ToList();

        Assert.All(names, name => Assert.False(string.IsNullOrEmpty(name)));
        Assert.Empty(names.Intersect([.. Required, "install.sh on macos"], StringComparer.Ordinal));
        Assert.Contains(
            "No ruleset requires any check of `.github/workflows/codex-sandbox.yml`",
            Read(["DEVELOPMENT.md"]).ReplaceLineEndings(" "),
            StringComparison.Ordinal);
    }

    /// <summary>
    /// One job runs all of the UI's checks, in the order ui/README.md gives them: the install, the static checks, the unit
    /// and screen layers, the build and its package, and the browser smoke against the runtime the job built. None of
    /// them may fail without failing the job, and none may be skipped: the steps that run them carry no condition of
    /// their own, and the job carries no <c>continue-on-error</c>.
    /// </summary>
    [Fact]
    public void The_ui_job_runs_every_layer_of_the_ui_s_tests_in_order()
    {
        var job = Mapping(Jobs(), "ui");
        var steps = Steps(job);
        var commands = new[] { "npm ci", "npm run check", "npm test", "npm run build", "npm run package", "npm run e2e" };
        static List<string> Lines(YamlMappingNode step) => [.. (Scalar(step, "run") ?? "").Split('\n').Select(line => line.Trim())];
        var runs = steps.SelectMany(Lines).ToList();

        var order = commands.Select(command => runs.IndexOf(command)).ToList();

        Assert.DoesNotContain(-1, order);
        Assert.Equal(order.Order(), order);
        Assert.All(steps.Where(step => Scalar(step, "run") is not null), step => Assert.Null(Node(step, "continue-on-error")));
        Assert.All(steps.Where(step => Lines(step).Intersect(commands, StringComparer.Ordinal).Any()), step => Assert.Null(Node(step, "if")));
        Assert.Null(Node(job, "continue-on-error"));
    }

    /// <summary>
    /// The system packages the browser asks for may fail to install without failing the job: on 2026-11-11 the hosted
    /// runners could not resolve the package servers' names for hours. Both steps that install them fall back to the
    /// browser alone and say so in a warning, and the browser smoke after them, which carries no condition, is what
    /// proves the browser starts. Nothing in the job continues on an error.
    /// </summary>
    [Fact]
    public void A_browser_whose_system_packages_cannot_be_installed_is_left_to_the_smoke()
    {
        var job = Mapping(Jobs(), "ui");
        var steps = Steps(job);
        var smoke = steps.FindIndex(step => Scalar(step, "name") == "Browser smoke");
        Assert.True(smoke >= 0);
        Assert.Equal("npm run e2e", Scalar(steps[smoke], "run")?.Trim());
        Assert.Null(Node(steps[smoke], "if"));

        foreach (var (name, install) in new[]
        {
            ("Browser", "npx playwright install --with-deps chromium firefox webkit"),
            ("Browser's system libraries", "npx playwright install-deps chromium firefox webkit"),
        })
        {
            var index = steps.FindIndex(step => Scalar(step, "name") == name);
            Assert.InRange(index, 0, smoke - 1);
            Assert.Equal("bash", Scalar(steps[index], "shell"));
            var lines = Scalar(steps[index], "run")!.Split('\n')
                .Select(line => line.Trim())
                .Where(line => line.Length > 0)
                .ToList();
            Assert.Equal($"if ! {install}; then", lines[0]);
            Assert.StartsWith("echo \"::warning title=Browser's system packages::", lines[1], StringComparison.Ordinal);
            Assert.EndsWith("the browser smoke decides.\"", lines[1], StringComparison.Ordinal);
            Assert.Equal("npx playwright install chromium firefox webkit", lines[2]);
            Assert.Equal("fi", lines[3]);
            Assert.Equal(4, lines.Count);
        }

        Assert.All(steps, step => Assert.Null(Node(step, "continue-on-error")));
        Assert.Null(Node(job, "continue-on-error"));
    }

    /// <summary>
    /// The browser smoke runs the sealed probe, a hostile page in the console's frame, which runs nowhere but here: the
    /// step names it, and the three engines it runs in are installed and cached under a key of their own, so a cache that
    /// holds one engine is never taken for one that holds three.
    /// </summary>
    [Fact]
    public void The_browser_smoke_runs_the_sealed_probe_in_three_engines()
    {
        var steps = Steps(Mapping(Jobs(), "ui"));
        var smoke = steps.Single(step => Scalar(step, "name") == "Browser smoke");
        Assert.Equal("1", Scalar(Mapping(smoke, "env"), "JASON_SEALED_PROBE"));
        var cache = steps.Single(step => Scalar(step, "id") == "browser");
        Assert.StartsWith("playwright-chromium-firefox-webkit-", Scalar(Mapping(cache, "with"), "key"), StringComparison.Ordinal);
    }

    /// <summary>
    /// One job runs the desktop application's checks, in the order desktop/README.md gives them: the install, the
    /// type-check and the Node tests, in the desktop's own folder, on a node of 22 or later, which runs the tests' TypeScript
    /// as it is. No test starts a window, so the install fetches no Electron binary; one step before the Node tests fetches
    /// it, by the electron package's own installer, for the rows that run code under it as Node, and the Node tests are
    /// told that its absence is a failure there, never a skip. None of the steps may fail without failing the job, and
    /// none is skipped but on the pages set, which runs the install and the page tests alone of them.
    /// </summary>
    [Fact]
    public void The_desktop_job_runs_the_install_the_type_check_and_the_node_tests_in_order()
    {
        var job = Mapping(Jobs(), "desktop");
        Assert.Equal("The desktop on ubuntu", Scalar(job, "name"));
        Assert.Equal(Desktop, Scalar(job, "if"));
        Assert.Equal("ubuntu-latest", Scalar(job, "runs-on"));
        Assert.Equal("desktop", Scalar(Mapping(Mapping(job, "defaults"), "run"), "working-directory"));
        Assert.Equal("1", Scalar(Mapping(job, "env"), "ELECTRON_SKIP_BINARY_DOWNLOAD"));
        Assert.Equal("read", Scalar(Mapping(job, "permissions"), "contents"));

        var steps = Steps(job);
        var commands = new[] { "npm ci", "npm run check", "npm test" };
        var runs = steps.Select(step => Scalar(step, "run")?.Trim()).ToList();
        var order = commands.Select(command => runs.IndexOf(command)).ToList();
        Assert.DoesNotContain(-1, order);
        Assert.Equal(order.Order(), order);

        var electron = runs.IndexOf("node node_modules/electron/install.js");
        Assert.InRange(electron, order[0] + 1, order[2] - 1);
        Assert.Equal("", Scalar(Mapping(steps[electron], "env"), "ELECTRON_SKIP_BINARY_DOWNLOAD"));
        Assert.Equal(NotOnPages, Scalar(steps[electron], "if"));
        Assert.Equal("1", Scalar(Mapping(steps[order[2]], "env"), "JASON_DESKTOP_ELECTRON_REQUIRED"));

        var node = steps.FindIndex(step => Scalar(step, "uses")?.StartsWith("actions/setup-node@", StringComparison.Ordinal) == true);
        Assert.InRange(node, 0, order[0] - 1);
        var with = Mapping(steps[node], "with");
        Assert.InRange(int.Parse(Scalar(with, "node-version")!, System.Globalization.CultureInfo.InvariantCulture), 22, int.MaxValue);
        Assert.Equal("desktop/package-lock.json", Scalar(with, "cache-dependency-path"));

        Assert.All(steps.Where(step => Scalar(step, "run") is not null), step => Assert.Null(Node(step, "continue-on-error")));
        Assert.Null(Node(steps[order[0]], "if"));
        Assert.Equal(NotOnPages, Scalar(steps[order[1]], "if"));
        Assert.Equal(NotOnPages, Scalar(steps[order[2]], "if"));
        Assert.Null(Node(job, "continue-on-error"));
    }

    /// <summary>
    /// On the pages set the desktop's job runs its install, the desktop's page tests — the test files named
    /// <c>*-pages.test.ts</c>, by a script of their own, which needs neither zsh nor Electron's binary — and the download
    /// address's tests, whose every test reads <c>docs/INSTALL.md</c>; nothing else of it runs: no type check, no zsh, no
    /// Electron binary, no whole <c>npm test</c>, no package and no apt index. Every other set that runs the job runs every
    /// step of it but the page tests alone, which its whole <c>npm test</c> runs among the rest.
    /// </summary>
    [Fact]
    public void On_the_pages_set_the_desktop_job_runs_its_install_its_page_tests_and_the_download_address_s_tests_alone()
    {
        var steps = Steps(Mapping(Jobs(), "desktop"));
        var onPages = Decide(APagesChange()).Outputs;
        Assert.Equal("true", onPages["desktop"]);

        string Says(YamlMappingNode step) => Scalar(step, "uses") ?? Scalar(step, "run")!.Trim();
        Assert.Equal(
            ["actions/checkout@v7", "actions/setup-node@v5", "npm ci", "npm run test:pages", "node --test"],
            steps.Where(step => DesktopStepRuns(step, onPages)).Select(Says));

        var pages = Assert.Single(steps, step => Scalar(step, "run")?.Trim() == "npm run test:pages");
        Assert.Equal(OnPages, Scalar(pages, "if"));
        Assert.Null(Node(pages, "env"));
        Assert.Null(Node(pages, "continue-on-error"));
        Assert.Equal(steps.FindIndex(step => Scalar(step, "run")?.Trim() == "npm ci") + 1, steps.IndexOf(pages));

        foreach (var kind in new[] { "a draft's push into main", "a push to main" })
        {
            var said = Decide(Kinds[kind].Run).Outputs;
            Assert.Equal(("true", "false"), (said["desktop"], said["pages"]));
            Assert.Equal(steps.Where(step => step != pages), steps.Where(step => DesktopStepRuns(step, said)));
        }

        var scripts = JsonNode.Parse(Read(["desktop", "package.json"]))!["scripts"]!;
        Assert.Equal(((string?)scripts["test"])!.Replace("\"test/*.test.ts\"", "\"test/*-pages.test.ts\"", StringComparison.Ordinal), (string?)scripts["test:pages"]);
        Assert.Contains("\"test/*-pages.test.ts\"", (string?)scripts["test:pages"], StringComparison.Ordinal);
    }

    /// <summary>
    /// The download address's short paths, <c>get/</c>, are tested by Node's own runner in the desktop job, which already
    /// has a node of 22.13 or later, the first 22 to run <c>node:sqlite</c> without a flag: a step of its own, in its own
    /// folder, after the node is set up, which neither fails quietly nor is skipped. <c>get/</c> has no dependencies, so
    /// nothing is installed for it. Pinned by its text: node may be absent where these tests run.
    /// </summary>
    [Fact]
    public void The_download_address_is_tested_by_node_in_the_desktop_job()
    {
        var steps = Steps(Mapping(Jobs(), "desktop"));
        var testing = Assert.Single(steps, step => Scalar(step, "name") == "The download address's tests");
        Assert.Equal("node --test", Scalar(testing, "run")?.Trim());
        Assert.Equal("get", Scalar(testing, "working-directory"));
        Assert.Null(Node(testing, "if"));
        Assert.Null(Node(testing, "continue-on-error"));

        var node = steps.FindIndex(step => Scalar(step, "uses")?.StartsWith("actions/setup-node@", StringComparison.Ordinal) == true);
        Assert.InRange(steps.IndexOf(testing), node + 1, steps.Count - 1);
    }

    /// <summary>
    /// Every plugin package's JavaScript is parsed by node, on the one runner that has it, before the runtime is built and
    /// anything of the UI is installed, so a syntax error is reported in seconds rather than after a full build: the files
    /// are found under <c>plugins/*/</c>, so a package joins by being there, and the step names none. Pinned by its text:
    /// node may be absent where these tests run. The node it runs is 22 or later: the plugin files are ES modules with no
    /// <c>package.json</c> to say so, and <c>node --check</c> parses them only through node's detection of module syntax,
    /// which an older node does not do, so it would refuse every <c>import</c> as a syntax error.
    /// </summary>
    [Fact]
    public void Every_plugin_package_s_javascript_is_parsed_by_node_whichever_packages_there_are()
    {
        var steps = Steps(Mapping(Jobs(), "ui"));
        var parsing = Assert.Single(steps, step => Scalar(step, "name") == "Every plugin's JavaScript parses");
        var run = Scalar(parsing, "run")!.Trim();
        Assert.Equal("find plugins/*/ -name '*.js' -print0 | xargs -0 -r -n1 node --check", run);
        Assert.Equal("bash", Scalar(parsing, "shell"));
        Assert.Equal(".", Scalar(parsing, "working-directory"));

        var node = steps.FindIndex(step => Scalar(step, "uses")?.StartsWith("actions/setup-node@", StringComparison.Ordinal) == true);
        Assert.True(node >= 0);
        Assert.InRange(int.Parse(Scalar(Mapping(steps[node], "with"), "node-version")!, System.Globalization.CultureInfo.InvariantCulture), 22, int.MaxValue);
        var build = steps.FindIndex(step => Scalar(step, "run")?.StartsWith("dotnet build ", StringComparison.Ordinal) == true);
        var install = steps.FindIndex(step => Scalar(step, "run") == "npm ci");
        Assert.True(node >= 0 && build >= 0 && install >= 0);
        Assert.InRange(steps.IndexOf(parsing), node + 1, Math.Min(build, install) - 1);

        var packages = Directory.GetDirectories(Path.Combine(RepositoryRoot(), "plugins")).Select(Path.GetFileName).OfType<string>().ToList();
        Assert.NotEmpty(packages);
        Assert.All(packages, package => Assert.DoesNotContain(package, run, StringComparison.Ordinal));
    }

    /// <summary>
    /// Claude Code's plugin of Jason, <c>embedded/claude-code/</c>, is tested by Claude Code's own runner in the UI's job,
    /// which every run of the Linux set and of every check makes: one step downloads the linux-x64 binary of the version
    /// that step names, the one place in the workflow it is pinned, from the vendor's release host, with that version's
    /// own manifest, checks the binary's sha256 against the manifest before it reaches the PATH, and runs nothing it
    /// downloaded: no install script, and no other release; the next runs <c>claude plugin test</c> over the plugin's
    /// folder, which exits 1 when a test fails. Both downloads are retried in the form the SDK's install retries its own.
    /// Neither step is skipped nor fails quietly, both run before the runtime's build, and both keep the background
    /// updater and every nonessential request off, so a run keeps the version it placed. No other job runs them, and
    /// DEVELOPMENT.md and the plugin's README say the same. Pinned by its text: Claude Code may be absent where these
    /// tests run.
    /// </summary>
    [Fact]
    [Pages]
    public void The_claude_code_plugin_s_tests_run_in_the_ui_job_under_a_pinned_claude_code()
    {
        var steps = Steps(Mapping(Jobs(), "ui"));
        var install = Assert.Single(steps, step => Scalar(step, "name") == "Install Claude Code for its plugin's tests");
        var testing = Assert.Single(steps, step => Scalar(step, "name") == "Claude Code's plugin tests");

        var version = Scalar(Mapping(install, "env"), "CLAUDE_CODE_VERSION");
        Assert.Matches(@"^\d+\.\d+\.\d+$", version);
        var installing = Scalar(install, "run")!.Split('\n').Select(line => line.Trim()).Where(line => line.Length > 0).ToList();

        // The whole step, line by line, so an added line, a re-read checksum or a check that no longer stops the step turns
        // this red. Two downloads, the pinned version's manifest and its linux-x64 binary, each retried as the SDK's
        // install retries its own, a dropped or refused connection included; the manifest is the pinned version's and
        // names a sha256 for linux-x64; the binary matches it before it is made executable and put on the PATH; each
        // check that fails stops the step.
        const string Retried = "curl --fail --silent --show-error --location --retry 3 --retry-all-errors --retry-delay 5";
        Assert.Contains($"{Retried} --output \"$script\" https://dot.net/v1/dotnet-install.sh", Read([".github", "actions", "setup-dotnet", "action.yml"]), StringComparison.Ordinal);
        Assert.Equal(
            new[]
            {
                "set -euo pipefail",
                "release=\"https://downloads.claude.ai/claude-code-releases/$CLAUDE_CODE_VERSION\"",
                "install=\"$RUNNER_TEMP/claude-code\"",
                "mkdir -p \"$install\"",
                $"{Retried} --output \"$install/manifest.json\" \"$release/manifest.json\"",
                "[[ \"$(jq --raw-output '.version' \"$install/manifest.json\")\" == \"$CLAUDE_CODE_VERSION\" ]] || { echo \"The manifest at $release/manifest.json is not Claude Code $CLAUDE_CODE_VERSION's.\" >&2; exit 1; }",
                "checksum=$(jq --raw-output '.platforms[\"linux-x64\"].checksum // empty' \"$install/manifest.json\")",
                "[[ \"$checksum\" =~ ^[a-f0-9]{64}$ ]] || { echo \"The manifest of Claude Code $CLAUDE_CODE_VERSION names no sha256 for linux-x64.\" >&2; exit 1; }",
                $"{Retried} --output \"$install/claude\" \"$release/linux-x64/claude\"",
                "echo \"$checksum  $install/claude\" | sha256sum --check --strict || { echo \"Claude Code $CLAUDE_CODE_VERSION's linux-x64 binary does not match the sha256 its manifest names.\" >&2; exit 1; }",
                "chmod +x \"$install/claude\"",
                "echo \"$install\" >> \"$GITHUB_PATH\"",
            },
            installing);

        // Nothing downloaded is run: no install script, no install subcommand, no other release than the pinned one.
        Assert.DoesNotContain(installing, line => line.Contains("install.sh", StringComparison.Ordinal) || line.Contains("| bash", StringComparison.Ordinal));
        Assert.DoesNotContain(installing, line => line.StartsWith("claude", StringComparison.Ordinal) || line.StartsWith("\"$install/claude\"", StringComparison.Ordinal));
        Assert.DoesNotContain(installing, line => line.Contains("/latest", StringComparison.Ordinal) || line.Contains("/stable", StringComparison.Ordinal));
        Assert.Equal("claude plugin test embedded/claude-code", Scalar(testing, "run")?.Trim());

        foreach (var step in new[] { install, testing })
        {
            Assert.Equal("bash", Scalar(step, "shell"));
            Assert.Equal(".", Scalar(step, "working-directory"));
            Assert.Null(Node(step, "if"));
            Assert.Null(Node(step, "continue-on-error"));
            Assert.Equal("1", Scalar(Mapping(step, "env"), "DISABLE_AUTOUPDATER"));
            Assert.Equal("1", Scalar(Mapping(step, "env"), "CLAUDE_CODE_DISABLE_NONESSENTIAL_TRAFFIC"));
        }

        var build = steps.FindIndex(step => Scalar(step, "run")?.StartsWith("dotnet build ", StringComparison.Ordinal) == true);
        Assert.Equal(steps.IndexOf(install) + 1, steps.IndexOf(testing));
        Assert.InRange(steps.IndexOf(testing), 0, build - 1);

        var workflow = Read(Ci);
        Assert.Single(Regex.Matches(workflow, "claude plugin test"));
        Assert.Single(Regex.Matches(workflow, "CLAUDE_CODE_VERSION:"));
        Assert.Single(Regex.Matches(workflow, Regex.Escape(version!)));
        Assert.DoesNotContain("claude.ai/install.sh", workflow, StringComparison.Ordinal);

        const string Placed = "its linux-x64 binary downloaded from the vendor's release host and checked against that version's manifest, with no install script run";
        var page = Regex.Replace(Read(["DEVELOPMENT.md"]), @"\s+", " ");
        Assert.Contains("Claude Code's plugin: `claude plugin test embedded/claude-code`", page, StringComparison.Ordinal);
        Assert.Contains("under the Claude Code version `.github/workflows/ci.yml` pins, " + Placed, page, StringComparison.Ordinal);
        Assert.Equal(2, Regex.Matches(page, Regex.Escape("the UI's checks with Claude Code's plugin tests")).Count);
        Assert.DoesNotContain(version!, page, StringComparison.Ordinal);
        var readme = Regex.Replace(Read(["embedded", "claude-code", "README.md"]), @"\s+", " ");
        Assert.Contains("CI runs the tests in the UI's job", readme, StringComparison.Ordinal);
        Assert.Contains("under the Claude Code version `.github/workflows/ci.yml` pins, " + Placed, readme, StringComparison.Ordinal);
    }

    /// <summary>
    /// install.sh's job is the apt route's leg, run against the deb and the index the desktop job built and uploaded, and
    /// then the leg that opens that deb's Jason Desktop by <c>jason ui open</c>: it needs that job, runs on the Linux set's
    /// word, and has no condition of its own on a step, so whenever the desktop job packages this one runs too, and a
    /// change to the install line, the package, a link or a leg is never passed by a skip. The desktop job packages on
    /// every set it runs on but the pages set, which runs neither the Linux set nor this job.
    /// </summary>
    [Fact]
    public void The_install_line_s_job_runs_whenever_the_desktop_job_packages_against_what_it_uploaded()
    {
        var job = Mapping(Jobs(), "install-sh");
        var desktop = Mapping(Jobs(), "desktop");
        Assert.Equal(["version", "desktop"], Assert.IsType<YamlSequenceNode>(Node(job, "needs")).Children.Select(need => need.ToString()));
        Assert.Equal(Linux, Scalar(job, "if"));
        Assert.Equal(Desktop, Scalar(desktop, "if"));
        var packaging = Assert.Single(Steps(desktop), step => Scalar(step, "uses") == "./.github/actions/package");
        Assert.Equal(NotOnPages, Scalar(packaging, "if"));
        foreach (var kind in new[] { "a draft's push into main", "a push to main", "marking a pull request into main that changes pages alone ready", "marking the version pull request ready" })
        {
            // The Linux set's word is the desktop's word on every set but the pages set, where the desktop does not package.
            var said = Decide(Kinds[kind].Run).Outputs;
            Assert.Equal(said["linux"] == "true", said["desktop"] == "true" && said["pages"] != "true");
        }

        Assert.Null(Node(job, "continue-on-error"));
        var steps = Steps(job);
        Assert.All(steps, step => Assert.Null(Node(step, "if")));
        Assert.All(steps, step => Assert.Null(Node(step, "continue-on-error")));
        // The deb alone: the leg makes its own key and both releases, so nothing else of the desktop job's is read, and it
        // is called with the one folder it takes (a second argument ends it with its usage line).
        Assert.Equal(
            ["ci-desktop-linux-x64-desktop"],
            steps.Where(step => Scalar(step, "uses") == "actions/download-artifact@v7").Select(step => Scalar(Mapping(step, "with"), "name")));
        Assert.EndsWith("bash .github/scripts/test-apt-route.sh apt", (Scalar(steps[^2], "run") ?? "").Trim(), StringComparison.Ordinal);
        Assert.Equal("bash .github/scripts/test-desktop-link.sh apt", (Scalar(steps[^1], "run") ?? "").Trim());
    }

    /// <summary>
    /// What CI uploads is kept three days: it exists for the jobs of the same run and for a person looking at a failure.
    /// The packaging action is shared with the release, whose calls name no retention, and the action's default, 0, is
    /// upload-artifact's own word for the repository's retention — so a release keeps what it always kept, the desktop's
    /// packages included.
    /// </summary>
    [Fact]
    public void Ci_keeps_what_it_uploads_three_days_and_a_release_what_it_always_kept()
    {
        var action = Parse(Read(Action));
        var retention = Mapping(Mapping(action, "inputs"), "retention-days");
        Assert.Equal("0", Scalar(retention, "default"));
        // The platform's upload, and the desktop's three: Windows' and the Macs', which only a release's calls make, and
        // Linux's, which CI's desktop job makes too, kept three days as everything CI uploads.
        var uploads = Assert.IsType<YamlSequenceNode>(Node(Mapping(action, "runs"), "steps")).Children.Cast<YamlMappingNode>()
            .Where(step => Scalar(step, "uses")?.StartsWith("actions/upload-artifact@", StringComparison.Ordinal) == true)
            .ToList();
        Assert.Equal(4, uploads.Count);
        Assert.All(uploads, upload => Assert.Equal("${{ inputs.retention-days }}", Scalar(Mapping(upload, "with"), "retention-days")));

        var ci = PackagingCalls(Ci);
        Assert.NotEmpty(ci);
        Assert.All(ci, call => Assert.Equal("3", Scalar(Mapping(call, "with"), "retention-days")));

        var release = PackagingCalls(Release);
        Assert.NotEmpty(release);
        Assert.All(release, call => Assert.Null(Scalar(Mapping(call, "with"), "retention-days")));
    }

    // --- a failed test run again ---------------------------------------------------------------------------------

    /// <summary>
    /// Every step of ci.yml that tests runs the suite through one script, which hands each <c>dotnet test</c> the test
    /// platform's own repeat: a failed test is run again, alone, at most twice. The whole suite's step and the suite under a
    /// release's version filter nothing; the tier's step adds the Critical trait and, only where its leg is told
    /// <c>with_pages</c>, the Pages trait beside it, and the pages' step the Pages trait and nothing else. Each step is run as a runner runs it, with a stand-in for <c>dotnet</c>, so the
    /// commands below are the ones a runner makes.
    /// </summary>
    [Fact]
    public void Every_test_step_runs_the_suite_with_the_platform_s_repeat_of_a_failed_test()
    {
        var steps = TestSteps(Mapping(Jobs(), Testing)).Concat(TestSteps(Mapping(Jobs(), "release-stamp"))).ToList();
        Assert.Equal(4, steps.Count);
        foreach (var step in steps)
        {
            var run = Scalar(step, "run")!;
            Assert.Contains("./.github/scripts/Invoke-Tests.ps1 ", run, StringComparison.Ordinal);
            Assert.DoesNotContain("dotnet test", run, StringComparison.Ordinal);
            Assert.Equal("pwsh", Scalar(step, "shell"));

            // A part that names no project and no namespace: the whole solution, as the tier's one part and the suite under
            // a release's version run it.
            var tests = RunTests(step, [[]], environment: Unnamed);
            Assert.True(tests.Exit == 0, tests.Output);
            var call = Assert.Single(tests.Calls);
            var critical = Tiered(run) ? "--filter-trait Category=Critical " : Paged(run) ? "--filter-trait Category=Pages " : string.Empty;
            Assert.Equal(
                $"test --solution dotnet/Jason.slnx --configuration Release --no-build -p:Version={TestedVersion} --results-directory <results>/1 -- {critical}--retry-failed-tests 2 --report-xunit-trx",
                call);
        }
    }

    /// <summary>
    /// Asked for the critical tier and the pages together, the script hands one <c>dotnet test</c> both traits' filters,
    /// which the test platform takes as either of them: each test that carries the Critical trait, the Pages trait or both
    /// runs once, in one run, and nothing else runs.
    /// </summary>
    [Fact]
    public void The_test_script_asked_for_the_critical_tier_and_the_pages_runs_the_tests_that_carry_either_trait_in_one_run()
    {
        var step = new YamlMappingNode
        {
            { "run", $"./.github/scripts/Invoke-Tests.ps1 -Version $env:VERSION -Results (Join-Path $env:RUNNER_TEMP 'test-results') -Title 'both groups' {TierSwitch} {PagesSwitch}" },
            { "env", new YamlMappingNode { { "VERSION", "${{ needs.version.outputs.version }}" } } },
        };

        var tests = RunTests(step, [[]]);

        Assert.True(tests.Exit == 0, tests.Output);
        var call = Assert.Single(tests.Calls);
        Assert.Equal(
            $"test --solution dotnet/Jason.slnx --configuration Release --no-build -p:Version={TestedVersion} --results-directory <results>/1 -- --filter-trait Category=Critical --filter-trait Category=Pages --retry-failed-tests 2 --report-xunit-trx",
            call);
    }

    /// <summary>
    /// A test that fails and then passes on a repeat keeps the run green, and is named: on the job's summary under "passed
    /// after a repeat", with the attempt it passed on, and as a warning among the run's annotations. Nothing else is named.
    /// </summary>
    [Fact]
    public void A_test_that_passes_on_a_repeat_keeps_the_run_green_and_is_named_on_the_summary()
    {
        var tests = RunTests(
            Assert.Single(TestSteps(Mapping(Jobs(), "release-stamp"))),
            [[
                [("Acme.Tests.Starts.Once", "Failed"), ("Acme.Tests.Steady", "Passed"), ("Acme.Tests.Starts.Twice", "Failed")],
                [("Acme.Tests.Starts.Once", "Passed"), ("Acme.Tests.Starts.Twice", "Failed")],
                [("Acme.Tests.Starts.Twice", "Passed")],
            ]]);

        Assert.True(tests.Exit == 0, tests.Output);
        Assert.Contains("Passed after a repeat: 2", tests.Summary, StringComparison.Ordinal);
        Assert.Contains("- `Acme.Tests.Starts.Once (passed on attempt 2 of 3)`", tests.Summary, StringComparison.Ordinal);
        Assert.Contains("- `Acme.Tests.Starts.Twice (passed on attempt 3 of 3)`", tests.Summary, StringComparison.Ordinal);
        Assert.DoesNotContain("Acme.Tests.Steady", tests.Summary, StringComparison.Ordinal);
        Assert.DoesNotContain("Failed every attempt", tests.Summary, StringComparison.Ordinal);
        Assert.Contains("::warning title=Passed after a repeat (The suite under a release's version)::Acme.Tests.Starts.Once (passed on attempt 2 of 3)", tests.Output, StringComparison.Ordinal);
    }

    /// <summary>
    /// A test that fails every attempt fails the run, and is named; a test that passed on a repeat beside it is still named
    /// as one. And a run whose platform reports a failure with no report at all fails too, with nothing named as repeated.
    /// </summary>
    [Fact]
    public void A_test_that_fails_every_attempt_fails_the_run_and_a_run_that_failed_without_a_report_fails_too()
    {
        var step = Assert.Single(TestSteps(Mapping(Jobs(), "release-stamp")));

        var failed = RunTests(
            step,
            [[
                [("Acme.Tests.Never", "Failed"), ("Acme.Tests.Later", "Failed")],
                [("Acme.Tests.Never", "Failed"), ("Acme.Tests.Later", "Passed")],
                [("Acme.Tests.Never", "Failed")],
            ]],
            exits: [2]);
        Assert.Equal(1, failed.Exit);
        Assert.Contains("Failed every attempt: 1", failed.Summary, StringComparison.Ordinal);
        Assert.Contains("- `Acme.Tests.Never (failed 3 attempts)`", failed.Summary, StringComparison.Ordinal);
        Assert.Contains("- `Acme.Tests.Later (passed on attempt 2 of 3)`", failed.Summary, StringComparison.Ordinal);

        var unreported = RunTests(step, [[]], exits: [8]);
        Assert.Equal(1, unreported.Exit);
        Assert.Contains("Passed after a repeat: none.", unreported.Summary, StringComparison.Ordinal);
        Assert.Contains("dotnet/Jason.slnx exited 8", unreported.Summary, StringComparison.Ordinal);
    }

    /// <summary>
    /// The repeat is the test platform's own, so every test project references its package, at the one version the
    /// central file pins: a project without it would refuse the option and run nothing.
    /// </summary>
    [Fact]
    public void Every_test_project_references_the_platform_s_repeat()
    {
        var tests = Path.Combine(RepositoryRoot(), "dotnet", "tests");
        var projects = Directory.GetDirectories(tests).Select(Path.GetFileName).Where(name => name!.EndsWith(".Tests", StringComparison.Ordinal)).ToList();
        Assert.True(projects.Count >= 5, $"only {projects.Count} test projects were found");
        Assert.All(projects, name => Assert.Contains(
            "<PackageReference Include=\"Microsoft.Testing.Extensions.Retry\" />",
            File.ReadAllText(Path.Combine(tests, name!, $"{name}.csproj")),
            StringComparison.Ordinal));
        Assert.Matches(
            "<PackageVersion Include=\"Microsoft.Testing.Extensions.Retry\" Version=\"[0-9.]+\" />",
            File.ReadAllText(Path.Combine(RepositoryRoot(), "dotnet", "Directory.Packages.props")));
    }

    /// <summary>
    /// Every job that builds the solution on a runner its matrix chooses, which may be Windows, first leaves the workspace
    /// and the temporary directories out of the antivirus's real-time scan, on Windows alone and before anything is
    /// restored. It is a speed and nothing else, so a runner where it cannot be done says so and the job goes on.
    /// </summary>
    [Fact]
    public void A_job_that_builds_on_windows_first_leaves_its_workspace_and_temporary_directories_out_of_the_real_time_scan()
    {
        var building = Jobs().Children
            .Where(pair => Scalar((YamlMappingNode)pair.Value, "runs-on") == "${{ matrix.os }}")
            .Where(pair => Steps((YamlMappingNode)pair.Value).Any(step => Scalar(step, "run") == "dotnet restore dotnet/Jason.slnx"))
            .ToList();
        Assert.NotEmpty(building);
        foreach (var (key, value) in building)
        {
            var steps = Steps((YamlMappingNode)value);
            var leaving = steps.FindIndex(step => Scalar(step, "name") == "Leave the workspace and the temporary directories out of the real-time scan");
            Assert.True(leaving >= 0, $"the {key} job builds on a runner its matrix chooses and leaves nothing out of the real-time scan");
            var step = steps[leaving];
            Assert.Equal("runner.os == 'Windows'", Scalar(step, "if"));
            Assert.Equal("pwsh", Scalar(step, "shell"));
            Assert.True(leaving < steps.FindIndex(next => Scalar(next, "run") == "dotnet restore dotnet/Jason.slnx"), $"the {key} job restores before it leaves anything out of the scan");

            var run = Scalar(step, "run")!;
            Assert.Contains("Add-MpPreference -ExclusionPath $paths", run, StringComparison.Ordinal);
            Assert.Contains("@($env:GITHUB_WORKSPACE, $env:RUNNER_TEMP, [IO.Path]::GetTempPath())", run, StringComparison.Ordinal);
            Assert.DoesNotContain("ExclusionProcess", run, StringComparison.Ordinal);
            Assert.DoesNotContain("DisableRealtimeMonitoring", run, StringComparison.Ordinal);
            Assert.EndsWith("exit 0", run.TrimEnd(), StringComparison.Ordinal);
        }
    }

    // --- the parts of a platform's tests, and the check that sums them up ------------------------------------------

    /// <summary>
    /// The whole suite runs in parts, and together they are all of it: every test project is in a part, either whole and in
    /// one part alone, or split over parts that hold that project alone. A split project's parts each name namespaces it
    /// declares or patterns of the classes in one of them, never both, and no name twice; exactly one of them is the rest,
    /// which names nothing and runs what no other part names, so it holds tests of its own. A class pattern is a namespace
    /// the project declares and the start of a class name directly in it, with one wildcard at its end: it matches a class
    /// the project declares, no namespace starts with it, and no pattern starts another, so a class matches at most one.
    /// The critical tier is one part, the whole solution under the tier's switch, and the pages are one part, the whole
    /// solution under the pages' switch; every part says whether it is either.
    /// </summary>
    [Fact]
    public void The_whole_suite_s_parts_hold_every_test_project_once_whole_or_split_with_one_rest()
    {
        var parts = Parts();
        var tier = Assert.Single(parts, part => part["tier"] == "true");
        Assert.Equal(("the critical tier", "false", "", "", "", "false"), (tier["part"], tier["pages"], tier["projects"], tier["namespaces"], tier["classes"], tier["rest"]));
        var pages = Assert.Single(parts, part => part["pages"] == "true");
        Assert.Equal(("the pages", "false", "", "", "", "false"), (pages["part"], pages["tier"], pages["projects"], pages["namespaces"], pages["classes"], pages["rest"]));

        var whole = WholeParts();
        Assert.Equal(8, whole.Count);
        Assert.All(parts, part => Assert.True(part["tier"] is "true" or "false" && part["pages"] is "true" or "false", $"the part '{part["part"]}' does not say whether it is the tier's or the pages'"));
        Assert.Equal(whole.Count + 2, parts.Count);
        Assert.Equal(parts.Count, parts.Select(part => part["part"]).Distinct(StringComparer.Ordinal).Count());

        var tests = Path.Combine(RepositoryRoot(), "dotnet", "tests");
        var projects = Directory.GetDirectories(tests).Select(Path.GetFileName).OfType<string>()
            .Where(name => name.EndsWith(".Tests", StringComparison.Ordinal)).Order(StringComparer.Ordinal).ToList();
        Assert.True(projects.Count >= 5, $"only {projects.Count} test projects were found");
        Assert.Equal(projects, whole.SelectMany(part => Words(part["projects"])).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal));

        foreach (var project in projects)
        {
            var holding = whole.Where(part => Words(part["projects"]).Contains(project, StringComparer.Ordinal)).ToList();
            if (holding.Count == 1)
            {
                Assert.True(
                    holding[0]["namespaces"] == "" && holding[0]["classes"] == "" && holding[0]["rest"] == "false",
                    $"{project} is in the part '{holding[0]["part"]}' alone, which must run it whole");
                continue;
            }

            Assert.All(holding, part => Assert.True(part["projects"] == project, $"the part '{part["part"]}' splits {project} and holds another project too"));
            var rest = Assert.Single(holding, part => part["rest"] == "true");
            Assert.Equal(("", ""), (rest["namespaces"], rest["classes"]));
            var others = holding.Where(part => part != rest).ToList();
            Assert.All(others, part => Assert.True(
                Words(part["namespaces"]).Length > 0 != Words(part["classes"]).Length > 0,
                $"the part '{part["part"]}' must name namespaces of {project} or classes of it, one of the two"));

            var namespaces = others.SelectMany(part => Words(part["namespaces"])).ToList();
            var patterns = others.SelectMany(part => Words(part["classes"])).ToList();
            Assert.Equal(namespaces.Count, namespaces.Distinct(StringComparer.Ordinal).Count());
            Assert.Equal(patterns.Count, patterns.Distinct(StringComparer.Ordinal).Count());

            var declared = Namespaces(Path.Combine(tests, project));
            var classes = Classes(Path.Combine(tests, project));
            Assert.All(namespaces, name => Assert.True(declared.Any(it => Inside(it, name)), $"{project} declares no namespace {name}, so its part would run nothing"));
            foreach (var pattern in patterns)
            {
                Assert.Matches(@"^[A-Za-z0-9_.]+\.[A-Za-z0-9_]+\*$", pattern);
                var prefix = pattern[..^1];
                Assert.True(declared.Contains(prefix[..prefix.LastIndexOf('.')]), $"{project} declares no namespace that the pattern {pattern} names");
                Assert.True(classes.Any(name => name.StartsWith(prefix, StringComparison.Ordinal)), $"{project} declares no class the pattern {pattern} matches, so its part would run nothing of it");
                Assert.DoesNotContain(declared, name => name.StartsWith(prefix, StringComparison.Ordinal));
                Assert.DoesNotContain(patterns, other => other != pattern && other.StartsWith(prefix, StringComparison.Ordinal));
            }

            Assert.True(
                declared.Any(it => !namespaces.Any(name => Inside(it, name))),
                $"every namespace of {project} is named by a part, so its rest runs nothing");
        }
    }

    /// <summary>
    /// Each part leaves out exactly what a more specific part of its project names inside what it runs: a part that names
    /// namespaces leaves out every namespace another part names inside them and every pattern of the classes in them; a part
    /// that names classes leaves out nothing; the rest leaves out every name the others name. The deciding step works this
    /// out from the parts it is given, and the script hands each name to the test platform, a namespace with every
    /// namespace inside it, as the parts are run on a runner.
    /// </summary>
    [Fact]
    public void Each_part_leaves_out_exactly_what_a_more_specific_part_of_its_project_runs()
    {
        var decided = Decide(Kinds["a push to main"].Run);
        var parts = WholeParts();
        var legs = Legs(decided.Outputs["tests"]);
        Assert.Equal(3 * parts.Count, legs.Count);
        foreach (var leg in legs)
        {
            var part = Assert.Single(parts, candidate => candidate["part"] == leg["part"]);
            Assert.Equal((part["projects"], part["namespaces"], part["classes"]), (leg["projects"], leg["namespaces"], leg["classes"]));
            var others = parts.Where(other => other != part && other["projects"] == part["projects"]).ToList();
            var holds = Words(part["namespaces"]);
            var rest = part["rest"] == "true";
            var namespaces = others.SelectMany(other => Words(other["namespaces"]))
                .Where(name => rest || holds.Any(outer => name != outer && Inside(name, outer)));
            var classes = others.SelectMany(other => Words(other["classes"]))
                .Where(pattern => rest || holds.Any(outer => Inside(pattern[..pattern.LastIndexOf('.')], outer)));
            Assert.Equal(namespaces.Order(StringComparer.Ordinal), Words(leg["not_namespaces"]).Order(StringComparer.Ordinal));
            Assert.Equal(classes.Order(StringComparer.Ordinal), Words(leg["not_classes"]).Order(StringComparer.Ordinal));
        }

        var filters = RuntimeFilters.Value["linux-x64"];
        Assert.Contains("--filter-not-namespace Jason.Runtime.Tests.Plugins.Reply", filters["Runtime 1 of 6"]);
        Assert.Contains("--filter-not-namespace Jason.Runtime.Tests.Plugins.Reply.*", filters["Runtime 1 of 6"]);
        Assert.DoesNotContain(filters["Runtime 2 of 6"], filter => filter.StartsWith("--filter-not-", StringComparison.Ordinal));
        Assert.All(Words(parts.Single(part => part["part"] == "Runtime 2 of 6")["classes"]), pattern => Assert.Contains($"--filter-not-class {pattern}", filters["Runtime 3 of 6"]));
        Assert.DoesNotContain(filters["Runtime 6 of 6"], filter => !filter.StartsWith("--filter-not-", StringComparison.Ordinal));
    }

    /// <summary>
    /// Every class of a split project runs in exactly one part on each platform, as the filters the script hands the test
    /// platform select it: a namespace filter names a namespace exactly or, ending in a wildcard, every name that starts
    /// with what comes before it; a class filter does the same over a class's full name; a test is run when it matches one of
    /// its part's include filters, there being any, and none of its exclude filters. No part mixes the two kinds of include,
    /// so the answer does not depend on how the platform joins them.
    /// </summary>
    [Fact]
    public void Every_class_of_a_split_project_runs_in_exactly_one_part()
    {
        var project = Path.Combine(RepositoryRoot(), "dotnet", "tests", "Jason.Runtime.Tests");
        var classes = Classes(project);
        Assert.True(classes.Count > 100, $"only {classes.Count} classes were found");
        foreach (var rid in new[] { "linux-x64", "win-x64", "osx-arm64" })
        {
            var filters = RuntimeFilters.Value[rid];
            Assert.All(filters, pair => Assert.False(
                pair.Value.Any(filter => filter.StartsWith("--filter-namespace ", StringComparison.Ordinal)) && pair.Value.Any(filter => filter.StartsWith("--filter-class ", StringComparison.Ordinal)),
                $"the part '{pair.Key}' includes by namespace and by class at once"));
            Assert.All(classes, name => Assert.Single(filters, pair => Runs(pair.Value, name)));
        }
    }

    /// <summary>
    /// A class added later lands in exactly one part without anyone naming it: a class whose name a part's pattern matches
    /// in that part; a class no pattern matches in the part of the deepest namespace a part names around it; and a class
    /// in a namespace no part names, the project's own included, in the rest.
    /// </summary>
    [Theory]
    [InlineData("Jason.Runtime.Tests.Plugins.Reply.ReplyNewOperationTests", "Runtime 3 of 6")]
    [InlineData("Jason.Runtime.Tests.Plugins.Reply.ReplyMessageNewTests", "Runtime 2 of 6")]
    [InlineData("Jason.Runtime.Tests.Plugins.Reply.Deeper.ReplyMessageTests", "Runtime 3 of 6")]
    [InlineData("Jason.Runtime.Tests.Plugins.PluginNewTests", "Runtime 1 of 6")]
    [InlineData("Jason.Runtime.Tests.Plugins.Newcomer.NewTests", "Runtime 1 of 6")]
    [InlineData("Jason.Runtime.Tests.Dispatch.NewTests", "Runtime 4 of 6")]
    [InlineData("Jason.Runtime.Tests.WorkItems.NewTests", "Runtime 5 of 6")]
    [InlineData("Jason.Runtime.Tests.Newcomer.NewTests", "Runtime 6 of 6")]
    [InlineData("Jason.Runtime.Tests.NewTests", "Runtime 6 of 6")]
    public void A_class_added_later_lands_in_exactly_one_part(string name, string part)
    {
        Assert.All(RuntimeFilters.Value, platform => Assert.Equal(part, Assert.Single(platform.Value, pair => Runs(pair.Value, name)).Key));
    }


    /// <summary>
    /// Each part runs its own projects, namespaces and classes through the script, one <c>dotnet test</c> per project, with
    /// the platform's repeat: a part that names projects runs each, a part that names namespaces includes each with every
    /// namespace inside it, a part that names classes includes each pattern, and each leaves out what it is told to the same
    /// way. Run as a runner runs the step, with a stand-in for <c>dotnet</c>.
    /// </summary>
    [Fact]
    public void Each_part_runs_its_projects_namespaces_and_classes_with_the_platform_s_repeat()
    {
        var decided = Decide(Kinds["a push to main"].Run);
        var step = Assert.Single(TestSteps(Mapping(Jobs(), Testing)), candidate => Scalar(candidate, "if") == Whole);
        foreach (var leg in Legs(decided.Outputs["tests"]).Where(candidate => candidate["rid"] == "win-x64"))
        {
            var tests = RunTests(step, [[]], environment: Told(leg));
            Assert.True(tests.Exit == 0, tests.Output);
            Assert.Contains($"### win-x64 tests: {leg["part"]}", tests.Summary, StringComparison.Ordinal);

            var filters = string.Concat(
                Words(leg["namespaces"]).Select(name => $"--filter-namespace {name} --filter-namespace {name}.* ")
                    .Concat(Words(leg["not_namespaces"]).Select(name => $"--filter-not-namespace {name} --filter-not-namespace {name}.* "))
                    .Concat(Words(leg["classes"]).Select(pattern => $"--filter-class {pattern} "))
                    .Concat(Words(leg["not_classes"]).Select(pattern => $"--filter-not-class {pattern} ")));
            var expected = Words(leg["projects"]).Select((project, at) =>
                $"test --project dotnet/tests/{project}/{project}.csproj --configuration Release --no-build -p:Version={TestedVersion} --results-directory <results>/{at + 1} -- {filters}--retry-failed-tests 2 --report-xunit-trx");
            Assert.Equal(expected, tests.Calls);
        }
    }

    /// <summary>
    /// Every platform that runs is tested in the parts of what it tests — the tier's one part, or the whole suite's six —
    /// each on the platform's own runner, and reports its package and each part under a name of its own, none of which a
    /// ruleset requires, and none of which any other job reports.
    /// </summary>
    [Theory]
    [MemberData(nameof(KindsOfRun))]
    public void Each_platform_that_runs_is_tested_in_the_parts_of_what_it_tests_each_under_a_name_no_ruleset_requires(string kind)
    {
        var decided = Decide(Kinds[kind].Run);
        var platforms = Legs(decided.Outputs["platforms"]);
        var parts = Parts().Where(part => part["tier"] == decided.Outputs["tier"] && part["pages"] == decided.Outputs["pages"]).Select(part => part["part"]).ToList();
        Assert.Equal(decided.Outputs["tier"] == "true" || decided.Outputs["pages"] == "true" ? 1 : 8, parts.Count);

        Assert.Equal(
            platforms.SelectMany(platform => parts.Select(part => $"{platform["rid"]} on {platform["os"]}: {part}")),
            Legs(decided.Outputs["tests"]).Select(leg => $"{leg["rid"]} on {leg["os"]}: {leg["part"]}"));

        var reported = PartsReported(decided.Outputs);
        var expected = platforms.SelectMany(platform => parts.Select(part => $"{platform["rid"]} tests: {part}")
            .Concat(decided.Outputs["package"] == "true" ? [$"{platform["rid"]} package"] : []));
        Assert.Equal(expected.Order(StringComparer.Ordinal), reported.Order(StringComparer.Ordinal));
        Assert.Empty(reported.Intersect(Required, StringComparer.Ordinal));
        Assert.Empty(reported.Intersect(Report(decided.Outputs).Ran, StringComparer.Ordinal));
    }

    /// <summary>
    /// A platform's check, under the name the rulesets require, is reported by one job: it waits for the version job, the
    /// package and every part, runs whatever they ended as — so a failure is never a skip, which would report success —
    /// and reads this run's jobs with a token that may read runs and nothing more. The package and the parts report under
    /// names of their own, and the parts check out the whole history, tags included, as a test that reads the last
    /// release's tag needs.
    /// </summary>
    [Fact]
    public void A_platform_s_check_waits_for_its_package_and_every_part_and_runs_whatever_they_ended_as()
    {
        var jobs = Jobs();
        var platform = Mapping(jobs, Platform);
        Assert.Equal("${{ matrix.name }}", Scalar(platform, "name"));
        Assert.Equal(["version", Packaging, Testing], Assert.IsType<YamlSequenceNode>(Node(platform, "needs")).Children.Select(need => need.ToString()));
        Assert.Equal(Always, Scalar(platform, "if"));
        Assert.Equal("${{ fromJSON(needs.version.outputs.platforms) }}", Scalar(Mapping(platform, "strategy"), "matrix"));
        Assert.Equal("false", Scalar(Mapping(platform, "strategy"), "fail-fast"));
        Assert.Equal(["actions=read"], Grants(Mapping(platform, "permissions")));
        Assert.Null(Node(platform, "continue-on-error"));
        var step = Steps(platform)[0];
        Assert.Equal("Every job of this platform succeeded", Scalar(step, "name"));
        Assert.Null(Scalar(step, "if"));
        Assert.Null(Node(step, "continue-on-error"));
        var env = Variables(Mapping(step, "env"));
        Assert.Equal("${{ matrix.rid }}", env["RID"]);
        Assert.Equal("${{ needs.version.outputs.tests }}", env["TESTS"]);
        Assert.Equal("${{ needs.version.outputs.package }}", env["PACKAGE"]);
        Assert.Equal("${{ github.run_id }}", env["RUN"]);
        Assert.Equal("${{ github.repository }}", env["REPOSITORY"]);

        var package = Mapping(jobs, Packaging);
        Assert.Equal("${{ matrix.rid }} package", Scalar(package, "name"));
        Assert.Equal(Package, Scalar(package, "if"));
        Assert.Equal("${{ fromJSON(needs.version.outputs.platforms) }}", Scalar(Mapping(package, "strategy"), "matrix"));
        Assert.Empty(TestSteps(package));

        var testing = Mapping(jobs, Testing);
        Assert.Equal("${{ matrix.rid }} tests: ${{ matrix.part }}", Scalar(testing, "name"));
        Assert.Equal("version", Scalar(testing, "needs"));
        Assert.Equal("${{ matrix.os }}", Scalar(testing, "runs-on"));
        Assert.Equal("${{ fromJSON(needs.version.outputs.tests) }}", Scalar(Mapping(testing, "strategy"), "matrix"));
        Assert.Equal("false", Scalar(Mapping(testing, "strategy"), "fail-fast"));
        var checkout = Assert.Single(Steps(testing), candidate => Scalar(candidate, "uses")?.StartsWith("actions/checkout@", StringComparison.Ordinal) == true);
        Assert.Equal("0", Scalar(Mapping(checkout, "with"), "fetch-depth"));

        Assert.All(
            jobs.Children.Where(pair => pair.Key.ToString() != Platform),
            pair => Assert.True(Scalar((YamlMappingNode)pair.Value, "name") != "${{ matrix.name }}", $"the {pair.Key} job reports a platform's name"));
    }

    /// <summary>
    /// A platform's check is green only when its package and every part the version job decided for it are listed once,
    /// completed, and succeeded, each by its latest attempt. Anything else fails it — a part that failed, was cancelled, was
    /// skipped or has not finished, a part that is missing or listed twice, a package that failed, a list of jobs the API
    /// did not give, a platform no part was decided for — and another platform's failure does not. Run as a runner runs
    /// the step, with a stand-in for <c>gh</c>.
    /// </summary>
    [Theory]
    [InlineData("every job of the platform succeeded", null, "completed", "success", 0)]
    [InlineData("a part failed", "linux-x64 tests: Runtime 4 of 6", "completed", "failure", 1)]
    [InlineData("a part was cancelled", "linux-x64 tests: App", "completed", "cancelled", 1)]
    [InlineData("a part was skipped", "linux-x64 tests: Runtime 6 of 6", "completed", "skipped", 1)]
    [InlineData("a part timed out", "linux-x64 tests: Runtime 1 of 6", "completed", "timed_out", 1)]
    [InlineData("a part has not finished", "linux-x64 tests: Cli, Contracts and PluginHost", "in_progress", "", 1)]
    [InlineData("a part is missing", "linux-x64 tests: Runtime 3 of 6", "missing", "", 1)]
    [InlineData("a part is listed twice", "linux-x64 tests: App", "twice", "", 1)]
    [InlineData("the package failed", "linux-x64 package", "completed", "failure", 1)]
    [InlineData("the package is missing", "linux-x64 package", "missing", "", 1)]
    [InlineData("the API did not list the jobs", null, "unreadable", "", 1)]
    [InlineData("no part was decided for the platform", null, "undecided", "", 1)]
    [InlineData("another platform's part failed", "win-x64 tests: Runtime 2 of 6", "completed", "failure", 0)]
    [InlineData("another platform's package failed", "win-x64 package", "completed", "failure", 0)]
    public void A_platform_s_check_is_green_only_when_its_package_and_every_part_succeeded(string what, string? job, string status, string conclusion, int exit)
    {
        var decided = Decide(Kinds["a push to main"].Run);
        var tests = decided.Outputs["tests"];
        var jobs = Legs(tests).Select(leg => $"{leg["rid"]} tests: {leg["part"]}")
            .Concat(Legs(decided.Outputs["platforms"]).Select(platform => $"{platform["rid"]} package"))
            .Concat(["The version this tree carries", "linux-x64", "win-x64", "osx-arm64"])
            .Select(name => (Name: name, Status: name is "linux-x64" or "win-x64" or "osx-arm64" ? "in_progress" : "completed", Conclusion: name is "linux-x64" or "win-x64" or "osx-arm64" ? "" : "success"))
            .ToList();
        switch (status)
        {
            case "missing":
                jobs.RemoveAll(listed => listed.Name == job);
                break;
            case "twice":
                jobs.Add(jobs.First(listed => listed.Name == job));
                break;
            case "undecided":
                tests = JsonSerializer.Serialize(new { include = Legs(tests).Where(leg => leg["rid"] != "linux-x64") });
                break;
            case "unreadable":
                break;
            default:
                jobs = [.. jobs.Select(listed => listed.Name == job ? (listed.Name, status, conclusion) : listed)];
                break;
        }

        var verdict = CheckPlatform("linux-x64", tests, jobs, listed: status != "unreadable");

        Assert.True(verdict.Exit == exit, $"{what}: the check exited {verdict.Exit}: {verdict.Output}");
        if (status != "undecided")
        {
            Assert.Equal(["api --paginate repos/acme/jason/actions/runs/42/jobs?filter=latest&per_page=100 --jq .jobs[] | [.name, .status, (.conclusion // \"\")] | @tsv"], verdict.Calls);
        }

        if (exit == 0)
        {
            Assert.Contains("| linux-x64 tests: Runtime 6 of 6 | success |", verdict.Summary, StringComparison.Ordinal);
            Assert.Contains("| linux-x64 package | success |", verdict.Summary, StringComparison.Ordinal);
            Assert.DoesNotContain("win-x64", verdict.Summary, StringComparison.Ordinal);
        }
        else if (job is not null)
        {
            Assert.Contains(job, verdict.Output, StringComparison.Ordinal);
        }
    }

    /// <summary>
    /// On the pages set a platform's check expects no package, since none is built, and is green only when the one part
    /// the version job decided, the pages, is listed once, completed, and succeeded: a pages part that failed, was skipped
    /// or is missing fails it. Only the version job's word that no package is built drops the package from what the check
    /// expects: any other word, an empty one among them, expects it. Run as a runner runs the step, with a stand-in for
    /// <c>gh</c>.
    /// </summary>
    [Theory]
    [InlineData("the pages part succeeded", null, "completed", "success", "false", 0)]
    [InlineData("the pages part failed", "linux-x64 tests: the pages", "completed", "failure", "false", 1)]
    [InlineData("the pages part was skipped", "linux-x64 tests: the pages", "completed", "skipped", "false", 1)]
    [InlineData("the pages part is missing", "linux-x64 tests: the pages", "missing", "", "false", 1)]
    [InlineData("the pages part has not finished", "linux-x64 tests: the pages", "in_progress", "", "false", 1)]
    [InlineData("no word on the package was handed on", "linux-x64 package", "completed", "success", "", 1)]
    [InlineData("a package was said to be built", "linux-x64 package", "completed", "success", "true", 1)]
    [InlineData("no part was decided for the platform", null, "undecided", "", "false", 1)]
    public void On_the_pages_set_a_platform_s_check_expects_no_package_and_is_green_only_when_the_pages_part_succeeded(string what, string? job, string status, string conclusion, string package, int exit)
    {
        var decided = Decide(APagesChange());
        Assert.Equal("false", decided.Outputs["package"]);
        var tests = decided.Outputs["tests"];
        Assert.Equal(["linux-x64 tests: the pages"], Legs(tests).Select(leg => $"{leg["rid"]} tests: {leg["part"]}"));
        var jobs = new List<(string Name, string Status, string Conclusion)>
        {
            ("The version this tree carries", "completed", "success"),
            ("linux-x64 tests: the pages", "completed", "success"),
            ("linux-x64", "in_progress", ""),
            ("The desktop on ubuntu", "completed", "success"),
        };
        switch (status)
        {
            case "missing":
                jobs.RemoveAll(listed => listed.Name == job);
                break;
            case "undecided":
                tests = JsonSerializer.Serialize(new { include = Array.Empty<object>() });
                break;
            default:
                jobs = [.. jobs.Select(listed => listed.Name == job ? (listed.Name, status, conclusion) : listed)];
                break;
        }

        var verdict = CheckPlatform("linux-x64", tests, jobs, listed: true, package: package);

        Assert.True(verdict.Exit == exit, $"{what}: the check exited {verdict.Exit}: {verdict.Output}");
        if (exit == 0)
        {
            Assert.Contains("| linux-x64 tests: the pages | success |", verdict.Summary, StringComparison.Ordinal);
            Assert.DoesNotContain("package", verdict.Summary, StringComparison.Ordinal);
        }
        else if (job is not null)
        {
            Assert.Contains(job, verdict.Output, StringComparison.Ordinal);
        }
    }

    // --- the test methods a platform's parts ran, against the whole suite it lists ----------------------------------

    /// <summary>
    /// A part of the whole suite writes what its first attempt ran, over every project it runs, from that attempt's own
    /// reports: every test method, by its test assembly and its full name, each once however many rows of a theory ran,
    /// and the number of tests, the rows. A test run again after a failure is counted once. A part none of whose attempts left a report writes
    /// nothing, and neither the critical tier's step nor the suite under a release's version writes anything. Run as a
    /// runner runs the step, with a stand-in for <c>dotnet</c>.
    /// </summary>
    [Fact]
    public void A_part_writes_the_test_methods_and_the_tests_its_first_attempt_ran_over_every_project()
    {
        var decided = Decide(Kinds["a push to main"].Run);
        var steps = TestSteps(Mapping(Jobs(), Testing));
        var step = Assert.Single(steps, candidate => Scalar(candidate, "if") == Whole);
        var leg = Assert.Single(Legs(decided.Outputs["tests"]), candidate => candidate["rid"] == "linux-x64" && candidate["part"] == "Cli, Contracts and PluginHost");

        var tests = RunTests(
            step,
            [
                [
                    [("Acme.Tests.One.Passes", "Passed"), ("Acme.Tests.One.Fails", "Failed"), ("Acme.Tests.One.Skips", "NotExecuted"), ("Acme.Tests.Rows.Each(code: \"a\")", "Passed"), ("Acme.Tests.Rows.Each(code: \"b\")", "Passed"), ("Acme.Tests.Rows.Each(code: \"c\")", "Passed")],
                    [("Acme.Tests.One.Fails", "Passed")],
                ],
                [[("Acme.Tests.Two+Nested.Runs", "Passed")]],
                [],
            ],
            environment: Told(leg));
        Assert.True(tests.Exit == 0, tests.Output);
        Assert.Equal(3, tests.Calls.Count);
        var ran = Ran(tests.Counted);
        Assert.Equal(7, ran.Rows);
        Assert.Equal(
            ["Jason.Cli.Tests: Acme.Tests.One.Fails", "Jason.Cli.Tests: Acme.Tests.One.Passes", "Jason.Cli.Tests: Acme.Tests.One.Skips", "Jason.Cli.Tests: Acme.Tests.Rows.Each", "Jason.Contracts.Tests: Acme.Tests.Two+Nested.Runs"],
            ran.Methods);

        Assert.Null(RunTests(step, [[]], environment: Told(leg)).Counted);
        var tier = Assert.Single(steps, candidate => Scalar(candidate, "if") == "needs.version.outputs.tier == 'true'");
        Assert.Null(RunTests(tier, [[[("Acme.Tests.One.Passes", "Passed")]]], environment: Unnamed).Counted);
        Assert.Null(RunTests(Assert.Single(TestSteps(Mapping(Jobs(), "release-stamp"))), [[[("Acme.Tests.One.Passes", "Passed")]]]).Counted);
    }

    /// <summary>
    /// A part of the whole suite keeps what it ran, after its tests, as an artifact of its own named by its platform and
    /// its part, three days, for the platform's check; a part that wrote nothing leaves a warning rather than failing. The
    /// critical tier's part keeps nothing. Beside it the part keeps its test reports (the next test), and the job uploads
    /// nothing else.
    /// </summary>
    [Fact]
    public void A_part_of_the_whole_suite_keeps_what_it_ran_for_the_platform_s_check()
    {
        var steps = Steps(Mapping(Jobs(), Testing));
        var uploads = steps.Where(step => Scalar(step, "uses")?.StartsWith("actions/upload-artifact@", StringComparison.Ordinal) == true).ToList();
        Assert.Equal(
            ["tests-ran-${{ matrix.rid }}-${{ matrix.part }}", "test-results-${{ matrix.rid }}-${{ matrix.part }}"],
            uploads.Select(step => Scalar(Mapping(step, "with"), "name")));
        var keeping = uploads[0];
        Assert.Equal(Whole, Scalar(keeping, "if"));
        var with = Mapping(keeping, "with");
        Assert.Equal(
            ("tests-ran-${{ matrix.rid }}-${{ matrix.part }}", "${{ runner.temp }}/tests-ran", "3", "warn"),
            (Scalar(with, "name"), Scalar(with, "path"), Scalar(with, "retention-days"), Scalar(with, "if-no-files-found")));
        Assert.True(
            steps.IndexOf(keeping) > steps.FindIndex(step => Scalar(step, "if") == Whole && Scalar(step, "run")?.Contains("Invoke-Tests.ps1", StringComparison.Ordinal) == true),
            "what the part ran is kept before its tests have run");
    }

    /// <summary>
    /// A part of the whole suite keeps its test reports, the TRX files the test script writes under its results directory,
    /// every attempt's among them, as an artifact of its own named by its platform and its part, a week, so the run says how
    /// long each test took on each platform. Its name starts <c>test-results-</c>, which the platform's check's
    /// <c>tests-*</c> never fetches; it is kept on the same runs as what the part ran, after it, and also when the part's
    /// tests failed, the run whose reports are wanted most, though never on a run that was cancelled; a part that wrote no
    /// report leaves a warning rather than failing.
    /// </summary>
    [Fact]
    public void A_part_of_the_whole_suite_keeps_its_test_reports_a_week()
    {
        var steps = Steps(Mapping(Jobs(), Testing));
        var uploads = steps.Where(step => Scalar(step, "uses")?.StartsWith("actions/upload-artifact@", StringComparison.Ordinal) == true).ToList();
        var ran = Assert.Single(uploads, step => Scalar(Mapping(step, "with"), "name") == "tests-ran-${{ matrix.rid }}-${{ matrix.part }}");
        var reports = Assert.Single(uploads, step => Scalar(Mapping(step, "with"), "name") == "test-results-${{ matrix.rid }}-${{ matrix.part }}");
        Assert.Equal(Whole, Scalar(ran, "if"));
        Assert.Equal("${{ !cancelled() && " + Whole + " }}", Scalar(reports, "if"));
        var with = Mapping(reports, "with");
        Assert.Equal(
            ("${{ runner.temp }}/test-results/**/*.trx", "7", "warn"),
            (Scalar(with, "path"), Scalar(with, "retention-days"), Scalar(with, "if-no-files-found")));
        Assert.Equal(steps.IndexOf(ran) + 1, steps.IndexOf(reports));
        Assert.Contains("-Results (Join-Path $env:RUNNER_TEMP 'test-results')", Scalar(Assert.Single(steps, step => Scalar(step, "if") == Scalar(ran, "if") && Scalar(step, "run")?.Contains("Invoke-Tests.ps1", StringComparison.Ordinal) == true), "run"), StringComparison.Ordinal);
        Assert.DoesNotMatch(@"^tests-", Scalar(with, "name")!);
    }

    /// <summary>
    /// Each platform's package job, on a run of the whole suite, lists the whole suite after its build, and runs none of
    /// it: each test project's built assembly is asked by the test framework's own runner for every test it holds, and each
    /// test method is kept once, by its assembly's name — the listing's own, or the project's where it gives none — and its
    /// full name, a theory once however many rows it has; a test that runs only when asked by name is left out. The names are kept as an artifact named by the platform, three days, for the platform's
    /// check.
    /// </summary>
    [Fact]
    public void Each_package_job_lists_the_whole_suite_s_test_methods_after_its_build_and_keeps_them()
    {
        var steps = Steps(Mapping(Jobs(), Packaging));
        var listing = Assert.Single(steps, step => Scalar(step, "name") == "List the whole suite");
        Assert.Equal(Whole, Scalar(listing, "if"));
        Assert.Equal("pwsh", Scalar(listing, "shell"));
        Assert.Equal("${{ matrix.rid }}", Variables(Mapping(listing, "env"))["RID"]);
        Assert.True(
            steps.IndexOf(listing) > steps.FindIndex(step => Scalar(step, "name") == "Build (warnings are errors)"),
            "the suite is listed before it is built");

        var keeping = Assert.Single(steps, step => Scalar(step, "uses")?.StartsWith("actions/upload-artifact@", StringComparison.Ordinal) == true
            && Scalar(Mapping(step, "with"), "name") == "tests-listed-${{ matrix.rid }}");
        Assert.Equal(Whole, Scalar(keeping, "if"));
        var with = Mapping(keeping, "with");
        Assert.Equal(("${{ runner.temp }}/tests-listed", "3", "warn"), (Scalar(with, "path"), Scalar(with, "retention-days"), Scalar(with, "if-no-files-found")));
        Assert.True(steps.IndexOf(keeping) > steps.IndexOf(listing), "the names are kept before the suite is listed");

        var listed = ListSuite(new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["Jason.App.Tests"] = """
                [{"Assembly":"/work/bin/Release/net10.0/Jason.App.Tests.dll","Class":"Acme.A","Method":"One","Explicit":false},
                 {"Assembly":"/work/bin/Release/net10.0/Jason.App.Tests.dll","Class":"Acme.A","Method":"Rows","Explicit":false},
                 {"Assembly":"/work/bin/Release/net10.0/Jason.App.Tests.dll","Class":"Acme.A","Method":"Rows","Explicit":false},
                 {"Assembly":"/work/bin/Release/net10.0/Jason.App.Tests.dll","Class":"Acme.A+Nested","Method":"Inner","Explicit":false},
                 {"Assembly":"/work/bin/Release/net10.0/Jason.App.Tests.dll","Class":"Acme.A","Method":"Asked","Explicit":true}]
                """,
            ["Jason.Runtime.Tests"] = """[{"Class":"Acme.R","Method":"One","Explicit":false}]""",
        });
        Assert.True(listed.Exit == 0, listed.Output);
        var projects = Directory.GetDirectories(Path.Combine(RepositoryRoot(), "dotnet", "tests")).Select(Path.GetFileName).OfType<string>()
            .Where(name => Regex.IsMatch(name, @"^Jason\.[A-Za-z]+\.Tests$")).Order(StringComparer.Ordinal).ToList();
        Assert.True(projects.Count >= 5, $"only {projects.Count} test projects were found");
        Assert.Equal(projects.Select(project => $"dotnet/tests/{project}/bin/Release/net10.0/{project}.dll -list full/json"), listed.Calls);
        Assert.Equal(["Jason.App.Tests: Acme.A+Nested.Inner", "Jason.App.Tests: Acme.A.One", "Jason.App.Tests: Acme.A.Rows", "Jason.Runtime.Tests: Acme.R.One"], Ran(listed.Listed).Methods);
        Assert.DoesNotContain("::warning", listed.Output, StringComparison.Ordinal);
    }

    /// <summary>
    /// A listing that cannot be read leaves the whole suite unlisted, with a warning that names the platform and the project,
    /// and keeps the package job green: the count is a report, and a platform with no listing is said to have none on its
    /// check's summary.
    /// </summary>
    [Theory]
    [InlineData("a project's listing exits with an error", "exit 1", "Jason.Cli.Tests exited 1")]
    [InlineData("a project's listing is not JSON", "not json", "Jason.Cli.Tests listed no JSON")]
    public void A_listing_that_cannot_be_read_leaves_the_suite_unlisted_with_a_warning(string what, string answer, string said)
    {
        var listed = ListSuite(new Dictionary<string, string>(StringComparer.Ordinal) { ["Jason.Cli.Tests"] = answer });
        Assert.True(listed.Exit == 0, $"{what}: {listed.Output}");
        Assert.Null(listed.Listed);
        Assert.Contains($"::warning title=linux-x64 whole suite::the whole suite was not listed: {said}", listed.Output, StringComparison.Ordinal);
    }

    /// <summary>
    /// A platform's check, on a run of the whole suite, fetches its platform's counts and compares them after its jobs have
    /// passed. The fetch continues on an error, so a fetch that fails can never turn the check red: what it did not fetch
    /// reads as a difference. Neither step runs where the critical tier alone was tested.
    /// </summary>
    [Fact]
    public void A_platform_s_check_fetches_its_own_counts_and_compares_them_on_a_run_of_the_whole_suite()
    {
        var steps = Steps(Mapping(Jobs(), Platform));
        Assert.Equal(3, steps.Count);
        Assert.Equal("Every job of this platform succeeded", Scalar(steps[0], "name"));

        Assert.StartsWith("actions/download-artifact@", Scalar(steps[1], "uses"), StringComparison.Ordinal);
        Assert.Equal(Whole, Scalar(steps[1], "if"));
        Assert.Equal("true", Scalar(steps[1], "continue-on-error"));
        var with = Mapping(steps[1], "with");
        Assert.Equal(("tests-*-${{ matrix.rid }}*", "${{ runner.temp }}/tests-counted"), (Scalar(with, "pattern"), Scalar(with, "path")));
        Assert.Null(Scalar(with, "merge-multiple"));

        Assert.Equal(Whole, Scalar(steps[2], "if"));
        Assert.Equal("pwsh", Scalar(steps[2], "shell"));
        var env = Variables(Mapping(steps[2], "env"));
        Assert.Equal(
            ("${{ matrix.rid }}", "${{ needs.version.outputs.tests }}", "${{ runner.temp }}/tests-counted"),
            (env["RID"], env["TESTS"], env["COUNTS"]));
        Assert.Null(Node(steps[2], "continue-on-error"));
    }

    /// <summary>
    /// The comparison is by test method, for its platform: the methods the whole suite lists against the methods the parts
    /// ran, each known by its test assembly and its full name, so a class compiled into two test assemblies is a method of
    /// each and runs once in each, and only a method its own assembly ran in two parts ran twice. It says both numbers, each part's methods and rows, and the rows in all as information compared with nothing,
    /// since a theory's rows are counted when it runs and not when it is listed. A difference is raised as a warning naming
    /// the platform and both numbers, and the check stays green: a method listed and run by no part, a method run and not
    /// listed, a method run in more than one part — each named on the summary — a part with no count, or no listing.
    /// Another platform's counts are not its business. Run as a runner runs the step.
    /// </summary>
    [Theory]
    [InlineData("every listed method ran in one part", "agree", "linux-x64: the parts ran 24 test methods, the whole suite lists 24", "", "")]
    [InlineData("a class compiled into two assemblies ran in each one's part", "linked", "linux-x64: the parts ran 26 test methods, the whole suite lists 26", "", "")]
    [InlineData("a listed method ran in no part", "unrun", "linux-x64: the parts ran 24 test methods, the whole suite lists 25", "listed and run by no part: 1, run and not listed: 0, run in more than one part: 0", "- `Jason.Runtime.Tests: Acme.Extra.Listed`")]
    [InlineData("a method ran that is not listed", "unlisted-method", "linux-x64: the parts ran 25 test methods, the whole suite lists 24", "listed and run by no part: 0, run and not listed: 1, run in more than one part: 0", "- `Jason.App.Tests: Acme.Extra.Ran`")]
    [InlineData("a method of one assembly ran in two parts", "twice", "linux-x64: the parts ran 24 test methods, the whole suite lists 24", "listed and run by no part: 0, run and not listed: 0, run in more than one part: 1", "- `Jason.Runtime.Tests: Acme.P2.Test1` (Runtime 1 of 6, Runtime 3 of 6)")]
    [InlineData("a part has no count", "uncounted", "linux-x64: the parts ran 21 test methods, the whole suite lists 24; not counted: Runtime 2 of 6", "listed and run by no part: 3, run and not listed: 0, run in more than one part: 0", "- `Jason.Runtime.Tests: Acme.P3.Test1`")]
    [InlineData("the whole suite was not listed", "unlisted", "linux-x64: the parts ran 24 test methods, the whole suite lists no number: it was not listed", "", "")]
    [InlineData("another platform's counts differ", "elsewhere", "linux-x64: the parts ran 24 test methods, the whole suite lists 24", "", "")]
    public void The_comparison_is_by_test_method_and_warns_where_the_sets_differ(string what, string kind, string line, string facts, string named)
    {
        var compared = CompareCounts(Counts(kind));
        Assert.True(compared.Exit == 0, $"{what}: the step exited {compared.Exit}: {compared.Output}");
        Assert.Contains("### linux-x64: the tests counted", compared.Summary, StringComparison.Ordinal);
        Assert.Contains(line, compared.Summary, StringComparison.Ordinal);
        Assert.Contains("| Part | Test methods it ran | Tests it ran |", compared.Summary, StringComparison.Ordinal);
        Assert.Contains(kind is "unlisted-method" or "linked" ? "| App | 4 | 10 |" : "| App | 3 | 10 |", compared.Summary, StringComparison.Ordinal);
        Assert.Contains(kind == "uncounted" ? "| Runtime 2 of 6 | not counted | not counted |" : "| Runtime 2 of 6 | 3 | 80 |", compared.Summary, StringComparison.Ordinal);
        Assert.Contains(
            $"The parts ran {(kind == "uncounted" ? 280 : 360)} tests in all, a theory's every row. This is compared with nothing: a theory's rows are counted when it runs, not when it is listed.",
            compared.Summary,
            StringComparison.Ordinal);
        Assert.DoesNotContain("win-x64", compared.Summary, StringComparison.Ordinal);
        if (named.Length > 0)
        {
            Assert.Contains(named, compared.Summary, StringComparison.Ordinal);
        }

        var warned = kind is "agree" or "elsewhere" or "linked" ? null : facts.Length > 0 ? $"{line}; {facts}" : line;
        if (warned is null)
        {
            Assert.DoesNotContain("::warning", compared.Output, StringComparison.Ordinal);
        }
        else
        {
            Assert.Contains($"::warning title=linux-x64 tests counted::{warned}", compared.Output, StringComparison.Ordinal);
        }
    }

    /// <summary>
    /// A difference names at most twenty methods of a kind, in order, and says how many more there are.
    /// </summary>
    [Fact]
    public void A_difference_names_twenty_methods_and_counts_the_rest()
    {
        var counts = Counts("agree");
        var listing = Ran(counts["tests-listed-linux-x64"]).Methods.Concat(Enumerable.Range(10, 25).Select(at => $"Jason.App.Tests: Acme.Extra.Listed{at}"));
        counts["tests-listed-linux-x64"] = JsonSerializer.Serialize(new { methods = listing });
        var compared = CompareCounts(counts);
        Assert.Contains("Listed, and run by no part: 25", compared.Summary, StringComparison.Ordinal);
        Assert.Contains("- `Jason.App.Tests: Acme.Extra.Listed29`", compared.Summary, StringComparison.Ordinal);
        Assert.DoesNotContain("Acme.Extra.Listed30", compared.Summary, StringComparison.Ordinal);
        Assert.Contains("- and 5 more", compared.Summary, StringComparison.Ordinal);
    }

    /// <summary>
    /// A theory whose data cannot be listed row by row is listed once and runs as several rows; compared by method, it is
    /// no difference. Through the steps themselves: the part's step writes what a stand-in for the test platform ran, the
    /// package job's step lists what a stand-in for the runner listed, and the comparison reads both.
    /// </summary>
    [Fact]
    public void A_theory_listed_once_and_run_as_several_rows_is_no_difference()
    {
        var decided = Decide(Kinds["a push to main"].Run);
        var step = Assert.Single(TestSteps(Mapping(Jobs(), Testing)), candidate => Scalar(candidate, "if") == Whole);
        var leg = Assert.Single(Legs(decided.Outputs["tests"]), candidate => candidate["rid"] == "linux-x64" && candidate["part"] == "App");
        var ran = RunTests(
            step,
            [[[("Acme.Skills.Codes.Each(code: \"a\")", "Passed"), ("Acme.Skills.Codes.Each(code: \"b\")", "Passed"), ("Acme.Skills.Codes.Each(code: \"c\")", "Passed"), ("Acme.Skills.Codes.Single", "Passed")]]],
            environment: Told(leg));
        Assert.True(ran.Exit == 0, ran.Output);
        var listed = ListSuite(new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["Jason.App.Tests"] = """[{"Assembly":"/work/Jason.App.Tests.dll","Class":"Acme.Skills.Codes","Method":"Each","Explicit":false},{"Assembly":"/work/Jason.App.Tests.dll","Class":"Acme.Skills.Codes","Method":"Single","Explicit":false}]""",
        });
        Assert.True(listed.Exit == 0, listed.Output);

        var counts = Legs(decided.Outputs["tests"]).Where(other => other["rid"] == "linux-x64")
            .ToDictionary(other => $"tests-ran-linux-x64-{other["part"]}", other => other["part"] == "App" ? ran.Counted! : """{"rows":0,"methods":[]}""", StringComparer.Ordinal);
        counts["tests-listed-linux-x64"] = listed.Listed!;
        var compared = CompareCounts(counts);
        Assert.True(compared.Exit == 0, compared.Output);
        Assert.Contains("linux-x64: the parts ran 2 test methods, the whole suite lists 2", compared.Summary, StringComparison.Ordinal);
        Assert.Contains("| App | 2 | 4 |", compared.Summary, StringComparison.Ordinal);
        Assert.DoesNotContain("::warning", compared.Output, StringComparison.Ordinal);
    }

    /// <summary>
    /// Making a difference fail the check is one line: the comparison names the level of what it raises once, as a
    /// warning, and the same step with that one line saying error fails on a difference, naming the platform and both
    /// numbers, and still passes where the sets agree.
    /// </summary>
    [Fact]
    public void Making_a_difference_fail_the_check_is_a_one_line_change()
    {
        var script = Scalar(Steps(Mapping(Jobs(), Platform))[2], "run")!;
        const string Warning = "$difference = 'warning'";
        Assert.Single(script.Split('\n'), text => text.Trim() == Warning);

        var failing = script.Replace(Warning, "$difference = 'error'", StringComparison.Ordinal);
        var differs = CompareCounts(Counts("unrun"), failing);
        Assert.Equal(1, differs.Exit);
        Assert.Contains("::error title=linux-x64 tests counted::linux-x64: the parts ran 24 test methods, the whole suite lists 25", differs.Output, StringComparison.Ordinal);
        Assert.Equal(0, CompareCounts(Counts("agree"), failing).Exit);
    }

    /// <summary>What a part ran or the whole suite lists, as its file says it: the rows, where it says them, and the methods.</summary>
    private static (long Rows, List<string> Methods) Ran(string? json)
    {
        Assert.NotNull(json);
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        return (
            root.TryGetProperty("rows", out var rows) ? rows.GetInt64() : -1,
            [.. root.GetProperty("methods").EnumerateArray().Select(method => method.GetString()!)]);
    }

    /// <summary>
    /// The counts of a push to main as the fetch leaves them, by artifact name, for linux-x64 and win-x64: the parts of each
    /// platform in turn ran three methods each, <c>Acme.P&lt;n&gt;.Test1</c> to <c>Test3</c>, in the assembly of the part's
    /// project, and 10, 20, 40, 80, 80, 80, 40 and 10 rows, and the whole suite lists those 24 methods; as
    /// <paramref name="kind"/> changes it — <c>linked</c> runs one class in App's and in Cli's assembly and lists it in both,
    /// <c>unrun</c> lists one method more, <c>unlisted-method</c> runs one more in App, <c>twice</c> runs Runtime 1 of 6's
    /// first method in Runtime 3 of 6 as well, <c>uncounted</c> drops Runtime 2 of 6's file, <c>unlisted</c> drops the
    /// listing, and <c>elsewhere</c> gives win-x64 a listing that differs.
    /// </summary>
    private static Dictionary<string, string> Counts(string kind)
    {
        var tests = Decide(Kinds["a push to main"].Run).Outputs["tests"];
        int[] rows = [10, 20, 40, 80, 80, 80, 40, 10];
        var counts = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var rid in new[] { "linux-x64", "win-x64" })
        {
            var parts = Legs(tests).Where(leg => leg["rid"] == rid).Select(leg => leg["part"]).ToList();
            Assert.Equal(rows.Length, parts.Count);
            var listed = new List<string>();
            for (var at = 0; at < parts.Count; at++)
            {
                var assembly = parts[at] switch { "App" => "Jason.App.Tests", "Cli, Contracts and PluginHost" => "Jason.Cli.Tests", _ => "Jason.Runtime.Tests" };
                var methods = Enumerable.Range(1, 3).Select(test => $"{assembly}: Acme.P{at}.Test{test}").ToList();
                if (rid == "linux-x64" && kind == "linked" && assembly is "Jason.App.Tests" or "Jason.Cli.Tests")
                {
                    methods.Add($"{assembly}: Jason.Runtime.Tests.CriticalTierTests.Every_case_is_named");
                }


                listed.AddRange(methods);
                if (rid == "linux-x64" && kind == "uncounted" && parts[at] == "Runtime 2 of 6")
                {
                    continue;
                }

                var ran = new List<string>(methods);
                if (rid == "linux-x64" && kind == "unlisted-method" && parts[at] == "App")
                {
                    ran.Add("Jason.App.Tests: Acme.Extra.Ran");
                }

                if (rid == "linux-x64" && kind == "twice" && parts[at] == "Runtime 3 of 6")
                {
                    ran.Add("Jason.Runtime.Tests: Acme.P2.Test1");
                }

                counts[$"tests-ran-{rid}-{parts[at]}"] = JsonSerializer.Serialize(new { rows = rows[at], methods = ran });
            }

            if (rid == "linux-x64" && kind == "unrun")
            {
                listed.Add("Jason.Runtime.Tests: Acme.Extra.Listed");
            }

            if (rid == "win-x64" && kind == "elsewhere")
            {
                listed.Add("Jason.Runtime.Tests: Acme.Extra.Elsewhere");
            }

            if (!(rid == "linux-x64" && kind == "unlisted"))
            {
                counts[$"tests-listed-{rid}"] = JsonSerializer.Serialize(new { methods = listed });
            }
        }

        return counts;
    }

    /// <summary>
    /// The package job's listing step run as a runner runs it, from the repository's root, for linux-x64, with a stand-in
    /// for <c>dotnet</c> that answers each test project's listing from <paramref name="answers"/> by the project's name — a
    /// JSON listing, <c>exit 1</c> for a listing that fails, anything else as it is — and an empty listing for a project
    /// it does not name. Says the calls, with the path's separators as forward slashes, and the file it kept.
    /// </summary>
    private static (int Exit, List<string> Calls, string? Listed, string Output) ListSuite(Dictionary<string, string> answers)
    {
        using var tree = new TempTree();
        var step = Assert.Single(Steps(Mapping(Jobs(), Packaging)), candidate => Scalar(candidate, "name") == "List the whole suite");
        var script = Path.Combine(tree.Root, "list.ps1");
        File.WriteAllText(script, Scalar(step, "run"));
        var calls = Path.Combine(tree.Root, "calls");
        File.WriteAllText(calls, string.Empty);
        var plan = Path.Combine(tree.Root, "answers.json");
        File.WriteAllText(plan, JsonSerializer.Serialize(answers));

        var harness = Path.Combine(tree.Root, "harness.ps1");
        File.WriteAllText(harness, $$"""
            $ErrorActionPreference = 'Stop'
            function dotnet {
                Add-Content -LiteralPath '{{calls}}' -Value (($args -join ' ').Replace('\', '/'))
                $answers = Get-Content -Raw -LiteralPath '{{plan}}' | ConvertFrom-Json -AsHashtable
                $name = [IO.Path]::GetFileNameWithoutExtension("$($args[0])")
                $answer = if ($answers.ContainsKey($name)) { $answers[$name] } else { '[]' }
                if ($answer -ceq 'exit 1') { $global:LASTEXITCODE = 1; return }
                $global:LASTEXITCODE = 0
                $answer
            }
            Set-Location -LiteralPath '{{RepositoryRoot()}}'
            & '{{script}}'
            exit $LASTEXITCODE
            """);

        var told = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["RID"] = "linux-x64",
            ["RUNNER_TEMP"] = tree.Root,
        };
        var ran = Pwsh(told, "-File", harness);
        var listed = Path.Combine(tree.Root, "tests-listed", "listed.json");
        return (
            ran.Exit,
            [.. File.ReadAllLines(calls).Where(line => line.Length > 0)],
            File.Exists(listed) ? File.ReadAllText(listed).Trim() : null,
            ran.Stdout + ran.Stderr);
    }

    /// <summary>
    /// The platform job's comparing step run as a runner runs it, for linux-x64 on a push to main, with the counts laid out
    /// as the fetch leaves them: each artifact, by name, a folder holding its one file, <c>ran.json</c> for a part and
    /// <c>listed.json</c> for the listing. <paramref name="script"/> stands in for the step's own.
    /// </summary>
    private static (int Exit, string Summary, string Output) CompareCounts(Dictionary<string, string> counts, string? script = null)
    {
        using var tree = new TempTree();
        var step = Steps(Mapping(Jobs(), Platform))[2];
        var file = Path.Combine(tree.Root, "compare.ps1");
        File.WriteAllText(file, script ?? Scalar(step, "run"));
        var summary = Path.Combine(tree.Root, "summary");
        File.WriteAllText(summary, string.Empty);
        var fetched = Path.Combine(tree.Root, "tests-counted");
        foreach (var (artifact, content) in counts)
        {
            Directory.CreateDirectory(Path.Combine(fetched, artifact));
            File.WriteAllText(Path.Combine(fetched, artifact, artifact.StartsWith("tests-listed-", StringComparison.Ordinal) ? "listed.json" : "ran.json"), content);
        }

        var told = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["RID"] = "linux-x64",
            ["TESTS"] = Decide(Kinds["a push to main"].Run).Outputs["tests"],
            ["COUNTS"] = fetched,
            ["GITHUB_STEP_SUMMARY"] = summary,
        };
        var ran = Pwsh(told, "-File", file);
        return (ran.Exit, File.ReadAllText(summary), ran.Stdout + ran.Stderr);
    }

    /// <summary>The parts a platform's tests run in, as the deciding step is given them.</summary>
    private static List<Dictionary<string, string>> Parts() => Legs($"{{\"include\":{Scalar(Mapping(Step("legs"), "env"), "PARTS")}}}");

    /// <summary>The parts of the whole suite: every part that is neither the critical tier's nor the pages'.</summary>
    private static List<Dictionary<string, string>> WholeParts() => [.. Parts().Where(part => part["tier"] == "false" && part["pages"] == "false")];

    /// <summary>The words of a space-separated list a part names.</summary>
    private static string[] Words(string list) => list.Split(' ', StringSplitOptions.RemoveEmptyEntries);

    /// <summary>Whether <paramref name="name"/> is <paramref name="outer"/> or a namespace inside it.</summary>
    private static bool Inside(string name, string outer) => name == outer || name.StartsWith(outer + ".", StringComparison.Ordinal);

    /// <summary>The namespaces a test project's own sources declare, its build output aside.</summary>
    private static HashSet<string> Namespaces(string project) =>
        [.. Directory.EnumerateFiles(project, "*.cs", SearchOption.AllDirectories)
            .Where(file => !file.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar).Any(segment => segment is "bin" or "obj"))
            .SelectMany(file => Regex.Matches(File.ReadAllText(file), @"^namespace\s+([A-Za-z0-9_.]+)", RegexOptions.Multiline).Select(match => match.Groups[1].Value))];

    /// <summary>What a test step is told for one leg of the parts' matrix.</summary>
    private static Dictionary<string, string> Told(Dictionary<string, string> leg) =>
        new(StringComparer.Ordinal)
        {
            ["TITLE"] = $"{leg["rid"]} tests: {leg["part"]}",
            ["PROJECTS"] = leg["projects"],
            ["NAMESPACES"] = leg["namespaces"],
            ["NOT_NAMESPACES"] = leg["not_namespaces"],
            ["CLASSES"] = leg["classes"],
            ["NOT_CLASSES"] = leg["not_classes"],
            ["WITH_PAGES"] = leg.GetValueOrDefault("with_pages", string.Empty),
        };

    /// <summary>
    /// The filters the script hands the test platform for each part that runs the runtime's tests, by platform and part,
    /// each as the option and its value: what a runner's step makes of the parts a push to main decides.
    /// </summary>
    private static readonly Lazy<Dictionary<string, Dictionary<string, List<string>>>> RuntimeFilters = new(() =>
    {
        var decided = Decide(Kinds["a push to main"].Run);
        var step = Assert.Single(TestSteps(Mapping(Jobs(), Testing)), candidate => Scalar(candidate, "if") == Whole);
        return Legs(decided.Outputs["tests"])
            .Where(leg => Words(leg["projects"]).Contains("Jason.Runtime.Tests", StringComparer.Ordinal))
            .GroupBy(leg => leg["rid"], StringComparer.Ordinal)
            .ToDictionary(
                platform => platform.Key,
                platform => platform.ToDictionary(
                    leg => leg["part"],
                    leg =>
                    {
                        var words = Assert.Single(RunTests(step, [[]], environment: Told(leg)).Calls).Split(' ');
                        return words.Select((word, at) => (word, at)).Where(pair => pair.word.StartsWith("--filter-", StringComparison.Ordinal))
                            .Select(pair => $"{pair.word} {words[pair.at + 1]}").ToList();
                    },
                    StringComparer.Ordinal),
                StringComparer.Ordinal);
    });

    /// <summary>
    /// Whether a part handed <paramref name="filters"/> runs the tests of the class <paramref name="name"/>, a full name: it
    /// matches one of the include filters of each kind the part has, and none of its exclude filters. A filter's value names
    /// a namespace or a class exactly, or, ending in a wildcard, every name that starts with what comes before it.
    /// </summary>
    private static bool Runs(List<string> filters, string name)
    {
        var space = name[..name.LastIndexOf('.')];
        List<string> Values(string option) => [.. filters.Where(filter => filter.StartsWith(option + " ", StringComparison.Ordinal)).Select(filter => filter[(option.Length + 1)..])];
        static bool Match(string value, string candidate) =>
            value.EndsWith('*') ? candidate.StartsWith(value[..^1], StringComparison.Ordinal) : candidate == value;

        var namespaces = Values("--filter-namespace");
        var classes = Values("--filter-class");
        return (namespaces.Count == 0 || namespaces.Any(value => Match(value, space)))
            && (classes.Count == 0 || classes.Any(value => Match(value, name)))
            && !Values("--filter-not-namespace").Any(value => Match(value, space))
            && !Values("--filter-not-class").Any(value => Match(value, name));
    }

    /// <summary>
    /// The full names of the classes a test project's own sources declare, its build output aside, as the test platform
    /// names them: a class declared inside another is named after it with a plus between, <c>Outer+Inner</c>. A class is
    /// inside the nearest class declared above it at a shallower indent.
    /// </summary>
    private static HashSet<string> Classes(string project) =>
        [.. Directory.EnumerateFiles(project, "*.cs", SearchOption.AllDirectories)
            .Where(file => !file.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar).Any(segment => segment is "bin" or "obj"))
            .SelectMany(file => Declared(File.ReadAllText(file)))];

    /// <summary>The full names of the classes one source file declares, nested ones as <c>Outer+Inner</c>.</summary>
    private static List<string> Declared(string text)
    {
        var space = Regex.Match(text, @"^namespace\s+([A-Za-z0-9_.]+)", RegexOptions.Multiline);
        if (!space.Success)
        {
            return [];
        }

        var names = new List<string>();
        var around = new Stack<(int Indent, string Name)>();
        foreach (Match match in Regex.Matches(text, @"^([ \t]*)(?:(?:public|internal|private|protected|sealed|static|abstract|partial|file)\s+)*(?:class|record)\s+(\w+)", RegexOptions.Multiline))
        {
            var indent = match.Groups[1].Value.Length;
            while (around.Count > 0 && around.Peek().Indent >= indent)
            {
                around.Pop();
            }

            var name = around.Count > 0 ? $"{around.Peek().Name}+{match.Groups[2].Value}" : match.Groups[2].Value;
            around.Push((indent, name));
            names.Add($"{space.Groups[1].Value}.{name}");
        }

        return names;
    }

    /// <summary>
    /// A class declared inside another is named as the test platform names it, the outer class, a plus, and the inner one,
    /// and a pattern of the outer class's name matches it; a class after the nested one at the outer indent is the outer
    /// class's sibling again.
    /// </summary>
    [Fact]
    public void A_nested_class_is_named_after_the_class_around_it_with_a_plus()
    {
        var names = Declared("""
            namespace Acme.Tests.Plugins.Reply;

            public class ReplyStubTests
            {
                private sealed class Fake
                {
                    public sealed record Row(string Name);
                }

                public static class Helpers
                {
                }
            }

            internal static class Other
            {
            }
            """);
        Assert.Equal(
            ["Acme.Tests.Plugins.Reply.ReplyStubTests", "Acme.Tests.Plugins.Reply.ReplyStubTests+Fake", "Acme.Tests.Plugins.Reply.ReplyStubTests+Fake+Row", "Acme.Tests.Plugins.Reply.ReplyStubTests+Helpers", "Acme.Tests.Plugins.Reply.Other"],
            names);
        Assert.True(Runs(["--filter-class Acme.Tests.Plugins.Reply.ReplyStub*"], "Acme.Tests.Plugins.Reply.ReplyStubTests+Fake"));
        Assert.False(Runs(["--filter-class Acme.Tests.Plugins.Reply.ReplyStub*"], "Acme.Tests.Plugins.Reply.Other"));
    }

    /// <summary>
    /// The platform job's step run as a runner runs it, for <paramref name="rid"/>, told the parts the version job decided,
    /// with a stand-in for <c>gh</c> that lists <paramref name="jobs"/> as the API's query hands them on — a name, a status and
    /// a conclusion to a line, tab-separated — or fails, when the list is not <paramref name="listed"/>.
    /// </summary>
    private static (int Exit, List<string> Calls, string Summary, string Output) CheckPlatform(
        string rid, string tests, IEnumerable<(string Name, string Status, string Conclusion)> jobs, bool listed, string package = "true")
    {
        using var tree = new TempTree();
        var step = Steps(Mapping(Jobs(), Platform))[0];
        var script = Path.Combine(tree.Root, "platform.ps1");
        File.WriteAllText(script, Scalar(step, "run"));
        var calls = Path.Combine(tree.Root, "calls");
        File.WriteAllText(calls, string.Empty);
        var summary = Path.Combine(tree.Root, "summary");
        File.WriteAllText(summary, string.Empty);
        var answer = Path.Combine(tree.Root, "jobs.tsv");
        File.WriteAllLines(answer, jobs.Select(job => $"{job.Name}\t{job.Status}\t{job.Conclusion}"));

        var harness = Path.Combine(tree.Root, "harness.ps1");
        File.WriteAllText(harness, $$"""
            function gh {
                Add-Content -LiteralPath '{{calls}}' -Value ($args -join ' ')
                if ('{{(listed ? "yes" : "no")}}' -eq 'no') { $global:LASTEXITCODE = 1; return }
                Get-Content -LiteralPath '{{answer}}'
                $global:LASTEXITCODE = 0
            }
            & '{{script}}'
            exit $LASTEXITCODE
            """);

        var told = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["GH_TOKEN"] = "not-a-token",
            ["REPOSITORY"] = ThisRepository,
            ["RUN"] = "42",
            ["RID"] = rid,
            ["TESTS"] = tests,
            ["PACKAGE"] = package,
            ["GITHUB_STEP_SUMMARY"] = summary,
        };
        var ran = Pwsh(told, "-File", harness);
        return (ran.Exit, [.. File.ReadAllLines(calls).Where(line => line.Length > 0)], File.ReadAllText(summary), ran.Stdout + ran.Stderr);
    }

    /// <summary>What a part of the tests that names no project and no namespace is told.</summary>
    private static readonly Dictionary<string, string> Unnamed = new(StringComparer.Ordinal) { ["PROJECTS"] = "", ["NAMESPACES"] = "", ["NOT_NAMESPACES"] = "", ["CLASSES"] = "", ["NOT_CLASSES"] = "" };

    /// <summary>The version a test step is told the build carries. Made up.</summary>
    private const string TestedVersion = "0.0.0-dev";

    /// <summary>One test result as a report names it: the test, and Passed or Failed.</summary>
    private sealed record Outcome(string Test, string Result)
    {
        public static implicit operator Outcome((string Test, string Result) pair) => new(pair.Test, pair.Result);
    }

    /// <summary>
    /// A test step of ci.yml run as a runner runs it, from the repository's root, with a stand-in for <c>dotnet</c>: a
    /// PowerShell function, which a command name finds before any program. Each call is recorded, with the results
    /// directory written as <c>&lt;results&gt;</c>, writes one report per attempt that <paramref name="attempts"/> gives
    /// for that call — each attempt the tests it ran and how each ended, in the layout the platform's repeat writes — and
    /// exits with the code <paramref name="exits"/> gives that call, 0 when it gives none. The step is told its own
    /// environment's names with made-up values, and <paramref name="environment"/> over them.
    /// </summary>
    private static (int Exit, List<string> Calls, string Summary, string Output, string? Counted) RunTests(
        YamlMappingNode step, Outcome[][][] attempts, int[]? exits = null, Dictionary<string, string>? environment = null)
    {
        using var tree = new TempTree();
        var results = Path.Combine(tree.Root, "test-results");
        var calls = Path.Combine(tree.Root, "calls");
        File.WriteAllText(calls, string.Empty);
        var summary = Path.Combine(tree.Root, "summary");
        File.WriteAllText(summary, string.Empty);
        var plan = Path.Combine(tree.Root, "plan.json");
        File.WriteAllText(plan, JsonSerializer.Serialize(new
        {
            attempts = attempts.Select(call => call.Select(attempt => attempt.Select(outcome => new[] { outcome.Test, outcome.Result }))),
            exits = exits ?? [],
        }));
        var script = Path.Combine(tree.Root, "step.ps1");
        File.WriteAllText(script, Scalar(step, "run"));

        var harness = Path.Combine(tree.Root, "harness.ps1");
        File.WriteAllText(harness, $$"""
            $ErrorActionPreference = 'Stop'
            $global:called = 0
            function dotnet {
                $plan = Get-Content -Raw -LiteralPath '{{plan}}' | ConvertFrom-Json
                $directory = $args[[array]::IndexOf($args, '--results-directory') + 1]
                Add-Content -LiteralPath '{{calls}}' -Value (($args -join ' ').Replace('{{results}}', '<results>').Replace('\', '/'))
                $call = $global:called
                $global:called++
                $assembly = if ($args -contains '--project') { [IO.Path]::GetFileNameWithoutExtension($args[[array]::IndexOf($args, '--project') + 1]) } else { 'Jason.Solution' }
                $attempt = 0
                foreach ($tests in @(if ($call -lt @($plan.attempts).Count) { $plan.attempts[$call] })) {
                    $attempt++
                    $into = Join-Path $directory "Retries/run/$attempt"
                    New-Item -ItemType Directory -Force -Path $into | Out-Null
                    $lines = @($tests | ForEach-Object { "<UnitTestResult testName=`"$([Security.SecurityElement]::Escape($_[0]))`" outcome=`"$($_[1])`" />" })
                    $definitions = @($tests | ForEach-Object {
                        $full = "$($_[0])".Split('(')[0]
                        $at = $full.LastIndexOf('.')
                        "<UnitTest name=`"$([Security.SecurityElement]::Escape($_[0]))`"><TestMethod codeBase=`"/work/bin/Release/net10.0/$assembly.dll`" className=`"$($full.Substring(0, $at))`" name=`"$($full.Substring($at + 1))`" /></UnitTest>"
                    })
                    Set-Content -LiteralPath (Join-Path $into 'attempt.trx') -Value "<TestRun xmlns=`"http://microsoft.com/schemas/VisualStudio/TeamTest/2010`"><TestDefinitions>$($definitions -join '')</TestDefinitions><Results>$($lines -join '')</Results></TestRun>"
                }
                $global:LASTEXITCODE = if ($call -lt @($plan.exits).Count) { $plan.exits[$call] } else { 0 }
            }
            Set-Location -LiteralPath '{{RepositoryRoot()}}'
            & '{{script}}'
            exit $LASTEXITCODE
            """);

        var told = Node(step, "env") is YamlMappingNode env
            ? Variables(env).ToDictionary(pair => pair.Key, pair => pair.Key == "VERSION" ? TestedVersion : $"a {pair.Key.ToLowerInvariant()}", StringComparer.Ordinal)
            : new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (name, value) in environment ?? [])
        {
            told[name] = value;
        }

        told["RUNNER_TEMP"] = tree.Root;
        told["GITHUB_STEP_SUMMARY"] = summary;
        var ran = Pwsh(told, "-File", harness);
        var counted = Path.Combine(tree.Root, "tests-ran", "ran.json");
        return (
            ran.Exit,
            [.. File.ReadAllLines(calls).Where(line => line.Length > 0)],
            File.ReadAllText(summary),
            ran.Stdout + ran.Stderr,
            File.Exists(counted) ? File.ReadAllText(counted).Trim() : null);
    }

    // --- what a run decides and reports --------------------------------------------------------------------------

    /// <summary>
    /// What the deciding step wrote: its outputs by name, the run's summary, what it printed, and the record it kept; and the
    /// listing of this run's tree it was given.
    /// </summary>
    private sealed record Decided(Dictionary<string, string> Outputs, string Summary, string Stdout, JsonNode? Record, string[] Listing);

    /// <summary>
    /// The deciding step's script, run as a runner runs a <c>pwsh</c> step, told about <paramref name="run"/> by the names the
    /// workflow tells it, with the legs the workflow gives it. A run whose earlier ready run is named gets that run's record —
    /// <see cref="Tested"/> under its tree, and the set it names — unless <paramref name="record"/> says what the record holds
    /// instead. A pull request whose props file is given on both sides runs in a repository of its own that holds the two
    /// texts as objects, and both listings name them, as a checkout holds the merge and its base.
    /// </summary>
    private static Decided Decide(Run run, string? record = null, bool recordIsThere = true, string? found = null, bool refused = false)
    {
        var step = Step("legs");
        var env = Mapping(step, "env");

        using var tree = new TempTree();
        var script = Path.Combine(tree.Root, "legs.ps1");
        File.WriteAllText(script, Scalar(step, "run"));
        var output = Path.Combine(tree.Root, "output");
        File.WriteAllText(output, string.Empty);
        var summary = Path.Combine(tree.Root, "summary");
        File.WriteAllText(summary, string.Empty);

        string[] lines = run.Listing ?? Tested;
        var baseLines = run.Base;
        var checkout = string.Empty;
        if (run.Props is var (before, after))
        {
            checkout = Path.Combine(tree.Root, "checkout");
            Directory.CreateDirectory(checkout);
            Git(checkout, "init", "--quiet");
            lines = [.. lines, PropsEntry(checkout, after)];
            baseLines = [.. baseLines ?? [], PropsEntry(checkout, before)];
        }

        var listing = Path.Combine(tree.Root, "listing.txt");
        File.WriteAllLines(listing, lines);
        var listed = string.Empty;
        if (baseLines is not null)
        {
            listed = Path.Combine(tree.Root, "base.txt");
            File.WriteAllLines(listed, baseLines);
        }

        var recorded = string.Empty;
        if (record is not null || run.TestedTree is not null)
        {
            recorded = Path.Combine(tree.Root, "earlier", "record.json");
            Directory.CreateDirectory(Path.GetDirectoryName(recorded)!);
            if (recordIsThere)
            {
                File.WriteAllText(recorded, record ?? RecordFor(PullRequestNumber, run.TestedTree!, run.TestedSet, FoundRef));
            }
        }

        var environment = new Dictionary<string, string>
        {
            ["EVENT"] = run.Event,
            ["ACTION"] = run.Action,
            ["DRAFT"] = run.Draft,
            ["PULL_REQUEST"] = run.Event == "pull_request" ? PullRequest : string.Empty,
            ["SHA"] = Sha,
            ["REF"] = RefOf(run),
            ["BRANCH"] = run.Event == "pull_request" ? run.Branch : string.Empty,
            ["TARGET"] = run.Target,
            ["TREE"] = Tree,
            ["LISTING"] = listing,
            ["BASE"] = listed,
            ["RECORD"] = recorded,
            ["FOUND"] = found ?? (recorded.Length > 0 ? $"run 301 on {FoundRef} tested tree {run.TestedTree}" : $"no run that passed kept a record of tree {Tree}"),
            ["REPOSITORY"] = ThisRepository,
            ["HEAD_REPOSITORY"] = run.Event == "pull_request" ? run.HeadRepository : string.Empty,
            ["OUTSIDE_A_HOTFIX"] = Scalar(env, "OUTSIDE_A_HOTFIX")!,
            ["PLATFORMS"] = Scalar(env, "PLATFORMS")!,
            ["PARTS"] = Scalar(env, "PARTS")!,
            ["UPDATES"] = Scalar(env, "UPDATES")!,
            ["GITHUB_OUTPUT"] = output,
            ["GITHUB_STEP_SUMMARY"] = summary,
            ["RUNNER_TEMP"] = tree.Root,
            ["GIT_CONFIG_NOSYSTEM"] = "1",
        };
        var into = checkout.Length > 0 ? $"Set-Location -LiteralPath '{checkout}'; " : string.Empty;
        var ran = Pwsh(environment, "-Command", $"$ErrorActionPreference = 'Stop'; {into}& '{script}'");
        Assert.True(refused ? ran.Exit != 0 : ran.Exit == 0, $"the deciding step exited {ran.Exit}: {ran.Stdout}{ran.Stderr}");

        var said = Outputs(output);
        JsonNode? kept = null;
        if (said.TryGetValue("record", out var directory) && directory.Length > 0)
        {
            kept = JsonNode.Parse(File.ReadAllText(Path.Combine(directory, "record.json")));
        }

        return new Decided(said, File.ReadAllText(summary), ran.Stdout, kept, lines);
    }

    /// <summary>The ref a run runs on, as the workflow tells the deciding step: a pull request's merge, or the branch a push lands on.</summary>
    private static string RefOf(Run run) => run.Event == "pull_request" ? $"refs/pull/{PullRequest}/merge" : $"refs/heads/{run.Target}";

    /// <summary>The props file's entry in a listing: <paramref name="text"/> written as an object of the repository at <paramref name="checkout"/>.</summary>
    private static string PropsEntry(string checkout, string text)
    {
        var file = Path.Combine(checkout, $"props-{Guid.NewGuid():N}");
        File.WriteAllText(file, text);
        return $"100644 blob {Git(checkout, "hash-object", "-w", file).Trim()}\t{VersionProps}";
    }

    /// <summary>The props file as the base holds it, with each change's text replaced, line by line.</summary>
    private static string Props(params (string From, string To)[] changes) =>
        string.Join('\n', PropsLines.Select(line => changes.Aggregate(line, (text, change) => text.Replace(change.From, change.To, StringComparison.Ordinal)))) + "\n";

    /// <summary>
    /// The listing of a pull request's tree against <see cref="AtTheBase"/>: the given pins moved — all four unless named —
    /// and each further path added, but for the props file, whose entry <see cref="Decide"/> adds.
    /// </summary>
    private static string[] PinsMoved(string[]? pins = null, params string[] added)
    {
        var moving = pins ?? Pins;
        var moved = AtTheBase.Select(line => moving.Contains(line[(line.IndexOf('\t') + 1)..], StringComparer.Ordinal)
            ? Regex.Replace(line, " blob [0-9a-f]{40}\t", " blob 9999999999999999999999999999999999999999\t")
            : line);
        return [.. moved, .. added.Select(path => $"100644 blob 5555555555555555555555555555555555555555\t{path}")];
    }

    /// <summary>
    /// What a run reports, from what its version job decided: the checks whose jobs run, the checks the stand-in reports as
    /// skipped by rule, and the checks of jobs a condition skips, which report success under their own names. A matrix job a
    /// condition skips reports no leg's name. A platform's package and the parts of its tests report under names of their
    /// own, which no ruleset requires; they are left out here and said by <see cref="PartsReported"/>.
    /// </summary>
    private static (List<string> Ran, List<string> ByRule, List<string> ByCondition) Report(Dictionary<string, string> decided)
    {
        var (ran, byRule, byCondition, _) = ReportAll(decided);
        return (ran, byRule, byCondition);
    }

    /// <summary>The checks a platform's package and the parts of its tests report under, from what the version job decided.</summary>
    private static List<string> PartsReported(Dictionary<string, string> decided) => ReportAll(decided).Parts;

    private static (List<string> Ran, List<string> ByRule, List<string> ByCondition, List<string> Parts) ReportAll(Dictionary<string, string> decided)
    {
        var ran = new List<string>();
        var byRule = new List<string>();
        var byCondition = new List<string>();
        var parts = new List<string>();
        foreach (var (key, value) in Jobs().Children)
        {
            var job = (YamlMappingNode)value;
            var name = Scalar(job, "name") ?? key.ToString();
            var condition = Scalar(job, "if");
            Assert.True(condition is null or Full or Build or Always or Package or Linux or Desktop or Skipping, $"The '{key}' job runs on '{condition}', which is none of the version job's words.");
            var on = condition switch
            {
                Full => decided["full"] == "true",
                Build or Always => decided["build"] == "true",
                Package => decided["package"] == "true",
                Linux => decided["linux"] == "true",
                Desktop => decided["desktop"] == "true",
                Skipping => decided["skipping"] == "true",
                _ => true,
            };

            var matrix = Node(job, "strategy") is YamlMappingNode strategy ? Node(strategy, "matrix") : null;
            if (matrix is null)
            {
                (on ? ran : byCondition).Add(name);
                continue;
            }

            if (!on)
            {
                continue;
            }

            var output = Regex.Match((matrix as YamlScalarNode)?.Value ?? string.Empty, @"^\$\{\{\s*fromJSON\(needs\.version\.outputs\.(\w+)\)\s*\}\}$");
            Assert.True(output.Success, $"The '{key}' job's matrix is not one the version job decides.");
            var names = Legs(decided[output.Groups[1].Value])
                .Select(leg => Regex.Replace(name, @"\$\{\{\s*matrix\.(\w+)\s*\}\}", match => leg[match.Groups[1].Value]));
            (key.ToString() switch { StandIn => byRule, Packaging or Testing => parts, _ => ran }).AddRange(names);
        }

        return (ran, byRule, byCondition, parts);
    }

    // --- what the step that looks finds ---------------------------------------------------------------------------

    /// <summary>The head a run of the release's pull request ran at. Made up.</summary>
    private const string Head = "feed0000000000000000000000000000000000c3";

    /// <summary>The ref of the run that kept the record a run is given, unless it is given another. Made up.</summary>
    private const string FoundRef = "refs/pull/7/merge";

    /// <summary>The call that asks for the records of <see cref="Tree"/>, the tree of the push a lookup runs for.</summary>
    private const string OfTheTree = $"api repos/acme/jason/actions/artifacts?name=tested-tree-{Tree}&per_page=20";

    private static Dictionary<string, string> Facts(string @event, string action = "", string draft = "", string target = "main", string branch = FeatureBranch) =>
        new(StringComparer.Ordinal)
    {
        ["EVENT"] = @event,
        ["ACTION"] = action,
        ["DRAFT"] = draft,
        ["PULL_REQUEST"] = @event == "pull_request" ? PullRequest : string.Empty,
        ["BRANCH"] = @event == "pull_request" ? branch : string.Empty,
        ["TARGET"] = target,
        ["TREE"] = Tree,
        ["REPOSITORY"] = "acme/jason",
        ["GH_TOKEN"] = "not-a-token",
    };

    /// <summary>The runs the API lists, newest first, each from this repository.</summary>
    private static string RunsAnswer(params long[] ids) => RunsAnswerFrom([.. ids.Select(id => (id, ThisRepository))]);

    /// <summary>The runs the API lists, newest first, each with the repository its head came from, null once that repository is gone.</summary>
    private static string RunsAnswerFrom(params (long Id, string? HeadRepository)[] runs) =>
        new JsonObject
        {
            ["workflow_runs"] = new JsonArray(runs.Select(run => (JsonNode)new JsonObject
            {
                ["id"] = run.Id,
                ["head_sha"] = Head,
                ["head_repository"] = run.HeadRepository is null ? null : new JsonObject { ["full_name"] = run.HeadRepository },
            }).ToArray()),
        }.ToJsonString();

    /// <summary>A run's artifacts, as the API lists them: each by its name, expired or not.</summary>
    private static string RunArtifactsAnswer(params (string Name, bool Expired)[] artifacts) =>
        new JsonObject
        {
            ["artifacts"] = new JsonArray(artifacts.Select(artifact => (JsonNode)new JsonObject { ["name"] = artifact.Name, ["expired"] = artifact.Expired }).ToArray()),
        }.ToJsonString();

    /// <summary>The artifacts named by <see cref="Tree"/>, as the API lists them: each with the run that kept it, when, and whether it has expired.</summary>
    private static string TreeArtifactsAnswer(params (long Run, string Created, bool Expired)[] artifacts) =>
        new JsonObject
        {
            ["total_count"] = artifacts.Length,
            ["artifacts"] = new JsonArray(artifacts.Select(artifact => (JsonNode)new JsonObject
            {
                ["name"] = $"tested-tree-{Tree}",
                ["expired"] = artifact.Expired,
                ["created_at"] = artifact.Created,
                ["workflow_run"] = new JsonObject { ["id"] = artifact.Run, ["head_sha"] = Head },
            }).ToArray()),
        }.ToJsonString();

    /// <summary>
    /// A run as the API answers for it: whether it has finished, and how, and the repository its head came from, which is
    /// null once that repository is gone.
    /// </summary>
    private static string RunAnswer(string status, string? conclusion, string? headRepository = ThisRepository) =>
        new JsonObject
        {
            ["status"] = status,
            ["conclusion"] = conclusion,
            ["head_repository"] = headRepository is null ? null : new JsonObject { ["full_name"] = headRepository },
        }.ToJsonString();

    /// <summary>
    /// A record as a run keeps it, naming the set it ran and the ref it ran on; one that names no set, or no ref, names none.
    /// A push's record names no pull request.
    /// </summary>
    private static string RecordFor(int? pullRequest, string tree, string? checks = null, string? @ref = null)
    {
        var record = new JsonObject
        {
            ["tree"] = tree,
            ["commit"] = AnotherSha,
            ["pull_request"] = pullRequest,
        };
        if (@ref is not null)
        {
            record["ref"] = @ref;
        }

        if (checks is not null)
        {
            record["checks"] = checks;
        }

        record["listing"] = JsonSerializer.SerializeToNode(Tested);
        return record.ToJsonString();
    }

    /// <summary>
    /// The step that looks for what an earlier run tested, run as a runner runs it, with a stand-in for <c>gh</c> defined
    /// before it: a PowerShell function, which a command name finds before any program, answers each call named in
    /// <paramref name="answers"/> and fails every other, and <c>gh run download</c> hands over the record kept for that run in
    /// <paramref name="records"/>. What came back: the step's outputs, the calls it made, and the record it found.
    /// </summary>
    private static (Dictionary<string, string> Outputs, List<string> Calls, string? Record) Look(
        Dictionary<string, string> facts, Dictionary<string, string> answers, Dictionary<long, string>? records = null)
    {
        using var tree = new TempTree();
        var script = Path.Combine(tree.Root, "earlier.ps1");
        File.WriteAllText(script, Scalar(Step("earlier"), "run"));
        var output = Path.Combine(tree.Root, "output");
        File.WriteAllText(output, string.Empty);
        var calls = Path.Combine(tree.Root, "calls");
        File.WriteAllText(calls, string.Empty);
        var answered = Path.Combine(tree.Root, "answers.json");
        File.WriteAllText(answered, JsonSerializer.Serialize(answers));
        var kept = Path.Combine(tree.Root, "kept");
        foreach (var (id, record) in records ?? new Dictionary<long, string>())
        {
            Directory.CreateDirectory(Path.Combine(kept, id.ToString(System.Globalization.CultureInfo.InvariantCulture)));
            File.WriteAllText(Path.Combine(kept, id.ToString(System.Globalization.CultureInfo.InvariantCulture), "record.json"), record);
        }

        var harness = Path.Combine(tree.Root, "harness.ps1");
        File.WriteAllText(harness, $$"""
            $ErrorActionPreference = 'Stop'
            function gh {
                $call = $args -join ' '
                Add-Content -LiteralPath '{{calls}}' -Value $call
                if ($args[0] -eq 'run' -and $args[1] -eq 'download') {
                    $from = Join-Path '{{kept}}' $args[2]
                    if (-not (Test-Path -LiteralPath $from)) { $global:LASTEXITCODE = 1; return }
                    $into = $args[[array]::IndexOf($args, '--dir') + 1]
                    New-Item -ItemType Directory -Force -Path $into | Out-Null
                    Copy-Item -LiteralPath (Join-Path $from 'record.json') -Destination $into
                    $global:LASTEXITCODE = 0
                    return
                }
                $answers = Get-Content -Raw -LiteralPath '{{answered}}' | ConvertFrom-Json -AsHashtable
                if ($answers.ContainsKey($call)) { $global:LASTEXITCODE = 0; $answers[$call] } else { $global:LASTEXITCODE = 1 }
            }
            & '{{script}}'
            """);

        var environment = new Dictionary<string, string>(facts) { ["GITHUB_OUTPUT"] = output, ["RUNNER_TEMP"] = tree.Root };
        var ran = Pwsh(environment, "-File", harness);
        Assert.True(ran.Exit == 0, $"the step failed rather than finding nothing: {ran.Stderr}");

        var said = Outputs(output);
        var found = said.TryGetValue("record", out var path) && path.Length > 0 ? File.ReadAllText(path) : null;
        return (said, [.. File.ReadAllLines(calls).Where(line => line.Length > 0)], found);
    }

    /// <summary>
    /// The step that looks, for a push to <paramref name="target"/> of <see cref="Tree"/>, where the one artifact named by that
    /// tree holds <paramref name="record"/> and its run passed.
    /// </summary>
    private static (Dictionary<string, string> Outputs, List<string> Calls, string? Record) LookForTheRecord(string target, string record) =>
        Look(
            Facts("push", target: target),
            new Dictionary<string, string>(StringComparer.Ordinal)
            {
                [OfTheTree] = TreeArtifactsAnswer((301, "2026-10-22T10:00:00Z", false)),
                ["api repos/acme/jason/actions/runs/301"] = RunAnswer("completed", "success"),
            },
            new Dictionary<long, string> { [301] = record });

    // --- reading the workflow -------------------------------------------------------------------------------------

    /// <summary>The tree <see cref="Tested"/> with one path's entry changed or added, of the given mode, or taken out.</summary>
    private static string[] Changed(string path, string mode = "100644", bool removed = false)
    {
        var kept = Tested.Where(line => line[(line.IndexOf('\t') + 1)..] != path);
        return removed ? [.. kept] : [.. kept, $"{mode} blob 5555555555555555555555555555555555555555\t{path}"];
    }

    /// <summary>The tree <see cref="Tested"/> with each of <paramref name="paths"/> changed or added, as <see cref="Changed"/> changes one.</summary>
    private static string[] ChangedAll(params string[] paths) =>
        [.. Tested.Where(line => !paths.Contains(line[(line.IndexOf('\t') + 1)..], StringComparer.Ordinal)),
            .. paths.Select(path => $"100644 blob 5555555555555555555555555555555555555555\t{path}")];

    private static YamlMappingNode Jobs() => Mapping(Parse(Read(Ci)), "jobs");

    /// <summary>A permissions mapping as <c>scope=access</c>, in order.</summary>
    private static List<string> Grants(YamlMappingNode permissions) =>
        [.. permissions.Children.Select(pair => $"{pair.Key}={pair.Value}").Order(StringComparer.Ordinal)];

    /// <summary>A job's steps that run the test suite: by <c>dotnet test</c>, or through the script that runs it.</summary>
    private static List<YamlMappingNode> TestSteps(YamlMappingNode job) =>
        Node(job, "steps") is YamlSequenceNode steps
            ? [.. steps.Children.Cast<YamlMappingNode>().Where(step => Scalar(step, "run") is { } run
                && (run.Contains("dotnet test", StringComparison.Ordinal) || run.Contains("Invoke-Tests.ps1", StringComparison.Ordinal)))]
            : [];

    /// <summary>Whether a test step of ci.yml tests the critical tier alone: it hands the script the tier's switch.</summary>
    private static bool Tiered(string command) => Regex.IsMatch(command, $@"\s{TierSwitch}(\s|$)");

    /// <summary>Whether a test step of ci.yml tests the pages group alone: it hands the script the pages' switch.</summary>
    private static bool Paged(string command) => Regex.IsMatch(command, $@"\s{PagesSwitch}(\s|$)");

    /// <summary>Whether a step runs, given what the version job decided: on no condition, or on the word of the tier, the whole suite or the pages.</summary>
    private static bool StepRuns(YamlMappingNode step, Dictionary<string, string> decided) =>
        Scalar(step, "if") switch
        {
            null => true,
            "needs.version.outputs.tier == 'true'" => decided["tier"] == "true",
            Whole => decided["whole"] == "true",
            OnPages => decided["pages"] == "true",
            var condition => throw new InvalidOperationException($"A test step runs on '{condition}', which is none of the words of the tier, the whole suite or the pages."),
        };

    /// <summary>Whether a step of the desktop's job runs, given what the version job decided: on no condition, or on the pages' word either way.</summary>
    private static bool DesktopStepRuns(YamlMappingNode step, Dictionary<string, string> decided) =>
        Scalar(step, "if") switch
        {
            null => true,
            OnPages => decided["pages"] == "true",
            NotOnPages => decided["pages"] != "true",
            var condition => throw new InvalidOperationException($"A step of the desktop's job runs on '{condition}', which is not the pages' word."),
        };

    private static List<YamlMappingNode> Steps(YamlMappingNode job) =>
        [.. Assert.IsType<YamlSequenceNode>(Node(job, "steps")).Children.Cast<YamlMappingNode>()];

    /// <summary>One of the version job's steps, by its id.</summary>
    private static YamlMappingNode Step(string id) =>
        Assert.Single(Steps(Mapping(Jobs(), "version")), step => Scalar(step, "id") == id);

    private static Dictionary<string, string> Variables(YamlMappingNode env) =>
        env.Children.ToDictionary(pair => pair.Key.ToString(), pair => pair.Value.ToString(), StringComparer.Ordinal);

    /// <summary>What a step wrote to <c>GITHUB_OUTPUT</c>, by name.</summary>
    private static Dictionary<string, string> Outputs(string output) =>
        File.ReadAllLines(output)
            .Where(line => line.Contains('=', StringComparison.Ordinal))
            .ToDictionary(line => line[..line.IndexOf('=', StringComparison.Ordinal)], line => line[(line.IndexOf('=', StringComparison.Ordinal) + 1)..], StringComparer.Ordinal);

    /// <summary>The legs of a matrix the version job decided: <c>{"include":[{"rid":…,"os":…}]}</c>, or the checks it skips.</summary>
    private static List<Dictionary<string, string>> Legs(string matrix)
    {
        using var document = JsonDocument.Parse(matrix);
        return [.. document.RootElement.GetProperty("include").EnumerateArray()
            .Select(leg => leg.EnumerateObject().ToDictionary(property => property.Name, property => property.Value.GetString()!, StringComparer.Ordinal))];
    }
}
