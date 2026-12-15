using FluentValidation;
using Microsoft.Extensions.DependencyInjection;
using UNIO.Shared;

namespace UNIO.Application.Abstractions;

public interface ICommand<TResponse>;
public interface IQuery<TResponse>;

public interface ICommandHandler<in TCommand, TResponse> where TCommand : ICommand<TResponse>
{
    Task<Result<TResponse>> HandleAsync(TCommand command, CancellationToken ct);
}

public interface IQueryHandler<in TQuery, TResponse> where TQuery : IQuery<TResponse>
{
    Task<Result<TResponse>> HandleAsync(TQuery query, CancellationToken ct);
}

/// <summary>Minimal in-process dispatcher with validation. Deliberately tiny: no licence strings, no hidden pipelines.</summary>
public interface IDispatcher
{
    Task<Result<TResponse>> SendAsync<TResponse>(ICommand<TResponse> command, CancellationToken ct = default);
    Task<Result<TResponse>> QueryAsync<TResponse>(IQuery<TResponse> query, CancellationToken ct = default);
}

internal sealed class Dispatcher(IServiceProvider services) : IDispatcher
{
    public async Task<Result<TResponse>> SendAsync<TResponse>(ICommand<TResponse> command, CancellationToken ct = default)
    {
        if (await ValidateAsync(command, ct) is { } invalid) return invalid;
        dynamic handler = services.GetRequiredService(typeof(ICommandHandler<,>).MakeGenericType(command.GetType(), typeof(TResponse)));
        return await handler.HandleAsync((dynamic)command, ct);
    }

    public async Task<Result<TResponse>> QueryAsync<TResponse>(IQuery<TResponse> query, CancellationToken ct = default)
    {
        if (await ValidateAsync(query, ct) is { } invalid) return invalid;
        dynamic handler = services.GetRequiredService(typeof(IQueryHandler<,>).MakeGenericType(query.GetType(), typeof(TResponse)));
        return await handler.HandleAsync((dynamic)query, ct);
    }

    private async Task<Error?> ValidateAsync(object request, CancellationToken ct)
    {
        if (services.GetService(typeof(IValidator<>).MakeGenericType(request.GetType())) is not IValidator validator) return null;
        var result = await validator.ValidateAsync(new ValidationContext<object>(request), ct);
        if (result.IsValid) return null;
        var details = result.Errors.GroupBy(e => e.PropertyName)
            .ToDictionary(g => g.Key, g => g.Select(e => e.ErrorMessage).ToArray());
        return new Error("validation.failed", "One or more validation errors occurred.", ErrorType.Validation, details);
    }
}
