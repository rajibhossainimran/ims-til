using IMS.API.Attributes;
using IMS.Application.Features.Purchasing.PurchaseApprovals.Commands;
using IMS.Application.Features.Purchasing.Purchases.Commands;
using IMS.Application.Features.Purchasing.Purchases.Queries;
using IMS.Domain.Constants;
using IMS.Domain.Enums;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using IMS.Application.Common.Interfaces;
using IMS.Domain.Entities.Purchasing;
using Microsoft.EntityFrameworkCore;

namespace IMS.API.Controllers.Purchasing
{
    [ApiController]
    [Route("api/purchases")]
    [Authorize]
    public class PurchasesController : ControllerBase
    {
        private readonly IMediator _mediator;
        public PurchasesController(IMediator mediator) => _mediator = mediator;

        [HttpGet]
        [RequirePermission(PermissionModules.Purchase, PermissionActions.View)]
        public async Task<IActionResult> GetPurchases([FromQuery] GetPurchasesQuery query) =>
            Ok(new { success = true, data = await _mediator.Send(query) });

        [HttpGet("pending-approval")]
        [RequirePermission(PermissionModules.Purchase, PermissionActions.View)]
        public async Task<IActionResult> GetPending() =>
            Ok(new { success = true, data = await _mediator.Send(new GetMyPendingPurchasesQuery()) });

        [HttpGet("{id:long}")]
        [RequirePermission(PermissionModules.Purchase, PermissionActions.View)]
        public async Task<IActionResult> GetPurchase(long id) =>
            Ok(new { success = true, data = await _mediator.Send(new GetPurchaseByIdQuery { Id = id }) });

        [HttpGet("{id:long}/history")]
        [RequirePermission(PermissionModules.Purchase, PermissionActions.View)]
        public async Task<IActionResult> GetHistory(long id) =>
            Ok(new { success = true, data = await _mediator.Send(new GetPurchaseHistoryQuery { Id = id }) });

        [HttpGet("{id:long}/edit-history")]
        [RequirePermission(PermissionModules.Purchase, PermissionActions.View)]
        public async Task<IActionResult> GetEditHistory(long id) =>
            Ok(new { success = true, data = await _mediator.Send(new GetPurchaseEditHistoryQuery { Id = id }) });

        [HttpPost]
        [RequirePermission(PermissionModules.Purchase, PermissionActions.Create)]
        public async Task<IActionResult> Create([FromBody] SavePurchaseCommand command)
        {
            command.Id = 0;
            return StatusCode(201, new { success = true, message = "Purchase created", data = await _mediator.Send(command) });
        }

        [HttpPut("{id:long:min(1)}")]
        [RequirePermission(PermissionModules.Purchase, PermissionActions.Update)]
        public async Task<IActionResult> Update(long id, [FromBody] SavePurchaseCommand command)
        {
            command.Id = id;
            await _mediator.Send(command);
            return Ok(new { success = true, message = "Purchase updated" });
        }

        [HttpDelete("{id:long}")]
        [RequirePermission(PermissionModules.Purchase, PermissionActions.Delete)]
        public async Task<IActionResult> Delete(long id)
        {
            await _mediator.Send(new DeletePurchaseCommand { Id = id });
            return Ok(new { success = true, message = "Purchase deleted" });
        }

        [HttpPost("{id:long}/dispatch")]
        [RequirePermission(PermissionModules.Purchase, PermissionActions.Update)]
        public async Task<IActionResult> Dispatch(long id)
        {
            await _mediator.Send(new DispatchPurchaseCommand { Id = id });
            return Ok(new { success = true, message = "Purchase dispatched" });
        }

        [HttpPost("{id:long}/receive")]
        public async Task<IActionResult> Receive(long id)
        {
            await _mediator.Send(new ReceivePurchaseCommand { Id = id });
            return Ok(new { success = true, message = "Purchase received" });
        }

        // ============= INVOICES =============
        [HttpPost("{id:long}/invoices")]
        [RequirePermission(PermissionModules.Purchase, PermissionActions.Update)]
        [RequestSizeLimit(UploadPurchaseInvoiceCommand.MaxBytes + 1024 * 1024)]
        public async Task<IActionResult> UploadInvoice(long id, IFormFile file)
        {
            using var stream = new MemoryStream();
            await file.CopyToAsync(stream);
            var documentId = await _mediator.Send(new UploadPurchaseInvoiceCommand
            {
                PurchaseId = id,
                FileName = file.FileName,
                Content = stream.ToArray()
            });
            return StatusCode(201, new { success = true, message = "File attached", data = documentId });
        }

        [HttpGet("{id:long}/invoices/{documentId:long}")]
        [RequirePermission(PermissionModules.Purchase, PermissionActions.View)]
        public async Task<IActionResult> DownloadInvoice(long id, long documentId)
        {
            var file = await _mediator.Send(new GetPurchaseInvoiceQuery { PurchaseId = id, DocumentId = documentId });
            Response.Headers.XContentTypeOptions = "nosniff";
            return File(file.Content, file.ContentType, file.FileName);
        }

        [HttpDelete("{id:long}/invoices/{documentId:long}")]
        [RequirePermission(PermissionModules.Purchase, PermissionActions.Update)]
        public async Task<IActionResult> DeleteInvoice(long id, long documentId)
        {
            await _mediator.Send(new DeletePurchaseInvoiceCommand { PurchaseId = id, DocumentId = documentId });
            return Ok(new { success = true, message = "Invoice deleted" });
        }

        // ============= APPROVAL =============
        [HttpPost("{id:long}/submit")]
        [RequirePermission(PermissionModules.Purchase, PermissionActions.Submit)]
        public async Task<IActionResult> Submit(long id, [FromBody] SubmitPurchaseCommand command)
        {
            command.Id = id;
            await _mediator.Send(command);
            return Ok(new { success = true, message = "Purchase submitted" });
        }

        // Who may decide comes from the configured approval step, not from a fixed permission.
        [HttpPost("{id:long}/approve")]
        public Task<IActionResult> Approve(long id, [FromBody] DecidePurchaseCommand command) =>
            Decide(id, command, ApprovalAction.Approved);

        [HttpPost("{id:long}/return")]
        public Task<IActionResult> Return(long id, [FromBody] DecidePurchaseCommand command) =>
            Decide(id, command, ApprovalAction.Returned);

        [HttpPost("{id:long}/reject")]
        public Task<IActionResult> Reject(long id, [FromBody] DecidePurchaseCommand command) =>
            Decide(id, command, ApprovalAction.Rejected);

        private async Task<IActionResult> Decide(long id, DecidePurchaseCommand command, ApprovalAction action)
        {
            command.Id = id;
            command.Action = action;
            return Ok(new { success = true, data = new { status = await _mediator.Send(command) } });
        }
    }
}
