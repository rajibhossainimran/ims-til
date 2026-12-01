using IMS.API.Attributes;
using IMS.Application.Features.Organization.Stores.Commands;
using IMS.Application.Features.Organization.Stores.Queries;
using IMS.Domain.Constants;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace IMS.API.Controllers.Organization
{
    [ApiController]
    [Route("api/stores")]
    [Authorize]
    public class StoresController : ControllerBase
    {
        private readonly IMediator _mediator;
        public StoresController(IMediator mediator) => _mediator = mediator;

        [HttpGet]
        [RequirePermission(PermissionModules.Organization, PermissionActions.View)]
        public async Task<IActionResult> GetStores([FromQuery] GetStoresQuery query) =>
            Ok(new { success = true, data = await _mediator.Send(query) });

        [HttpPost]
        [RequirePermission(PermissionModules.Organization, PermissionActions.Create)]
        public async Task<IActionResult> Create([FromBody] SaveStoreCommand command)
        {
            command.Id = 0;
            return StatusCode(201, new { success = true, message = "Store created", data = await _mediator.Send(command) });
        }

        [HttpPut("{id:long:min(1)}")]
        [RequirePermission(PermissionModules.Organization, PermissionActions.Update)]
        public async Task<IActionResult> Update(long id, [FromBody] SaveStoreCommand command)
        {
            command.Id = id;
            await _mediator.Send(command);
            return Ok(new { success = true, message = "Store updated" });
        }
    }
}
