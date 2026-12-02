using IMS.Application.Common;
using IMS.Application.Common.Interfaces;
using IMS.Application.Contracts.Identity;
using IMS.Application.Features.Returns;
using IMS.Application.Features.Transfers;
using IMS.Domain.Constants;
using IMS.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace IMS.Application.Features.Dashboard.Queries
{
    /// <summary>today, 7d, month, 90d or all.</summary>
    public static class DashboardPeriod
    {
        public static DateTime? Start(string? period)
        {
            var today = LocalTime.Today;
            return period switch
            {
                "today" => LocalTime.StartOfDayUtc(today),
                "7d" => LocalTime.StartOfDayUtc(today.AddDays(-6)),
                "month" => LocalTime.StartOfDayUtc(new DateOnly(today.Year, today.Month, 1)),
                "90d" => LocalTime.StartOfDayUtc(today.AddDays(-89)),
                _ => null
            };
        }
    }

    /// <summary>Goods that moved in a store the user may see, grouped by kind of movement.</summary>
    public class FlowDto
    {
        /// <summary>purchased, received, returned, issued, distributed, sentBack or writtenOff.</summary>
        public string Kind { get; set; } = string.Empty;
        public int Documents { get; set; }
        public int Lines { get; set; }
        public decimal Value { get; set; }
    }

    public class DayFlowDto
    {
        public string Date { get; set; } = string.Empty; // yyyy-MM-dd
        public decimal In { get; set; }
        public decimal Out { get; set; }
    }

    public class MovementDto
    {
        public DateTime PostedAt { get; set; }
        public string StoreName { get; set; } = string.Empty;
        public string ItemName { get; set; } = string.Empty;
        public string UnitName { get; set; } = string.Empty;
        public StockMovementType MovementType { get; set; }
        public StockCondition Condition { get; set; }
        public decimal Quantity { get; set; }
        public decimal Value { get; set; }
        public string DocumentNo { get; set; } = string.Empty;
        public string? PostedByName { get; set; }
    }

    public class StatusCountDto
    {
        public string Status { get; set; } = string.Empty;
        public int Count { get; set; }
    }

    /// <summary>Documents made in the period, by status; null without the permission.</summary>
    public class DocumentStatsDto
    {
        public int Total { get; set; }
        public decimal Value { get; set; }
        public List<StatusCountDto> Statuses { get; set; } = new();

        /// <summary>Stock issues: vouchers with lines waiting for approval.</summary>
        public int Waiting { get; set; }
    }

    public class ActivityDto
    {
        public List<FlowDto> Period { get; set; } = new();
        public List<FlowDto> Today { get; set; } = new();
        public List<DayFlowDto> Days { get; set; } = new();
        public List<MovementDto> TodayMovements { get; set; } = new();
        public DocumentStatsDto? Purchases { get; set; }
        public DocumentStatsDto? StockIssues { get; set; }
        public DocumentStatsDto? Distributions { get; set; }
        public DocumentStatsDto? Returns { get; set; }
    }

    internal static class DashboardActivity
    {
        private static readonly Dictionary<StockMovementType, string> Kinds = new()
        {
            [StockMovementType.PurchaseIn] = "purchased",
            [StockMovementType.ReceiptIn] = "received",
            [StockMovementType.DamagedIn] = "received",
            [StockMovementType.ShortageDelivered] = "received",
            [StockMovementType.ReturnIn] = "returned",
            [StockMovementType.ShortageReturned] = "returned",
            [StockMovementType.IssueOut] = "issued",
            [StockMovementType.DistributionOut] = "distributed",
            [StockMovementType.ReturnOut] = "sentBack",
            [StockMovementType.DamageWrittenOff] = "writtenOff"
        };

        private static readonly string[] Ins = ["purchased", "received", "returned"];

        public static async Task<ActivityDto> BuildAsync(IApplicationDbContext context, TransferAccess access, IPermissionService permissions,
            Func<string, string, bool> has, List<long> storeIds, string? period, CancellationToken cancellationToken)
        {
            var start = DashboardPeriod.Start(period);
            var today = LocalTime.StartOfDayUtc(LocalTime.Today);
            var counted = Kinds.Keys.ToList();
            var ledger = context.StockLedger.AsNoTracking().Where(e => storeIds.Contains(e.StoreId) && counted.Contains(e.MovementType));

            async Task<List<FlowDto>> FlowsAsync(DateTime? from)
            {
                var rows = await ledger.Where(e => from == null || e.PostedAt >= from)
                    .GroupBy(e => new { e.MovementType, e.DocumentNo })
                    .Select(g => new { g.Key.MovementType, g.Key.DocumentNo, Lines = g.Count(), Value = g.Sum(e => (e.Quantity < 0 ? -e.Quantity : e.Quantity) * e.Lot.UnitCost) })
                    .ToListAsync(cancellationToken);
                return Kinds.Values.Distinct().Select(kind =>
                {
                    var own = rows.Where(r => Kinds[r.MovementType] == kind).ToList();
                    return new FlowDto { Kind = kind, Documents = own.Select(r => r.DocumentNo).Distinct().Count(), Lines = own.Sum(r => r.Lines), Value = own.Sum(r => r.Value) };
                }).ToList();
            }

            var first = LocalTime.Today.AddDays(-13);
            var since = LocalTime.StartOfDayUtc(first);
            var recent = await ledger.Where(e => e.PostedAt >= since)
                .Select(e => new { e.PostedAt, e.MovementType, Value = (e.Quantity < 0 ? -e.Quantity : e.Quantity) * e.Lot.UnitCost })
                .ToListAsync(cancellationToken);
            var dto = new ActivityDto
            {
                Period = await FlowsAsync(start),
                Today = await FlowsAsync(today),
                Days = Enumerable.Range(0, 14).Select(n => first.AddDays(n)).Select(day =>
                {
                    var (from, to) = (LocalTime.StartOfDayUtc(day), LocalTime.StartOfDayUtc(day.AddDays(1)));
                    var own = recent.Where(r => r.PostedAt >= from && r.PostedAt < to).ToList();
                    return new DayFlowDto
                    {
                        Date = day.ToString("yyyy-MM-dd"),
                        In = own.Where(r => Ins.Contains(Kinds[r.MovementType])).Sum(r => r.Value),
                        Out = own.Where(r => !Ins.Contains(Kinds[r.MovementType])).Sum(r => r.Value)
                    };
                }).ToList(),
                TodayMovements = await ledger.Where(e => e.PostedAt >= today)
                    .OrderByDescending(e => e.PostedAt).ThenByDescending(e => e.Id).Take(12)
                    .Select(e => new MovementDto
                    {
                        PostedAt = e.PostedAt,
                        StoreName = e.Store.Name,
                        ItemName = e.Lot.Item.Name,
                        UnitName = e.Lot.Item.BaseUnit.Name,
                        MovementType = e.MovementType,
                        Condition = e.Condition,
                        Quantity = e.Quantity,
                        Value = e.Quantity * e.Lot.UnitCost,
                        DocumentNo = e.DocumentNo,
                        PostedByName = context.Users.Where(u => u.Id == e.PostedBy).Select(u => u.FullName ?? u.Username).FirstOrDefault()
                    })
                    .ToListAsync(cancellationToken)
            };

            if (has(PermissionModules.Purchase, PermissionActions.View))
            {
                var purchases = context.Purchases.AsNoTracking().Where(p => start == null || p.CreatedAt >= start);
                dto.Purchases = new DocumentStatsDto
                {
                    Statuses = await purchases.GroupBy(p => p.Status).Select(g => new StatusCountDto { Status = g.Key.ToString(), Count = g.Count() }).ToListAsync(cancellationToken),
                    Value = await context.PurchaseItems.Where(i => i.Purchase.Status == PurchaseStatus.Approved && (start == null || i.Purchase.CreatedAt >= start))
                        .SumAsync(i => i.LineTotal, cancellationToken)
                };
                dto.Purchases.Total = dto.Purchases.Statuses.Sum(s => s.Count);
            }

            foreach (var type in new[] { DocumentType.StockIssue, DocumentType.Distribution })
            {
                if (!has(TransferAccess.Module(type), PermissionActions.View)) continue;
                var vouchers = (await access.VisibleAsync(type)).AsNoTracking()
                    .Where(t => t.Status != TransferStatus.Cancelled && (start == null || t.CreatedAt >= start));
                var stats = new DocumentStatsDto
                {
                    Statuses = await vouchers.GroupBy(t => t.Status).Select(g => new StatusCountDto { Status = g.Key.ToString(), Count = g.Count() }).ToListAsync(cancellationToken),
                    Value = await vouchers.SelectMany(t => t.Items).SumAsync(i => i.Quantity * i.Lot.UnitCost, cancellationToken),
                    Waiting = await vouchers.CountAsync(t => t.Items.Any(i => i.Approval == LineApproval.Pending), cancellationToken)
                };
                stats.Total = stats.Statuses.Sum(s => s.Count);
                if (type == DocumentType.StockIssue) dto.StockIssues = stats; else dto.Distributions = stats;
            }

            if (has(PermissionModules.StockReturn, PermissionActions.View))
            {
                var returns = (await ReturnVisibility.VisibleAsync(context, access, permissions)).Where(r => start == null || r.CreatedAt >= start);
                dto.Returns = new DocumentStatsDto
                {
                    Statuses = await returns.GroupBy(r => r.Source).Select(g => new StatusCountDto { Status = g.Key.ToString(), Count = g.Count() }).ToListAsync(cancellationToken),
                    Value = await returns.SelectMany(r => r.Items).SumAsync(i => i.Quantity * i.Lot.UnitCost, cancellationToken)
                };
                dto.Returns.Total = dto.Returns.Statuses.Sum(s => s.Count);
            }
            return dto;
        }
    }
}
