using Isdlc.Application.Identity;
using Isdlc.Application.Identity.Dtos;
using Isdlc.Domain.Identity;

namespace Isdlc.Application.Tests.Common;

/// <summary>For tests of a service that never sends a link: any use fails the test.</summary>
public sealed class NoPasswordLinks : IPasswordLinkService
{
    public bool IsEnabled => false;

    public string Invite(User user) => throw new NotSupportedException();

    public Task<bool> TrySendAsync(User user, string token, CancellationToken cancellationToken) => throw new NotSupportedException();

    public Task SendAgainAsync(User user, CancellationToken cancellationToken) => throw new NotSupportedException();

    public Task RequestAsync(string email, CancellationToken cancellationToken) => throw new NotSupportedException();

    public Task<PasswordLinkDto> GetAsync(string token, CancellationToken cancellationToken) => throw new NotSupportedException();

    public Task SetPasswordAsync(SetPasswordDto request, CancellationToken cancellationToken) => throw new NotSupportedException();
}
