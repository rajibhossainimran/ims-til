using IMS.API.Attributes;
using IMS.Application.Features.Identity.Roles.Commands;
using IMS.Application.Features.Identity.Roles.Queries;
using IMS.Domain.Constants;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace IMS.API.Controllers.Identity
{
    [ApiController]
    [Route("api/roles")]
    [Authorize]
    public class RolesController : ControllerBase
    {
        private readonly IMediator _mediator;
        public RolesController(IMediator mediator) => _mediator = mediator;

        [HttpGet]
        [RequirePermission(PermissionModules.RoleManagement, PermissionActions.View)]
        public async Task<IActionResult> GetRoles() =>
            Ok(new { success = true, data = await _mediator.Send(new GetRolesQuery()) });

        [HttpGet("permissions")]
        [RequirePermission(PermissionModules.RoleManagement, PermissionActions.View)]
        public async Task<IActionResult> GetPermissions() =>
            Ok(new { success = true, data = await _mediator.Send(new GetPermissionsQuery()) });

        [HttpPost]
        [RequirePermission(PermissionModules.RoleManagement, PermissionActions.Create)]
        public async Task<IActionResult> Create([FromBody] SaveRoleCommand command)
        {
            command.Id = 0;
            return StatusCode(201, new { success = true, message = "Role created", data = await _mediator.Send(command) });
        }

        [HttpPut("{id:long:min(1)}")]
        [RequirePermission(PermissionModules.RoleManagement, PermissionActions.Update)]
        public async Task<IActionResult> Update(long id, [FromBody] SaveRoleCommand command)
        {
            command.Id = id;
            await _mediator.Send(command);
            return Ok(new { success = true, message = "Role updated" });
        }

        [HttpDelete("{id:long}")]
        [RequirePermission(PermissionModules.RoleManagement, PermissionActions.Delete)]
        public async Task<IActionResult> Delete(long id)
        {
            await _mediator.Send(new DeleteRoleCommand { Id = id });
            return Ok(new { success = true, message = "Role deleted" });
        }
    }
}
