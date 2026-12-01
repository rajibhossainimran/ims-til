using IMS.API.Attributes;
using IMS.Application.Features.Catalog.Units.Commands;
using IMS.Application.Features.Catalog.Units.Queries;
using IMS.Domain.Constants;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace IMS.API.Controllers.Catalog
{
    [ApiController]
    [Route("api/units")]
    [Authorize]
    public class UnitsController : ControllerBase
    {
        private readonly IMediator _mediator;
        public UnitsController(IMediator mediator) => _mediator = mediator;

        [HttpGet]
        [RequirePermission(PermissionModules.Unit, PermissionActions.View)]
        public async Task<IActionResult> GetUnits([FromQuery] GetUnitsQuery query) =>
            Ok(new { success = true, data = await _mediator.Send(query) });

        [HttpPost]
        [RequirePermission(PermissionModules.Unit, PermissionActions.Create)]
        public async Task<IActionResult> Create([FromBody] SaveUnitCommand command)
        {
            command.Id = 0;
            return StatusCode(201, new { success = true, message = "Unit created", data = await _mediator.Send(command) });
        }

        [HttpPut("{id:long:min(1)}")]
        [RequirePermission(PermissionModules.Unit, PermissionActions.Update)]
        public async Task<IActionResult> Update(long id, [FromBody] SaveUnitCommand command)
        {
            command.Id = id;
            await _mediator.Send(command);
            return Ok(new { success = true, message = "Unit updated" });
        }

        [HttpDelete("{id:long}")]
        [RequirePermission(PermissionModules.Unit, PermissionActions.Delete)]
        public async Task<IActionResult> Delete(long id)
        {
            await _mediator.Send(new DeleteUnitCommand { Id = id });
            return Ok(new { success = true, message = "Unit deleted" });
        }
    }
}
