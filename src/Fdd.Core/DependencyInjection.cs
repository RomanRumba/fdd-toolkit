using System.Reflection;
using Fdd.Core.Abstractions;
using Fdd.Core.Behaviors;
using Fdd.Core.Integrations;
using Fdd.Core.Integrations.AzureDevOps;
using Fdd.Core.Integrations.GitHub;
using Fdd.Core.Integrations.Jira;
using Fdd.Core.Integrations.Slack;
using Fdd.Core.Outbox;
using Fdd.Core.Outbox.Handlers;
using Fdd.Core.Persistence;
using Fdd.Core.Security;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Fdd.Core;

public static class DependencyInjection
{
    /// <summary>
    /// Registers the dispatcher, the pipeline behaviors, every handler and validator in Fdd.Core, and the DbContext.
    /// The host must also register an <see cref="ICurrentUser"/>.
    /// </summary>
    public static IServiceCollection AddFddCore(this IServiceCollection services, Action<DbContextOptionsBuilder> configureDb)
    {
        services.TryAddSingleton(TimeProvider.System);
        services.TryAddSingleton<WriteGate>();
        services.AddDbContext<FddDbContext>((sp, options) =>
        {
            configureDb(options);
            options.AddInterceptors(sp.GetRequiredService<WriteGate>());
        });
        services.TryAddScoped<IDispatcher, Dispatcher>();
        services.AddScoped<Security.AgentGuard>();

        // Order matters: outermost first.
        services.AddScoped(typeof(IPipelineBehavior<,>), typeof(AuthorizationBehavior<,>));
        services.AddScoped(typeof(IPipelineBehavior<,>), typeof(AgentPolicyBehavior<,>));
        services.AddScoped(typeof(IPipelineBehavior<,>), typeof(ValidationBehavior<,>));
        services.AddScoped(typeof(IPipelineBehavior<,>), typeof(TransactionBehavior<,>));
        services.AddScoped(typeof(IPipelineBehavior<,>), typeof(OutboxBehavior<,>));

        services.AddFddHandlers(typeof(DependencyInjection).Assembly);

        // Credentials: the key comes from the environment, never the database.
        services.TryAddSingleton<IEncryptionKeyProvider, EnvironmentKeyProvider>();
        services.TryAddSingleton<CredentialProtector>();
        services.TryAddScoped<TokenService>();

        // Outbox and external sync.
        services.TryAddSingleton<OutboxProcessor>();
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IOutboxHandler, SyncExternalItemHandler>());
        services.AddHttpClient<AzureDevOpsTracker>(http => http.Timeout = TimeSpan.FromSeconds(30));
        services.AddTransient<IExternalTracker>(sp => sp.GetRequiredService<AzureDevOpsTracker>());
        services.AddHttpClient<GitHubTracker>(http => http.Timeout = TimeSpan.FromSeconds(30));
        services.AddTransient<IExternalTracker>(sp => sp.GetRequiredService<GitHubTracker>());
        services.AddHttpClient<JiraTracker>(http => http.Timeout = TimeSpan.FromSeconds(30));
        services.AddTransient<IExternalTracker>(sp => sp.GetRequiredService<JiraTracker>());

        // Notifications.
        services.AddLogging();
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IOutboxHandler, NotificationHandler>());
        services.AddHttpClient<SlackChannel>(http => http.Timeout = TimeSpan.FromSeconds(15));
        services.AddTransient<INotificationChannel>(sp => sp.GetRequiredService<SlackChannel>());
        return services;
    }

    /// <summary>Registers every command handler, query handler and validator found in <paramref name="assembly"/>, public or internal.</summary>
    public static IServiceCollection AddFddHandlers(this IServiceCollection services, Assembly assembly)
    {
        var contracts = new[] { typeof(ICommandHandler<,>), typeof(IQueryHandler<,>), typeof(IValidator<>) };

        var registrations =
            from type in assembly.GetTypes()
            where type is { IsAbstract: false, IsInterface: false, IsGenericTypeDefinition: false }
            from contract in type.GetInterfaces()
            where contract.IsGenericType && contracts.Contains(contract.GetGenericTypeDefinition())
            select (contract, type);

        foreach (var (contract, type) in registrations)
            services.TryAddEnumerable(ServiceDescriptor.Scoped(contract, type));

        return services;
    }
}
