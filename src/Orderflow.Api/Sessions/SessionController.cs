using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;

namespace Orderflow.Sessions;

public sealed record LoginRequest([Required, MaxLength(64)] string Username, [Required, MaxLength(256)] string Password);
public sealed record OperatorView(string Username);

public sealed class DemoOperator
{
    private readonly PasswordHasher<string> hasher = new();
    private readonly string passwordHash;
    private readonly string username;

    public DemoOperator(IConfiguration configuration)
    {
        username = configuration["Operator:Username"] ?? "operator";
        var password = configuration["Operator:Password"];
        if (string.IsNullOrWhiteSpace(password) || username.Length is < 1 or > 64)
            throw new InvalidOperationException("Operator:Password and a valid Operator:Username are required.");
        passwordHash = hasher.HashPassword(username, password);
    }

    public bool Verify(LoginRequest request)
    {
        var result = hasher.VerifyHashedPassword(username, passwordHash, request.Password);
        return result != PasswordVerificationResult.Failed && request.Username == username;
    }
}

[ApiController, Route("api/v1/session")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class SessionController(IAntiforgery antiforgery, DemoOperator user) : ControllerBase
{
    [AllowAnonymous, HttpGet("csrf")]
    public IActionResult Csrf()
    {
        var tokens = antiforgery.GetAndStoreTokens(HttpContext);
        Response.Cookies.Append("Orderflow-XSRF", tokens.RequestToken!, new CookieOptions
        {
            HttpOnly = false, SameSite = SameSiteMode.Lax, Secure = Request.IsHttps, Path = "/"
        });
        return NoContent();
    }

    [AllowAnonymous, HttpPost("login")]
    public async Task<ActionResult<OperatorView>> Login(LoginRequest request)
    {
        if (!user.Verify(request))
            return Unauthorized();
        var identity = new ClaimsIdentity(
            [new Claim(ClaimTypes.Name, request.Username)], CookieAuthenticationDefaults.AuthenticationScheme);
        await HttpContext.SignInAsync(new ClaimsPrincipal(identity));
        return new OperatorView(request.Username);
    }

    [Authorize, HttpGet]
    public OperatorView Current() => new(User.Identity!.Name!);

    [Authorize, HttpPost("logout")]
    public async Task<IActionResult> Logout()
    {
        await HttpContext.SignOutAsync();
        Response.Cookies.Delete("Orderflow-XSRF", new CookieOptions { Path = "/" });
        return NoContent();
    }
}
