using System.Security.Claims;
using Microsoft.AspNetCore.Http;

namespace Resume_Maker.Controllers;

internal static class OAuthControllerSupport
{
    public const string SessionCookieName = "OAuthSessionBinding";

    public static void AppendSessionCookie(HttpResponse response, HttpRequest request, string token, DateTime expiresAt)
    {
        response.Cookies.Append(SessionCookieName, token, new CookieOptions
        {
            HttpOnly = true,
            IsEssential = true,
            SameSite = SameSiteMode.Lax,
            Secure = request.IsHttps,
            Expires = expiresAt
        });
    }

    public static bool TryGetUserId(ClaimsPrincipal user, out Guid userId) =>
        Guid.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier), out userId) && userId != Guid.Empty;
}
