using System.Globalization;
using LinkedinBot.Infra.Interfaces.AppServices;

namespace LinkedinBot.Api.Middleware;

/// <summary>
/// Sets the scoped current SaaS user from the authenticated principal's "sub" claim (never from the body, query
/// or headers). Must run after authentication. Anonymous requests leave it unset (0), which matches no user data.
/// </summary>
public class CurrentUserMiddleware
{
    public const string USER_ID_CLAIM = "sub";

    private readonly RequestDelegate _next;

    public CurrentUserMiddleware(RequestDelegate next)
    {
        _next = next;
    }

    public async Task InvokeAsync(HttpContext context, ICurrentUserContext currentUser)
    {
        if (context.User.Identity?.IsAuthenticated == true
            && long.TryParse(context.User.FindFirst(USER_ID_CLAIM)?.Value, NumberStyles.None, CultureInfo.InvariantCulture, out var userId)
            && userId > 0)
        {
            currentUser.SetUser(userId);
        }

        await _next(context);
    }
}
