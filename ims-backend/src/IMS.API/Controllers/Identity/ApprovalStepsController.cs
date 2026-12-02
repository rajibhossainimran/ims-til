using IMS.API.Attributes;
using IMS.Application.Features.Approvals;
using IMS.Domain.Constants;
using IMS.Domain.Enums;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace IMS.API.Controllers.Identity
{
    /// <summary>Which roles approve purchases, stock issues and distributions, and in what order.</summary>
    [ApiController]
    [Route("api/approval-steps/{documentType}")]
    [Authorize]
    public class ApprovalStepsController : ControllerBase
    {
        private readonly IMediator _mediator;
        public ApprovalStepsController(IMediator mediator) => _mediator = mediator;

        [HttpGet]
        [RequirePermission(PermissionModules.ApprovalSetup, PermissionActions.View)]
        public async Task<IActionResult> GetSteps(DocumentType documentType) =>
            Ok(new { success = true, data = await _mediator.Send(new GetApprovalStepsQuery { DocumentType = documentType }) });

        /// <summary>The people who may approve the Active lines of a stock issue.</summary>
        [HttpGet("/api/approval-approvers/stock-issue")]
        [RequirePermission(PermissionModules.ApprovalSetup, PermissionActions.View)]
        public async Task<IActionResult> GetIssueApprovers() =>
            Ok(new { success = true, data = await _mediator.Send(new IMS.Application.Features.Transfers.Commands.GetIssueApproversQuery()) });

        [HttpPut("/api/approval-approvers/stock-issue")]
        [RequirePermission(PermissionModules.ApprovalSetup, PermissionActions.Update)]
        public async Task<IActionResult> SetIssueApprovers([FromBody] IMS.Application.Features.Transfers.Commands.SetIssueApproversCommand command)
        {
            await _mediator.Send(command);
            return Ok(new { success = true, message = "Approvers saved" });
        }

        [HttpPut]
        [RequirePermission(PermissionModules.ApprovalSetup, PermissionActions.Update)]
        public async Task<IActionResult> SetSteps(DocumentType documentType, [FromBody] SetApprovalStepsCommand command)
        {
            command.DocumentType = documentType;
            await _mediator.Send(command);
            return Ok(new { success = true, message = "Approval steps saved" });
        }
    }
}
