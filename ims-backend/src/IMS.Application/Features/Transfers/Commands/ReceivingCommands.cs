using FluentValidation;
using IMS.Application.Common.Exceptions;
using IMS.Application.Common.Interfaces;
using IMS.Domain.Constants;
using IMS.Domain.Entities.Inventory;
using IMS.Domain.Entities.Transfers;
using IMS.Domain.Enums;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace IMS.Application.Features.Transfers.Commands
{
    // ============= RECEIVE =============
    /// <summary>
    /// The receiver says how much arrived good, damaged or short. Whatever is not mentioned stays in transit,
    /// so a delivery can be received in parts; but then the receiver must write where the rest is
    /// (line remarks for a line confirmed in part, receipt remarks for lines not confirmed at all).
    /// </summary>
    public class ReceiveTransferCommand : IRequest<long>
    {
        public long TransferId { get; set; }
        public int Version { get; set; }
        public string? Remarks { get; set; }
        public List<ReceiptItemInput> Items { get; set; } = new();
    }

    public class ReceiptItemInput
    {
        public long TransferItemId { get; set; }
        public decimal GoodQuantity { get; set; }
        public decimal DamagedQuantity { get; set; }
        public decimal ShortQuantity { get; set; }
        public List<string> GoodSerials { get; set; } = new();
        public List<string> DamagedSerials { get; set; } = new();
        public List<string> ShortSerials { get; set; } = new();
        public string? Remarks { get; set; }
    }

    public class ReceiveTransferCommandValidator : AbstractValidator<ReceiveTransferCommand>
    {
        public ReceiveTransferCommandValidator()
        {
            RuleFor(x => x.Remarks).MaximumLength(1000);
            RuleFor(x => x.Items).NotEmpty().Must(i => i == null || i.Select(l => l.TransferItemId).Distinct().Count() == i.Count)
                .WithMessage("Each line can be listed only once.");
            RuleForEach(x => x.Items).ChildRules(line =>
            {
                line.RuleFor(l => l.GoodQuantity).GreaterThanOrEqualTo(0).PrecisionScale(18, 3, true);
                line.RuleFor(l => l.DamagedQuantity).GreaterThanOrEqualTo(0).PrecisionScale(18, 3, true);
                line.RuleFor(l => l.ShortQuantity).GreaterThanOrEqualTo(0).PrecisionScale(18, 3, true);
                line.RuleFor(l => l).Must(l => l.GoodQuantity + l.DamagedQuantity + l.ShortQuantity > 0)
                    .WithMessage("Enter a quantity for every line.");
                line.RuleFor(l => l.GoodSerials).NotNull();
                line.RuleFor(l => l.DamagedSerials).NotNull();
                line.RuleFor(l => l.ShortSerials).NotNull();
                line.RuleFor(l => l.Remarks).MaximumLength(1000);
                line.RuleFor(l => l.Remarks).NotEmpty().When(l => l.DamagedQuantity > 0 || l.ShortQuantity > 0)
                    .WithMessage("Remarks are required for short or damaged quantities.");
            });
        }
    }

    public class ReceiveTransferCommandHandler : IRequestHandler<ReceiveTransferCommand, long>
    {
        private readonly IApplicationDbContext _context;
        private readonly TransferAccess _access;
        private readonly IStockPostingService _posting;
        private readonly IDocumentNumberService _numbers;

        public ReceiveTransferCommandHandler(IApplicationDbContext context, TransferAccess access,
            IStockPostingService posting, IDocumentNumberService numbers)
        {
            _context = context;
            _access = access;
            _posting = posting;
            _numbers = numbers;
        }

        public Task<long> Handle(ReceiveTransferCommand request, CancellationToken cancellationToken) =>
            _context.ExecuteInTransactionAsync(() => ReceiveAsync(request, cancellationToken), cancellationToken);

        private async Task<long> ReceiveAsync(ReceiveTransferCommand request, CancellationToken cancellationToken)
        {
            await _access.EnsureAsync(PermissionModules.Receiving, PermissionActions.Receive);
            var transfer = await (await _access.ReceivableAsync())
                .Include(t => t.Items).ThenInclude(i => i.Lot).ThenInclude(l => l.Item).ThenInclude(i => i.BaseUnit)
                .Include(t => t.Items).ThenInclude(i => i.Receipts)
                .FirstOrDefaultAsync(t => t.Id == request.TransferId, cancellationToken)
                ?? throw new NotFoundException("Voucher", request.TransferId);
            if (!transfer.IsReceivable)
                throw new BadRequestException($"A voucher in status {transfer.Status} cannot be received.");
            TransferAccess.EnsureVersion(transfer, request.Version);
            if (transfer.DispatchedBy == _access.UserId)
                throw new ForbiddenAccessException("You cannot receive a voucher you dispatched.");

            var receipt = new Receipt
            {
                ReceiptNo = await _numbers.NextAsync("RCV", DateTime.UtcNow.Year, cancellationToken),
                TransferId = transfer.Id,
                ReceivedBy = _access.UserId,
                ReceivedAt = DateTime.UtcNow,
                Remarks = string.IsNullOrWhiteSpace(request.Remarks) ? null : request.Remarks.Trim()
            };
            _context.Receipts.Add(receipt);

            // Sent 100, confirmed 90: the remaining 10 stay in transit, and the receiver has to say where they are.
            var untouched = transfer.Items.Where(i => i.InTransit > 0 && request.Items.All(x => x.TransferItemId != i.Id)).ToList();
            if (untouched.Count > 0 && string.IsNullOrWhiteSpace(request.Remarks))
                throw new BadRequestException(
                    $"{string.Join(", ", untouched.Select(i => i.Lot.Item.Name))}: not confirmed. Write in the receipt remarks where the goods are.");

            var movements = new List<StockMovement>();
            var lines = new List<(StockTransferItem Item, ReceiptItem Line)>();
            foreach (var input in request.Items)
            {
                var item = transfer.Items.FirstOrDefault(i => i.Id == input.TransferItemId)
                    ?? throw new BadRequestException("A line does not belong to this voucher.");
                var line = BuildLine(input, item);
                line.Receipt = receipt;
                _context.ReceiptItems.Add(line);
                lines.Add((item, line));

                item.GoodQuantity += line.GoodQuantity;
                item.DamagedQuantity += line.DamagedQuantity;
                item.ShortQuantity += line.ShortQuantity;

                // The final receiver of a distribution keeps no stock, so only a sub-store gains good stock.
                if (line.GoodQuantity > 0 && transfer.ToStoreId != null)
                    movements.Add(new StockMovement(transfer.ToStoreId.Value, item.LotId, StockCondition.Good,
                        StockMovementType.ReceiptIn, line.GoodQuantity, line.Id, receipt.ReceiptNo, line.Remarks));
                if (line.DamagedQuantity > 0)
                    movements.Add(new StockMovement(DamageStore(transfer), item.LotId, StockCondition.Damaged,
                        StockMovementType.DamagedIn, line.DamagedQuantity, line.Id, receipt.ReceiptNo, line.Remarks));
            }

            transfer.RefreshDeliveryStatus();
            transfer.Version++;
            await _context.SaveChangesAsync(cancellationToken);
            await _posting.PostAsync(movements, cancellationToken);

            foreach (var (item, line) in lines.OrderBy(l => l.Item.LotId))
            {
                await _access.MoveSerialsAsync(item.LotId, line.GoodSerials, null, StockCondition.Good,
                    transfer.ToStoreId, StockCondition.Good, cancellationToken);
                await _access.MoveSerialsAsync(item.LotId, line.DamagedSerials, null, StockCondition.Good,
                    DamageStore(transfer), StockCondition.Damaged, cancellationToken);
            }
            return receipt.Id;
        }

        /// <summary>The receiving sub-store, or for a distribution the sub-store the goods came from.</summary>
        private static long DamageStore(StockTransfer transfer) => transfer.ToStoreId ?? transfer.FromStoreId;

        private static ReceiptItem BuildLine(ReceiptItemInput input, StockTransferItem item)
        {
            var total = input.GoodQuantity + input.DamagedQuantity + input.ShortQuantity;
            if (total > item.InTransit)
                throw new BadRequestException($"{item.Lot.Item.Name}: only {item.InTransit:0.###} is still to be received.");
            if (total < item.InTransit && string.IsNullOrWhiteSpace(input.Remarks))
                throw new BadRequestException(
                    $"{item.Lot.Item.Name}: {item.InTransit:0.###} to receive, {total:0.###} confirmed. Write where the remaining {item.InTransit - total:0.###} is.");

            var good = TransferAccess.NormalizeSerials(input.GoodSerials);
            var damaged = TransferAccess.NormalizeSerials(input.DamagedSerials);
            var missing = TransferAccess.NormalizeSerials(input.ShortSerials);
            TransferAccess.EnsureQuantity(input.GoodQuantity, item.Lot, good.Count);
            TransferAccess.EnsureQuantity(input.DamagedQuantity, item.Lot, damaged.Count);
            TransferAccess.EnsureQuantity(input.ShortQuantity, item.Lot, missing.Count);

            var pending = item.SerialNumbers.Except(item.Receipts.SelectMany(r => r.GoodSerials.Concat(r.DamagedSerials).Concat(r.ShortSerials)));
            var all = TransferAccess.NormalizeSerials(good.Concat(damaged).Concat(missing));
            if (all.Except(pending).Any())
                throw new BadRequestException($"{item.Lot.Item.Name}: a serial number is not part of this delivery.");

            return new ReceiptItem
            {
                TransferItemId = item.Id,
                GoodQuantity = input.GoodQuantity,
                DamagedQuantity = input.DamagedQuantity,
                ShortQuantity = input.ShortQuantity,
                GoodSerials = good,
                DamagedSerials = damaged,
                ShortSerials = missing,
                Remarks = string.IsNullOrWhiteSpace(input.Remarks) ? null : input.Remarks.Trim()
            };
        }
    }

    // ============= RESOLVE SHORTAGE =============
    /// <summary>The user decides what happened to a short quantity, in one go or in parts.</summary>
    public class ResolveShortageCommand : IRequest<bool>
    {
        public long ReceiptItemId { get; set; }
        public ShortageAction Action { get; set; }
        public decimal Quantity { get; set; }
        public List<string> SerialNumbers { get; set; } = new();
        public string Remarks { get; set; } = string.Empty;
    }

    public class ResolveShortageCommandValidator : AbstractValidator<ResolveShortageCommand>
    {
        public ResolveShortageCommandValidator()
        {
            RuleFor(x => x.Action).IsInEnum();
            RuleFor(x => x.Quantity).GreaterThan(0).PrecisionScale(18, 3, true);
            RuleFor(x => x.SerialNumbers).NotNull();
            RuleFor(x => x.Remarks).NotEmpty().MaximumLength(1000);
        }
    }

    public class ResolveShortageCommandHandler : IRequestHandler<ResolveShortageCommand, bool>
    {
        private readonly IApplicationDbContext _context;
        private readonly TransferAccess _access;
        private readonly IStockPostingService _posting;

        public ResolveShortageCommandHandler(IApplicationDbContext context, TransferAccess access, IStockPostingService posting)
        {
            _context = context;
            _access = access;
            _posting = posting;
        }

        public Task<bool> Handle(ResolveShortageCommand request, CancellationToken cancellationToken) =>
            _context.ExecuteInTransactionAsync(() => ResolveAsync(request, cancellationToken), cancellationToken);

        private async Task<bool> ResolveAsync(ResolveShortageCommand request, CancellationToken cancellationToken)
        {
            await _access.EnsureAsync(PermissionModules.Shortage, PermissionActions.Resolve);
            var line = await _context.ReceiptItems
                .Include(r => r.Receipt).ThenInclude(r => r.Transfer)
                .Include(r => r.TransferItem).ThenInclude(i => i.Lot).ThenInclude(l => l.Item).ThenInclude(i => i.BaseUnit)
                .Include(r => r.Resolutions)
                .FirstOrDefaultAsync(r => r.Id == request.ReceiptItemId, cancellationToken)
                ?? throw new NotFoundException("Shortage", request.ReceiptItemId);
            var transfer = line.Receipt.Transfer;
            await _access.EnsureCanActOnStoreAsync(transfer.FromStoreId, cancellationToken);

            var open = line.ShortQuantity - line.ResolvedShortQuantity;
            if (request.Quantity > open)
                throw new BadRequestException($"Only {open:0.###} of this shortage is still open.");
            var serials = TransferAccess.NormalizeSerials(request.SerialNumbers);
            TransferAccess.EnsureQuantity(request.Quantity, line.TransferItem.Lot, serials.Count);
            if (serials.Except(line.ShortSerials.Except(line.Resolutions.SelectMany(r => r.SerialNumbers))).Any())
                throw new BadRequestException("A serial number is not part of this shortage.");

            var resolution = new ShortageResolution
            {
                ReceiptItemId = line.Id,
                Action = request.Action,
                Quantity = request.Quantity,
                SerialNumbers = serials,
                Remarks = request.Remarks.Trim(),
                ResolvedBy = _access.UserId,
                ResolvedAt = DateTime.UtcNow
            };
            _context.ShortageResolutions.Add(resolution);
            line.ResolvedShortQuantity += request.Quantity;
            await _context.SaveChangesAsync(cancellationToken);

            var (storeId, type) = request.Action switch
            {
                ShortageAction.ReturnedToSender => ((long?)transfer.FromStoreId, StockMovementType.ShortageReturned),
                ShortageAction.DeliveredLater => (transfer.ToStoreId, StockMovementType.ShortageDelivered),
                _ => (null, default)
            };
            if (storeId != null)
            {
                await _posting.PostAsync([new StockMovement(storeId.Value, line.TransferItem.LotId, StockCondition.Good, type,
                    request.Quantity, resolution.Id, transfer.VoucherNo, resolution.Remarks)], cancellationToken);
                await _access.MoveSerialsAsync(line.TransferItem.LotId, serials, null, StockCondition.Good,
                    storeId, StockCondition.Good, cancellationToken);
            }
            return true;
        }
    }

    // ============= RESOLVE DAMAGED STOCK =============
    public class ResolveDamageCommand : IRequest<bool>
    {
        public long StoreId { get; set; }
        public long LotId { get; set; }
        public DamageAction Action { get; set; }
        public decimal Quantity { get; set; }
        public List<string> SerialNumbers { get; set; } = new();
        public string Remarks { get; set; } = string.Empty;
    }

    public class ResolveDamageCommandValidator : AbstractValidator<ResolveDamageCommand>
    {
        public ResolveDamageCommandValidator()
        {
            RuleFor(x => x.Action).IsInEnum();
            RuleFor(x => x.Quantity).GreaterThan(0).PrecisionScale(18, 3, true);
            RuleFor(x => x.SerialNumbers).NotNull();
            RuleFor(x => x.Remarks).NotEmpty().MaximumLength(1000);
        }
    }

    public class ResolveDamageCommandHandler : IRequestHandler<ResolveDamageCommand, bool>
    {
        private readonly IApplicationDbContext _context;
        private readonly TransferAccess _access;
        private readonly IStockPostingService _posting;

        public ResolveDamageCommandHandler(IApplicationDbContext context, TransferAccess access, IStockPostingService posting)
        {
            _context = context;
            _access = access;
            _posting = posting;
        }

        public Task<bool> Handle(ResolveDamageCommand request, CancellationToken cancellationToken) =>
            _context.ExecuteInTransactionAsync(() => ResolveAsync(request, cancellationToken), cancellationToken);

        private async Task<bool> ResolveAsync(ResolveDamageCommand request, CancellationToken cancellationToken)
        {
            await _access.EnsureAsync(PermissionModules.DamagedStock, PermissionActions.Resolve);
            await _access.EnsureCanActOnStoreAsync(request.StoreId, cancellationToken);
            var lot = await _context.StockLots.AsNoTracking()
                .Include(l => l.Item).ThenInclude(i => i.BaseUnit)
                .FirstOrDefaultAsync(l => l.Id == request.LotId && _context.StockBalances.Any(b =>
                    b.LotId == l.Id && b.StoreId == request.StoreId && b.Condition == StockCondition.Damaged), cancellationToken)
                ?? throw new NotFoundException(nameof(StockLot), request.LotId);
            var serials = TransferAccess.NormalizeSerials(request.SerialNumbers);
            TransferAccess.EnsureQuantity(request.Quantity, lot, serials.Count);

            var resolution = new DamageResolution
            {
                StoreId = request.StoreId,
                LotId = lot.Id,
                Action = request.Action,
                Quantity = request.Quantity,
                SerialNumbers = serials,
                Remarks = request.Remarks.Trim(),
                ResolvedBy = _access.UserId,
                ResolvedAt = DateTime.UtcNow
            };
            _context.DamageResolutions.Add(resolution);
            await _context.SaveChangesAsync(cancellationToken);

            var repaired = request.Action == DamageAction.Repaired;
            var type = repaired ? StockMovementType.DamageRepaired : StockMovementType.DamageWrittenOff;
            var movements = new List<StockMovement>
            {
                new(request.StoreId, lot.Id, StockCondition.Damaged, type, -request.Quantity, resolution.Id, lot.LotNo, resolution.Remarks)
            };
            if (repaired)
                movements.Add(new(request.StoreId, lot.Id, StockCondition.Good, type, request.Quantity, resolution.Id, lot.LotNo, resolution.Remarks));
            await _posting.PostAsync(movements, cancellationToken);
            await _access.MoveSerialsAsync(lot.Id, serials, request.StoreId, StockCondition.Damaged,
                repaired ? request.StoreId : null, repaired ? StockCondition.Good : StockCondition.Damaged, cancellationToken);
            return true;
        }
    }
}
