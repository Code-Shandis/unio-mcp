using FluentValidation;
using Microsoft.Extensions.DependencyInjection;
using UNIO.Application.Abstractions;
using UNIO.Shared;

namespace UNIO.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        var asm = typeof(DependencyInjection).Assembly;
        services.AddSingleton<IClock, SystemClock>();
        services.AddScoped<IDispatcher, Dispatcher>();
        services.AddValidatorsFromAssembly(asm, includeInternalTypes: true);

        foreach (var type in asm.GetTypes().Where(t => t is { IsClass: true, IsAbstract: false }))
            foreach (var i in type.GetInterfaces().Where(i => i.IsGenericType &&
                (i.GetGenericTypeDefinition() == typeof(ICommandHandler<,>) || i.GetGenericTypeDefinition() == typeof(IQueryHandler<,>))))
                services.AddScoped(i, type);

        return services;
    }
}
