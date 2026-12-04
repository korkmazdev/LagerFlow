using FluentValidation;
using LagerFlow.Application.Auth;
using LagerFlow.Application.Dashboard;
using LagerFlow.Application.Integration;
using LagerFlow.Application.Orders;
using LagerFlow.Application.Products;
using LagerFlow.Application.Users;
using Microsoft.Extensions.DependencyInjection;

namespace LagerFlow.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        services.AddScoped<ProductService>();
        services.AddScoped<OrderService>();
        services.AddScoped<PickListService>();
        services.AddScoped<AuthService>();
        services.AddScoped<MfaService>();
        services.AddScoped<StockHistoryService>();
        services.AddScoped<DashboardService>();
        services.AddScoped<FailedImportService>();
        services.AddScoped<UserAdminService>();
        services.AddScoped<Notifications.NotificationQueries>();
        services.AddScoped<Notifications.NotificationHandler>();
        services.AddSingleton(TimeProvider.System);
        services.AddValidatorsFromAssembly(typeof(DependencyInjection).Assembly);
        return services;
    }
}
