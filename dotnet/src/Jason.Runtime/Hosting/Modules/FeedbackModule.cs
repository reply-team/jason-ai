using Jason.Contracts.Api;
using Jason.Runtime.Api;
using Jason.Runtime.Feedback;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace Jason.Runtime.Hosting.Modules;

/// <summary>
/// A person's feedback on Jason. Two verbs: preview an item, masked and shown as it would go, and send what a preview
/// showed by its mark.
/// </summary>
public static class FeedbackModule
{
    public static IServiceCollection AddFeedbackModule(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.AddSingleton<FeedbackPreviews>();
        services.AddSingleton<FeedbackSender>();
        services.AddScoped<FeedbackMaskingSource>();
        services.AddScoped<IFeedbackInvoker, PluginFeedbackInvoker>();
        return services.AddScoped<FeedbackService>();
    }

    public static void MapFeedbackOperations(this IEndpointRouteBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);

        app.MapOperation<FeedbackService, FeedbackPreviewRequest, FeedbackPreviewDto>(
            Operations.FeedbackPreview, (service, request, cancellationToken) => service.PreviewAsync(request, cancellationToken));
        app.MapOperation<FeedbackService, FeedbackSendRequest, FeedbackSendDto>(
            Operations.FeedbackSend, (service, request, cancellationToken) => service.SendAsync(request, cancellationToken));
    }
}
