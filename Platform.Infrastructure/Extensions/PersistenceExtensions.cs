using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Platform.Caching;
using Platform.Infrastructure.Data;

namespace Platform.Infrastructure.Extensions;

public static class PersistenceExtensions
{
    public static IServiceCollection AddPersistence(this IServiceCollection services, IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("DefaultConnection")
            ?? throw new InvalidOperationException("DefaultConnection was not found in configuration.");

        services.AddDbContext<ApplicationDbContext>(options => options.UseSqlServer(connectionString));

        // ICacheService: in-memory or Redis, chosen by "Caching:Provider"
        services.AddCaching(configuration);

        return services;
    }
}
