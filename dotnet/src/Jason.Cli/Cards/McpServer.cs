using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Jason.Contracts;
using Jason.Contracts.Discovery;

namespace Jason.Cli.Cards;

/// <summary>
/// <c>jason mcp-server</c>: a Model Context Protocol server over standard input and output, one JSON-RPC 2.0 message a
/// line, written by hand so that no package stands between the protocol and what is written. It offers seven read-only
/// tools whose answers an agent host draws as Jason's cards (<see cref="CardTools"/>) and the one page that draws them
/// (<see cref="CardsPage"/>). A mode of the executable, never a verb: an agent host starts it, nobody types it.
/// </summary>
/// <remarks>
/// Nothing but protocol lines is ever written to <c>output</c>; a diagnostic goes to the environment's stderr and names
/// what happened, never a line it was handed or a word a person or a letter holds. It is a client of the Runtime API as a
/// verb is, through the descriptor of the data directory its environment names, and it starts nothing: with no runtime a
/// tool says so. Two reads are not the runtime's: Reply's sign-in and accounts, from Reply's own program, and the plugin
/// catalog, one <c>GET</c> of the store's published file, which is the only request the cards' server itself sends off
/// the machine.
/// It reads until its input ends, then exits 0.
/// <para>
/// Limits, named and not mended: a line is read whole whatever its length, and a runtime's response too, both writers
/// being local and trusted; and it answers one request at a time, so a ping or a cancel sent during a call waits for that
/// call, which a runtime that does not answer can hold for its reads' own time budgets.
/// </para>
/// </remarks>
public static class McpServer
{
    /// <summary>The protocol versions it speaks, the newest first; a client asking for another is answered with the first.</summary>
    internal static readonly string[] ProtocolVersions = ["2025-11-25", "2025-06-18", "2025-03-26", "2024-11-05"];

    /// <summary>The MCP Apps extension's identifier.</summary>
    internal const string AppsExtension = "io.modelcontextprotocol/ui";

    private const int ParseError = -32700;

    private const int InvalidRequest = -32600;

    private const int MethodNotFound = -32601;

    private const int InvalidParams = -32602;

    /// <summary>MCP's code for a resource the server does not hold.</summary>
    private const int ResourceNotFound = -32002;

    /// <summary>The one line a wrong argument is answered with on stderr.</summary>
    internal const string UsageLine =
        "usage: jason mcp-server [--data-dir <absolute path>]; an agent host starts it and speaks MCP on its standard input and output.";

