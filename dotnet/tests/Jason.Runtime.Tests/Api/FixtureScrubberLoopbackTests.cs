using System.Text.Json.Nodes;

namespace Jason.Runtime.Tests.Api;

/// <summary>
/// A stand-in on the loopback interface listens on a port the run chose, and a package pointed at it names that port as its
/// host; in a recorded exchange each port is a fixed number, numbered by first appearance, so a file recorded again is the
/// same file and two stand-ins stay two, and every other host is left as it is. The handlers such a story runs are real children, and what each took is fixed too, where the
/// recording asks for it.
/// </summary>
public sealed class FixtureScrubberLoopbackTests
{
    private const string Data = "/data-of-the-run";

    [Fact]
    public void A_loopback_host_s_port_is_a_fixed_number_by_first_appearance_wherever_it_stands_and_another_host_is_left_alone()
    {
        JsonNode Run(int port, int other) => new FixtureScrubber(Data).Scrub(new JsonObject
        {
            ["entry"] = $"127.0.0.1:{port}",
            ["hosts"] = new JsonArray($"127.0.0.1:{port}", "api.hubapi.com", "localhost:8787"),
            ["message"] = $"the host 127.0.0.1:{port} is not granted",
            ["url"] = $"http://127.0.0.1:{other}/workflows/1?sig=a",
        })!;

        var first = Run(49152, 50333);
        var second = Run(61017, 49001);

        Assert.True(JsonNode.DeepEquals(first, second), $"{first.ToJsonString()} differs from {second.ToJsonString()}");
        Assert.Equal("127.0.0.1:61001", first["entry"]!.GetValue<string>());
        Assert.Equal(["127.0.0.1:61001", "api.hubapi.com", "localhost:8787"], first["hosts"]!.AsArray().Select(each => each!.GetValue<string>()));
        Assert.Equal("the host 127.0.0.1:61001 is not granted", first["message"]!.GetValue<string>());
        Assert.Equal("http://127.0.0.1:61002/workflows/1?sig=a", first["url"]!.GetValue<string>());
    }

    /// <summary>What a real child took is the machine's clock's, never the test's: one fixed number where a recording asks.</summary>
    [Fact]
    public void A_measured_duration_is_one_fixed_number_only_where_the_recording_asks_for_it()
    {
        var handler = new JsonObject { ["plugin_id"] = "hubspot", ["duration_ms"] = 763 };

        Assert.Equal(FixtureScrubber.FixedDuration, new FixtureScrubber(Data, durations: true).Scrub(handler)!["duration_ms"]!.GetValue<int>());
        Assert.Equal(763, new FixtureScrubber(Data).Scrub(handler)!["duration_ms"]!.GetValue<int>());
    }
}
