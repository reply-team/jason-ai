using System.Reflection;
using Xunit.v3;

namespace Jason.Runtime.Tests;

/// <summary>
/// A test of the critical tier: the one test that goes red first when the behaviour its family names breaks.
/// </summary>
/// <remarks>
/// <para>
/// The tier is the fast loop a commit runs before it is pushed:
/// <c>dotnet test --solution dotnet/Jason.slnx -- --filter-trait "Category=Critical"</c>, a few minutes on a
/// workstation. It never stands for the whole suite, which runs once before a pull request is marked ready and again on
/// CI. What else a family holds stays in the suite; the tier takes the test that would fail first.
/// </para>
/// <para>
/// It also takes, method by method, two kinds of test a unit can turn red without touching them, which a tier of first
/// failures alone leaves for the whole suite to find: the tests that run a migration's <c>Up</c> or <c>Down</c> over a
/// database they seeded or hold the migrations' history, which a later migration breaks, and the tests of the commands
/// the pages print, which an edit to a page breaks. Each gives one of the reasons of <see cref="BrokenUntouched"/>.
/// The guard holds every method of those classes to the tier by the classes' names (<see cref="CriticalTier.CarriedWhole"/>);
/// an upgrade method inside a schema class has no name to be held by, and the unit that adds one marks it. The tier's
/// table counts each method of those classes once, however many rows it runs, so a line added to a page, or any row
/// added to a theory of theirs, moves no count in it; a method added to or taken from those classes does.
/// </para>
/// <para>
/// A test of the pages runs beside the tier only on a change that names a path under <c>docs/</c>, so a claim-order,
/// block-clear or canonical-reads guard that also reads code other than the operation catalog, or a file outside
/// <c>docs/</c>, is in the tier by a mark of its own, method by method or row by row, whose reason says what it holds on
/// that side: a change to that side alone names nothing under <c>docs/</c>. Other page guards that read code are read
/// first at the release's pull request.
/// </para>
/// <para>
/// On a fact, or on a theory whose every row belongs to the tier, the attribute marks the method. A theory of which only
/// some rows belong marks those rows instead and carries no attribute: an <c>InlineData</c> row takes
/// <c>Traits = ["Category", "Critical", "CriticalFamily", nameof(Family.X1)]</c>, a member's row is marked through
/// <see cref="CriticalRows"/>, and the reason is a comment above the row, since a row takes no argument of its own.
/// </para>
/// <para>
/// This file is linked into every test project, so the tier is one vocabulary across the six assemblies.
/// <c>Category</c> is also the key of the manual live runs' trait; the two values never meet.
/// </para>
/// </remarks>
[AttributeUsage(AttributeTargets.Method, AllowMultiple = false)]
public sealed class CriticalAttribute(Family family, string why) : Attribute, ITraitAttribute
{
    /// <summary>The trait every critical test carries, with <see cref="Value"/>.</summary>
    public const string Trait = "Category";

    /// <summary>The value of <see cref="Trait"/> that selects the tier.</summary>
    public const string Value = "Critical";

    /// <summary>The trait that names the family, so a family's critical tests can be run, or counted, alone.</summary>
    public const string FamilyTrait = "CriticalFamily";

    public Family Family { get; } = family;

    /// <summary>Why this test is the one of its family that goes red first.</summary>
    public string Why { get; } = why;

    public IReadOnlyCollection<KeyValuePair<string, string>> GetTraits() =>
        [KeyValuePair.Create(Trait, Value), KeyValuePair.Create(FamilyTrait, Family.ToString())];
}

/// <summary>
/// The reasons of the tests the tier carries because a unit can turn them red without touching them, rather than because
/// they fail first. A test that also fails first for a family of its own keeps that family and its own reason.
/// </summary>
public static class BrokenUntouched
{
    /// <summary>A test that runs a migration's <c>Up</c> or <c>Down</c> over a database it seeded, or holds the migrations' history.</summary>
    public const string Migration = "a later migration turns it red without touching it";

    /// <summary>A test of the commands and lines a page prints.</summary>
    public const string PrintedCommand = "an edit to a page turns it red without touching it";
}

