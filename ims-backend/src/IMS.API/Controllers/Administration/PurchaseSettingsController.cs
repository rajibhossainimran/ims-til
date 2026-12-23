using IMS.Application.Common.Interfaces;
using IMS.Domain.Entities.Purchasing;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace IMS.API.Controllers.Administration
{
    [ApiController]
    [Route("api/settings/purchases")]
    [Authorize]
    public class PurchaseSettingsController : ControllerBase
    {
        private const string EditLimitKey = "PurchaseEditLimit";
        private readonly IApplicationDbContext _context;
        private readonly ICurrentUserService _currentUser;

        public PurchaseSettingsController(IApplicationDbContext context, ICurrentUserService currentUser)
        {
            _context = context;
            _currentUser = currentUser;
        }

        [HttpGet("edit-limit")]
        public async Task<IActionResult> Get(CancellationToken cancellationToken)
        {
            var setting = await _context.ApplicationSettings.AsNoTracking()
                .FirstOrDefaultAsync(s => s.Key == EditLimitKey, cancellationToken);
            return Ok(new { success = true, data = new { editLimit = int.TryParse(setting?.Value, out var value) ? value : 3 } });
        }

        [HttpPut("edit-limit")]
        public async Task<IActionResult> Update([FromBody] UpdatePurchaseEditLimitRequest request, CancellationToken cancellationToken)
        {
            if (!_currentUser.IsSuperAdmin)
                return Forbid();
            if (request.EditLimit < 0 || request.EditLimit > 100)
                return BadRequest(new { success = false, message = "Edit limit must be between 0 and 100." });

            var setting = await _context.ApplicationSettings.FirstOrDefaultAsync(s => s.Key == EditLimitKey, cancellationToken);
            if (setting == null)
            {
                setting = new ApplicationSetting { Key = EditLimitKey, Value = request.EditLimit.ToString() };
                _context.ApplicationSettings.Add(setting);
            }
            else setting.Value = request.EditLimit.ToString();
            await _context.SaveChangesAsync(cancellationToken);
            return Ok(new { success = true, data = new { editLimit = request.EditLimit } });
        }
    }

    public class UpdatePurchaseEditLimitRequest
    {
        public int EditLimit { get; set; }
    }
}
