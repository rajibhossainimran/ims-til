using IMS.Application.Features.Dashboard.Queries;
using IMS.Application.Features.Lookups;
using IMS.Application.Features.Reports.Queries;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace IMS.API.Controllers.Reporting
{
    [ApiController]
    [Authorize]
    [Route("api")]
    public class ReportingController : ControllerBase
    {
        private readonly IMediator _mediator;
        public ReportingController(IMediator mediator) => _mediator = mediator;

        /// <summary>What waits for the signed-in user. Every user may ask.</summary>
        [HttpGet("notifications")]
        public async Task<IActionResult> GetNotifications() =>
            Ok(new { success = true, data = await _mediator.Send(new GetNotificationsQuery()) });

        [HttpGet("dashboard")]
        public async Task<IActionResult> GetDashboard([FromQuery] string? period) =>
            Ok(new { success = true, data = await _mediator.Send(new GetDashboardQuery { Period = period }) });

        [HttpGet("reports/monthly-stock")]
        public async Task<IActionResult> GetMonthlyStock([FromQuery] GetMonthlyStockReportQuery query) =>
            Ok(new { success = true, data = await _mediator.Send(query) });

        [HttpGet("lookups")]
        public async Task<IActionResult> GetLookups() =>
            Ok(new { success = true, data = await _mediator.Send(new GetLookupsQuery()) });
    }
}
