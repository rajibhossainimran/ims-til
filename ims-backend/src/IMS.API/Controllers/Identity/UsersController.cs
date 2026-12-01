using IMS.API.Attributes;
using IMS.Application.Features.Identity.Users;
using IMS.Application.Features.Identity.Users.Commands;
using IMS.Application.Features.Identity.Users.Queries;
using IMS.Domain.Constants;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace IMS.API.Controllers.Identity
{
    [ApiController]
    [Route("api/users")]
    [Authorize]
    public class UsersController : ControllerBase
    {
        private readonly IMediator _mediator;
        public UsersController(IMediator mediator) => _mediator = mediator;

        [HttpGet]
        [RequirePermission(PermissionModules.UserManagement, PermissionActions.View)]
        public async Task<IActionResult> GetUsers([FromQuery] GetUsersQuery query) =>
            Ok(new { success = true, data = await _mediator.Send(query) });

        [HttpGet("{id:long}")]
        [RequirePermission(PermissionModules.UserManagement, PermissionActions.View)]
        public async Task<IActionResult> GetUser(long id) =>
            Ok(new { success = true, data = await _mediator.Send(new GetUserByIdQuery { Id = id }) });

        [HttpPost]
        [RequirePermission(PermissionModules.UserManagement, PermissionActions.Create)]
        public async Task<IActionResult> Create([FromBody] CreateUserCommand command) =>
            StatusCode(201, new { success = true, message = "User created", data = await _mediator.Send(command) });

        [HttpPut("{id:long}")]
        [RequirePermission(PermissionModules.UserManagement, PermissionActions.Update)]
        public async Task<IActionResult> Update(long id, [FromBody] UpdateUserCommand command)
        {
            command.Id = id;
            await _mediator.Send(command);
            return Ok(new { success = true, message = "User updated" });
        }

        [HttpPost("{id:long}/reset-password")]
        [RequirePermission(PermissionModules.UserManagement, PermissionActions.Update)]
        public async Task<IActionResult> ResetPassword(long id, [FromBody] ResetUserPasswordCommand command)
        {
            command.Id = id;
            await _mediator.Send(command);
            return Ok(new { success = true, message = "Password reset" });
        }

        // ============= PHOTO =============
        // Own photo, or another user's with the USER_MANAGEMENT permission; the handlers check which.
        [HttpGet("{id:long}/photo")]
        public async Task<IActionResult> GetPhoto(long id)
        {
            var photo = await _mediator.Send(new GetUserPhotoQuery { UserId = id });
            Response.Headers.XContentTypeOptions = "nosniff";
            Response.Headers.CacheControl = "no-store";
            return File(photo.Content, photo.ContentType);
        }

        [HttpPost("{id:long}/photo")]
        [RequestSizeLimit(SetUserPhotoCommand.MaxBytes + 1024 * 1024)]
        public async Task<IActionResult> SetPhoto(long id, IFormFile file)
        {
            using var stream = new MemoryStream();
            await file.CopyToAsync(stream);
            var photo = await _mediator.Send(new SetUserPhotoCommand { UserId = id, Content = stream.ToArray() });
            return Ok(new { success = true, message = "Photo saved", data = photo });
        }

        [HttpDelete("{id:long}/photo")]
        public async Task<IActionResult> RemovePhoto(long id)
        {
            await _mediator.Send(new RemoveUserPhotoCommand { UserId = id });
            return Ok(new { success = true, message = "Photo removed" });
        }
    }
}
