using IMS.API.Attributes;
using IMS.Application.Features.Catalog.Items.Commands;
using IMS.Application.Features.Catalog.Items.Queries;
using IMS.Domain.Constants;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace IMS.API.Controllers.Catalog
{
    [ApiController]
    [Route("api/items")]
    [Authorize]
    public class ItemsController : ControllerBase
    {
        private readonly IMediator _mediator;
        public ItemsController(IMediator mediator) => _mediator = mediator;

        [HttpGet]
        [RequirePermission(PermissionModules.Item, PermissionActions.View)]
        public async Task<IActionResult> GetItems([FromQuery] GetItemsQuery query) =>
            Ok(new { success = true, data = await _mediator.Send(query) });

        [HttpGet("{id:long}")]
        [RequirePermission(PermissionModules.Item, PermissionActions.View)]
        public async Task<IActionResult> GetItem(long id) =>
            Ok(new { success = true, data = await _mediator.Send(new GetItemByIdQuery { Id = id }) });

        [HttpPost]
        [RequirePermission(PermissionModules.Item, PermissionActions.Create)]
        public async Task<IActionResult> Create([FromBody] SaveItemCommand command)
        {
            command.Id = 0;
            return StatusCode(201, new { success = true, message = "Item created", data = await _mediator.Send(command) });
        }

        [HttpPut("{id:long:min(1)}")]
        [RequirePermission(PermissionModules.Item, PermissionActions.Update)]
        public async Task<IActionResult> Update(long id, [FromBody] SaveItemCommand command)
        {
            command.Id = id;
            await _mediator.Send(command);
            return Ok(new { success = true, message = "Item updated" });
        }

        [HttpDelete("{id:long}")]
        [RequirePermission(PermissionModules.Item, PermissionActions.Delete)]
        public async Task<IActionResult> Delete(long id)
        {
            await _mediator.Send(new DeleteItemCommand { Id = id });
            return Ok(new { success = true, message = "Item deleted" });
        }
    }
}
