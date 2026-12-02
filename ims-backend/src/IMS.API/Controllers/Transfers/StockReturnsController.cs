using IMS.Application.Features.Returns;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace IMS.API.Controllers.Transfers
{
    /// <summary>Goods taken back into a store. Permissions depend on the store, so the handlers check them.</summary>
    [ApiController]
    [Authorize]
    [Route("api/stock-returns")]
    public class StockReturnsController : ControllerBase
    {
        private readonly IMediator _mediator;

        public StockReturnsController(IMediator mediator) => _mediator = mediator;

        [HttpGet]
        public async Task<IActionResult> GetAll([FromQuery] GetStockReturnsQuery query) =>
            Ok(new { success = true, data = await _mediator.Send(query) });

        [HttpGet("{id:long}")]
        public async Task<IActionResult> Get(long id) =>
            Ok(new { success = true, data = await _mediator.Send(new GetStockReturnQuery(id)) });

        /// <summary>With sourceStoreId, that sub-store's good stock; without, every batch, for returns from people.</summary>
        [HttpGet("lots")]
        public async Task<IActionResult> GetLots([FromQuery] long? sourceStoreId) =>
            Ok(new { success = true, data = await _mediator.Send(new GetReturnLotsQuery { SourceStoreId = sourceStoreId }) });

        [HttpPost]
        public async Task<IActionResult> Create([FromBody] CreateStockReturnCommand command) =>
            StatusCode(201, new { success = true, message = "Return received", data = await _mediator.Send(command) });
    }
}
