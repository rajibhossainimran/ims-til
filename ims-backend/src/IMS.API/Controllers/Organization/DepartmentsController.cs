using IMS.API.Attributes;
using IMS.Application.Features.Organization.Departments.Commands;
using IMS.Application.Features.Organization.Departments.Queries;
using IMS.Domain.Constants;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace IMS.API.Controllers.Organization
{
    [ApiController]
    [Route("api/departments")]
    [Authorize]
    public class DepartmentsController : ControllerBase
    {
        private readonly IMediator _mediator;
        public DepartmentsController(IMediator mediator) => _mediator = mediator;

        [HttpGet]
        [RequirePermission(PermissionModules.Organization, PermissionActions.View)]
        public async Task<IActionResult> GetDepartments([FromQuery] GetDepartmentsQuery query) =>
            Ok(new { success = true, data = await _mediator.Send(query) });

        [HttpPost]
        [RequirePermission(PermissionModules.Organization, PermissionActions.Create)]
        public async Task<IActionResult> Create([FromBody] SaveDepartmentCommand command)
        {
            command.Id = 0;
            return StatusCode(201, new { success = true, message = "Department created", data = await _mediator.Send(command) });
        }

        [HttpPut("{id:long:min(1)}")]
        [RequirePermission(PermissionModules.Organization, PermissionActions.Update)]
        public async Task<IActionResult> Update(long id, [FromBody] SaveDepartmentCommand command)
        {
            command.Id = id;
            await _mediator.Send(command);
            return Ok(new { success = true, message = "Department updated" });
        }
    }
}
