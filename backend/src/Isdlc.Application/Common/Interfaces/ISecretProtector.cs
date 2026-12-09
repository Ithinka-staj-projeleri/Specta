namespace Isdlc.Application.Common.Interfaces;

/// <summary>
/// Encrypts secrets of outside systems (an Azure DevOps access token) before they are saved. Implemented with ASP.NET Core
/// Data Protection in Infrastructure; its keys live outside git (DataProtection:KeysPath). Contract: docs/azure-devops.md → 8.
/// </summary>
public interface ISecretProtector
{
    string Protect(string secret);

    /// <summary>Null when the value cannot be decrypted, for example after the Data Protection keys were lost.</summary>
    string? TryUnprotect(string protectedSecret);
}
