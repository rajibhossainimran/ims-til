using IMS.Application.Features.Inventory;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace IMS.API.Controllers.Inventory
{
    /// <summary>Stock of the Main Store or a sub-store. Access depends on the store, so the handlers check it.</summary>
    [ApiController]
    [Route("api/stores/{storeId:long}")]
    [Authorize]
    public class StockController : ControllerBase
    {
        private readonly IMediator _mediator;
        public StockController(IMediator mediator) => _mediator = mediator;

        [HttpGet("stock")]
        public async Task<IActionResult> GetStock(long storeId, [FromQuery] GetStoreStockQuery query)
        {
            query.StoreId = storeId;
            return Ok(new { success = true, data = await _mediator.Send(query) });
        }

        [HttpGet("stock/categories")]
        public async Task<IActionResult> GetCategoryStock(long storeId) =>
            Ok(new { success = true, data = await _mediator.Send(new GetStoreCategoryStockQuery { StoreId = storeId }) });

        /// <summary>Details of one item: current and previous purchases, batch by batch.</summary>
        [HttpGet("stock/items/{itemId:long}")]
        public async Task<IActionResult> GetItemDetail(long storeId, long itemId, [FromQuery] bool includeEmpty = false) =>
            Ok(new
            {
                success = true,
                data = await _mediator.Send(new GetStoreItemDetailQuery
                {
                    StoreId = storeId, ItemId = itemId, IncludeEmpty = includeEmpty
                })
            });

        [HttpGet("ledger")]
        public async Task<IActionResult> GetLedger(long storeId, [FromQuery] GetStockLedgerQuery query)
        {
            query.StoreId = storeId;
            return Ok(new { success = true, data = await _mediator.Send(query) });
        }
    }
}
