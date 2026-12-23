using System.ComponentModel.DataAnnotations;
using Isdlc.Domain.Identity;

namespace Isdlc.Application.Identity.Dtos;

// Contract: docs/multi-tenancy.md → Uç noktalar, Şirket Yöneticisi.

/// <summary>
/// A user of the company as the user list shows them (GET /users/manage). Permissions: Faz 7 · A2, the boxes as stored; an
/// administrator has every permission whatever they hold (PermissionRules), and they count again without the mark.
/// InvitationSent: only in the answer of POST /users with an invitation; false when the mail could not be sent.
/// </summary>
public record UserDto(
    int Id,
    string FullName,
    string Email,
    IReadOnlyList<Permission> Permissions,
    bool IsActive,
    bool IsTenantAdmin,
    bool MustChangePassword,
    bool IsInvitationPending = false,
    bool? InvitationSent = null);

/// <summary>POST /users: a new user of the signed-in administrator's company, invited by e-mail or with a temporary password.</summary>
public class CreateUserDto
{
    [Required(ErrorMessage = "Ad soyad zorunludur.")]
    [MaxLength(100, ErrorMessage = "En fazla 100 karakter olabilir.")]
    public string FullName { get; set; } = string.Empty;

    [Required(ErrorMessage = "E-posta zorunludur.")]
    [EmailAddress(ErrorMessage = "Geçerli bir e-posta adresi girin.")]
    [MaxLength(256, ErrorMessage = "En fazla 256 karakter olabilir.")]
    public string Email { get; set; } = string.Empty;

    /// <summary>May be empty: the user then does only work outside the flow. An unknown value is a 400.</summary>
    public List<Permission>? Permissions { get; set; }

    public bool IsTenantAdmin { get; set; }

    /// <summary>Not given: the user is invited by e-mail and sets their own password (docs/email-invitations.md).</summary>
    [MinLength(PasswordRules.MinLength, ErrorMessage = "Parola en az 12 karakter olmalıdır.")]
    [MaxLength(PasswordRules.MaxLength, ErrorMessage = "En fazla 200 karakter olabilir.")]
    public string? TemporaryPassword { get; set; }
}

/// <summary>PUT /users/{id}: everything but the e-mail, which is the sign-in name and never changes.</summary>
public class UpdateUserDto
{
    [Required(ErrorMessage = "Ad soyad zorunludur.")]
    [MaxLength(100, ErrorMessage = "En fazla 100 karakter olabilir.")]
    public string FullName { get; set; } = string.Empty;

    /// <summary>The user's whole permission list after the change; empty takes them all away, null leaves them as they are.</summary>
    public List<Permission>? Permissions { get; set; }

    public bool IsActive { get; set; } = true;

    public bool IsTenantAdmin { get; set; }
}

/// <summary>POST /users/{id}/reset-password.</summary>
public class ResetPasswordDto
{
    [Required(ErrorMessage = "Geçici parola zorunludur.")]
    [MinLength(PasswordRules.MinLength, ErrorMessage = "Parola en az 12 karakter olmalıdır.")]
    [MaxLength(PasswordRules.MaxLength, ErrorMessage = "En fazla 200 karakter olabilir.")]
    public string TemporaryPassword { get; set; } = string.Empty;
}
