using IMS.API.Attributes;
using IMS.Application.Features.Catalog.Categories.Commands;
using IMS.Application.Features.Catalog.Categories.Queries;
using IMS.Domain.Constants;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace IMS.API.Controllers.Catalog
{
    [ApiController]
    [Route("api/categories")]
    [Authorize]
    public class CategoriesController : ControllerBase
    {
        private readonly IMediator _mediator;
        public CategoriesController(IMediator mediator) => _mediator = mediator;

        [HttpGet]
        [RequirePermission(PermissionModules.Category, PermissionActions.View)]
        public async Task<IActionResult> GetCategories([FromQuery] GetCategoriesQuery query) =>
            Ok(new { success = true, data = await _mediator.Send(query) });

        [HttpPost]
        [RequirePermission(PermissionModules.Category, PermissionActions.Create)]
        public async Task<IActionResult> Create([FromBody] SaveCategoryCommand command)
        {
            command.Id = 0;
            return StatusCode(201, new { success = true, message = "Category created", data = await _mediator.Send(command) });
        }

        [HttpPut("{id:long:min(1)}")]
        [RequirePermission(PermissionModules.Category, PermissionActions.Update)]
        public async Task<IActionResult> Update(long id, [FromBody] SaveCategoryCommand command)
        {
            command.Id = id;
            await _mediator.Send(command);
            return Ok(new { success = true, message = "Category updated" });
        }

        [HttpDelete("{id:long}")]
        [RequirePermission(PermissionModules.Category, PermissionActions.Delete)]
        public async Task<IActionResult> Delete(long id)
        {
            await _mediator.Send(new DeleteCategoryCommand { Id = id });
            return Ok(new { success = true, message = "Category deleted" });
        }
    }
}
