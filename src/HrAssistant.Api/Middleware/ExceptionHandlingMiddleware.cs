using System.Diagnostics;
using HrAssistant.Application.Auth;
using HrAssistant.Application.Common.Validation;
using HrAssistant.Domain.Exceptions;
using Microsoft.AspNetCore.Mvc;

namespace HrAssistant.Api.Middleware;

/// <summary>
/// Single place where exceptions become RFC 9457 ProblemDetails:
/// 400 validation (with errors map), 401 bad credentials, 403, 404, 409, 422 business rule, 503 dependency, 500 otherwise.
/// </summary>
public class ExceptionHandlingMiddleware
{
    private readonly RequestDelegate _next;
    private readonly ILogger<ExceptionHandlingMiddleware> _logger;
    private readonly IHostEnvironment _env;

    public ExceptionHandlingMiddleware(RequestDelegate next, ILogger<ExceptionHandlingMiddleware> logger, IHostEnvironment env)
    {
        _next = next;
        _logger = logger;
        _env = env;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        try
        {
            await _next(context);
        }
        catch (Exception ex) when (!context.Response.HasStarted)
        {
            await WriteProblemAsync(context, ex);
        }
    }

    private async Task WriteProblemAsync(HttpContext context, Exception ex)
    {
        var (status, title, errors) = Map(ex);

        if (status >= 500)
            _logger.LogError(ex, "Unhandled exception for {Method} {Path}", context.Request.Method, context.Request.Path);
        else
            _logger.LogWarning("{Status} {Title}: {Detail} ({Method} {Path})", status, title, ex.Message, context.Request.Method, context.Request.Path);

        var problem = new ProblemDetails
        {
            Type = $"https://httpstatuses.io/{status}",
            Title = title,
            Status = status,
            Detail = status >= 500 && !_env.IsDevelopment() ? "An unexpected error occurred." : ex.Message,
            Instance = context.Request.Path
        };
        problem.Extensions["traceId"] = Activity.Current?.Id ?? context.TraceIdentifier;
        if (errors is not null) problem.Extensions["errors"] = errors;

        context.Response.Clear();
        context.Response.StatusCode = status;
        await context.Response.WriteAsJsonAsync(problem, options: null, contentType: "application/problem+json", context.RequestAborted);
    }

    private static (int Status, string Title, IDictionary<string, string[]>? Errors) Map(Exception ex) => ex switch
    {
        ValidationException v => (StatusCodes.Status400BadRequest, "Validation failed", v.Errors),
        AuthenticationFailedException => (StatusCodes.Status401Unauthorized, "Authentication failed", null),
        ForbiddenException => (StatusCodes.Status403Forbidden, "Forbidden", null),
        NotFoundException => (StatusCodes.Status404NotFound, "Not found", null),
        ConflictException => (StatusCodes.Status409Conflict, "Conflict", null),
        BusinessRuleException => (StatusCodes.Status422UnprocessableEntity, "Business rule violated", null),
        DependencyUnavailableException d => (StatusCodes.Status503ServiceUnavailable, $"{d.Dependency} unavailable", null),
        OperationCanceledException => (StatusCodes.Status499ClientClosedRequest, "Request cancelled", null),
        _ => (StatusCodes.Status500InternalServerError, "Internal server error", null)
    };
}
