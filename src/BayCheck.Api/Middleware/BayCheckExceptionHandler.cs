using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using BayCheck.Core;

namespace BayCheck.Api.Middleware;

public sealed class BayCheckExceptionHandler : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(
        HttpContext httpContext,
        Exception exception,
        CancellationToken cancellationToken)
    {
        ProblemDetails? problem = exception switch
        {
            InvalidWorkflowTransitionException ex => new ProblemDetails
            {
                Status = StatusCodes.Status409Conflict,
                Title = "Invalid corrective-action transition",
                Detail = ex.Message,
                Type = "https://baycheck.local/problems/invalid-state-transition",
                Extensions =
                {
                    ["currentStatus"] = ex.Current.ToString(),
                    ["targetStatus"] = ex.Target.ToString()
                }
            },
            DbUpdateConcurrencyException => new ProblemDetails
            {
                Status = StatusCodes.Status409Conflict,
                Title = "Concurrency conflict",
                Detail = "The record was modified by another request. Reload and retry.",
                Type = "https://baycheck.local/problems/concurrency-conflict"
            },
            _ => null
        };

        if (problem is null)
            return false;

        problem.Instance = httpContext.Request.Path;
        httpContext.Response.StatusCode = problem.Status ?? StatusCodes.Status409Conflict;
        await httpContext.Response.WriteAsJsonAsync(problem, cancellationToken);
        return true;
    }
}