/// <summary>
/// Marks the critical rows of a theory fed by a member. A member's rows are shared by every theory that names the
/// member, so a theory with critical rows names a member of its own that marks them, and the member it reads stays
/// unmarked.
/// </summary>
public static class CriticalRows
{
    /// <summary>
    /// Marks every row of <paramref name="rows"/> whose data <paramref name="chosen"/> accepts, where it stands, and
    /// returns the same rows. Pass rows made for this call: a member that returns a new collection each time.
    /// </summary>
    /// <exception cref="InvalidOperationException">No row is accepted: a chosen row has gone from the data. xUnit then
    /// replaces the theory with one failing case, so the whole suite goes red; a run filtered to the tier does not see
    /// it, since that case carries no trait, and the tier's count is held by its guard.</exception>
    public static TRows Mark<TRows>(TRows rows, Family family, Func<object?[], bool> chosen)
        where TRows : IEnumerable<TheoryDataRowBase>
    {
        var marked = 0;
        foreach (var row in rows)
        {
            if (chosen(((ITheoryDataRow)row).GetData()))
            {
                row.WithTrait(CriticalAttribute.Trait, CriticalAttribute.Value)
                    .WithTrait(CriticalAttribute.FamilyTrait, family.ToString());
                marked++;
            }
        }

        return marked > 0
            ? rows
            : throw new InvalidOperationException(
                $"No row of this theory's data is the critical row of {family} it was asked to mark; the row has gone from the data.");
    }
}

/// <summary>
/// The families of the critical tier: each names a behaviour whose breaking must show in the tier, and each has at
/// least one critical test. The UI's golden path is not here: it runs in the browser, under <c>ui/</c>.
/// </summary>
public enum Family
{
    // The boundaries the build enforces.

    /// <summary>The child-process door: every child made by <c>ChildProcess.StartInfo</c>, without a window or a shell, with an environment that is built rather than inherited.</summary>
    B1,

    /// <summary>The references: the CLI, the plugin host, the contracts and the runtime load only what they may, and one executable picks its mode from argv.</summary>
    B2,

    /// <summary>Nothing a person typed reaches a log or a refusal.</summary>
    B3,

    /// <summary>The tree's hygiene: nothing in it points into the work that produced it, and nothing in it points outside it.</summary>
    B4,

    /// <summary>The third-party notices cover every package of the closure at its exact version.</summary>
    B5,

    /// <summary>The UI is one more client of the API: without <c>&lt;data&gt;/ui/</c> the runtime is unchanged, and the UI's fixtures are held one to one.</summary>
    B6,

    /// <summary>The pipeline and the rulesets agree on the checks a merge waits for, and a release is tested before it is packaged.</summary>
    B7,

    /// <summary>The dispatcher reads no meaning from a work item's context.</summary>
    B8,

    /// <summary>The suite never reaches the machine: no real agent host, notification, feed, registration or provider CLI, and no orphaned child.</summary>
    B9,

    // Work execution.

    /// <summary>The transition table is the only way a status moves, and parked work never reaches a dispatcher.</summary>
    W1,

    /// <summary>Attempt fencing: the attempt id is the fence, a write is one guarded UPDATE, one live attempt per item.</summary>
    W2,

    /// <summary>The claim's checks, in their published order, fail closed before a child exists, with no fallback to another plugin or profile.</summary>
    W3,

    /// <summary>
    /// Attempts end through <c>AttemptOutcomes</c>: retried below the limit, final at it, leases and restarts, and a run
    /// that ends waiting, which costs no attempt and is released by the scan, never lost.
    /// </summary>
    W4,

    /// <summary>Never repeated after an ambiguous end: a lost answer costs a recovery read or a person, never a second effect.</summary>
    W5,

    /// <summary>The dispatcher's claim: <c>BEGIN IMMEDIATE</c>, no more items than free slots, one per campaign per scan, one runtime per data directory.</summary>
    W6,

    /// <summary>The launch envelope goes on stdin and nothing on argv; a running attempt keeps the snapshot it was given.</summary>
    W7,

    /// <summary>A caller's idempotency key is the caller's, never derived, and a repeat answers the first.</summary>
    W8,

    /// <summary>The campaign lifecycle, and what archiving cancels.</summary>
    W9,

    /// <summary>Pins: a provider identifier is pinned once per plugin, a different value is recorded beside it, and only a plugin's answer pins.</summary>
    W10,

    /// <summary>Routing: resolved by exact masking over a frozen snapshot; a bad route rejects the whole reload; provenance is never rewritten.</summary>
    W11,

    // Persistence.

    /// <summary>The append-only stores refuse a change three ways, and the runtime's own kinds are reserved.</summary>
    P1,

