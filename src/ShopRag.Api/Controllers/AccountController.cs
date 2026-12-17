using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ShopRag.Application.Accounts;

namespace ShopRag.Api.Controllers;

[ApiController]
[Route("api/account")]
public sealed class AccountController(IAccountService accountService) : ControllerBase
{
    [AllowAnonymous]
    [HttpPost("register")]
    [ProducesResponseType<AccountProfile>(StatusCodes.Status201Created)]
    public async Task<ActionResult<AccountProfile>> Register(
        [FromBody] RegisterAccountRequest request,
        CancellationToken cancellationToken)
    {
        var profile = await accountService.RegisterAsync(
            new RegisterAccountInput(request.Name, request.Email, request.Password), cancellationToken);
        await SignInAsync(profile);
        return Created("/api/account/me", profile);
    }

    [AllowAnonymous]
    [HttpPost("login")]
    [ProducesResponseType<AccountProfile>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<AccountProfile>> Login(
        [FromBody] LoginAccountRequest request,
        CancellationToken cancellationToken)
    {
        var profile = await accountService.AuthenticateAsync(
            new LoginAccountInput(request.Email, request.Password), cancellationToken);
        if (profile is null)
            return Unauthorized(new ProblemDetails { Status = StatusCodes.Status401Unauthorized, Title = "Неправильна електронна пошта або пароль." });

        await SignInAsync(profile);
        return Ok(profile);
    }

    [Authorize]
    [HttpGet("me")]
    [ProducesResponseType<AccountProfile>(StatusCodes.Status200OK)]
    public async Task<ActionResult<AccountProfile>> GetCurrent(CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var customerId)) return Unauthorized();
        var profile = await accountService.GetProfileAsync(customerId, cancellationToken);
        return profile is null ? NotFound() : Ok(profile);
    }

    /// <summary>Updates the signed-in customer's name and, optionally, password.</summary>
    [Authorize]
    [HttpPut("profile")]
    [ProducesResponseType<AccountProfile>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<AccountProfile>> UpdateProfile(
        [FromBody] UpdateAccountRequest request,
        CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var customerId)) return Unauthorized();
        var profile = await accountService.UpdateProfileAsync(customerId,
            new UpdateAccountInput(request.CurrentPassword, request.Name, request.NewPassword), cancellationToken);
        return profile is null ? NotFound() : Ok(profile);
    }

    [Authorize]
    [HttpPost("logout")]
    public async Task<IActionResult> Logout()
    {
        await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        return NoContent();
    }

    private Task SignInAsync(AccountProfile profile)
    {
        var claims = new[]
        {
            new Claim(ClaimTypes.NameIdentifier, profile.CustomerId.ToString()),
            new Claim(ClaimTypes.Name, profile.Name),
            new Claim(ClaimTypes.Email, profile.Email)
        };
        var identity = new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme);
        return HttpContext.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, new ClaimsPrincipal(identity));
    }
}

public sealed class UpdateAccountRequest
{
    [Required, StringLength(128, MinimumLength = 1)]
    public string CurrentPassword { get; init; } = string.Empty;

    [Required, StringLength(200, MinimumLength = 2)]
    public string Name { get; init; } = string.Empty;

    [StringLength(128, MinimumLength = 10)]
    public string? NewPassword { get; init; }
}

public sealed class RegisterAccountRequest
{
    [Required, StringLength(200, MinimumLength = 2)]
    public string Name { get; init; } = string.Empty;

    [Required, EmailAddress, StringLength(320)]
    public string Email { get; init; } = string.Empty;

    [Required, StringLength(128, MinimumLength = 10)]
    public string Password { get; init; } = string.Empty;
}

public sealed class LoginAccountRequest
{
    [Required, EmailAddress, StringLength(320)]
    public string Email { get; init; } = string.Empty;

    [Required, StringLength(128, MinimumLength = 1)]
    public string Password { get; init; } = string.Empty;
}
