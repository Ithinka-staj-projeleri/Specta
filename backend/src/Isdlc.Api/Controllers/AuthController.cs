using Isdlc.Api.Common;
using Isdlc.Application.Common.Interfaces;
using Isdlc.Application.Identity;
using Isdlc.Application.Identity.Dtos;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Isdlc.Api.Controllers;

/// <summary>Sign-in: /api/v1/auth</summary>
public class AuthController(
    IAuthService authService, IPasswordLinkService passwordLinks, ICurrentUserService currentUser) : ApiControllerBase
{
    /// <summary>Returns a JWT. A wrong e-mail, wrong password or an inactive user all give the same 401.</summary>
    [AllowAnonymous]
    [HttpPost("login")]
    [EnableRateLimiting(SignInRateLimit.Policy)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests)]
    [ProducesResponseType<LoginResultDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<LoginResultDto>> Login(LoginDto request, CancellationToken cancellationToken)
    {
        var result = await authService.LoginAsync(request, cancellationToken);
        if (result is null)
        {
            return Problem(
                title: "Giriş yapılamadı.",
                detail: "E-posta veya parola hatalı.",
                statusCode: StatusCodes.Status401Unauthorized);
        }

        return Ok(result);
    }

    /// <summary>
    /// Changes the signed-in user's password; the only request a user with a temporary password may make.
    /// Returns a new token without "mustChangePassword". Contract: docs/multi-tenancy.md → Parola.
    /// </summary>
    [HttpPost("change-password")]
    [EnableRateLimiting(SignInRateLimit.Policy)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests)]
    [ProducesResponseType<LoginResultDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<LoginResultDto> ChangePassword(ChangePasswordDto request, CancellationToken cancellationToken)
    {
        // The fallback policy lets only signed-in users here, so the token always has a user id.
        return await authService.ChangePasswordAsync(currentUser.UserId!.Value, request, cancellationToken);
    }

    // ---- E-mailed password links: nobody is signed in (docs/email-invitations.md) ----

    /// <summary>Whether mail is set up: the screens show "Parolamı unuttum" and the invitation only then.</summary>
    [AllowAnonymous]
    [HttpGet("options")]
    [ProducesResponseType<AuthOptionsDto>(StatusCodes.Status200OK)]
    public AuthOptionsDto Options() => new(passwordLinks.IsEnabled);

    /// <summary>Mails a password link if the address is a user's. Always 204: the answer does not tell whether it is.</summary>
    [AllowAnonymous]
    [HttpPost("forgot-password")]
    [EnableRateLimiting(SignInRateLimit.Policy)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> ForgotPassword(ForgotPasswordDto request, CancellationToken cancellationToken)
    {
        await passwordLinks.RequestAsync(request.Email, cancellationToken);
        return NoContent();
    }

    /// <summary>Whose link it is; 400 when it is used, old or unknown. Reading it does not use it up.</summary>
    [AllowAnonymous]
    [HttpPost("password-link")]
    [EnableRateLimiting(SignInRateLimit.Policy)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests)]
    [ProducesResponseType<PasswordLinkDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<PasswordLinkDto> PasswordLink(PasswordLinkTokenDto request, CancellationToken cancellationToken)
    {
        return await passwordLinks.GetAsync(request.Token, cancellationToken);
    }

    /// <summary>Sets the password with the link and uses the link up; the user then signs in.</summary>
    [AllowAnonymous]
    [HttpPost("set-password")]
    [EnableRateLimiting(SignInRateLimit.Policy)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> SetPassword(SetPasswordDto request, CancellationToken cancellationToken)
    {
        await passwordLinks.SetPasswordAsync(request, cancellationToken);
        return NoContent();
    }
}
