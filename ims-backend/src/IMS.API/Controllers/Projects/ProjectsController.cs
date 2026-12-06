using IMS.API.Attributes;
using IMS.Application.Features.Projects;
using IMS.Domain.Constants;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace IMS.API.Controllers.Projects
{
    /// <summary>Projects and their members. A project's stock is read through api/stores/{id}/stock like any store.</summary>
    [ApiController]
    [Route("api/projects")]
    [Authorize]
    public class ProjectsController : ControllerBase
    {
        private readonly IMediator _mediator;
        public ProjectsController(IMediator mediator) => _mediator = mediator;

        [HttpGet]
        [RequirePermission(PermissionModules.Project, PermissionActions.View)]
        public async Task<IActionResult> GetProjects([FromQuery] GetProjectsQuery query) =>
            Ok(new { success = true, data = await _mediator.Send(query) });

        [HttpPost]
        [RequirePermission(PermissionModules.Project, PermissionActions.Create)]
        public async Task<IActionResult> Create([FromBody] SaveProjectCommand command)
        {
            command.Id = 0;
            return StatusCode(201, new { success = true, message = "Project created", data = await _mediator.Send(command) });
        }

        [HttpPut("{id:long:min(1)}")]
        [RequirePermission(PermissionModules.Project, PermissionActions.Update)]
        public async Task<IActionResult> Update(long id, [FromBody] SaveProjectCommand command)
        {
            command.Id = id;
            await _mediator.Send(command);
            return Ok(new { success = true, message = "Project updated" });
        }
    }
}
