using IMS.Application.Common.Interfaces;
using IMS.Application.Contracts.Identity;
using IMS.Application.Features.Purchasing.Purchases.Queries;
using IMS.Application.Features.Transfers;
using IMS.Domain.Constants;
using IMS.Domain.Enums;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace IMS.Application.Features.Dashboard.Queries
{
    /// <summary>
    /// What is waiting for the signed-in user: deliveries to confirm, documents to approve, purchases sent back and open
    /// shortages. Open to every user; each part is shown only with the permission it needs.
    /// </summary>
    public class GetNotificationsQuery : IRequest<NotificationsDto>
    {
    }

    public class NotificationsDto
    {
        public int Total { get; set; }
        public int Receipts { get; set; }
        public int Approvals { get; set; }
        public List<NotificationDto> Items { get; set; } = new();
    }

    public class NotificationDto
    {
        /// <summary>Stable while the task is open, so the page can tell a new one from one it has shown.</summary>
        public string Key { get; set; } = string.Empty;

        /// <summary>receive, approve, returned or shortage.</summary>
        public string Kind { get; set; } = string.Empty;
        public string Title { get; set; } = string.Empty;
        public string Detail { get; set; } = string.Empty;

        /// <summary>The page to open, a path of the web application.</summary>
        public string Link { get; set; } = string.Empty;
        public DateTime? At { get; set; }
    }

    public class GetNotificationsQueryHandler(IApplicationDbContext context, IPermissionService permissions, IMediator mediator,
        ICurrentUserService currentUser) : IRequestHandler<GetNotificationsQuery, NotificationsDto>
    {
        private const int Shown = 30;

        public async Task<NotificationsDto> Handle(GetNotificationsQuery request, CancellationToken cancellationToken)
        {
            var userId = currentUser.UserId ?? throw new UnauthorizedAccessException();
            var granted = await permissions.GetPermissionsAsync(userId);
            bool Has(string module, string action = PermissionActions.View) => granted.Allows(PermissionCatalog.Code(module, action));
            var result = new NotificationsDto();

            if (Has(PermissionModules.Receiving))
            {
                var incoming = await mediator.Send(new GetIncomingTransfersQuery { PageSize = Shown }, cancellationToken);
                result.Receipts = incoming.TotalCount;
                result.Items.AddRange(incoming.Items.Select(t => new NotificationDto
                {
                    Key = $"receive-{t.Id}",
                    Kind = "receive",
                    Title = $"Confirm delivery {t.VoucherNo}",
                    Detail = $"From {t.FromStoreName}, {t.LineCount} {(t.LineCount == 1 ? "line" : "lines")}",
                    Link = $"/app/receiving/{t.Id}",
                    At = t.DispatchedAt
                }));
            }

            if (Has(PermissionModules.Purchase))
            {
                var purchases = await mediator.Send(new GetMyPendingPurchasesQuery(), cancellationToken);
                result.Approvals += purchases.Count;
                result.Items.AddRange(purchases.Select(p => new NotificationDto
                {
                    Key = $"approve-purchase-{p.Id}",
                    Kind = "approve",
                    Title = $"Approve purchase {p.ReferenceNo}",
                    Detail = $"{p.SupplierName}, ৳ {p.TotalAmount:N2}",
                    Link = "/app/approvals?tab=purchases",
                    At = p.CreatedAt
                }));

                var returned = await context.Purchases.AsNoTracking()
                    .Where(p => p.Status == PurchaseStatus.Returned && (p.CreatedBy == userId || p.SubmittedBy == userId))
                    .OrderByDescending(p => p.Id).Take(Shown)
                    .Select(p => new { p.Id, p.ReferenceNo, p.UpdatedAt }).ToListAsync(cancellationToken);
                result.Items.AddRange(returned.Select(p => new NotificationDto
                {
                    Key = $"returned-{p.Id}-{p.UpdatedAt:O}",
                    Kind = "returned",
                    Title = $"Purchase {p.ReferenceNo} was returned",
                    Detail = "Correct it and submit again",
                    Link = $"/app/purchases/{p.Id}",
                    At = p.UpdatedAt
                }));
            }

            foreach (var (type, module, tab, name) in new[]
            {
                (DocumentType.StockIssue, PermissionModules.StockIssue, "stock-issues", "stock issue"),
                (DocumentType.Distribution, PermissionModules.Distribution, "distributions", "distribution")
            })
            {
                if (!Has(module)) continue;
                var vouchers = await mediator.Send(new GetMyPendingTransfersQuery { Type = type }, cancellationToken);
                result.Approvals += vouchers.Count;
                result.Items.AddRange(vouchers.Select(t => new NotificationDto
                {
                    Key = $"approve-{tab}-{t.Id}",
                    Kind = "approve",
                    Title = $"Approve {name} {t.VoucherNo}",
                    Detail = t.PendingLines > 0
                        ? $"{t.PendingLines} Active {(t.PendingLines == 1 ? "line" : "lines")} to {t.ToStoreName}"
                        : $"{t.FromStoreName} to {t.ToStoreName ?? t.RecipientUserName ?? t.RecipientDepartmentName}",
                    Link = $"/app/approvals?tab={tab}",
                    At = t.DispatchedAt ?? t.CreatedAt
                }));
            }

            if (Has(PermissionModules.Shortage, PermissionActions.Resolve))
            {
                var open = (await mediator.Send(new GetShortagesQuery { PageSize = 1 }, cancellationToken)).TotalCount;
                if (open > 0)
                    result.Items.Add(new NotificationDto
                    {
                        Key = $"shortages-{open}",
                        Kind = "shortage",
                        Title = $"{open} open {(open == 1 ? "shortage" : "shortages")}",
                        Detail = "Decide what happened to the missing goods",
                        Link = "/app/shortages"
                    });
            }

            result.Items = result.Items.OrderByDescending(i => i.At ?? DateTime.MinValue).Take(Shown).ToList();
            result.Total = result.Receipts + result.Approvals + result.Items.Count(i => i.Kind is "returned" or "shortage");
            return result;
        }
    }
}
