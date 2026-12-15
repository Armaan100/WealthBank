using System.Reflection;
using FluentValidation;
using Microsoft.Extensions.DependencyInjection;

namespace WealthBank.Application;

/// <summary>
/// Registers everything Application provides for itself - right now just
/// its FluentValidation validators, auto-discovered from this assembly so
/// adding a new feature's validator never means touching Program.cs again.
/// </summary>
public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        services.AddValidatorsFromAssembly(Assembly.GetExecutingAssembly());

        return services;
    }
}
