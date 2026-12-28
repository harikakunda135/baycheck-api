using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using BayCheck.Api.Middleware;
using BayCheck.Core;
using BayCheck.Core.Entities;

namespace BayCheck.Tests;

public class BayCheckExceptionHandlerTests
{
    [Fact]
    public async Task InvalidTransitionWritesConflictProblemDetails()
    {
        var handler = new BayCheckExceptionHandler();
        var context = new DefaultHttpContext();
        context.Request.Path = "/api/actions/1/verify";
        context.Response.Body = new MemoryStream();

        var handled = await handler.TryHandleAsync(
            context,
            new InvalidWorkflowTransitionException(
                CorrectiveActionStatus.Open,
                CorrectiveActionStatus.Verified),
            CancellationToken.None);

        context.Response.Body.Position = 0;
        using var document = await JsonDocument.ParseAsync(context.Response.Body);

        Assert.True(handled);
        Assert.Equal(StatusCodes.Status409Conflict, context.Response.StatusCode);
        Assert.Equal(
            "Invalid corrective-action transition",
            document.RootElement.GetProperty("title").GetString());
        Assert.Equal("Open", document.RootElement.GetProperty("currentStatus").GetString());
        Assert.Equal("Verified", document.RootElement.GetProperty("targetStatus").GetString());
    }

    [Fact]
    public async Task ConcurrencyConflictWritesConflictProblemDetails()
    {
        var handler = new BayCheckExceptionHandler();
        var context = new DefaultHttpContext();
        context.Request.Path = "/api/actions/1/fix";
        context.Response.Body = new MemoryStream();

        var handled = await handler.TryHandleAsync(
            context,
            new DbUpdateConcurrencyException("The record was modified."),
            CancellationToken.None);

        context.Response.Body.Position = 0;
        using var document = await JsonDocument.ParseAsync(context.Response.Body);

        Assert.True(handled);
        Assert.Equal(StatusCodes.Status409Conflict, context.Response.StatusCode);
        Assert.Equal("Concurrency conflict", document.RootElement.GetProperty("title").GetString());
    }
}
