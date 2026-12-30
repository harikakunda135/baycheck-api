using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using BayCheck.Api.Authentication;
using BayCheck.Core;
using BayCheck.Core.Entities;
using BayCheck.Infrastructure;

namespace BayCheck.Api.Controllers;

[ApiController]
[Route("api/dashboard")]
public sealed class DashboardController(
    BayCheckDbContext db,
    IStoreAccessService storeAccess) : ControllerBase
{
    [HttpGet("summary")]
    [Authorize(Policy = BayCheckAuthorization.Access)]
    public async Task<ActionResult<DashboardSummaryResponse>> Summary(
        [FromQuery] Guid storeId,
        CancellationToken cancellationToken)
    {
        if (!await storeAccess.CanAccessStoreAsync(
                storeId,
                BayCheckRole.Technician,
                cancellationToken))
        {
            return Forbid();
        }

        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var actions = await db.CorrectiveActions
            .AsNoTracking()
            .Where(action => action.StoreId == storeId)
            .Select(action => new
            {
                action.Status,
                action.Severity,
                action.DueDate
            })
            .ToListAsync(cancellationToken);
        var inspections = await db.Inspections
            .AsNoTracking()
            .CountAsync(
                inspection =>
                    inspection.StoreId == storeId
                    && inspection.Status == InspectionStatus.Submitted,
                cancellationToken);

        return Ok(new DashboardSummaryResponse(
            actions.Count(action => action.Status != CorrectiveActionStatus.Verified),
            actions.Count(action =>
                action.Status != CorrectiveActionStatus.Verified
                && action.Severity == Severity.High),
            actions.Count(action =>
                action.Status != CorrectiveActionStatus.Verified
                && action.DueDate < today),
            inspections));
    }

    [HttpGet("overdue")]
    [Authorize(Policy = BayCheckAuthorization.Access)]
    public async Task<ActionResult<IReadOnlyList<DashboardActionResponse>>> Overdue(
        [FromQuery] Guid storeId,
        CancellationToken cancellationToken)
    {
        if (!await storeAccess.CanAccessStoreAsync(
                storeId,
                BayCheckRole.Technician,
                cancellationToken))
        {
            return Forbid();
        }

        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var query = db.CorrectiveActions
            .AsNoTracking()
            .Include(action => action.InspectionAnswer)
            .Include(action => action.AssignedToUser)
            .Where(action =>
                action.StoreId == storeId
                && action.Status != CorrectiveActionStatus.Verified
                && action.DueDate < today);
        var actions = await CorrectiveActionOrdering.BySeverityDescending(query)
            .ThenBy(action => action.DueDate)
            .ToListAsync(cancellationToken);

        return Ok(actions.Select(action => new DashboardActionResponse(
            action.Id,
            action.InspectionAnswer.QuestionSnapshot,
            action.Severity,
            action.DueDate,
            action.Status,
            action.AssignedToUser?.DisplayName)).ToArray());
    }
}
