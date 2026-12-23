using Isdlc.Application.Agents;
using Isdlc.Application.Common.Interfaces;
using Isdlc.Infrastructure.Agents;
using Isdlc.Infrastructure.Automations;
using Isdlc.Infrastructure.Email;
using Isdlc.Infrastructure.Identity;
using Isdlc.Infrastructure.Integrations;
using Isdlc.Application.Integrations;
using Microsoft.AspNetCore.DataProtection;
using Isdlc.Application.Identity;
using Isdlc.Infrastructure.Persistence;
using Isdlc.Infrastructure.Persistence.Interceptors;
using Isdlc.Infrastructure.Persistence.Seeding;
using Isdlc.Infrastructure.Storage;
using Isdlc.Infrastructure.Tenants;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Isdlc.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("Default")
            ?? throw new InvalidOperationException("Connection string 'Default' is not configured.");

        services.AddSingleton(TimeProvider.System);

        // The company of the request; the query filters and TenantInterceptor read it (docs/multi-tenancy.md).
        services.AddScoped<ITenantContext, TenantContext>();
        services.AddScoped<TenantInterceptor>();
        services.AddScoped<AuditableEntityInterceptor>();
        services.AddScoped<AuditLogInterceptor>();
        services.AddScoped<AzureDevOpsChangeInterceptor>();
        // Not pooled (AddDbContextPool): the query filters read the scope's ITenantContext.
        services.AddDbContext<IsdlcDbContext>((sp, options) => options
            // Queries that load several collections run as one SQL query (EF Core's default, set explicitly).
            // For a large collection, a query can opt into AsSplitQuery().
            .UseSqlServer(connectionString, sql => sql.UseQuerySplittingBehavior(QuerySplittingBehavior.SingleQuery))
            // Order matters: Azure DevOps links are added first (docs/azure-devops.md → 5.1), then the company is
            // written, then the audit fields, then the log reads both.
            .AddInterceptors(
                sp.GetRequiredService<AzureDevOpsChangeInterceptor>(),
                sp.GetRequiredService<TenantInterceptor>(),
                sp.GetRequiredService<AuditableEntityInterceptor>(),
                sp.GetRequiredService<AuditLogInterceptor>()));

        // Application services see the same DbContext instance through this interface.
        services.AddScoped<IApplicationDbContext>(sp => sp.GetRequiredService<IsdlcDbContext>());

        services.AddScoped<DatabaseSeeder>();
        services.AddSingleton<IPasswordHasher, Pbkdf2PasswordHasher>();
        services.AddScoped<UserPasswordSeeder>();
        services.AddScoped<PlatformAdminSeeder>();
        services.AddSingleton(new PlatformAdminSettings(
            configuration["Platform:AdminEmail"], configuration["Platform:AdminPassword"], configuration["Identity:TestPassword"]));

        // Mail for invitations and forgotten passwords (docs/email-invitations.md); off until the account is given.
        services.AddSingleton(configuration.GetSection("Email").Get<EmailOptions>() ?? new EmailOptions());
        services.AddSingleton<IEmailSender, SmtpEmailSender>();
        services.AddSingleton(new PublicUrl(configuration["App:PublicUrl"]));

        AddAgents(services, configuration);
        AddIntegrations(services, configuration);

        // Uploaded files (work item attachments, docs/work-items.md → Dosya depolama). Empty Storage:RootPath keeps
        // them in App_Data/files next to the running API (ignored by git).
        var storageRoot = configuration["Storage:RootPath"];
        services.AddSingleton<IFileStorage>(new LocalFileStorage(string.IsNullOrWhiteSpace(storageRoot)
            ? Path.Combine(Directory.GetCurrentDirectory(), "App_Data", "files")
            : storageRoot));

        return services;
    }

    /// <summary>
    /// Outside systems (docs/azure-devops.md). Their tokens are encrypted with Data Protection; its keys are kept in
    /// DataProtection:KeysPath (empty: App_Data/keys next to the running API, ignored by git). Losing that folder means the
    /// saved tokens must be entered again.
    /// </summary>
    private static void AddIntegrations(IServiceCollection services, IConfiguration configuration)
    {
        var keysPath = configuration["DataProtection:KeysPath"];
        services.AddDataProtection()
            .SetApplicationName("Specta")
            .PersistKeysToFileSystem(new DirectoryInfo(string.IsNullOrWhiteSpace(keysPath)
                ? Path.Combine(Directory.GetCurrentDirectory(), "App_Data", "keys")
                : keysPath));
        services.AddSingleton<ISecretProtector, DataProtectionSecretProtector>();

        // One HttpClient for the app's lifetime; every call carries its own company's address and token.
        var http = new HttpClient(HttpAzureDevOpsClient.CreateHandler()) { Timeout = Timeout.InfiniteTimeSpan };
        services.AddSingleton<IAzureDevOpsClient>(sp =>
            new HttpAzureDevOpsClient(http, sp.GetRequiredService<ILogger<HttpAzureDevOpsClient>>()));

        // Sends pending work items every minute (docs/azure-devops.md → 5.2). Runs only under a host (the API); the tests
        // build a plain service provider, so it never starts there.
        var syncOptions = configuration.GetSection("AzureDevOps").Get<AzureDevOpsSyncOptions>() ?? new AzureDevOpsSyncOptions();
        services.AddSingleton(syncOptions);
        if (syncOptions.Enabled)
        {
            services.AddHostedService<AzureDevOpsSyncWorker>();
        }
    }

    /// <summary>The AI service client (ai/). Without Agents:ServiceUrl the AI features are off and the screens hide them.</summary>
    private static void AddAgents(IServiceCollection services, IConfiguration configuration)
    {
        var options = new AgentOptions
        {
            ServiceUrl = configuration["Agents:ServiceUrl"],
            ServiceKey = configuration["Agents:ServiceKey"],
        };

        // One HttpClient for the app's lifetime; connections are renewed so a changed address (DNS) is picked up.
        var http = new HttpClient(new SocketsHttpHandler { PooledConnectionLifetime = TimeSpan.FromMinutes(5) })
        {
            // Each call sets its own time limit (HttpAgentClient): a recording takes far longer than a model call.
            Timeout = Timeout.InfiniteTimeSpan,
        };
        if (!string.IsNullOrWhiteSpace(options.ServiceUrl))
        {
            http.BaseAddress = new Uri(options.ServiceUrl.TrimEnd('/') + "/");
        }

        services.AddSingleton<IAgentClient>(sp =>
            new HttpAgentClient(
                http, options, sp.GetRequiredService<TimeProvider>(), sp.GetRequiredService<ILogger<HttpAgentClient>>()));

        // Runs the automations the companies switched on (docs/automations.md → 3). Like the Azure DevOps worker it runs
        // only under a host, never in the tests.
        var automationOptions = configuration.GetSection("Automations").Get<AutomationOptions>() ?? new AutomationOptions();
        services.AddSingleton(automationOptions);
        if (automationOptions.Enabled)
        {
            services.AddHostedService<AutomationWorker>();
        }
    }
}
