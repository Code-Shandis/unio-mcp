using System.Diagnostics;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using UNIO.Shared;

namespace UNIO.Api.Infrastructure;

public static class ProblemMapping
{
    public static IResult ToProblem(this Error e, HttpContext ctx)
    {
        var status = e.Type switch
        {
            ErrorType.Validation => StatusCodes.Status400BadRequest,
            ErrorType.NotFound => StatusCodes.Status404NotFound,
            ErrorType.Conflict => StatusCodes.Status409Conflict,
            ErrorType.Forbidden => StatusCodes.Status403Forbidden,
            ErrorType.Unauthorized => StatusCodes.Status401Unauthorized,
            _ => StatusCodes.Status500InternalServerError,
        };
        var pd = new ProblemDetails { Status = status, Title = e.Message, Type = $"https://unio.dev/problems/{e.Code}" };
        pd.Extensions["code"] = e.Code;
        pd.Extensions["correlationId"] = ctx.TraceIdentifier;
        if (e.Details is not null) pd.Extensions["errors"] = e.Details;
        return Results.Problem(pd);
    }

    public static IResult ToHttp<T>(this Result<T> r, HttpContext ctx, Func<T, IResult>? onSuccess = null) =>
        r.IsFailure ? r.Error!.ToProblem(ctx) : onSuccess is null ? Results.Ok(r.Value) : onSuccess(r.Value);
}

/// <summary>Central exception handling: nothing internal ever leaks to the client.</summary>
public sealed class GlobalExceptionHandler(ILogger<GlobalExceptionHandler> log) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext ctx, Exception ex, CancellationToken ct)
    {
        var (status, code, title) = ex switch
        {
            DbUpdateConcurrencyException => (409, "concurrency.conflict", "The resource was modified by someone else. Reload and retry."),
            DbUpdateException { InnerException: PostgresException { SqlState: PostgresErrorCodes.UniqueViolation } } =>
                (409, "conflict.duplicate", "A resource with the same unique values already exists."),
            BadHttpRequestException => (400, "request.malformed", "The request body could not be read."),
            OperationCanceledException when ctx.RequestAborted.IsCancellationRequested => (499, "request.cancelled", "Request cancelled."),
            _ => (500, "internal.error", "An unexpected error occurred."),
        };

        if (status >= 500) log.LogError(ex, "Unhandled exception for {Path}", ctx.Request.Path);
        else log.LogInformation("Handled {Code} for {Path}", code, ctx.Request.Path);

        ctx.Response.StatusCode = status;
        var pd = new ProblemDetails { Status = status, Title = title, Type = $"https://unio.dev/problems/{code}" };
        pd.Extensions["code"] = code;
        pd.Extensions["correlationId"] = ctx.TraceIdentifier;
        pd.Extensions["traceId"] = Activity.Current?.TraceId.ToString();
        await ctx.Response.WriteAsJsonAsync(pd, ct);
        return true;
    }
}
