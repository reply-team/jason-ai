using System.Net;
using Jason.Cli;
using Jason.Cli.Doctor;
using Jason.Cli.Http;
using Jason.Runtime.Tests;

namespace Jason.Cli.Tests;

public class CliAppTests
{
    [Fact]
    [Critical(Family.R2, "exit 2")]
    public async Task Unknown_command_is_a_usage_error()
    {
        using var dir = new TempPaths();
        var output = new StringWriter();
        var error = new StringWriter();

        var exit = await CliApp.RunAsync(["bogus"], new CliEnvironment(output, error, dir.Paths), TestContext.Current.CancellationToken);

        Assert.Equal(ExitCodes.Usage, exit);
        Assert.Contains("bogus", error.ToString(), StringComparison.Ordinal);
        Assert.Equal(string.Empty, output.ToString());
    }

    [Fact]
    public async Task No_arguments_is_a_usage_error()
    {
        using var dir = new TempPaths();
        var exit = await CliApp.RunAsync([], new CliEnvironment(new StringWriter(), new StringWriter(), dir.Paths), TestContext.Current.CancellationToken);
        Assert.Equal(ExitCodes.Usage, exit);
    }

    [Fact]
    public async Task Help_succeeds_and_lists_the_runtime_command()
    {
        using var dir = new TempPaths();
        var output = new StringWriter();

        var exit = await CliApp.RunAsync(["--help"], new CliEnvironment(output, new StringWriter(), dir.Paths), TestContext.Current.CancellationToken);

        Assert.Equal(ExitCodes.Success, exit);
        Assert.Contains("runtime", output.ToString(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("runtime")]
    [InlineData("campaign")]
    [InlineData("contact")]
    [InlineData("journal")]
    [InlineData("suppression")]
    [InlineData("plugin")]
    [InlineData("update")]
    public async Task Help_lists_every_command_group(string group)
    {
        using var dir = new TempPaths();
        var output = new StringWriter();

        var exit = await CliApp.RunAsync(["--help"], new CliEnvironment(output, new StringWriter(), dir.Paths), TestContext.Current.CancellationToken);

        Assert.Equal(ExitCodes.Success, exit);
        Assert.Contains(group, output.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Runtime_status_is_routed_to_the_command()
    {
        using var dir = new TempPaths();
        var output = new StringWriter();

        var exit = await CliApp.RunAsync(["runtime", "status"], new CliEnvironment(output, new StringWriter(), dir.Paths), TestContext.Current.CancellationToken);

        Assert.Equal(ExitCodes.RuntimeUnavailable, exit);
        Assert.Contains("\"code\":\"no_descriptor\"", output.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_reserved_actor_is_a_usage_error()
    {
        using var dir = new TempPaths();
        var output = new StringWriter();
        var error = new StringWriter();

        var exit = await CliApp.RunAsync(["runtime", "status", "--actor", "system"], new CliEnvironment(output, error, dir.Paths), TestContext.Current.CancellationToken);

        Assert.Equal(ExitCodes.Usage, exit);
        Assert.Contains("--actor", error.ToString(), StringComparison.Ordinal);
        Assert.Contains("Run 'jason --help' for usage.", error.ToString(), StringComparison.Ordinal);
        Assert.Equal(string.Empty, output.ToString());
    }

    [Fact]
    public async Task The_actor_option_is_accepted_before_and_after_the_subcommand()
    {
        using var dir = new TempPaths();

        var before = await CliApp.RunAsync(["--actor", "role:planner", "runtime", "status"], new CliEnvironment(new StringWriter(), new StringWriter(), dir.Paths), TestContext.Current.CancellationToken);
        var after = await CliApp.RunAsync(["runtime", "status", "--actor", "human:ada"], new CliEnvironment(new StringWriter(), new StringWriter(), dir.Paths), TestContext.Current.CancellationToken);

        Assert.Equal(ExitCodes.RuntimeUnavailable, before);
        Assert.Equal(ExitCodes.RuntimeUnavailable, after);
    }

    [Fact]
    public async Task An_unexpected_failure_prints_every_cause_rather_than_the_outermost_one()
    {
        // A type initializer that fails says only that it failed; what failed is in the exception it wraps. A
        // published build once answered an uninstall with exactly that one sentence after the uninstall had
        // already deleted things, and nothing on the screen said why.
        using var dir = new TempPaths();
        dir.WriteDescriptor(new("v1", "0.1.0-dev", "rt_LIVE", 77, "http://127.0.0.1:5000", "the-token", DateTimeOffset.UnixEpoch));
        var error = new StringWriter();
        var handler = new FakeHandler(_ => throw new TypeInitializationException(
            "Some.Serializer",
            new InvalidOperationException("the outer cause", new FileNotFoundException("Could not load file or assembly 'Some.Assembly'."))));

        var exit = await CliApp.RunAsync(["campaign", "list"], new CliEnvironment(new StringWriter(), error, dir.Paths, handler), TestContext.Current.CancellationToken);

        Assert.Equal(ExitCodes.ApiError, exit);
        var said = error.ToString();
        Assert.Contains("The type initializer for 'Some.Serializer' threw an exception.", said, StringComparison.Ordinal);
        Assert.Contains("InvalidOperationException: the outer cause", said, StringComparison.Ordinal);
        Assert.Contains("FileNotFoundException: Could not load file or assembly 'Some.Assembly'.", said, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Help_describes_the_global_actor_option()
    {
        using var dir = new TempPaths();
        var output = new StringWriter();

        var exit = await CliApp.RunAsync(["--help"], new CliEnvironment(output, new StringWriter(), dir.Paths), TestContext.Current.CancellationToken);

        Assert.Equal(ExitCodes.Success, exit);
        Assert.Contains("--actor", output.ToString(), StringComparison.Ordinal);
    }
}

/// <summary>
/// The proxy a call to the runtime takes: the one the environment or the system names, only where it is on this machine's
/// loopback and does not bypass the runtime's address; otherwise none, so the call goes straight to the runtime.
/// </summary>
public class LoopbackProxyTests
{
    private static readonly Uri Runtime = new("http://127.0.0.1:5000/v1/workitem.get");

    /// <summary>Proxies on this machine's loopback, as an agent host's own local proxy is.</summary>
    public static TheoryData<string> OnLoopback => ["http://127.0.0.1:3128", "http://localhost:3128", "http://LOCALHOST:3128", "http://[::1]:3128", "http://127.0.0.2:3128"];

    /// <summary>A proxy on loopback that does not bypass the runtime's address is taken.</summary>
    [Theory]
    [MemberData(nameof(OnLoopback))]
    public void A_proxy_on_loopback_is_taken(string proxy)
    {
        var taken = new LoopbackProxy(new Named(new Uri(proxy)));

        Assert.Equal(new Uri(proxy), taken.GetProxy(Runtime));
        Assert.False(taken.IsBypassed(Runtime));
    }

    /// <summary>Proxies anywhere but this machine's loopback, by address or by a name that is not <c>localhost</c>.</summary>
    public static TheoryData<string> Elsewhere => ["http://192.0.2.1:9", "http://10.0.0.1:8080", "http://0.0.0.0:8080", "http://proxy.example:3128", "http://localhost.example:3128", "http://[2001:db8::1]:3128"];

    /// <summary>A proxy anywhere else is not taken: the call goes straight to the runtime.</summary>
    [Theory]
    [MemberData(nameof(Elsewhere))]
    public void A_proxy_anywhere_else_is_not_taken_and_the_call_goes_straight_to_the_runtime(string proxy)
    {
        var taken = new LoopbackProxy(new Named(new Uri(proxy)));

        Assert.Null(taken.GetProxy(Runtime));
        Assert.True(taken.IsBypassed(Runtime));
    }

    /// <summary>A proxy that bypasses the runtime's address, as one told to reach this machine without it does, stays bypassed.</summary>
    [Fact]
    public void A_proxy_that_bypasses_the_runtime_s_address_is_bypassed_as_before()
    {
        var taken = new LoopbackProxy(new Named(new Uri("http://127.0.0.1:3128"), bypassed: true));

        Assert.Null(taken.GetProxy(Runtime));
        Assert.True(taken.IsBypassed(Runtime));
    }

    /// <summary>Where nothing names a proxy, there is none to take.</summary>
    [Fact]
    public void Where_no_proxy_is_named_the_call_goes_straight_to_the_runtime()
    {
        var taken = new LoopbackProxy(new Named(null));

        Assert.Null(taken.GetProxy(Runtime));
        Assert.True(taken.IsBypassed(Runtime));
    }

    /// <summary>The credentials are the named proxy's own, read and written through.</summary>
    [Fact]
    public void The_credentials_are_the_named_proxy_s_own()
    {
        var named = new Named(new Uri("http://127.0.0.1:3128"));
        var credentials = new NetworkCredential("someone", "something");

        _ = new LoopbackProxy(named) { Credentials = credentials };

        Assert.Same(credentials, named.Credentials);
    }

    /// <summary>
    /// The diagnostic bundle's requests take a proxy by the same rule: where the environment names no handler of its own,
    /// the one they are sent through takes a proxy only on loopback.
    /// </summary>
    [Fact]
    public void The_doctor_s_requests_take_a_proxy_by_the_same_rule()
    {
        using var paths = new TempPaths();

        using var handler = DoctorComposer.Handler(new CliEnvironment(TextWriter.Null, TextWriter.Null, paths.Paths));

        Assert.IsType<LoopbackProxy>(Assert.IsType<SocketsHttpHandler>(handler).Proxy);
    }

    /// <summary>A proxy as the environment or the system would name it: one address for every destination, bypassed or not.</summary>
    private sealed class Named(Uri? proxy, bool bypassed = false) : IWebProxy
    {
        public ICredentials? Credentials { get; set; }

        public Uri? GetProxy(Uri destination) => proxy;

        public bool IsBypassed(Uri host) => bypassed;
    }
}
