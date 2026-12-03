using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Construction.Cost.Infrastructure;

public static class CostInfrastructureRegistration
{
    /// <summary>
    /// Cost infrastructure. The <c>CostDbContext</c>, repositories and application handlers are
    /// registered by the persistence and application slices of CST-201.
    /// </summary>
    public static IServiceCollection AddCostInfrastructure(
        this IServiceCollection services,
        IConfiguration config)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(config);
        return services;
    }
}
