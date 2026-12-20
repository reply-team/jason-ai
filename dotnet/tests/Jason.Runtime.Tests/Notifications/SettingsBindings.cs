using System.Text;
using System.Text.Json.Nodes;
using Jason.Contracts.Api;
using Jason.Contracts.Discovery;
using Jason.Contracts.Json;
using Jason.Runtime.Configuration;
using Jason.Runtime.Notifications;

namespace Jason.Runtime.Tests.Notifications;

/// <summary>
/// A notification plugin's binding as a person writes it: as text in the settings file, under
/// <c>Notifications:Plugins:&lt;id&gt;:Binding</c>, and read back by the runtime the way it reads every channel. The
/// settings file goes through .NET configuration, a string store, so a value spelled like a number reaches the plugin as
/// the number (docs/routing.md, "What a global binding cannot express"); a package test that hands its binding over as a
/// JSON object never meets that, and this is the door it is met at.
/// </summary>
internal static class SettingsBindings
{
    /// <summary>Names the plugin as a channel with the binding given as the JSON text a person types, beside what the file holds.</summary>
    public static void Name(JasonPaths paths, string id, string binding)
    {
        var settings = File.Exists(paths.UserSettingsFile)
            ? JsonNode.Parse(File.ReadAllText(paths.UserSettingsFile))!.AsObject()
            : new JsonObject();
        settings["Notifications"] = new JsonObject
        {
            ["Toast"] = false,
            ["Plugins"] = new JsonObject { [id] = new JsonObject { ["Binding"] = JsonNode.Parse(binding) } },
        };
        File.WriteAllText(paths.UserSettingsFile, settings.ToJsonString(JasonJson.Options), new UTF8Encoding(false));
    }

    /// <summary>The channel the runtime makes for the plugin from the settings in force: the one a notification is sent through.</summary>
    public static INotificationChannel Channel(RuntimeApiFixture api, string id) =>
        api.Resolve<INotificationChannels>()
            .Resolve(api.Resolve<LiveSettings<NotificationsOptions>>().Current)
            .Single(channel => channel.Name == id);

    /// <summary>What the runtime's own report says of the channel: whether a notification would be tried on it now, and why not.</summary>
    public static async Task<NotificationChannelInfo> ReportedAsync(RuntimeApiFixture api, string id, CancellationToken cancellationToken)
    {
        var info = await api.PostOkAsync<SystemInfoResponse>(Operations.SystemInfo, new { }, cancellationToken);
        return info.Notifications!.Channels.Single(channel => channel.Channel == id);
    }
}
