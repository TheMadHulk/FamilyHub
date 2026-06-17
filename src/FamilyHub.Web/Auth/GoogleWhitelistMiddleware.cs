using System.Security.Claims;
using FamilyHub.Application.Options;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.Extensions.Options;

namespace FamilyHub.Web.Auth;

public class GoogleWhitelistMiddleware(RequestDelegate next, IOptions<AuthOptions> authOptions)
{
    private readonly HashSet<string> _allowed = authOptions.Value.AllowedEmails
        .Select(e => e.Trim().ToLowerInvariant())
        .Where(e => !string.IsNullOrEmpty(e))
        .ToHashSet();

    public async Task InvokeAsync(HttpContext context)
    {
        if (context.User.Identity?.IsAuthenticated == true)
        {
            var email = context.User.FindFirst(ClaimTypes.Email)?.Value?.ToLowerInvariant();
            if (email is null || (_allowed.Count > 0 && !_allowed.Contains(email)))
            {
                await context.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
                context.Response.Redirect("/access-denied");
                return;
            }
        }

        await next(context);
    }
}
