using IMS.Application.Features.Auth.Commands;
using IMS.Application.Features.Auth.Queries;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace IMS.API.Controllers.Identity
{
    [ApiController]
    [Route("api/auth")]
    [Authorize]
    public class AuthController : ControllerBase
    {
        public const string RateLimitPolicy = "auth";

        private readonly IMediator _mediator;
        public AuthController(IMediator mediator) => _mediator = mediator;

        [HttpPost("login")]
        [AllowAnonymous]
        [EnableRateLimiting(RateLimitPolicy)]
        public async Task<IActionResult> Login([FromBody] LoginCommand command) =>
            Ok(new { success = true, data = await _mediator.Send(command) });

        [HttpPost("refresh")]
        [AllowAnonymous]
        [EnableRateLimiting(RateLimitPolicy)]
        public async Task<IActionResult> Refresh([FromBody] RefreshTokenCommand command) =>
            Ok(new { success = true, data = await _mediator.Send(command) });

        [HttpPost("logout")]
        public async Task<IActionResult> Logout()
        {
            await _mediator.Send(new LogoutCommand());
            return Ok(new { success = true, message = "Logged out" });
        }

        [HttpPost("heartbeat")]
        public async Task<IActionResult> Heartbeat()
        {
            await _mediator.Send(new HeartbeatCommand());
            return Ok(new { success = true });
        }

        [HttpPost("change-password")]
        [EnableRateLimiting(RateLimitPolicy)]
        public async Task<IActionResult> ChangePassword([FromBody] ChangePasswordCommand command)
        {
            await _mediator.Send(command);
            return Ok(new { success = true, message = "Password changed" });
        }

        [HttpGet("me")]
        public async Task<IActionResult> Me() =>
            Ok(new { success = true, data = await _mediator.Send(new GetCurrentUserQuery()) });
    }
}
