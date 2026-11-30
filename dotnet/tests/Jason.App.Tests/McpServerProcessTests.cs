using System.Diagnostics;
using System.Text.Json.Nodes;
using Jason.Runtime.Tests;

namespace Jason.App.Tests;

/// <summary>
/// The real executable in its MCP server mode: what the console entry gives an agent host, which no in-process test sees.
/// Its standard output is the protocol in UTF-8 with no byte order mark, a ping is answered, and the end of its input ends
/// it with exit 0. It is given a data directory of its own with no runtime in it, and starts nothing.
/// </summary>
public sealed class McpServerProcessTests
{
    [Fact]
    public async Task The_real_executable_answers_a_ping_in_utf8_with_no_byte_order_mark_and_exits_0_at_the_end_of_input()
    {
        var data = Path.Combine(Path.GetTempPath(), "jason-mcp-server-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(data);
        try
        {
            var start = new ProcessStartInfo("dotnet")
            {
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
            };
            start.ArgumentList.Add(Path.Combine(AppContext.BaseDirectory, "jason.dll"));
            start.ArgumentList.Add("mcp-server");
            start.ArgumentList.Add("--data-dir");
            start.ArgumentList.Add(data);
            TestRuntimeEnvironment.Offline(start.Environment, data);

            using var process = Process.Start(start) ?? throw new InvalidOperationException("The executable did not start.");
            var error = process.StandardError.ReadToEndAsync(TestContext.Current.CancellationToken);
            using var output = new MemoryStream();
            var copied = process.StandardOutput.BaseStream.CopyToAsync(output, TestContext.Current.CancellationToken);
            await process.StandardInput.WriteAsync("{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"ping\"}\n");
            process.StandardInput.Close();

            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
            deadline.CancelAfter(TimeSpan.FromSeconds(60));
            await process.WaitForExitAsync(deadline.Token);
            await copied;

            var bytes = output.ToArray();
            Assert.Equal(0, process.ExitCode);
            Assert.True(bytes.Length > 0, "Nothing was written to standard output. Stderr: " + await error);
            Assert.Equal((byte)'{', bytes[0]);
            var line = System.Text.Encoding.UTF8.GetString(bytes).TrimEnd('\n');
            Assert.DoesNotContain('\n', line);
            var answer = JsonNode.Parse(line)!;
            Assert.Equal(1, answer["id"]!.GetValue<int>());
            Assert.Empty(answer["result"]!.AsObject());
        }
        finally
        {
            Directory.Delete(data, recursive: true);
        }
    }
}
