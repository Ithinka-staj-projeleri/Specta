using System.Security.Cryptography;
using Isdlc.Application.Common.Interfaces;
using Microsoft.AspNetCore.DataProtection;

namespace Isdlc.Infrastructure.Integrations;

/// <summary>ISecretProtector with ASP.NET Core Data Protection (part of the framework, no extra package).</summary>
public class DataProtectionSecretProtector(IDataProtectionProvider provider) : ISecretProtector
{
    /// <summary>The purpose separates these values from anything else the application protects.</summary>
    public const string Purpose = "Isdlc.Integrations.AzureDevOps.Token";

    private readonly IDataProtector _protector = provider.CreateProtector(Purpose);

    public string Protect(string secret) => _protector.Protect(secret);

    public string? TryUnprotect(string protectedSecret)
    {
        try
        {
            return _protector.Unprotect(protectedSecret);
        }
        catch (CryptographicException)
        {
            return null;
        }
    }
}