    /// <summary>
    /// The mode as the executable enters it: standard input and output as UTF-8 whatever the console's code page, the data
    /// directory <see cref="PathsFor"/> names, and an environment whose own stdout is nowhere, so nothing but protocol
    /// reaches the real one.
    /// </summary>
    public static async Task<int> RunAsync(string[] args, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(args);
        if (PathsFor(args, out var problem) is not { } paths)
        {
            await Console.Error.WriteLineAsync($"{UsageLine} {problem}").ConfigureAwait(false);
            return ExitCodes.Usage;
        }

        var env = new CliEnvironment(TextWriter.Null, Console.Error, paths);
        using var input = new StreamReader(Console.OpenStandardInput(), new UTF8Encoding(false));
        using var output = new StreamWriter(Console.OpenStandardOutput(), new UTF8Encoding(false));
        return await RunAsync(env, input, output, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// The installation the server reads: the data directory <c>--data-dir</c> names, which wins over the environment as
    /// <c>runtime run</c>'s flag does, since a registration that carries its installation must not be overruled by what the
    /// session it starts in has set; else the one <c>JASON_DATA_DIR</c> names, else the default. The path must be absolute;
    /// any other argument, or the flag twice, is refused, and the refusal never repeats what was given.
    /// </summary>
    internal static JasonPaths? PathsFor(string[] args, out string? problem)
    {
        ArgumentNullException.ThrowIfNull(args);
        problem = null;
        switch (args)
        {
            case []:
                return JasonPaths.FromEnvironment();
            case ["--data-dir", var named] when Path.IsPathFullyQualified(named):
                return new JasonPaths(named);
            case ["--data-dir", _]:
                problem = "--data-dir takes an absolute path.";
                return null;
            default:
                problem = "It takes --data-dir and its path, once, or nothing.";
                return null;
        }
    }

    public static async Task<int> RunAsync(CliEnvironment env, TextReader input, TextWriter output, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(env);
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(output);

        var tools = new CardTools(env);
        while (await input.ReadLineAsync(cancellationToken).ConfigureAwait(false) is { } line)
        {
            if (string.IsNullOrWhiteSpace(line))
            {
                continue;
            }

            if (await AnswerAsync(line, tools, env.Error, cancellationToken).ConfigureAwait(false) is { } answer)
            {
                // One message a line: the serializer escapes every line break inside a string, so none ends a message early.
                await output.WriteAsync(answer.ToJsonString() + "\n").ConfigureAwait(false);
                await output.FlushAsync(cancellationToken).ConfigureAwait(false);
            }
        }

        return 0;
    }

    /// <summary>The answer to one line, or null for a notification, a response, or anything else that wants none.</summary>
    private static async Task<JsonObject?> AnswerAsync(string line, CardTools tools, TextWriter error, CancellationToken cancellationToken)
    {
        JsonNode? message;
        try
        {
            message = JsonNode.Parse(line);
        }
        catch (JsonException)
        {
            error.WriteLine("mcp-server: a line that is not JSON was answered with a parse error.");
            return Error(null, ParseError, "The line is not JSON.");
        }

        if (message is not JsonObject request)
        {
            // A batch among them: the protocol's later versions have none, and no host sends one.
            error.WriteLine("mcp-server: a message that is not one JSON object was refused.");
            return Error(null, InvalidRequest, "A message is one JSON object.");
        }

        // The id as far as it was read: a member named twice, or any other surprise in reading the message, refuses that
        // message alone and never the server, and what stderr says holds no text of it.
        JsonNode? id = null;
        try
        {
            return await AnswerAsync(request, tools, error, readId => id = readId, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception unforeseen) when (unforeseen is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            error.WriteLine("mcp-server: a message that could not be read was refused.");
            return Error(id, InvalidRequest, "The message could not be read.");
        }
    }

    private static async Task<JsonObject?> AnswerAsync(JsonObject request, CardTools tools, TextWriter error, Action<JsonNode?> readId, CancellationToken cancellationToken)
    {
        var hasId = request.TryGetPropertyValue("id", out var idNode);
        var id = idNode is JsonValue value && value.GetValueKind() is JsonValueKind.String or JsonValueKind.Number ? idNode.DeepClone() : null;
        readId(id?.DeepClone());
        if (Text(request["method"]) is not { } method)
        {
            // A response to a request this server never sends is not answered; anything else without a method is refused.
            return request.ContainsKey("result") || request.ContainsKey("error") ? null : Error(id, InvalidRequest, "A request names its method.");
        }

        if (!hasId)
        {
            // A notification: initialized, cancelled, a change of roots. None asks anything of this server.
            return null;
        }

        if (id is null || Text(request["jsonrpc"]) != "2.0")
        {
            error.WriteLine("mcp-server: a request without a usable id or version was refused.");
            return Error(id, InvalidRequest, "A request carries jsonrpc 2.0 and an id that is a string or a number.");
        }

        var parameters = request["params"] as JsonObject ?? [];
        switch (method)
        {
            case "initialize":
                tools.DrawsPage = DeclaresApps(parameters);
                return Result(id, Initialize(parameters));
            case "ping":
                return Result(id, []);
            case "tools/list":
                return Result(id, new JsonObject { ["tools"] = tools.List() });
            case "tools/call":
                if (Text(parameters["name"]) is not { } name || !CardTools.Knows(name))
                {
                    return Error(id, InvalidParams, "Unknown tool.");
                }

                // Arguments are one object of the members the tool's schema lists: anything else is refused, never read as none.
                var given = parameters["arguments"];
                if (given is not null and not JsonObject)
                {
                    return Error(id, InvalidParams, "The arguments are one JSON object.");
                }

                var arguments = given as JsonObject ?? [];
                if (!CardTools.TakesAll(name, arguments))
                {
                    return Error(id, InvalidParams, "An argument the tool does not take.");
                }

                return Result(id, await tools.CallAsync(name, arguments, cancellationToken).ConfigureAwait(false));
            case "resources/list":
                return Result(id, new JsonObject { ["resources"] = new JsonArray(CardsPage.Listed()) });
            case "resources/templates/list":
                return Result(id, new JsonObject { ["resourceTemplates"] = new JsonArray() });
            case "resources/read":
                return Text(parameters["uri"]) == CardsPage.Uri
                    ? Result(id, new JsonObject { ["contents"] = new JsonArray(CardsPage.Contents()) })
                    : Error(id, ResourceNotFound, "No such resource.");
            default:
                // server/discover among them, which a host may send before initialize: unknown here, and the host goes on.
                return Error(id, MethodNotFound, "Method not found.");
        }
    }

    /// <summary>
    /// The client's version where it is one this server speaks, else the newest it does; the tools and the resources; and
    /// the MCP Apps extension said, though nothing here waits on the client's saying it: a client that draws no page gets
    /// the same tools, whose answers read as text, and only the reports a page reads are left out for it
    /// (<see cref="DeclaresApps"/>).
    /// </summary>
    private static JsonObject Initialize(JsonObject parameters)
    {
        var asked = Text(parameters["protocolVersion"]);
        return new JsonObject
        {
            ["protocolVersion"] = asked is not null && ProtocolVersions.Contains(asked, StringComparer.Ordinal) ? asked : ProtocolVersions[0],
            ["capabilities"] = new JsonObject
            {
                ["tools"] = new JsonObject { ["listChanged"] = false },
                ["resources"] = new JsonObject { ["listChanged"] = false, ["subscribe"] = false },
                ["extensions"] = new JsonObject
                {
                    [AppsExtension] = new JsonObject { ["mimeTypes"] = new JsonArray(CardsPage.MimeType) },
                },
            },
            ["serverInfo"] = new JsonObject
            {
                ["name"] = "jason",
                ["title"] = "Jason",
                ["version"] = JasonVersion.Current,
            },
        };
    }

    /// <summary>
    /// Whether the client's <c>initialize</c> declared the MCP Apps extension, an object under its key in
    /// <c>capabilities.extensions</c>: a host that draws the cards' page says so there, and one that draws none, a terminal
    /// session among them, does not. Absent, null or of another shape, it is not declared.
    /// </summary>
    internal static bool DeclaresApps(JsonObject parameters) =>
        parameters["capabilities"] is JsonObject capabilities
        && capabilities["extensions"] is JsonObject extensions
        && extensions[AppsExtension] is JsonObject;

    /// <summary>A node's text when it is a JSON string, else null.</summary>
    internal static string? Text(JsonNode? node) =>
        node is JsonValue value && value.GetValueKind() == JsonValueKind.String ? value.GetValue<string>() : null;

    private static JsonObject Result(JsonNode id, JsonObject result) => new()
    {
        ["jsonrpc"] = "2.0",
        ["id"] = id,
        ["result"] = result,
    };

    private static JsonObject Error(JsonNode? id, int code, string message) => new()
    {
        ["jsonrpc"] = "2.0",
        ["id"] = id,
        ["error"] = new JsonObject { ["code"] = code, ["message"] = message },
    };
}
