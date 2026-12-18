using Microsoft.Extensions.DependencyInjection;
using WealthPortal.Application.Abstractions;
using WealthPortal.Application.Administration;
using WealthPortal.Application.Applications;
using WealthPortal.Application.Assistant;
using WealthPortal.Application.Documents;
using WealthPortal.Application.Notifications;
using WealthPortal.Application.Operations;
using WealthPortal.Application.Products;
using WealthPortal.Application.Profiles;
using WealthPortal.Application.Support;

namespace WealthPortal.Application;

public static class DependencyInjection
{
    /// <summary>
    /// Scoped = one instance per HTTP request, so every service in a request shares one DbContext
    /// and therefore one transaction.
    /// </summary>
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        services.AddScoped<ProfileService>();
        services.AddScoped<ProductService>();
        services.AddScoped<DocumentService>();
        services.AddScoped<ApplicationDetailBuilder>();
        services.AddScoped<ApplicationService>();
        services.AddScoped<ReviewService>();
        services.AddScoped<TicketService>();
        services.AddScoped<SupportDeskService>();
        services.AddScoped<AssistantService>();
        services.AddScoped<NotificationService>();
        services.AddScoped<AdminService>();

        services.AddScoped<IAuditTrail, AuditTrail>();
        services.AddScoped<INotifier, Notifier>();
        services.AddScoped<IOutboxHandler, EmailOutboxHandler>();
        services.AddScoped<IOutboxHandler, AnalyzeTicketOutboxHandler>();

        services.AddSingleton(TimeProvider.System);
        services.AddSingleton<RuleBasedTicketAssistant>();
        return services;
    }
}
