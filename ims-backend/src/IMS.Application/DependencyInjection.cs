using System.Reflection;
using FluentValidation;
using IMS.Application.Common.Behaviors;
using IMS.Application.Features.Approvals;
using IMS.Application.Features.Imports;
using IMS.Application.Features.Inventory;
using IMS.Application.Features.Transfers;
using MediatR;
using Microsoft.Extensions.DependencyInjection;

namespace IMS.Application
{
    public static class DependencyInjection
    {
        public static IServiceCollection AddApplication(this IServiceCollection services)
        {
            services.AddMediatR(cfg =>
            {
                cfg.RegisterServicesFromAssembly(Assembly.GetExecutingAssembly());
                cfg.AddBehavior(typeof(IPipelineBehavior<,>), typeof(ValidationBehavior<,>));
            });
            services.AddScoped<ApprovalService>();
            services.AddScoped<PurchaseStockPoster>();
            services.AddScoped<TransferAccess>();
            services.AddScoped<StockSheetImporter>();
            services.AddValidatorsFromAssembly(Assembly.GetExecutingAssembly());
            return services;
        }
    }
}
