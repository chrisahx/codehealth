using CodeHealth.Analyzer;
using CodeHealth.Analyzer.Metrics.Duplication;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Microsoft.Extensions.DependencyInjection;

/// <summary>Registers the reusable CodeHealth analysis services.</summary>
public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddCodeHealthAnalyzer(this IServiceCollection services)
    {
        if (services is null)
            throw new ArgumentNullException(nameof(services));
        services.TryAddSingleton<ICodeAnalyzer, TreeSitterCodeAnalyzer>();
        services.TryAddSingleton<DuplicationAnalyzer>();
        return services;
    }
}
