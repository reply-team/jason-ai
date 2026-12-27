using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;

/// <summary>
/// The two commands of the Salesforce CLI its plugin runs, answered from <c>sf.json</c> beside the program: <c>--version</c>
/// says <c>version</c>, and any other command says <c>stdout</c> and <c>stderr</c> and ends with <c>exit</c>, after
/// <c>sleep_ms</c>. Every start's arguments are a line of <c>sf.calls</c>, a JSON array.
/// </summary>
internal static class SalesforceCli
{
    public static async Task<int> RunAsync(string[] args)
    {
        var home = Path.GetDirectoryName(Environment.ProcessPath)!;
        await File.AppendAllTextAsync(Path.Combine(home, "sf.calls"), JsonSerializer.Serialize(args) + "\n");
        var answer = JsonNode.Parse(await File.ReadAllTextAsync(Path.Combine(home, "sf.json")))!;
        if (args is ["--version"])
        {
            await Console.Out.WriteLineAsync(string.Create(CultureInfo.InvariantCulture, $"@salesforce/cli/{answer["version"]} win32-x64 node-v22.20.0"));
            return 0;
        }

        await Task.Delay(answer["sleep_ms"]?.GetValue<int>() ?? 0);
        await Console.Error.WriteAsync(answer["stderr"]?.GetValue<string>() ?? string.Empty);
        await Console.Out.WriteAsync(answer["stdout"]?.GetValue<string>() ?? string.Empty);
        return answer["exit"]?.GetValue<int>() ?? 0;
    }
}