    /// <summary>Migrations apply at start after the backup, from the oldest database to the head, and a rollback restores only when nothing was written since.</summary>
    P2,

    /// <summary>A finished item's <c>result_json</c> is frozen, on every terminal path.</summary>
    P3,

    // People and safety.

    /// <summary>The do-not-contact register and the channel keys hold at the claim, the pre-flight and the provider.</summary>
    S1,

    /// <summary>The approval gate: nothing that needs a person's word reaches a plugin host without it, and a changed input needs a new word.</summary>
    S2,

    /// <summary>The capability token and every secret are redacted wherever they could land.</summary>
    S3,

    /// <summary>A diagnostic bundle carries shapes, counts and marks, never a value, unless <c>--include-journal</c> says so.</summary>
    S4,

    /// <summary>The loopback API's door: the bearer, the origin and host rules, the descriptor's access, the UI's pairing and its revocation.</summary>
    S5,

    /// <summary>A launched agent session cannot widen its permissions through a profile.</summary>
    S6,

    // Protocols.

    /// <summary>The plugin protocol: the digest the child recomputes, the exit codes, exactly one outcome, the five failure classes, manifests and reloads.</summary>
    R1,

    /// <summary>The CLI's exit codes and JSON, its declared exceptions, and the API's dialect and error envelope.</summary>
    R2,

    /// <summary>The contract documents, the schema dialect's vocabulary, the executed fixtures and <c>context.input</c>.</summary>
    R3,

    /// <summary>The plugin sandbox: no module, shell, state or directory outside the package and the invocation.</summary>
    R4,

    /// <summary>Declaration is not permission: a capability runs only where a grant names it.</summary>
    R5,

    // Install and update.

    /// <summary>Checksums and the release's assets.</summary>
    I1,

    /// <summary>Applying an update, its rollback, and the update check.</summary>
    I2,

    /// <summary>Uninstalling by receipt, skills deployed by receipt, and the belt around purging the data directory.</summary>
    I3,

    /// <summary>The logon registration: idempotent, undone when refused, never another account's.</summary>
    I4,

    // The golden path of each surface, by its steadiest test.

    /// <summary>The runtime and the CLI.</summary>
    E1,

    /// <summary>The executable, the plugin host and the provider's stand-in.</summary>
    E2,

    // Fragile places.

    /// <summary>One LinkedIn key per profile, the same in the runtime, the plugin host, the register, the claim and the migration.</summary>
    F1,

    /// <summary>The register's lift order: the exact text first, the key only where no entry holds the text.</summary>
    F2,

    /// <summary>Invariant mode and the machine's language: a runtime in invariant mode refuses to start, the mode reaches every child, and no test leans on a localized sentence.</summary>
    F3,

    /// <summary>A child's streams: UTF-8, caps that drain, kills that end, grandchildren that hold a pipe.</summary>
    F4,

    /// <summary>Held files: the wait counts from the first refusal and ends on time with its cause kept.</summary>
    F5,

    /// <summary>Program resolution on Windows: npm shims and <c>PATHEXT</c>.</summary>
    F6,

    // Further behaviours the suite holds.

    /// <summary>Configuration: a refused live edit keeps the last good settings, said once; a refused start names the path, never the value.</summary>
    C1,

    /// <summary>The manager loop: its triggers, one open check-in, no loop that feeds itself.</summary>
    M1,

    /// <summary>Inbound sync.</summary>
    N1,

    /// <summary>The events store.</summary>
    N2,

    /// <summary>Notifications as pointers.</summary>
    N3,

    /// <summary>A printed command is a real command: in a page, a skill or a repair.</summary>
    D1,

    /// <summary>A skill's verified row is earned.</summary>
    D2,

    /// <summary>A published document is true of the tree it ships in: no file it ships says what the tree has outgrown.</summary>
    D3,

    /// <summary>
    /// The words an agent is taught, by the skills and by the Desktop chat's instructions and fence, say what was decided:
    /// no sentence teaches what a pin over them refuses.
    /// </summary>
    D4,

    /// <summary>Edges and bounds: caps, cuts through a character, timeouts that are never verdicts, races decided once.</summary>
    X1,

    /// <summary>Containment: no path, link, archive entry or reference leaves its root or its campaign.</summary>
    X2,

    /// <summary>Injection: no value becomes a second terminal line, a script's argument or a provider's template.</summary>
    X3,
}

