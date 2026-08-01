using FluentValidation;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Integration.Core.Configuration;

public static class ConnectorOptionsExtensions
{
    /// <summary>Binds <typeparamref name="TOptions"/> from <paramref name="sectionName"/>,
    /// registers <typeparamref name="TValidator"/> against it, and enables
    /// <c>ValidateOnStart</c> so a bad connector-instance config stops the host at boot
    /// rather than surfacing on the first Service Bus message.</summary>
    public static IServiceCollection AddConnectorOptions<TOptions, TValidator>(
        this IServiceCollection services,
        IConfiguration configuration,
        string sectionName)
        where TOptions : class
        where TValidator : class, IValidator<TOptions>
    {
        services.AddSingleton<IValidator<TOptions>, TValidator>();
        services.AddSingleton<IValidateOptions<TOptions>>(sp =>
            new FluentValidationOptions<TOptions>(sp.GetRequiredService<IValidator<TOptions>>(), optionsName: null));

        services
            .AddOptions<TOptions>()
            .Bind(configuration.GetSection(sectionName))
            .ValidateOnStart();

        return services;
    }
}
