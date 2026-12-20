using System;
using System.Threading.Tasks;
using Jellyfin.Plugin.SportsHub.Services;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.Filters;

namespace Jellyfin.Plugin.SportsHub.Api;

/// <summary>
/// Notices when an app is about to play something (it asks for playback info or opens a live stream), so a running
/// channel test makes room for it.
/// </summary>
public sealed class ViewerStartingFilter : IAsyncActionFilter
{
    private readonly StreamActivity _activity;

    /// <summary>
    /// Initializes a new instance of the <see cref="ViewerStartingFilter"/> class.
    /// </summary>
    /// <param name="activity">The viewer activity.</param>
    public ViewerStartingFilter(StreamActivity activity)
    {
        _activity = activity;
    }

    /// <inheritdoc />
    public Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(next);
        if (context.ActionDescriptor is ControllerActionDescriptor { ControllerName: "MediaInfo" })
        {
            _activity.ViewerStarting();
        }

        return next();
    }
}
