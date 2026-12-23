using IMS.API.Attributes;
using IMS.Application.Features.Catalog.Brands.Commands;
using IMS.Application.Features.Catalog.Brands.Queries;
using IMS.Domain.Constants;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace IMS.API.Controllers.Catalog
{
    [ApiController]
    [Route("api/brands")]
    [Authorize]
    public class BrandsController : ControllerBase
    {
        private readonly IMediator _mediator;
        public BrandsController(IMediator mediator) => _mediator = mediator;

        [HttpGet]
        [RequirePermission(PermissionModules.Brand, PermissionActions.View)]
        public async Task<IActionResult> Get([FromQuery] GetBrandsQuery query) =>
            Ok(new { success = true, data = await _mediator.Send(query) });

        [HttpPost]
        [RequirePermission(PermissionModules.Brand, PermissionActions.Create)]
        public async Task<IActionResult> Create([FromBody] SaveBrandCommand command)
        {
            command.Id = 0;
            return StatusCode(201, new { success = true, message = "Brand created", data = await _mediator.Send(command) });
        }

        [HttpPut("{id:long:min(1)}")]
        [RequirePermission(PermissionModules.Brand, PermissionActions.Update)]
        public async Task<IActionResult> Update(long id, [FromBody] SaveBrandCommand command)
        {
            command.Id = id;
            await _mediator.Send(command);
            return Ok(new { success = true, message = "Brand updated" });
        }

        [HttpDelete("{id:long}")]
        [RequirePermission(PermissionModules.Brand, PermissionActions.Delete)]
        public async Task<IActionResult> Delete(long id)
        {
            await _mediator.Send(new DeleteBrandCommand { Id = id });
            return Ok(new { success = true, message = "Brand deleted" });
        }
    }
}
