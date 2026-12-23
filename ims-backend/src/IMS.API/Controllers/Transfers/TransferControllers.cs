using IMS.Application.Features.Transfers;
using IMS.Application.Features.Transfers.Commands;
using IMS.Domain.Enums;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace IMS.API.Controllers.Transfers
{
    /// <summary>
    /// Shared by stock issues and distributions. Permissions depend on the voucher type and store,
    /// so the handlers check them.
    /// </summary>
    [ApiController]
    [Authorize]
    public abstract class TransferControllerBase : ControllerBase
    {
        private readonly IMediator _mediator;
        private readonly DocumentType _type;

        protected TransferControllerBase(IMediator mediator, DocumentType type)
        {
            _mediator = mediator;
            _type = type;
        }

        [HttpGet]
        public async Task<IActionResult> GetAll([FromQuery] GetTransfersQuery query)
        {
            query.Type = _type;
            return Ok(new { success = true, data = await _mediator.Send(query) });
        }

        [HttpGet("pending-approval")]
        public async Task<IActionResult> GetPending() =>
            Ok(new { success = true, data = await _mediator.Send(new GetMyPendingTransfersQuery { Type = _type }) });

        [HttpGet("available-lots")]
        public async Task<IActionResult> GetAvailableLots([FromQuery] long? fromStoreId, [FromQuery] long? transferId) =>
            Ok(new { success = true, data = await _mediator.Send(new GetAvailableLotsQuery { Type = _type, FromStoreId = fromStoreId, TransferId = transferId }) });

        [HttpGet("{id:long}")]
        public async Task<IActionResult> Get(long id) =>
            Ok(new { success = true, data = await _mediator.Send(new GetTransferQuery { Type = _type, Id = id }) });

        [HttpGet("{id:long}/history")]
        public async Task<IActionResult> GetHistory(long id) =>
            Ok(new { success = true, data = await _mediator.Send(new GetTransferHistoryQuery { Type = _type, Id = id }) });

        [HttpPost]
        public async Task<IActionResult> Create([FromBody] SaveTransferCommand command)
        {
            command.Type = _type;
            command.Id = 0;
            return StatusCode(201, new { success = true, message = "Voucher created", data = await _mediator.Send(command) });
        }

        [HttpPut("{id:long:min(1)}")]
        public async Task<IActionResult> Update(long id, [FromBody] SaveTransferCommand command)
        {
            command.Type = _type;
            command.Id = id;
            await _mediator.Send(command);
            return Ok(new { success = true, message = "Voucher updated" });
        }

        [HttpPost("{id:long}/submit")]
        public Task<IActionResult> Submit(long id, [FromBody] SubmitTransferCommand command) => Run(id, command, "Voucher submitted");

        [HttpPost("{id:long}/cancel")]
        public Task<IActionResult> Cancel(long id, [FromBody] CancelTransferCommand command) => Run(id, command, "Voucher cancelled");

        [HttpPost("{id:long}/dispatch")]
        public Task<IActionResult> DispatchVoucher(long id, [FromBody] DispatchTransferCommand command) => Run(id, command, "Voucher dispatched");

        [HttpPost("{id:long}/edit-dispatched")]
        public async Task<IActionResult> EditDispatched(long id, [FromBody] EditDispatchedTransferCommand command)
        {
            command.TransferId = id;
            await _mediator.Send(command);
            return Ok(new { success = true, message = "Dispatched quantities updated" });
        }

        [HttpPost("{id:long}/approve")]
        public Task<IActionResult> Approve(long id, [FromBody] DecideTransferCommand command) => Decide(id, command, ApprovalAction.Approved);

        [HttpPost("{id:long}/return")]
        public Task<IActionResult> Return(long id, [FromBody] DecideTransferCommand command) => Decide(id, command, ApprovalAction.Returned);

        [HttpPost("{id:long}/reject")]
        public Task<IActionResult> Reject(long id, [FromBody] DecideTransferCommand command) => Decide(id, command, ApprovalAction.Rejected);

        private async Task<IActionResult> Run<T>(long id, T command, string message) where T : TransferActionCommand, IRequest<bool>
        {
            command.Type = _type;
            command.Id = id;
            await _mediator.Send(command);
            return Ok(new { success = true, message });
        }

        private async Task<IActionResult> Decide(long id, DecideTransferCommand command, ApprovalAction action)
        {
            command.Type = _type;
            command.Id = id;
            command.Action = action;
            return Ok(new { success = true, data = new { status = await _mediator.Send(command) } });
        }
    }

    [Route("api/stock-issues")]
    public class StockIssuesController : TransferControllerBase
    {
        private readonly IMediator _mediator;

        public StockIssuesController(IMediator mediator) : base(mediator, DocumentType.StockIssue)
        {
            _mediator = mediator;
        }

        /// <summary>Who the Active lines can be sent to.</summary>
        [HttpGet("approvers")]
        public async Task<IActionResult> GetApprovers() =>
            Ok(new { success = true, data = await _mediator.Send(new GetIssueApproversQuery()) });

        [HttpPost("{id:long}/lines/approve")]
        public Task<IActionResult> ApproveLines(long id, [FromBody] DecideIssueLinesCommand command) => DecideLines(id, command, true);

        [HttpPost("{id:long}/lines/reject")]
        public Task<IActionResult> RejectLines(long id, [FromBody] DecideIssueLinesCommand command) => DecideLines(id, command, false);

        private async Task<IActionResult> DecideLines(long id, DecideIssueLinesCommand command, bool approve)
        {
            command.Id = id;
            command.Approve = approve;
            return Ok(new { success = true, message = approve ? "Approved; the lines are on their way" : "Rejected; the stock is back in the main store",
                data = new { status = await _mediator.Send(command) } });
        }
    }

    [Route("api/distributions")]
    public class DistributionsController : TransferControllerBase
    {
        public DistributionsController(IMediator mediator) : base(mediator, DocumentType.Distribution)
        {
        }
    }

    /// <summary>What the signed-in receiver has to confirm, and has confirmed.</summary>
    [ApiController]
    [Route("api/receiving")]
    [Authorize]
    public class ReceivingController : ControllerBase
    {
        private readonly IMediator _mediator;
        public ReceivingController(IMediator mediator) => _mediator = mediator;

        [HttpGet]
        public async Task<IActionResult> GetIncoming([FromQuery] GetIncomingTransfersQuery query) =>
            Ok(new { success = true, data = await _mediator.Send(query) });

        [HttpGet("{transferId:long}")]
        public async Task<IActionResult> Get(long transferId) =>
            Ok(new { success = true, data = await _mediator.Send(new GetTransferQuery { Id = transferId, AsReceiver = true }) });

        [HttpPost("{transferId:long}/confirm")]
        public async Task<IActionResult> Confirm(long transferId, [FromBody] ReceiveTransferCommand command)
        {
            command.TransferId = transferId;
            return StatusCode(201, new { success = true, message = "Receipt saved", data = await _mediator.Send(command) });
        }

        [HttpPost("{transferId:long}/edit-dispatched")]
        public async Task<IActionResult> EditDispatched(long transferId, [FromBody] EditDispatchedTransferCommand command)
        {
            command.TransferId = transferId;
            await _mediator.Send(command);
            return Ok(new { success = true, message = "Dispatched quantities updated" });
        }
    }

    [ApiController]
    [Route("api/shortages")]
    [Authorize]
    public class ShortagesController : ControllerBase
    {
        private readonly IMediator _mediator;
        public ShortagesController(IMediator mediator) => _mediator = mediator;

        [HttpGet]
        public async Task<IActionResult> GetShortages([FromQuery] GetShortagesQuery query) =>
            Ok(new { success = true, data = await _mediator.Send(query) });

        [HttpPost("{receiptItemId:long}/resolve")]
        public async Task<IActionResult> Resolve(long receiptItemId, [FromBody] ResolveShortageCommand command)
        {
            command.ReceiptItemId = receiptItemId;
            await _mediator.Send(command);
            return Ok(new { success = true, message = "Shortage resolved" });
        }
    }

    [ApiController]
    [Route("api/damaged-stock")]
    [Authorize]
    public class DamagedStockController : ControllerBase
    {
        private readonly IMediator _mediator;
        public DamagedStockController(IMediator mediator) => _mediator = mediator;

        [HttpGet]
        public async Task<IActionResult> GetDamagedStock([FromQuery] GetDamagedStockQuery query) =>
            Ok(new { success = true, data = await _mediator.Send(query) });

        [HttpPost("resolve")]
        public async Task<IActionResult> Resolve([FromBody] ResolveDamageCommand command)
        {
            await _mediator.Send(command);
            return Ok(new { success = true, message = "Damaged stock resolved" });
        }
    }
}
