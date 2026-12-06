using Microsoft.AspNetCore.Mvc;
using TaskManager.Application.Dashboard;

namespace TaskManager.Api.Controllers;

[ApiController]
[Route("api/dashboard")]
[Produces("application/json")]
public sealed class DashboardController(IDashboardService dashboardService) : ControllerBase
{
    /// <summary>Task counts by status: the user's own tasks, or all tasks for admins.</summary>
    [HttpGet("summary")]
    [ProducesResponseType<DashboardSummary>(StatusCodes.Status200OK)]
    public Task<DashboardSummary> GetSummary(CancellationToken cancellationToken) =>
        dashboardService.GetSummaryAsync(cancellationToken);
}
