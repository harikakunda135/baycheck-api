using BayCheck.Core.Entities;

namespace BayCheck.Api.Controllers;

public static class CorrectiveActionOrdering
{
    public static IOrderedQueryable<CorrectiveAction> BySeverityDescending(
        IQueryable<CorrectiveAction> actions) =>
        actions.OrderByDescending(action =>
            action.Severity == Severity.High ? 3
            : action.Severity == Severity.Medium ? 2
            : 1);
}
