using System.Net;

namespace Jason.Runtime.Tests;

/// <summary>
/// How a loopback stand-in loses an answer so that the plugin host sees no answer at all, status 0, on every system.
/// </summary>
/// <remarks>
/// <see cref="HttpListenerResponse.Abort"/> alone does not do that everywhere. On Windows, http.sys resets the connection
/// and the client reads nothing. The listener .NET carries for every other system first writes the response it holds
/// and only then closes: with nothing written and no length declared, that is a whole, empty <c>200</c> in chunks,
/// which a plugin reads as an answer (dotnet/runtime, System.Net.HttpListener, <c>HttpConnection.Close</c> and
/// <c>HttpResponseStream.DisposeCore</c>). A body of one byte is declared before the abort, so that what the listener
/// writes there is a status line and headers promising a byte that never comes: the client's read of the body ends early,
/// and the plugin host hands the plugin status 0, as it does for a reset.
/// </remarks>
internal static class LostAnswer
{
    public static void Cut(HttpListenerResponse response)
    {
        ArgumentNullException.ThrowIfNull(response);
        try
        {
            response.ContentLength64 = 1;
        }
        catch (InvalidOperationException)
        {
            // The headers already went out, with the length the stand-in declared before it wrote; every stand-in that
            // calls this declares one, so the body still falls short of it.
        }

        response.Abort();
    }
}
