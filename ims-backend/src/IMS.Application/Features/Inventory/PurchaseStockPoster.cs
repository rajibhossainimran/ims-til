using IMS.Application.Common.Exceptions;
using IMS.Application.Common.Interfaces;
using IMS.Domain.Entities.Inventory;
using IMS.Domain.Entities.Purchasing;
using IMS.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace IMS.Application.Features.Inventory
{
    /// <summary>Turns an approved purchase into stock, one lot per line: in the Main Store, or in its project's store.</summary>
    public class PurchaseStockPoster
    {
        private readonly IApplicationDbContext _context;
        private readonly IStockPostingService _posting;

        public PurchaseStockPoster(IApplicationDbContext context, IStockPostingService posting)
        {
            _context = context;
            _posting = posting;
        }

        public async Task PostAsync(Purchase purchase, CancellationToken cancellationToken)
        {
            var main = purchase.ProjectStoreId != null
                ? await _context.Stores.SingleAsync(s => s.Id == purchase.ProjectStoreId && s.Type == StoreType.Project, cancellationToken)
                : await _context.Stores.SingleAsync(s => s.Type == StoreType.Main, cancellationToken);
            var lines = await _context.PurchaseItems
                .Where(i => i.PurchaseId == purchase.Id)
                .OrderBy(i => i.Id)
                .ToListAsync(cancellationToken);

            var movements = new List<StockMovement>();
            foreach (var (line, index) in lines.Select((line, index) => (line, index)))
            {
                var repeated = await _context.ItemSerials
                    .Where(s => s.ItemId == line.ItemId && line.SerialNumbers.Contains(s.SerialNo))
                    .Select(s => s.SerialNo)
                    .FirstOrDefaultAsync(cancellationToken);
                if (repeated != null)
                    throw new BadRequestException($"Serial number {repeated} is already in stock records.");

                var lot = new StockLot
                {
                    LotNo = $"{purchase.ReferenceNo}-{index + 1:D3}",
                    ItemId = line.ItemId,
                    Source = StockLotSource.Purchase,
                    PurchaseItemId = line.Id,
                    ReceivedDate = purchase.PurchaseDate,
                    UnitCost = Math.Round(line.UnitPrice / line.Factor, 6, MidpointRounding.AwayFromZero),
                    BatchNo = line.BatchNo,
                    ExpiryDate = line.ExpiryDate
                };
                _context.StockLots.Add(lot);
                _context.ItemSerials.AddRange(line.SerialNumbers.Select(serial => new ItemSerial
                {
                    ItemId = line.ItemId,
                    SerialNo = serial,
                    Lot = lot,
                    StoreId = main.Id
                }));
                movements.Add(new StockMovement(main.Id, lot.Id, StockCondition.Good, StockMovementType.PurchaseIn,
                    line.BaseQuantity, line.Id, purchase.ReferenceNo));
            }

            await _context.SaveChangesAsync(cancellationToken);
            await _posting.PostAsync(movements, cancellationToken);
        }
    }
}