/// <summary>
/// A test of the pages: one whose outcome can depend on a page, a Markdown file of the repository that no release packs.
/// A pull request into <c>main</c> that changes pages alone runs these tests alone, by the trait this attribute gives:
/// <c>dotnet test --solution dotnet/Jason.slnx -- --filter-trait "Category=Pages"</c>.
/// </summary>
/// <remarks>
/// <para>
/// A class carries it when its tests read a real page of the tree, by the page's path or by walking the tree, and a single
/// test method carries it when the method is the class's one reader of a page; a test that writes a Markdown file of its
/// own in a temporary folder reads no page. A class may carry it while some of its methods carry the Critical trait: both
/// are values of <c>Category</c>, and each filter takes the tests that carry its own.
/// </para>
/// <para>
/// This file is linked into every test project, so the group is one vocabulary across the five assemblies, and each
/// assembly holds its own test classes to the convention <see cref="PagesConventionTests"/> states.
/// </para>
/// </remarks>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, AllowMultiple = false)]
public sealed class PagesAttribute : Attribute, ITraitAttribute
{
    /// <summary>The trait every test of the pages carries, with <see cref="Value"/>.</summary>
    public const string Trait = "Category";

    /// <summary>The value of <see cref="Trait"/> that selects the pages.</summary>
    public const string Value = "Pages";

    public IReadOnlyCollection<KeyValuePair<string, string>> GetTraits() => [KeyValuePair.Create(Trait, Value)];
}

/// <summary>
/// The pages held to a convention, read from this test assembly by reflection: every test class in a namespace that ends
/// in <c>.Documentation</c>, or whose name ends in <c>DocTests</c> or holds <c>Page</c>, carries the Pages trait, on the
/// class or on at least one of its methods, or is named among the exceptions with the reason it reads no page. A class
/// outside the convention that reads a page carries the trait by its own mark, and is not held here.
/// </summary>
[Pages]
public sealed class PagesConventionTests
{
    /// <summary>The test classes the convention names that read no page, by test assembly and full name, each with its reason.</summary>
    private static readonly (string Assembly, string Class, string Why)[] Exceptions =
    [
        ("Jason.App.Tests", "Jason.App.Tests.EndToEnd.StartRefusalPageTests",
            "the page of its name is a console's code page, under which it hears the runtime's refusal; it reads no Markdown"),
        ("Jason.Cli.Tests", "Jason.Cli.Tests.Documentation.ChatWordsTests",
            "it reads the chat's instructions and the skills, which a release packs, so neither is a page"),
        ("Jason.Cli.Tests", "Jason.Cli.Tests.Documentation.DocumentedCommandsTests",
            "it types the commands of the skills and of the wiring check's page, copied beside the tests: the skills are packed, and the wiring check's page is code by the workflow's rule"),
        ("Jason.Cli.Tests", "Jason.Cli.Tests.Documentation.GuardsRegisterNothingTests",
            "it holds that the guards which type the pages' commands are handed a registrar that records; it reads no page itself"),
        ("Jason.Cli.Tests", "Jason.Cli.Tests.Documentation.InstallDesktopScriptTests",
            "it runs the install scripts under install/, which are code; it reads no page"),
        ("Jason.Cli.Tests", "Jason.Cli.Tests.Documentation.InstallScriptTests",
            "it runs the install scripts under install/, which are code; it reads no page"),
        ("Jason.Cli.Tests", "Jason.Cli.Tests.Documentation.ShellWordsTests",
            "it splits lines of its own into shell words; it reads no page"),
        ("Jason.Contracts.Tests", "Jason.Contracts.Tests.OperationContracts.PageTests",
            "the page of its name is a page of a read's results, which it builds itself; it reads no file of the tree"),
        ("Jason.Runtime.Tests", "Jason.Runtime.Tests.Dispatch.InboundSyncPagesTests",
            "the pages of its name are pages of a provider's read, which it makes itself; it reads no file of the tree"),
        ("Jason.Runtime.Tests", "Jason.Runtime.Tests.Documentation.CodexSandboxWorkflowTests",
            "it runs the Codex proof's deciding step over repositories it makes itself; of the tree it reads the workflow alone"),
        ("Jason.Runtime.Tests", "Jason.Runtime.Tests.Documentation.CompiledConsoleBytesTests",
            "it reads the text the programs compile, which is code, not a page"),
        ("Jason.Runtime.Tests", "Jason.Runtime.Tests.Documentation.HygieneWorkflowTests",
            "it runs the hygiene workflow's script over repositories it makes itself; of the tree it reads the workflow alone"),
        ("Jason.Runtime.Tests", "Jason.Runtime.Tests.Documentation.LevelOneFragmentTests",
            "it reads the contract documents, which are JSON, and the catalogue's fragments under skills/, which a release packs"),
        ("Jason.Runtime.Tests", "Jason.Runtime.Tests.Documentation.ShippedRoleSkillTests",
            "it reads the role skills under skills/, which a release packs, so they are no pages"),
        ("Jason.Runtime.Tests", "Jason.Runtime.Tests.Documentation.SkillsAssetTests",
            "it packs skills/ into the release's skills archive: the skills are packed, so they are no pages"),
        ("Jason.Runtime.Tests", "Jason.Runtime.Tests.Documentation.ThirdPartyNoticesTests",
            "it reads THIRD-PARTY-NOTICES and the lockfiles, none of which is Markdown"),
        ("Jason.Runtime.Tests", "Jason.Runtime.Tests.Documentation.WorkflowHarnessTests",
            "it tests the harness the workflow tests run steps through, on scripts of its own; it reads no page"),
        ("Jason.Runtime.Tests", "Jason.Runtime.Tests.Events.EventPageCheckTests",
            "the page of its name is a page of events a read returns, which it makes itself; it reads no file of the tree"),
    ];

