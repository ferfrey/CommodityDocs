using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using System.ClientModel;

namespace CommodityDocs.Api.Errors;

public class GlobalExceptionHandler(
    IProblemDetailsService problemDetailsService,
    IHostEnvironment hostEnvironment,
    ILogger<GlobalExceptionHandler> logger) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken ct)
    {
        if (exception is OperationCanceledException && httpContext.RequestAborted.IsCancellationRequested)
        {
            return true;
        }

        var problem = exception switch
        {
            AppException appException => new ProblemDetails
            {
                Status = appException.StatusCode,
                Title = appException.Title,
                Detail = appException.Message,
            },
            ClientResultException { Status: StatusCodes.Status429TooManyRequests } => new ProblemDetails
            {
                Status = StatusCodes.Status503ServiceUnavailable,
                Title = "AI service is busy",
                Detail = "The AI service is receiving too many requests. Please try again later."
            },
            ClientResultException => new ProblemDetails
            {
                Status = StatusCodes.Status502BadGateway,
                Title = "AI service error",
                Detail = "The AI service returned an error. Please try again later."
            },
            OperationCanceledException => new ProblemDetails
            {
                Status = StatusCodes.Status504GatewayTimeout,
                Title = "AI service timeout",
                Detail = "The AI service took too long to respond. Please try again."
            },
            _ => new ProblemDetails
            {
                Status = StatusCodes.Status500InternalServerError,
                Title = "Unexpected error occurred",
                Detail = hostEnvironment.IsDevelopment() ? exception.ToString() : null,
            }
        };

        if (exception is ClientResultException { Status: StatusCodes.Status429TooManyRequests } throttled)
        {
            httpContext.Response.Headers.RetryAfter = GetRetryAfter(throttled);
        }

        if (problem.Status >= 500)
        {
            logger.LogError(exception, "Unhandled exception for {m} {p}", httpContext.Request.Method, httpContext.Request.Path);
        }
        else
        {
            logger.LogWarning("Application error {s}: {m}", problem.Status, exception.Message);
        }

        httpContext.Response.StatusCode = problem.Status!.Value;

        return await problemDetailsService.TryWriteAsync(
            new ProblemDetailsContext
            {
                HttpContext = httpContext,
                ProblemDetails = problem,
                Exception = exception,
            });
    }

    private static string GetRetryAfter(ClientResultException exception)
    {
        var response = exception.GetRawResponse();
        if (response is not null && 
            response.Headers.TryGetValue("Retry-After", out var value) &&
            !string.IsNullOrEmpty(value))
        {
            return value;
        }

        return "10";
    }
}