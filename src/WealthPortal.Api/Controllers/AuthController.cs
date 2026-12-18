using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using WealthPortal.Api.Configuration;
using WealthPortal.Application.Abstractions;
using WealthPortal.Application.Common;
using WealthPortal.Application.Identity;

namespace WealthPortal.Api.Controllers;

[ApiController]
[Route("api/v1/auth")]
public sealed class AuthController(IAuthService auth, ICurrentUser user) : ControllerBase
{
    private const string CookieName = "wp_refresh";
    private const string CookiePath = "/api/v1/auth";

    [HttpPost("register"), AllowAnonymous, EnableRateLimiting(RateLimits.Auth)]
    public async Task<ActionResult<AuthResponse>> Register(RegisterRequest request, CancellationToken ct) =>
        StatusCode(StatusCodes.Status201Created, SetCookie(await auth.RegisterCustomerAsync(request, ct)));

    [HttpPost("login"), AllowAnonymous, EnableRateLimiting(RateLimits.Auth)]
    public async Task<ActionResult<AuthResponse>> Login(LoginRequest request, CancellationToken ct) =>
        SetCookie(await auth.LoginAsync(request, ct));

    /// <summary>Exchanges the refresh cookie for a new access token and a new cookie.</summary>
    [HttpPost("refresh"), AllowAnonymous, EnableRateLimiting(RateLimits.Refresh)]
    public async Task<ActionResult<AuthResponse>> Refresh(CancellationToken ct)
    {
        EnsureFromOurFrontend();
        try
        {
            return SetCookie(await auth.RefreshAsync(Request.Cookies[CookieName], ct));
        }
        catch (AuthenticationFailedException e)
        {
            // Answered here rather than by the exception handler, which would discard the cookie deletion.
            // A dead cookie left behind would fail again on every page load.
            DeleteCookie();
            return Problem(statusCode: StatusCodes.Status401Unauthorized, title: "Sign-in required", detail: e.Message,
                extensions: new Dictionary<string, object?> { ["errorCode"] = e.Code });
        }
    }

    [HttpPost("logout"), AllowAnonymous]
    public async Task<IActionResult> Logout(CancellationToken ct)
    {
        EnsureFromOurFrontend();
        await auth.LogoutAsync(Request.Cookies[CookieName], ct);
        DeleteCookie();
        return NoContent();
    }

    [HttpPost("change-password"), EnableRateLimiting(RateLimits.Auth)]
    public async Task<IActionResult> ChangePassword(ChangePasswordRequest request, CancellationToken ct)
    {
        await auth.ChangePasswordAsync(user.Id, request, ct);
        DeleteCookie();
        return NoContent();
    }

    /// <summary>
    /// CSRF defence for the two endpoints that act on a cookie. Another site can make a browser send a form,
    /// but cannot add a custom header without passing a CORS check, and this API allows no other origin.
    /// </summary>
    private void EnsureFromOurFrontend()
    {
        if (Request.Headers["X-Requested-With"] != "wealth-portal")
            throw new InputValidationException("X-Requested-With", "This header is required.");
    }

    private AuthResponse SetCookie(AuthSession session)
    {
        Response.Cookies.Append(CookieName, session.RefreshToken, Cookie(session.RefreshTokenExpiresAt));
        return session.Response;
    }

    private void DeleteCookie() => Response.Cookies.Delete(CookieName, Cookie(null));

    private static CookieOptions Cookie(DateTimeOffset? expires) => new()
    {
        HttpOnly = true,                  // JavaScript cannot read it
        Secure = true,                    // HTTPS only (browsers treat localhost as secure)
        SameSite = SameSiteMode.Strict,   // not sent on requests started by other sites
        Path = CookiePath,
        Expires = expires,
    };
}