    /// <summary>
    /// Every test class of this assembly the convention names carries the trait, or is an exception; and every exception of
    /// this assembly names a test class the convention names, which carries no trait, for a reason.
    /// </summary>
    [Fact]
    [Critical(Family.B7, "a test class of the pages' convention without the trait, whose page a pull request that changes pages alone would leave untested, turns this red")]
    public void Every_test_class_the_convention_names_carries_the_pages_trait_or_is_an_exception_for_a_reason()
    {
        var assembly = typeof(PagesConventionTests).Assembly;
        var name = assembly.GetName().Name!;
        var classes = TestClasses(assembly).ToDictionary(type => type.FullName!, StringComparer.Ordinal);
        var excepted = Exceptions.Where(exception => exception.Assembly == name).ToList();

        var unmarked = classes.Values
            .Where(type => Named(type) && !Marked(type) && !excepted.Any(exception => exception.Class == type.FullName))
            .Select(type => type.FullName!)
            .Order(StringComparer.Ordinal)
            .ToList();
        Assert.True(
            unmarked.Count == 0,
            $"{name}: {unmarked.Count} test class(es) the pages' convention names carry no Pages trait, on the class or on a method: "
                + $"{string.Join(", ", unmarked)}. A class that reads a page carries [Pages]; one that reads none is named among the exceptions, with its reason.");

        foreach (var (_, @class, why) in excepted)
        {
            Assert.True(classes.TryGetValue(@class, out var type) && Named(type), $"{name}: the exception {@class} names no test class the convention names.");
            Assert.False(Marked(type), $"{name}: {@class} carries the Pages trait, so it is no exception.");
            Assert.False(string.IsNullOrWhiteSpace(why), $"{name}: the exception {@class} gives no reason.");
        }
    }

    /// <summary>Whether the convention names a test class: by its namespace, or by its name.</summary>
    private static bool Named(Type type) =>
        (type.Namespace?.EndsWith(".Documentation", StringComparison.Ordinal) ?? false)
        || type.Name.EndsWith("DocTests", StringComparison.Ordinal)
        || type.Name.Contains("Page", StringComparison.Ordinal);

    /// <summary>Whether a test class carries the trait, on itself or on one of its test methods.</summary>
    private static bool Marked(Type type) =>
        type.IsDefined(typeof(PagesAttribute), inherit: true)
        || TestMethods(type).Any(method => method.IsDefined(typeof(PagesAttribute), inherit: true));

    /// <summary>The classes of an assembly that the runner runs tests of: concrete, with a fact or a theory among their methods.</summary>
    private static IEnumerable<Type> TestClasses(Assembly assembly) =>
        assembly.GetTypes().Where(type => type is { IsClass: true, IsAbstract: false } && TestMethods(type).Any());

    private static IEnumerable<MethodInfo> TestMethods(Type type) =>
        type.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static)
            .Where(method => method.IsDefined(typeof(FactAttribute), inherit: true));
}
