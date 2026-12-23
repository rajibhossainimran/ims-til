using FluentValidation;
using IMS.Application.Common.Exceptions;
using IMS.Application.Common.Interfaces;
using IMS.Domain.Constants;
using IMS.Domain.Enums;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace IMS.Application.Features.Transfers.Commands
{
    public class EditDispatchedTransferCommand : IRequest<bool>
    {
        public long TransferId { get; set; }
        public int Version { get; set; }
        public long? ToStoreId { get; set; }
        public string? Remarks { get; set; }
        public DateOnly? IssueDate { get; set; }
        public List<EditDispatchedTransferLine> Items { get; set; } = new();
    }

    public class EditDispatchedTransferLine
    {
        public long LotId { get; set; }
        public decimal Quantity { get; set; }
        public List<string> SerialNumbers { get; set; } = new();
    }

    public class EditDispatchedTransferCommandValidator : AbstractValidator<EditDispatchedTransferCommand>
    {
        public EditDispatchedTransferCommandValidator()
        {
            RuleFor(x => x.Items).NotEmpty().Must(x => x == null || x.Select(i => i.LotId).Distinct().Count() == x.Count);
            RuleFor(x => x.Remarks).MaximumLength(1000);
            RuleForEach(x => x.Items).ChildRules(line =>
            {
                line.RuleFor(x => x.Quantity).GreaterThan(0).LessThan(1_000_000_000).PrecisionScale(18, 3, true);
                line.RuleFor(x => x.SerialNumbers).NotNull();
            });
        }
    }

    public class EditDispatchedTransferCommandHandler : IRequestHandler<EditDispatchedTransferCommand, bool>
    {
        private readonly IApplicationDbContext _context;
        private readonly TransferAccess _access;
        private readonly IStockPostingService _posting;

        public EditDispatchedTransferCommandHandler(IApplicationDbContext context, TransferAccess access, IStockPostingService posting)
        { _context = context; _access = access; _posting = posting; }

        public Task<bool> Handle(EditDispatchedTransferCommand request, CancellationToken cancellationToken) =>
            _context.ExecuteInTransactionAsync(() => EditAsync(request, cancellationToken), cancellationToken);

        private async Task<bool> EditAsync(EditDispatchedTransferCommand request, CancellationToken cancellationToken)
        {
            var transfer = await _context.StockTransfers.Include(t => t.Items).ThenInclude(i => i.Lot).ThenInclude(l => l.Item).ThenInclude(i => i.BaseUnit)
                .Include(t => t.Items).ThenInclude(i => i.Receipts)
                .FirstOrDefaultAsync(t => t.Id == request.TransferId, cancellationToken) ?? throw new NotFoundException("Voucher", request.TransferId);
            if (transfer.DispatchedAt == null || transfer.Status is not (TransferStatus.Dispatched or TransferStatus.PartiallyReceived))
                throw new BadRequestException("Only a dispatched voucher can be edited.");
            TransferAccess.EnsureVersion(transfer, request.Version);
            await _access.EnsureAsync(transfer.Type, PermissionActions.Update);
            await _access.EnsureCanActOnStoreAsync(transfer.FromStoreId, cancellationToken);
            var headerChanged = transfer.Remarks != (string.IsNullOrWhiteSpace(request.Remarks) ? null : request.Remarks.Trim());
            if (transfer.Type == DocumentType.StockIssue)
            {
                if (!await _context.Stores.AnyAsync(s => s.Id == request.ToStoreId && s.Type == StoreType.Sub && s.IsActive, cancellationToken))
                    throw new BadRequestException("Recipient sub-store does not exist or is inactive.");
                headerChanged |= transfer.ToStoreId != request.ToStoreId ||
                    (request.IssueDate != null && DateOnly.FromDateTime(transfer.CreatedAt) != request.IssueDate);
                transfer.ToStoreId = request.ToStoreId;
                if (request.IssueDate.HasValue)
                    transfer.CreatedAt = request.IssueDate.Value.ToDateTime(TimeOnly.FromDateTime(DateTime.UtcNow), DateTimeKind.Utc);
            }
            transfer.Remarks = string.IsNullOrWhiteSpace(request.Remarks) ? null : request.Remarks.Trim();

            var movements = new List<StockMovement>();
            var serialMoves = new List<(long LotId, List<string> Serials, bool ReturnToStore)>();
            var changed = headerChanged;
            var requestedLots = request.Items.Select(i => i.LotId).ToHashSet();
            var adjustmentSourceLineId = -checked(transfer.Id * 1_000_000L + transfer.Version + 1L);
            foreach (var removed in transfer.Items.Where(i => !requestedLots.Contains(i.LotId)).ToList())
            {
                if (removed.Receipts.Any(r => r.GoodQuantity + r.DamagedQuantity + r.ShortQuantity > 0))
                    throw new BadRequestException($"{removed.Lot.Item.Name}: a received line cannot be removed.");
                if (removed.Approval == LineApproval.Pending) throw new BadRequestException("A line waiting for approval cannot be removed.");
                movements.Add(new(transfer.FromStoreId, removed.LotId, StockCondition.Good, StockMovementType.ReturnIn,
                    removed.Quantity, adjustmentSourceLineId, transfer.VoucherNo, "Dispatched line removed"));
                serialMoves.Add((removed.LotId, removed.SerialNumbers, true));
                _context.StockTransferItems.Remove(removed);
                changed = true;
            }
            foreach (var input in request.Items)
            {
                var item = transfer.Items.FirstOrDefault(i => i.LotId == input.LotId);
                if (item == null)
                {
                    var lot = await _context.StockLots.AsNoTracking().Include(l => l.Item).ThenInclude(i => i.BaseUnit)
                        .FirstOrDefaultAsync(l => l.Id == input.LotId, cancellationToken)
                        ?? throw new BadRequestException("A selected batch does not exist.");
                    var addedSerials = TransferAccess.NormalizeSerials(input.SerialNumbers);
                    TransferAccess.EnsureQuantity(input.Quantity, lot, addedSerials.Count);
                    var onHand = await _context.StockBalances.Where(b => b.StoreId == transfer.FromStoreId && b.LotId == lot.Id && b.Condition == StockCondition.Good)
                        .Select(b => (decimal?)b.Quantity).FirstOrDefaultAsync(cancellationToken) ?? 0;
                    if (onHand < input.Quantity) throw new BadRequestException($"Not enough stock of {lot.Item.Name} ({lot.LotNo}).");
                    if (addedSerials.Count > 0 && await _context.ItemSerials.CountAsync(s => s.LotId == lot.Id && s.StoreId == transfer.FromStoreId && s.Condition == StockCondition.Good && addedSerials.Contains(s.SerialNo), cancellationToken) != addedSerials.Count)
                        throw new BadRequestException($"{lot.Item.Name}: one or more serial numbers are not available.");
                    item = new IMS.Domain.Entities.Transfers.StockTransferItem { TransferId = transfer.Id, ItemId = lot.ItemId, LotId = lot.Id, Quantity = input.Quantity, SerialNumbers = addedSerials, Approval = LineApproval.NotRequired };
                    _context.StockTransferItems.Add(item);
                    movements.Add(new(transfer.FromStoreId, lot.Id, StockCondition.Good,
                        transfer.Type == DocumentType.StockIssue ? StockMovementType.IssueOut : StockMovementType.DistributionOut,
                        -input.Quantity, adjustmentSourceLineId, transfer.VoucherNo, "Dispatched line added"));
                    serialMoves.Add((lot.Id, addedSerials, false));
                    changed = true;
                    continue;
                }
                if (item.Approval == LineApproval.Pending)
                    throw new BadRequestException("A line waiting for approval cannot be edited.");
                // The stock ledger has a uniqueness guard per source line, movement type and lot.
                // A distinct negative source reference per voucher version lets later edits post safely.
                var serials = TransferAccess.NormalizeSerials(input.SerialNumbers);
                TransferAccess.EnsureQuantity(input.Quantity, item.Lot, serials.Count);
                var receivedQuantity = item.Receipts.Sum(r => r.GoodQuantity + r.DamagedQuantity + r.ShortQuantity);
                if (input.Quantity < receivedQuantity)
                    throw new BadRequestException($"{item.Lot.Item.Name}: quantity cannot be lower than the {receivedQuantity:0.###} already received.");
                var receivedSerials = item.Receipts.SelectMany(r => r.GoodSerials.Concat(r.DamagedSerials).Concat(r.ShortSerials)).ToHashSet();
                if (receivedSerials.Except(serials).Any())
                    throw new BadRequestException($"{item.Lot.Item.Name}: serial numbers already received cannot be removed.");
                var delta = input.Quantity - item.Quantity;
                if (delta == 0 && serials.Order().SequenceEqual(item.SerialNumbers.Order())) continue;
                if (delta > 0)
                {
                    var onHand = await _context.StockBalances.Where(b => b.StoreId == transfer.FromStoreId && b.LotId == item.LotId && b.Condition == StockCondition.Good)
                        .Select(b => (decimal?)b.Quantity).FirstOrDefaultAsync(cancellationToken) ?? 0;
                    if (onHand < delta) throw new BadRequestException($"Not enough stock to increase {item.Lot.Item.Name} by {delta:0.###}.");
                    movements.Add(new(transfer.FromStoreId, item.LotId, StockCondition.Good,
                        transfer.Type == DocumentType.StockIssue ? StockMovementType.IssueOut : StockMovementType.DistributionOut,
                        -delta, adjustmentSourceLineId, transfer.VoucherNo, "Dispatched quantity edited"));
                    serialMoves.Add((item.LotId, item.SerialNumbers.Except(serials).ToList(), true));
                    serialMoves.Add((item.LotId, serials.Except(item.SerialNumbers).ToList(), false));
                }
                else if (delta < 0)
                {
                    movements.Add(new(transfer.FromStoreId, item.LotId, StockCondition.Good, StockMovementType.ReturnIn,
                        -delta, adjustmentSourceLineId, transfer.VoucherNo, "Dispatched quantity edited"));
                    serialMoves.Add((item.LotId, item.SerialNumbers.Except(serials).ToList(), true));
                }
                else
                {
                    var removed = item.SerialNumbers.Except(serials).ToList();
                    var added = serials.Except(item.SerialNumbers).ToList();
                    serialMoves.Add((item.LotId, removed, true));
                    serialMoves.Add((item.LotId, added, false));
                }
                item.Quantity = input.Quantity;
                item.SerialNumbers = serials;
                changed = true;
            }
            if (!changed) return true;
            var itemKeys = transfer.Items.Select(i => i.Id.ToString()).ToList();
            var pastEdits = await _context.AuditLogs.AsNoTracking()
                .Where(a => a.Timestamp >= transfer.DispatchedAt && a.Action == "Modified" &&
                    ((a.EntityType == nameof(IMS.Domain.Entities.Transfers.StockTransfer) && a.EntityKey == transfer.Id.ToString()) ||
                     (a.EntityType == nameof(IMS.Domain.Entities.Transfers.StockTransferItem) && itemKeys.Contains(a.EntityKey))))
                .Select(a => new { a.Timestamp, a.ChangesJson }).ToListAsync(cancellationToken);
            var editCount = pastEdits.Select(a => a.Timestamp).Distinct().Count();
            var configured = await _context.ApplicationSettings.AsNoTracking()
                .Where(s => s.Key == "TransferEditLimit").Select(s => s.Value).FirstOrDefaultAsync(cancellationToken);
            var editLimit = int.TryParse(configured, out var value) ? value : 3;
            if (editCount >= editLimit)
                throw new BadRequestException($"The configured transfer edit limit ({editLimit}) has been reached.");
            transfer.Version++;
            await _context.SaveChangesAsync(cancellationToken);
            if (movements.Count > 0) await _posting.PostAsync(movements, cancellationToken);
            foreach (var move in serialMoves.Where(x => x.Serials.Count > 0))
            {
                await _access.MoveSerialsAsync(move.LotId, move.Serials, move.ReturnToStore ? null : transfer.FromStoreId,
                    StockCondition.Good, move.ReturnToStore ? transfer.FromStoreId : null, StockCondition.Good, cancellationToken);
            }
            return true;
        }
    }
}
