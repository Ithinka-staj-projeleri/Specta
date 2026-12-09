using Isdlc.Application.Common.Exceptions;
using Isdlc.Application.Common.Interfaces;
using Isdlc.Application.Integrations.Dtos;
using Isdlc.Application.Tenants;
using Isdlc.Domain.Integrations;
using Microsoft.EntityFrameworkCore;

namespace Isdlc.Application.Integrations;

public class AzureDevOpsConnectionService(
    IApplicationDbContext dbContext,
    ICurrentUserService currentUser,
    ISecretProtector secrets,
    IAzureDevOpsClient azure,
    TimeProvider? timeProvider = null) : IAzureDevOpsConnectionService
{
    private readonly TimeProvider _time = timeProvider ?? TimeProvider.System;

    public async Task<AzureDevOpsConnectionDto> GetAsync(CancellationToken cancellationToken)
    {
        EnsureTenantAdmin();

        // The query filter shows only the signed-in administrator's company.
        return await dbContext.AzureDevOpsConnections
            .AsNoTracking()
            .Select(c => new AzureDevOpsConnectionDto(
                true, c.OrganizationUrl, c.TokenHint, c.IsActive, c.LastCheckedAt, c.LastError,
                new AzureDevOpsActorDto(c.ActorUserId, c.ActorUser!.FullName)))
            .SingleOrDefaultAsync(cancellationToken)
            ?? AzureDevOpsConnectionDto.None;
    }

    public async Task<AzureDevOpsConnectionDto> SaveAsync(
        SaveAzureDevOpsConnectionDto request, CancellationToken cancellationToken)
    {
        var userId = EnsureTenantAdmin();

        var url = AzureDevOpsRules.NormalizeOrganizationUrl(request.OrganizationUrl)
            ?? throw FieldError("organizationUrl", AzureDevOpsRules.InvalidOrganizationUrl);

        var connection = await dbContext.AzureDevOpsConnections.SingleOrDefaultAsync(cancellationToken);

        var newToken = string.IsNullOrWhiteSpace(request.Token) ? null : request.Token.Trim();
        var token = newToken
            ?? (connection is null
                ? throw FieldError("token", AzureDevOpsRules.TokenRequired)
                : secrets.TryUnprotect(connection.EncryptedToken)
                  ?? throw FieldError("token", AzureDevOpsRules.TokenUnreadable));

        var isActive = request.IsActive!.Value;
        var now = _time.GetUtcNow().UtcDateTime;

        // Switching off needs no check, so a broken connection can always be turned off.
        if (isActive)
        {
            var result = await azure.CheckConnectionAsync(url, token, cancellationToken);
            if (AzureDevOpsRules.CheckError(result) is { } error)
            {
                if (error.Field.Length == 0)
                {
                    throw new ServiceUnavailableException(error.Message);
                }

                throw FieldError(error.Field, error.Message);
            }
        }

        if (connection is null)
        {
            connection = new AzureDevOpsConnection();
            dbContext.AzureDevOpsConnections.Add(connection);
        }

        connection.OrganizationUrl = url;
        if (newToken is not null || connection.EncryptedToken.Length == 0)
        {
            connection.EncryptedToken = secrets.Protect(token);
            connection.TokenHint = AzureDevOpsRules.TokenHint(token);
        }

        connection.IsActive = isActive;
        connection.ActorUserId = userId;
        if (isActive)
        {
            connection.LastCheckedAt = now;
            connection.LastError = null;
        }

        await dbContext.SaveChangesAsync(cancellationToken);

        return await GetAsync(cancellationToken);
    }

    private static FieldValidationException FieldError(string field, string message) =>
        new(new Dictionary<string, string[]> { [field] = [message] });

    /// <summary>The administrator's id. A Platform Administrator has no company, so is refused like any non-admin.</summary>
    private int EnsureTenantAdmin()
    {
        if (currentUser.UserId is not { } userId)
        {
            throw new ForbiddenException("İşlem yapmak için giriş yapılmalıdır.");
        }

        if (!currentUser.IsTenantAdmin || currentUser.TenantId is null)
        {
            throw new ForbiddenException(TenantSettingsService.TenantAdminRequired);
        }

        return userId;
    }
}
