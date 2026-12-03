using FluentValidation;
using LagerFlow.Application.Auth;
using LagerFlow.Application.Orders;
using LagerFlow.Application.Products;
using Microsoft.Extensions.DependencyInjection;

namespace LagerFlow.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        services.AddScoped<ProductService>();
        services.AddScoped<OrderService>();
        services.AddScoped<AuthService>();
        services.AddSingleton(TimeProvider.System);
        services.AddValidatorsFromAssembly(typeof(DependencyInjection).Assembly);
        return services;
    }
}
