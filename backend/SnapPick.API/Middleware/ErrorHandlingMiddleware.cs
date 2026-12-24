using Microsoft.AspNetCore.Mvc;

using SnapPick.Common.Exceptions;

namespace SnapPick.API.Middleware;

// Turns exceptions into consistent JSON problem responses instead of stack traces.
public class ErrorHandlingMiddleware(RequestDelegate next, ILogger<ErrorHandlingMiddleware> logger)
{
    public async Task Invoke(HttpContext context)
    {
        try
        {
            await next(context);
        }
        catch (BusinessException ex)
        {
            await Write(context, ex.StatusCode, ex.Message);
        }
        catch (UnauthorizedAccessException ex)
        {
            await Write(context, 401, ex.Message);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Unhandled error on {Method} {Path}", context.Request.Method, context.Request.Path);
            await Write(context, 500, "Something went wrong on our side. Try again in a moment.");
        }
    }

    private static Task Write(HttpContext context, int status, string title)
    {
        context.Response.StatusCode = status;
        return context.Response.WriteAsJsonAsync(new ProblemDetails { Status = status, Title = title });
    }
}
