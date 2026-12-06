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

            return await _context.StockBalances.AsNoTracking()
                .Where(b => b.StoreId == storeId && b.Condition == StockCondition.Good && b.Quantity > 0)
                .OrderBy(b => b.Lot.Item.Name).ThenBy(b => b.Lot.ReceivedDate).ThenBy(b => b.LotId)
                .Select(b => new AvailableLotDto
                {
                    LotId = b.LotId,
                    LotNo = b.Lot.LotNo,
                    ItemId = b.Lot.ItemId,
                    Sku = b.Lot.Item.Sku,
                    ItemName = b.Lot.Item.Name,
                    CategoryName = b.Lot.Item.Category.Name,
                    RequiresApproval = b.Lot.Item.Category.RequiresDistributionApproval,
                    UnitName = b.Lot.Item.BaseUnit.Name,
                    AllowsDecimal = b.Lot.Item.BaseUnit.AllowsDecimal,
                    IsSerialTracked = b.Lot.Item.TrackingMode == TrackingMode.Serial,
                    UnitCost = b.Lot.UnitCost,
                    ReceivedDate = b.Lot.ReceivedDate,
                    PurchaseReferenceNo = b.Lot.PurchaseItem != null ? b.Lot.PurchaseItem.Purchase.ReferenceNo : null,
                    BatchNo = b.Lot.BatchNo,
                    ExpiryDate = b.Lot.ExpiryDate,
                    Available = b.Quantity,
                    Serials = _context.ItemSerials
                        .Where(s => s.LotId == b.LotId && s.StoreId == storeId && s.Condition == StockCondition.Good)
                        .OrderBy(s => s.SerialNo).Select(s => s.SerialNo).ToList()
                })
                .ToListAsync(cancellationToken);
        }
    }
}
