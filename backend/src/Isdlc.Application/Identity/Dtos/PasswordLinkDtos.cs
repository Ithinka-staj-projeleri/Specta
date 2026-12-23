using System.ComponentModel.DataAnnotations;
using Isdlc.Domain.Identity;

namespace Isdlc.Application.Identity.Dtos;

// Contract: docs/email-invitations.md

/// <summary>GET /auth/options: what the sign-in and user forms offer.</summary>
public record AuthOptionsDto(bool EmailEnabled);

/// <summary>POST /auth/forgot-password.</summary>
public class ForgotPasswordDto
{
    [Required(ErrorMessage = "E-posta zorunludur.")]
    [EmailAddress(ErrorMessage = "Geçerli bir e-posta adresi girin.")]
    [MaxLength(256, ErrorMessage = "En fazla 256 karakter olabilir.")]
    public string Email { get; set; } = string.Empty;
}

/// <summary>POST /auth/password-link: in the body, so the token is not written to access logs.</summary>
public class PasswordLinkTokenDto
{
    [Required(ErrorMessage = "Bağlantı eksik.")]
    [MaxLength(100, ErrorMessage = "Bağlantı geçersiz.")]
    public string Token { get; set; } = string.Empty;
}

/// <summary>Whose link it is. CompanyName is null for the Platform Administrator.</summary>
public record PasswordLinkDto(string FullName, string Email, bool IsInvitation, string? CompanyName);

/// <summary>POST /auth/set-password.</summary>
public class SetPasswordDto : PasswordLinkTokenDto
{
    [Required(ErrorMessage = "Yeni parola zorunludur.")]
    [MinLength(PasswordRules.MinLength, ErrorMessage = "Parola en az 12 karakter olmalıdır.")]
    [MaxLength(PasswordRules.MaxLength, ErrorMessage = "En fazla 200 karakter olabilir.")]
    public string NewPassword { get; set; } = string.Empty;
}
