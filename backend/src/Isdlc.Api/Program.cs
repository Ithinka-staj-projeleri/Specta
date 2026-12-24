using System.Text;
using System.Text.Json.Serialization;
using Isdlc.Api.Chat;
using Isdlc.Api.Common;
using Isdlc.Api.Identity;
using Isdlc.Application;
using Isdlc.Application.Chat;
using Isdlc.Application.Common.Interfaces;
using Isdlc.Application.Identity;
using Isdlc.Domain.Tenants;
using Isdlc.Infrastructure;
using Isdlc.Infrastructure.Persistence;
using Isdlc.Infrastructure.Persistence.Seeding;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc.ApplicationModels;
using Microsoft.IdentityModel.Tokens;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddApplication();
builder.Services.AddInfrastructure(builder.Configuration);

// Sign-in: JWT. The signing key comes from user-secrets / environment, never from the repository.
var jwt = builder.Configuration.GetSection("Jwt").Get<JwtOptions>() ?? new JwtOptions();

builder.Services.AddSingleton(jwt);
builder.Services.AddSingleton<ITokenService, JwtTokenService>();
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<HttpCurrentUserService>();
// One per scope: the request's user, or whom background work runs as (IBackgroundUser, docs/azure-devops.md → 5.3).
builder.Services.AddScoped<CurrentUserService>();
builder.Services.AddScoped<ICurrentUserService>(sp => sp.GetRequiredService<CurrentUserService>());
builder.Services.AddScoped<IBackgroundUser>(sp => sp.GetRequiredService<CurrentUserService>());
// AccountGateMiddleware keeps whether a user and their company are active for a minute.
builder.Services.AddMemoryCache();
builder.Services.AddSingleton<IAccountStatusCache, AccountStatusCache>();
builder.Services
    .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.MapInboundClaims = false; // keep claim names as written: "sub", "role"
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidIssuer = jwt.Issuer,
            ValidAudience = jwt.Audience,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwt.SigningKey)),
            NameClaimType = "name",
            RoleClaimType = "role",
            ClockSkew = TimeSpan.FromMinutes(1),
        };

        // Mesajlar's hub: a WebSocket cannot carry a header, so the browser sends the token in the query (docs/chat.md → 3).
        options.Events = new JwtBearerEvents
        {
            OnMessageReceived = context =>
            {
                var token = context.Request.Query["access_token"];
                if (!string.IsNullOrEmpty(token) && context.HttpContext.Request.Path.StartsWithSegments("/hubs"))
                {
                    context.Token = token;
                }

                return Task.CompletedTask;
            },
        };
    });

// Mesajlar: new messages are pushed over SignalR.
builder.Services.AddSignalR()
    .AddJsonProtocol(options => options.PayloadSerializerOptions.Converters.Add(new JsonStringEnumConverter()));
builder.Services.AddScoped<IChatNotifier, SignalRChatNotifier>();

// Every endpoint requires sign-in unless it says [AllowAnonymous].
builder.Services.AddAuthorizationBuilder()
    .SetFallbackPolicy(new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build());

builder.Services.AddSignInRateLimit();

// Errors: every error response uses the ProblemDetails format.
builder.Services.AddProblemDetails(options =>
    options.CustomizeProblemDetails = context =>
        context.ProblemDetails.Extensions["traceId"] = context.HttpContext.TraceIdentifier);
builder.Services.AddExceptionHandler<GlobalExceptionHandler>();

// Routes: /api/v1/{controller in kebab-case}. JSON: enums as text.
// Validation errors (400): Turkish messages, camelCase field names (see ValidationConfiguration).
builder.Services
    .AddControllers(options =>
    {
        options.Conventions.Add(new RouteTokenTransformerConvention(new KebabCaseParameterTransformer()));
        ValidationConfiguration.Configure(options);
    })
    .ConfigureApiBehaviorOptions(ValidationConfiguration.ConfigureApiBehavior)
    .AddJsonOptions(options =>
    {
        options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter());
        // Unreadable JSON gets our Turkish message instead of the serializer's English one.
        options.AllowInputFormatterExceptionMessages = false;
    });

// The OpenAPI document reads these options, so Swagger also shows enums as text.
builder.Services.ConfigureHttpJsonOptions(options =>
    options.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));
builder.Services.AddOpenApi(options =>
{
    options.AddOperationTransformer<CamelCaseQueryParametersTransformer>();
    options.AddDocumentTransformer<BearerSecurityTransformer>();
});

var app = builder.Build();

// Fail fast when the API really starts. (Not at the top of the file: "dotnet ef" runs Program.cs
// without secrets and would fail there.)
if (jwt.SigningKey.Length < 32)
{
    throw new InvalidOperationException(
        "Jwt:SigningKey must be at least 32 characters. Set it with 'dotnet user-secrets set \"Jwt:SigningKey\" \"...\"'.");
}

// Without these the uploaded files and the encryption keys would sit in the app's own folder, which a new version replaces.
if (!app.Environment.IsDevelopment())
{
    foreach (var setting in new[] { "Storage:RootPath", "DataProtection:KeysPath" })
    {
        if (string.IsNullOrWhiteSpace(app.Configuration[setting]))
        {
            throw new InvalidOperationException($"{setting} must name a permanent folder outside the app (docs/deployment.md).");
        }
    }
}

await app.Services.InitializeDatabaseAsync(
    app.Environment.IsDevelopment(),
    migrate: app.Environment.IsDevelopment() || app.Configuration.GetValue<bool>("Database:MigrateOnStartup"));

if (app.Environment.IsDevelopment())
{
    await using var scope = app.Services.CreateAsyncScope();
    // The seed users are Ithinka's (docs/multi-tenancy.md → Seed).
    scope.ServiceProvider.GetRequiredService<ITenantContext>().Use(Tenant.IthinkaId);
    await scope.ServiceProvider.GetRequiredService<UserPasswordSeeder>().SeedAsync();
}

app.UseExceptionHandler();
app.UseStatusCodePages();

if (app.Environment.IsDevelopment())
{
    // OpenAPI document: /openapi/v1.json, test page: /swagger
    app.MapOpenApi().AllowAnonymous();
    app.UseSwaggerUI(options =>
    {
        options.SwaggerEndpoint("/openapi/v1.json", "Specta API v1");
        options.DocumentTitle = "Specta API";
    });
}

if (!app.Environment.IsDevelopment())
{
    app.UseHsts();
}

app.UseHttpsRedirection();

// Published, the built screens are in wwwroot and come from this address too; in development "ng serve" gives them.
app.UseWebApp();

app.UseRateLimiter();

app.UseAuthentication();
// Deactivated user or company → 401; temporary password → 403 until it is changed (docs/multi-tenancy.md).
app.UseMiddleware<AccountGateMiddleware>();
app.UseAuthorization();

app.MapControllers();
app.MapHub<ChatHub>(ChatHub.Path);
app.MapWebApp();

app.Run();