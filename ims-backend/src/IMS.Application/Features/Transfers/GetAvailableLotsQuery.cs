using IMS.Application.Common.Exceptions;
using IMS.Application.Common.Interfaces;
using IMS.Domain.Constants;
using IMS.Domain.Enums;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace IMS.Application.Features.Transfers
{
    /// <summary>The batches a voucher may give from, for the person preparing it.</summary>
    public class GetAvailableLotsQuery : IRequest<List<AvailableLotDto>>
    {
        public DocumentType Type { get; set; }

        /// <summary>Distribution only; a stock issue always reads the Main Store.</summary>
        public long? FromStoreId { get; set; }
        public long? TransferId { get; set; }
    }

    public class AvailableLotDto
    {
        public long LotId { get; set; }
        public string LotNo { get; set; } = string.Empty;
        public long ItemId { get; set; }
        public string Sku { get; set; } = string.Empty;
        public string ItemName { get; set; } = string.Empty;
        public string CategoryName { get; set; } = string.Empty;
        public bool RequiresApproval { get; set; }
        public string UnitName { get; set; } = string.Empty;
        public bool AllowsDecimal { get; set; }
        public bool IsSerialTracked { get; set; }
        public decimal UnitCost { get; set; }
        public DateOnly ReceivedDate { get; set; }
        public string? PurchaseReferenceNo { get; set; }
        public string? BatchNo { get; set; }
        public DateOnly? ExpiryDate { get; set; }
        public decimal Available { get; set; }
        public List<string> Serials { get; set; } = new();
    }

    public class GetAvailableLotsQueryHandler : IRequestHandler<GetAvailableLotsQuery, List<AvailableLotDto>>
    {
        private readonly IApplicationDbContext _context;
        private readonly TransferAccess _access;

        public GetAvailableLotsQueryHandler(IApplicationDbContext context, TransferAccess access)
        {
            _context = context;
            _access = access;
        }

        public async Task<List<AvailableLotDto>> Handle(GetAvailableLotsQuery request, CancellationToken cancellationToken)
        {
            var module = TransferAccess.Module(request.Type);
            if (!await _access.HasAsync(module, PermissionActions.Create) && !await _access.HasAsync(module, PermissionActions.Update))
                throw new ForbiddenAccessException();

            var isIssue = request.Type == DocumentType.StockIssue;
            var storeId = await _context.Stores
                .Where(s => isIssue ? s.Type == StoreType.Main : s.Id == request.FromStoreId && (s.Type == StoreType.Sub || s.Type == StoreType.Project))
                .Select(s => (long?)s.Id)
                .FirstOrDefaultAsync(cancellationToken) ?? throw new BadRequestException("Select a sub-store.");
            await _access.EnsureCanActOnStoreAsync(storeId, cancellationToken);

            var existingLotIds = request.TransferId == null ? new List<long>() : await _context.StockTransferItems
                .Where(i => i.TransferId == request.TransferId).Select(i => i.LotId).ToListAsync(cancellationToken);
            var lots = await _context.StockLots.AsNoTracking()
                .Where(l => _context.StockBalances.Any(b => b.StoreId == storeId && b.LotId == l.Id && b.Condition == StockCondition.Good && b.Quantity > 0) || existingLotIds.Contains(l.Id))
                .OrderBy(l => l.Item.Name).ThenBy(l => l.ReceivedDate).ThenBy(l => l.Id)
                .Select(l => new AvailableLotDto
                {
                    LotId = l.Id, LotNo = l.LotNo, ItemId = l.ItemId, Sku = l.Item.Sku, ItemName = l.Item.Name,
                    CategoryName = l.Item.Category.Name, RequiresApproval = l.Item.Category.RequiresDistributionApproval,
                    UnitName = l.Item.BaseUnit.Name, AllowsDecimal = l.Item.BaseUnit.AllowsDecimal,
                    IsSerialTracked = l.Item.TrackingMode == TrackingMode.Serial, UnitCost = l.UnitCost,
                    ReceivedDate = l.ReceivedDate, PurchaseReferenceNo = l.PurchaseItem != null ? l.PurchaseItem.Purchase.ReferenceNo : null,
                    BatchNo = l.BatchNo, ExpiryDate = l.ExpiryDate,
                    Available = _context.StockBalances.Where(b => b.StoreId == storeId && b.LotId == l.Id && b.Condition == StockCondition.Good).Select(b => (decimal?)b.Quantity).FirstOrDefault() ?? 0,
                    Serials = _context.ItemSerials
                        .Where(s => s.LotId == l.Id && s.StoreId == storeId && s.Condition == StockCondition.Good)
                        .OrderBy(s => s.SerialNo).Select(s => s.SerialNo).ToList()
                })
                .ToListAsync(cancellationToken);
            return lots;
        }
    }
}
