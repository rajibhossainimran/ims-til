using System.Security.Claims;
using IMS.Application.Contracts.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace IMS.API.Filters
{
    public class PermissionAuthorizationFilter : IAsyncAuthorizationFilter
    {
        private readonly string _feature;
        private readonly string _action;
        private readonly IPermissionService _permissionService;

        public PermissionAuthorizationFilter(string feature, string action, IPermissionService permissionService)
        {
            _feature = feature;
            _action = action;
            _permissionService = permissionService;
        }

        public async Task OnAuthorizationAsync(AuthorizationFilterContext context)
        {
            var userIdValue = context.HttpContext.User.FindFirstValue(ClaimTypes.NameIdentifier);
            if (context.HttpContext.User.Identity?.IsAuthenticated != true || !long.TryParse(userIdValue, out var userId))
            {
                context.Result = new UnauthorizedResult();
                return;
            }

            if (!await _permissionService.HasPermissionAsync(userId, _feature, _action))
                context.Result = new ForbidResult();
        }
    }
}
