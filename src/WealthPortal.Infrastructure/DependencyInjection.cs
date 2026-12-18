using Amazon.S3;
using Amazon.SimpleEmailV2;
using Anthropic.Bedrock;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using WealthPortal.Application.Abstractions;
using WealthPortal.Application.Assistant;
using WealthPortal.Application.Identity;
using WealthPortal.Infrastructure.Assistant;
using WealthPortal.Infrastructure.Email;
using WealthPortal.Infrastructure.Identity;
using WealthPortal.Infrastructure.Messaging;
using WealthPortal.Infrastructure.Persistence;
using WealthPortal.Infrastructure.Security;
using WealthPortal.Infrastructure.Storage;

namespace WealthPortal.Infrastructure;

/// <summary>Decides which implementation each port gets. Development and production differ only here and in configuration.</summary>
public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        AddOptions<JwtOptions>(services, configuration, JwtOptions.Section);
        AddOptions<FieldProtectionOptions>(services, configuration, FieldProtectionOptions.Section);
        AddOptions<StorageOptions>(services, configuration, StorageOptions.Section);
        AddOptions<EmailOptions>(services, configuration, EmailOptions.Section);
        AddOptions<AssistantOptions>(services, configuration, AssistantOptions.Section);
        AddOptions<OutboxOptions>(services, configuration, OutboxOptions.Section);
        AddOptions<SeedOptions>(services, configuration, SeedOptions.Section);

        AddDatabase(services, configuration);
        AddIdentity(services);
        AddStorage(services, configuration);
        AddEmail(services, configuration);
        AddAssistant(services);

        services.AddSingleton<OutboxProcessor>();
        if (configuration.GetValue("Outbox:WorkerEnabled", true))
            services.AddHostedService<OutboxWorker>();
        return services;
    }

    /// <summary>ValidateOnStart: a missing secret stops the app at startup instead of failing on the first request.</summary>
    private static void AddOptions<T>(IServiceCollection services, IConfiguration configuration, string section) where T : class =>
        services.AddOptions<T>().Bind(configuration.GetSection(section)).ValidateDataAnnotations().ValidateOnStart();

    private static void AddDatabase(IServiceCollection services, IConfiguration configuration)
    {
        // Read now, not on first use, so a missing value stops the app at startup.
        var connection = configuration.GetConnectionString("Default")
            ?? throw new InvalidOperationException("ConnectionStrings:Default is missing. Run scripts/setup-dev.ps1.");
        services.AddSingleton<FieldProtector>();
        services.AddSingleton<IFieldHasher>(sp => sp.GetRequiredService<FieldProtector>());
        services.AddDbContext<AppDbContext>(options => options.UseSqlServer(
            connection,
            sql => sql
                .EnableRetryOnFailure(maxRetryCount: 5)                       // survives brief network and failover errors
                .UseQuerySplittingBehavior(QuerySplittingBehavior.SplitQuery))); // no row explosion with several Includes
        services.AddScoped<IAppDbContext>(sp => sp.GetRequiredService<AppDbContext>());
        services.AddScoped<IReferenceNumbers, ReferenceNumbers>();
        services.AddScoped<DatabaseSeeder>();
    }

    private static void AddIdentity(IServiceCollection services)
    {
        services.AddIdentityCore<AppUser>(o =>
            {
                o.User.RequireUniqueEmail = true;
                // The user name is the email. The default list refuses valid addresses such as o'brien@example.com.
                o.User.AllowedUserNameCharacters = "";
                o.Password.RequiredLength = 12;
                o.Password.RequiredUniqueChars = 5;
                o.Lockout.MaxFailedAccessAttempts = 5;
                o.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
            })
            .AddRoles<IdentityRole<Guid>>()
            .AddEntityFrameworkStores<AppDbContext>();

        services.AddMemoryCache();
        services.AddSingleton<TokenService>();
        services.AddScoped<IAuthService, AuthService>();
        services.AddScoped<IUserDirectory, UserDirectory>();
        services.AddScoped<IUserAdministration, UserAdministration>();
        services.AddScoped<ActiveUserCheck>();
    }

    private static void AddStorage(IServiceCollection services, IConfiguration configuration)
    {
        var options = configuration.GetSection(StorageOptions.Section).Get<StorageOptions>() ?? new();
        if (options.Provider == "S3")
        {
            if (string.IsNullOrWhiteSpace(options.BucketName))
                throw new InvalidOperationException("Storage:BucketName is required when Storage:Provider is S3.");
            services.AddSingleton<IAmazonS3>(_ => new AmazonS3Client());
            services.AddSingleton<IDocumentStorage, S3DocumentStorage>();
        }
        else
        {
            services.AddSingleton<IDocumentStorage, LocalDocumentStorage>();
        }
    }

    private static void AddEmail(IServiceCollection services, IConfiguration configuration)
    {
        if (configuration["Email:Provider"] == "Ses")
        {
            services.AddSingleton<IAmazonSimpleEmailServiceV2>(_ => new AmazonSimpleEmailServiceV2Client());
            services.AddSingleton<IEmailSender, SesEmailSender>();
        }
        else
        {
            services.AddSingleton<IEmailSender, FileEmailSender>();
        }
    }

    internal static void AddAssistant(IServiceCollection services) =>
        services.AddSingleton<ITicketAssistant>(sp =>
        {
            var options = sp.GetRequiredService<IOptions<AssistantOptions>>().Value;
            var rules = sp.GetRequiredService<RuleBasedTicketAssistant>();
            ITicketAssistant? ai = options.Provider switch
            {
                "Bedrock" => new BedrockTicketAssistant(
                    new AnthropicBedrockMantleClient(new() { AwsRegion = options.AwsRegion }), options.Model),
                "Gemini" => new GeminiTicketAssistant(GeminiTicketAssistant.CreateHttpClient(), options.GeminiModel, options.GeminiApiKey),
                _ => null,
            };
            if (ai is null) return rules;

            // Whichever AI is chosen, the same timeout and fallback to the rules wrap it.
            return new ResilientTicketAssistant(
                ai, rules,
                TimeSpan.FromSeconds(options.TimeoutSeconds),
                sp.GetRequiredService<ILogger<ResilientTicketAssistant>>());
        });
}
