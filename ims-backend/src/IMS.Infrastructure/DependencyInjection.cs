using IMS.Application.Common.Interfaces;
using IMS.Application.Contracts.Identity;
using IMS.Infrastructure.Identity;
using IMS.Infrastructure.Persistence;
using IMS.Infrastructure.Persistence.Interceptors;
using IMS.Infrastructure.Security;
using IMS.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace IMS.Infrastructure
{
    public static class DependencyInjection
    {
        public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
        {
            services.AddMemoryCache();
            services.AddScoped<AuditableEntityInterceptor>();

            services.AddDbContext<ApplicationDbContext>((provider, options) => options
                .UseNpgsql(
                    configuration.GetConnectionString("DefaultConnection"),
                    b => b.MigrationsAssembly(typeof(ApplicationDbContext).Assembly.FullName)
                        .UseQuerySplittingBehavior(QuerySplittingBehavior.SplitQuery))
                .AddInterceptors(provider.GetRequiredService<AuditableEntityInterceptor>()));

            services.AddScoped<IApplicationDbContext>(provider => provider.GetRequiredService<ApplicationDbContext>());
            services.AddScoped<ApplicationDbContextInitialiser>();
            services.AddScoped<DefaultsSeeder>();
            services.AddScoped<TechnicianSeeder>();
            services.AddScoped<ItemCsvImporter>();
            services.AddScoped<OpeningStockImporter>();
            services.AddScoped<IPermissionService, PermissionService>();
            services.AddScoped<IAccessGuard, AccessGuard>();
            services.AddScoped<IStoreAccess, StoreAccess>();
            services.AddScoped<IStockPostingService, StockPostingService>();
            services.AddSingleton<ITokenService, TokenService>();
            services.AddSingleton<IFileStorage, LocalFileStorage>();
            services.AddScoped<IDocumentNumberService, DocumentNumberService>();
            return services;
        }
    }
}
