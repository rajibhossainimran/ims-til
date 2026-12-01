using IMS.API.Attributes;
using IMS.Application.Features.Purchasing.Suppliers;
using IMS.Domain.Constants;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace IMS.API.Controllers.Purchasing
{
    [ApiController]
    [Route("api/suppliers")]
    [Authorize]
    public class SuppliersController : ControllerBase
    {
        private readonly IMediator _mediator;
        public SuppliersController(IMediator mediator) => _mediator = mediator;

        [HttpGet]
        [RequirePermission(PermissionModules.Supplier, PermissionActions.View)]
        public async Task<IActionResult> GetSuppliers([FromQuery] GetSuppliersQuery query) =>
            Ok(new { success = true, data = await _mediator.Send(query) });

        [HttpPost]
        [RequirePermission(PermissionModules.Supplier, PermissionActions.Create)]
        public async Task<IActionResult> Create([FromBody] SaveSupplierCommand command)
        {
            command.Id = 0;
            return StatusCode(201, new { success = true, message = "Supplier created", data = await _mediator.Send(command) });
        }

        [HttpPut("{id:long:min(1)}")]
        [RequirePermission(PermissionModules.Supplier, PermissionActions.Update)]
        public async Task<IActionResult> Update(long id, [FromBody] SaveSupplierCommand command)
        {
            command.Id = id;
            await _mediator.Send(command);
            return Ok(new { success = true, message = "Supplier updated" });
        }

        [HttpDelete("{id:long}")]
        [RequirePermission(PermissionModules.Supplier, PermissionActions.Delete)]
        public async Task<IActionResult> Delete(long id)
        {
            await _mediator.Send(new DeleteSupplierCommand { Id = id });
            return Ok(new { success = true, message = "Supplier deleted" });
        }
    }
}
