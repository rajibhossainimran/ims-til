using IMS.Application.Common;
using IMS.Application.Common.Exceptions;
using IMS.Application.Common.Interfaces;
using IMS.Application.Features.Approvals;
using IMS.Application.Features.Reports.Queries;
using IMS.Application.Features.Returns;
using IMS.Application.Features.Transfers;
using IMS.Application.Features.Transfers.Commands;
using IMS.Domain.Entities.Approvals;
using IMS.Domain.Entities.Catalog;
using IMS.Domain.Entities.Identity;
using IMS.Domain.Entities.Inventory;
using IMS.Domain.Entities.Organization;
using IMS.Domain.Entities.Transfers;
using IMS.Domain.Enums;
using IMS.Infrastructure.Identity;
using IMS.Infrastructure.Persistence;
using IMS.Infrastructure.Persistence.Interceptors;
using IMS.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;

namespace IMS.Integration.Tests
{
    public class TransferTests : IAsyncLifetime
    {
        private sealed class TestUser : ICurrentUserService
        {
            public long? UserId { get; set; }
            public string? Username => "test";
            public string? IpAddress => null;
            public bool IsSuperAdmin => false;
        }

        private readonly string _connection = new NpgsqlConnectionStringBuilder(Environment.GetEnvironmentVariable("IMS_TEST_DB") ?? "")
        {
            Database = $"ims_test_{Guid.NewGuid():N}"
        }.ConnectionString;

        private ApplicationDbContext _context = null!;
        private User _keeper = null!, _site = null!, _site2 = null!, _otherSite = null!, _approver = null!, _endUser = null!, _colleague = null!;
        private Store _main = null!, _mirpur = null!, _savar = null!;
        private Department _hr = null!;
        private StockLot _cable = null!, _switch = null!, _router = null!;

        private ApplicationDbContext NewContext() => new(new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseNpgsql(_connection).AddInterceptors(new AuditableEntityInterceptor(new TestUser())).Options);

        public async Task InitializeAsync()
        {
            _context = NewContext();
            var initialiser = new ApplicationDbContextInitialiser(_context, new ConfigurationBuilder().Build(), NullLogger<ApplicationDbContextInitialiser>.Instance);
            await initialiser.MigrateDatabaseAsync();
            await initialiser.SeedAsync();

            _main = _context.Stores.Single();
            _mirpur = new Store { Code = "MIRPUR", Name = "Mirpur" };
            _savar = new Store { Code = "SAVAR", Name = "Savar" };
            _hr = new Department { Code = "HR", Name = "HR" };
            _context.AddRange(_mirpur, _savar, _hr);

            string[] voucher = ["VIEW", "CREATE", "UPDATE", "DELETE", "SUBMIT", "DISPATCH"];
            var keeper = NewRole("Keeper", [.. voucher.Select(a => "STOCK_ISSUE." + a), "STOCK_RETURN.VIEW", "STOCK_RETURN.CREATE", "MAIN_STORE.VIEW", "SHORTAGE.VIEW", "SHORTAGE.RESOLVE"]);
            var site = NewRole("Site", [.. voucher.Select(a => "DISTRIBUTION." + a), "STOCK_RETURN.VIEW", "STOCK_RETURN.CREATE", "RECEIVING.VIEW", "RECEIVING.RECEIVE",
                "DAMAGED_STOCK.VIEW", "DAMAGED_STOCK.RESOLVE", "SHORTAGE.VIEW", "SHORTAGE.RESOLVE"]);
            var receiver = NewRole("Receiver", ["RECEIVING.VIEW", "RECEIVING.RECEIVE"]);
            var approver = NewRole("Approver", ["STOCK_ISSUE.VIEW", "DISTRIBUTION.VIEW"]);
            _keeper = NewUser("keeper", keeper);
            _site = NewUser("site", site, _mirpur);
            _site2 = NewUser("site2", site, _mirpur);
            _otherSite = NewUser("other", site, _savar);
            _approver = NewUser("approver", approver);
            _endUser = NewUser("end", receiver);
            _colleague = NewUser("colleague", receiver);
            _colleague.Department = _hr;
            _context.ApprovalApprovers.Add(new ApprovalApprover { DocumentType = DocumentType.StockIssue, User = _approver });

            Category C(string code) => _context.Categories.Single(c => c.Code == code);
            Unit U(string code) => _context.Units.Single(u => u.Code == code);
            _cable = NewLot("CABLE", C("PASSIVE"), U("MTR"));
            _switch = NewLot("SWITCH", C("ACTIVE"), U("PCS"));
            _router = NewLot("ROUTER", C("PASSIVE"), U("PCS"), TrackingMode.Serial);
            foreach (var serial in new[] { "R1", "R2", "R3", "R4" })
                _context.ItemSerials.Add(new ItemSerial { Item = _router.Item, SerialNo = serial, Lot = _router, Store = _main });
            await _context.SaveChangesAsync();
            await Post(Opening(_cable, 100), Opening(_switch, 10), Opening(_router, 4));
        }

        public async Task DisposeAsync()
        {
            await _context.Database.EnsureDeletedAsync();
            await _context.DisposeAsync();
            NpgsqlConnection.ClearAllPools();
        }

        private Role NewRole(string name, IEnumerable<string> codes)
        {
            var role = new Role { Name = name };
            foreach (var code in codes)
                role.RolePermissions.Add(new RolePermission { Permission = _context.Permissions.Single(p => p.Code == code) });
            return role;
        }

        private User NewUser(string name, Role role, Store? store = null)
        {
            var user = new User { Username = name, PasswordHash = "x" };
            user.UserRoles.Add(new UserRole { Role = role });
            if (store != null) user.UserStores.Add(new UserStore { Store = store });
            _context.Users.Add(user);
            return user;
        }

        private StockLot NewLot(string sku, Category category, Unit unit, TrackingMode mode = TrackingMode.None)
        {
            var lot = new StockLot
            {
                LotNo = sku, Source = StockLotSource.OpeningPurchase, ReceivedDate = new DateOnly(2026, 1, 1), UnitCost = 10,
                Item = new Item { Sku = sku, Name = sku, Category = category, BaseUnit = unit, TrackingMode = mode }
            };
            _context.StockLots.Add(lot);
            return lot;
        }

        private StockMovement Opening(StockLot lot, decimal quantity) =>
            new(_main.Id, lot.Id, StockCondition.Good, StockMovementType.Opening, quantity, lot.Id, "OPEN");

        private Task<bool> Post(params StockMovement[] movements) => _context.ExecuteInTransactionAsync(async () =>
        {
            await new StockPostingService(_context, new TestUser()).PostAsync(movements, default);
            return true;
        }, default);

        /// <summary>Every action runs in its own context, as a separate request would.</summary>
        private async Task<T> As<T>(User user, Func<ApplicationDbContext, TransferAccess, ICurrentUserService, Task<T>> action)
        {
            var current = new TestUser { UserId = user.Id };
            await using var context = new ApplicationDbContext(new DbContextOptionsBuilder<ApplicationDbContext>()
                .UseNpgsql(_connection, o => o.UseQuerySplittingBehavior(QuerySplittingBehavior.SplitQuery))
                .AddInterceptors(new AuditableEntityInterceptor(current)).Options);
            var access = new TransferAccess(context, new PermissionService(context, new MemoryCache(new MemoryCacheOptions())), current);
            return await action(context, access, current);
        }

        private static TransferItemInput Line(StockLot lot, decimal quantity, params string[] serials) =>
            new() { LotId = lot.Id, Quantity = quantity, SerialNumbers = [.. serials] };

        private Task<long> Save(User user, SaveTransferCommand command) => As(user, (c, a, _) =>
            new SaveTransferCommandHandler(c, a, new DocumentNumberService(c)).Handle(command, default));

        /// <summary>With an Active line, the approver is the test approver.</summary>
        private Task<long> Issue(params TransferItemInput[] lines) => Save(_keeper, new SaveTransferCommand
        {
            Type = DocumentType.StockIssue, ToStoreId = _mirpur.Id, Items = [.. lines],
            ApproverId = lines.Any(l => l.LotId == _switch.Id) ? _approver.Id : null
        });

        private async Task<TransferStatus> DecideLines(User user, long id, bool approve)
        {
            var command = new DecideIssueLinesCommand { Id = id, Version = (await Get(id)).Version, Approve = approve, Remarks = "r" };
            return await As(user, (c, a, u) => new DecideIssueLinesCommandHandler(c, a, new StockPostingService(c, u),
                new PermissionService(c, new MemoryCache(new MemoryCacheOptions()))).Handle(command, default));
        }

        private Task<long> Distribute(User by, Store from, User? to, Department? department, params TransferItemInput[] lines) =>
            Save(by, new SaveTransferCommand
            {
                Type = DocumentType.Distribution, FromStoreId = from.Id, RecipientUserId = to?.Id,
                RecipientDepartmentId = department?.Id, Items = [.. lines]
            });

        private async Task<StockTransfer> Get(long id) =>
            await _context.StockTransfers.AsNoTracking().Include(t => t.Items).SingleAsync(t => t.Id == id);

        private async Task<T> Cmd<T>(long id) where T : TransferActionCommand, new()
        {
            var transfer = await Get(id);
            return new T { Type = transfer.Type, Id = id, Version = transfer.Version };
        }

        private async Task Submit(User user, long id)
        {
            var command = await Cmd<SubmitTransferCommand>(id);
            await As(user, (c, a, u) => new SubmitTransferCommandHandler(c, a, new ApprovalService(c, u)).Handle(command, default));
        }

        private async Task<TransferStatus> Decide(User user, long id, ApprovalAction action = ApprovalAction.Approved)
        {
            var command = await Cmd<DecideTransferCommand>(id);
            (command.Action, command.Remarks) = (action, "r");
            return await As(user, (c, a, u) => new DecideTransferCommandHandler(c, a, new ApprovalService(c, u)).Handle(command, default));
        }

        private async Task Dispatch(User user, long id) => await Dispatch(user, await Cmd<DispatchTransferCommand>(id));
        private Task<bool> Dispatch(User user, DispatchTransferCommand command) => As(user, (c, a, u) =>
            new DispatchTransferCommandHandler(c, a, new StockPostingService(c, u)).Handle(command, default));

        private async Task Receive(User user, long id, Func<StockTransferItem, ReceiptItemInput> line)
        {
            var transfer = await Get(id);
            await Receive(user, transfer, line);
        }

        private Task<long> Receive(User user, StockTransfer transfer, Func<StockTransferItem, ReceiptItemInput> line)
        {
            var command = new ReceiveTransferCommand
            {
                TransferId = transfer.Id, Version = transfer.Version,
                Items = transfer.Items.Select(i =>
                {
                    var input = line(i);
                    input.TransferItemId = i.Id;
                    return input;
                }).ToList()
            };
            return As(user, (c, a, u) => new ReceiveTransferCommandHandler(
                c, a, new StockPostingService(c, u), new DocumentNumberService(c)).Handle(command, default));
        }

        private Task<bool> ResolveShort(User user, ResolveShortageCommand command) => As(user, (c, a, u) =>
            new ResolveShortageCommandHandler(c, a, new StockPostingService(c, u)).Handle(command, default));

        private Task<bool> ResolveDamage(User user, ResolveDamageCommand command) => As(user, (c, a, u) =>
            new ResolveDamageCommandHandler(c, a, new StockPostingService(c, u)).Handle(command, default));

        private async Task<decimal> Stock(Store store, StockLot lot, StockCondition condition = StockCondition.Good) =>
            await _context.StockBalances.AsNoTracking()
                .Where(b => b.StoreId == store.Id && b.LotId == lot.Id && b.Condition == condition).SumAsync(b => b.Quantity);

        private static ReceiptItemInput Full(StockTransferItem i) => new() { GoodQuantity = i.Quantity, GoodSerials = [.. i.SerialNumbers] };

        private async Task<long> DeliverToMirpur(StockLot lot, decimal quantity, params string[] serials)
        {
            var id = await Issue(Line(lot, quantity, serials));
            await Dispatch(_keeper, id);
            if (lot == _switch)
                await DecideLines(_approver, id, true);
            await Receive(_site, id, Full);
            return id;
        }

        private static async Task<bool> Succeeds(Func<Task> action)
        {
            try { await action(); return true; }
            catch (Exception ex) when (ex is BadRequestException or DbUpdateException) { return false; }
        }

        private async Task AssertLedgerMatchesBalances()
        {
            var ledger = await _context.StockLedger.AsNoTracking()
                .GroupBy(e => new { e.StoreId, e.LotId, e.Condition })
                .Select(g => new { g.Key.StoreId, g.Key.LotId, g.Key.Condition, Total = g.Sum(e => e.Quantity) }).ToListAsync();
            var balances = await _context.StockBalances.AsNoTracking().ToListAsync();
            Assert.Equal(balances.OrderBy(b => b.StoreId).ThenBy(b => b.LotId).ThenBy(b => b.Condition).Select(b => b.Quantity),
                ledger.OrderBy(b => b.StoreId).ThenBy(b => b.LotId).ThenBy(b => b.Condition).Select(b => b.Total));
        }

        [PostgresFact]
        public async Task PassiveIssue_NeedsNoApproval_AndMovesThroughTransit()
        {
            var id = await Issue(Line(_cable, 12));
            Assert.Equal(100, await Stock(_main, _cable)); // a draft moves nothing
            await Assert.ThrowsAsync<BadRequestException>(() => Submit(_keeper, id));
            await Dispatch(_keeper, id);
            Assert.Equal((88m, 0m), (await Stock(_main, _cable), await Stock(_mirpur, _cable)));
            Assert.Equal(12, (await Get(id)).Items.Single().InTransit);

            await Receive(_site, id, Full);
            Assert.Equal((88m, 12m), (await Stock(_main, _cable), await Stock(_mirpur, _cable)));
            Assert.Equal(TransferStatus.Received, (await Get(id)).Status);
            await AssertLedgerMatchesBalances();
        }

        [PostgresFact]
        public async Task MixedIssue_PassiveLeaves_ActiveWaitsReserved_ForTheChosenApprover()
        {
            // 5 Passive and 2 Active on one voucher.
            await Assert.ThrowsAsync<BadRequestException>(() => Save(_keeper, new SaveTransferCommand
            {
                Type = DocumentType.StockIssue, ToStoreId = _mirpur.Id, Items = [Line(_cable, 5), Line(_switch, 2)]
            })); // no approver chosen
            await Assert.ThrowsAsync<BadRequestException>(() => Save(_keeper, new SaveTransferCommand
            {
                Type = DocumentType.StockIssue, ToStoreId = _mirpur.Id, Items = [Line(_cable, 5), Line(_switch, 2)], ApproverId = _site.Id
            })); // not on the approver list
            var id = await Issue(Line(_cable, 5), Line(_switch, 2));
            await Assert.ThrowsAsync<BadRequestException>(() => Submit(_keeper, id)); // no separate submit any more
            await Dispatch(_keeper, id);

            Assert.Equal((95m, 8m, 2m), (await Stock(_main, _cable), await Stock(_main, _switch), await Stock(_main, _switch, StockCondition.Reserved)));
            var voucher = await Get(id);
            Assert.Equal((5m, 0m), (voucher.Items.Single(i => i.LotId == _cable.Id).InTransit, voucher.Items.Single(i => i.LotId == _switch.Id).InTransit));
            var pending = await As(_approver, (c, a, _) => new GetMyPendingTransfersQueryHandler(c, a)
                .Handle(new GetMyPendingTransfersQuery { Type = DocumentType.StockIssue }, default));
            Assert.Equal(id, pending.Single().Id);

            // The Passive lines can be received now; the Active lines cannot.
            await Assert.ThrowsAsync<BadRequestException>(() => Receive(_site, id, Full));
            await Receive(_site, id, i => i.LotId == _cable.Id ? Full(i) : new ReceiptItemInput());
            Assert.Equal((5m, TransferStatus.PartiallyReceived), (await Stock(_mirpur, _cable), (await Get(id)).Status));

            await Assert.ThrowsAsync<ForbiddenAccessException>(() => DecideLines(_site, id, true));   // not the approver
            await Assert.ThrowsAsync<ForbiddenAccessException>(() => DecideLines(_keeper, id, true)); // prepared it
            Assert.Equal(TransferStatus.PartiallyReceived, await DecideLines(_approver, id, true));
            Assert.Equal((0m, 8m), (await Stock(_main, _switch, StockCondition.Reserved), await Stock(_main, _switch)));
            await Assert.ThrowsAsync<BadRequestException>(() => DecideLines(_approver, id, true)); // nothing waits now

            await Receive(_site, id, i => i.LotId == _switch.Id ? Full(i) : new ReceiptItemInput());
            Assert.Equal((2m, TransferStatus.Received), (await Stock(_mirpur, _switch), (await Get(id)).Status));
            await AssertLedgerMatchesBalances();
        }

        [PostgresFact]
        public async Task RejectedActiveLines_GoBackToStock_AndReservedStockIsNotGivenTwice()
        {
            var id = await Issue(Line(_switch, 7));
            await Dispatch(_keeper, id);
            Assert.Equal(TransferStatus.Dispatched, (await Get(id)).Status);
            var incoming = await As(_site, (_, a, _) => new GetIncomingTransfersQueryHandler(a).Handle(new GetIncomingTransfersQuery(), default));
            Assert.Empty(incoming.Items); // all of it waits, nothing to receive yet

            await Assert.ThrowsAsync<BadRequestException>(() => Issue(Line(_switch, 4))); // only 3 are free
            var other = await Issue(Line(_switch, 3));

            await Assert.ThrowsAsync<BadRequestException>(() => As(_approver, (c, a, u) => new DecideIssueLinesCommandHandler(c, a,
                new StockPostingService(c, u), new PermissionService(c, new MemoryCache(new MemoryCacheOptions())))
                .Handle(new DecideIssueLinesCommand { Id = id, Version = 1, Approve = false }, default))); // reject needs remarks
            Assert.Equal(TransferStatus.Received, await DecideLines(_approver, id, false));
            Assert.Equal((10m, 0m), (await Stock(_main, _switch), await Stock(_main, _switch, StockCondition.Reserved)));
            Assert.Equal(LineApproval.Rejected, (await Get(id)).Items.Single().Approval);
            await Dispatch(_keeper, other);
            await AssertLedgerMatchesBalances();
        }

                [PostgresFact]
        public async Task CategoryChangedAfterDraft_IsCheckedAtDispatch()
        {
            var id = await Issue(Line(_cable, 1));
            _context.Categories.Single(c => c.Code == "PASSIVE").RequiresDistributionApproval = true;
            await _context.SaveChangesAsync();
            await Assert.ThrowsAsync<BadRequestException>(() => Dispatch(_keeper, id)); // now it needs an approver
        }

        [PostgresFact]
        public async Task Shortage_IsRecorded_AndResolvedInParts()
        {
            var id = await Issue(Line(_cable, 12));
            await Dispatch(_keeper, id);
            await Receive(_site, id, _ => new ReceiptItemInput { GoodQuantity = 10, ShortQuantity = 2, Remarks = "10 peyechi, 12 hobar kotha" });
            Assert.Equal((88m, 10m, TransferStatus.Received), (await Stock(_main, _cable), await Stock(_mirpur, _cable), (await Get(id)).Status));

            var line = await _context.ReceiptItems.AsNoTracking().SingleAsync();
            ResolveShortageCommand Resolve(ShortageAction action, decimal quantity) =>
                new() { ReceiptItemId = line.Id, Action = action, Quantity = quantity, Remarks = "r" };
            await Assert.ThrowsAsync<ForbiddenAccessException>(() => ResolveShort(_endUser, Resolve(ShortageAction.WrittenOff, 1)));
            await Assert.ThrowsAsync<BadRequestException>(() => ResolveShort(_keeper, Resolve(ShortageAction.WrittenOff, 3)));
            await ResolveShort(_keeper, Resolve(ShortageAction.ReturnedToSender, 1));
            await ResolveShort(_keeper, Resolve(ShortageAction.DeliveredLater, 0.5m));
            await ResolveShort(_keeper, Resolve(ShortageAction.WrittenOff, 0.5m));
            await Assert.ThrowsAsync<BadRequestException>(() => ResolveShort(_keeper, Resolve(ShortageAction.WrittenOff, 1)));
            Assert.Equal((89m, 10.5m), (await Stock(_main, _cable), await Stock(_mirpur, _cable)));
            await AssertLedgerMatchesBalances();
        }

        [PostgresFact]
        public async Task ParallelShortageResolution_SettlesOnce()
        {
            var id = await Issue(Line(_cable, 12));
            await Dispatch(_keeper, id);
            await Receive(_site, id, _ => new ReceiptItemInput { GoodQuantity = 10, ShortQuantity = 2, Remarks = "r" });
            var line = await _context.ReceiptItems.AsNoTracking().SingleAsync();
            var results = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => Task.Run(() => Succeeds(() => ResolveShort(_keeper,
                new ResolveShortageCommand { ReceiptItemId = line.Id, Action = ShortageAction.ReturnedToSender, Quantity = 2, Remarks = "r" })))));
            Assert.Equal(1, results.Count(ok => ok));
            Assert.Equal(90, await Stock(_main, _cable));
        }

        [PostgresFact]
        public async Task Damaged_GoesToSeparateStock_AndCannotBeGivenOut()
        {
            var id = await Issue(Line(_cable, 10));
            await Dispatch(_keeper, id);
            await Receive(_site, id, _ => new ReceiptItemInput { GoodQuantity = 6, DamagedQuantity = 4, Remarks = "broken" });
            Assert.Equal((6m, 4m), (await Stock(_mirpur, _cable), await Stock(_mirpur, _cable, StockCondition.Damaged)));
            await Assert.ThrowsAsync<BadRequestException>(() => Distribute(_site, _mirpur, _endUser, null, Line(_cable, 7)));

            ResolveDamageCommand Resolve(DamageAction action, decimal quantity) =>
                new() { StoreId = _mirpur.Id, LotId = _cable.Id, Action = action, Quantity = quantity, Remarks = "r" };
            await Assert.ThrowsAsync<ForbiddenAccessException>(() => ResolveDamage(_otherSite, Resolve(DamageAction.Repaired, 1)));
            await Assert.ThrowsAsync<BadRequestException>(() => ResolveDamage(_site, Resolve(DamageAction.Repaired, 5)));
            await ResolveDamage(_site, Resolve(DamageAction.Repaired, 1));
            await ResolveDamage(_site, Resolve(DamageAction.WrittenOff, 2));
            Assert.Equal((7m, 1m), (await Stock(_mirpur, _cable), await Stock(_mirpur, _cable, StockCondition.Damaged)));
            var list = await As(_otherSite, (c, a, _) => new GetDamagedStockQueryHandler(c, a).Handle(new GetDamagedStockQuery(), default));
            Assert.Empty(list.Items);
            await AssertLedgerMatchesBalances();
        }

        [PostgresFact]
        public async Task PartialReceipts_AddUp_AndNeverExceed()
        {
            var id = await Issue(Line(_cable, 12));
            await Dispatch(_keeper, id);
            await Receive(_site, id, _ => new ReceiptItemInput { GoodQuantity = 5 });
            Assert.Equal((TransferStatus.PartiallyReceived, 7m), ((await Get(id)).Status, (await Get(id)).Items.Single().InTransit));
            await Assert.ThrowsAsync<BadRequestException>(() => Receive(_site, id, _ => new ReceiptItemInput { GoodQuantity = 8 }));
            await Receive(_site, id, _ => new ReceiptItemInput { GoodQuantity = 7 });
            await Assert.ThrowsAsync<BadRequestException>(() => Receive(_site, id, _ => new ReceiptItemInput { GoodQuantity = 1 }));
            Assert.Equal(12, await Stock(_mirpur, _cable));
        }

        [PostgresFact]
        public async Task ParallelReceiveAndDispatch_HappenOnce()
        {
            var id = await Issue(Line(_cable, 12));
            var dispatch = await Cmd<DispatchTransferCommand>(id);
            var sent = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => Task.Run(() => Succeeds(() => Dispatch(_keeper, dispatch)))));
            Assert.Equal((1, 88m), (sent.Count(ok => ok), await Stock(_main, _cable)));

            var transfer = await Get(id);
            var received = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => Task.Run(() => Succeeds(() => Receive(_site, transfer, Full)))));
            Assert.Equal((1, 12m), (received.Count(ok => ok), await Stock(_mirpur, _cable)));
        }

        [PostgresFact]
        public async Task TwoVouchers_CannotUseTheSameStock()
        {
            var first = await Issue(Line(_cable, 80));
            var second = await Issue(Line(_cable, 80));
            await Dispatch(_keeper, first);
            await Assert.ThrowsAsync<BadRequestException>(() => Dispatch(_keeper, second));
            Assert.Equal((20m, TransferStatus.Draft), (await Stock(_main, _cable), (await Get(second)).Status));
        }

        [PostgresFact]
        public async Task OnlyTheRightReceiver_CanConfirm()
        {
            var id = await Issue(Line(_cable, 1));
            await Dispatch(_keeper, id);
            await Assert.ThrowsAsync<NotFoundException>(() => Receive(_otherSite, id, Full));
            await Assert.ThrowsAsync<NotFoundException>(() => Receive(_endUser, id, Full));
            await Assert.ThrowsAsync<ForbiddenAccessException>(() => Receive(_keeper, id, Full));
            var incoming = await As(_otherSite, (_, a, _) => new GetIncomingTransfersQueryHandler(a).Handle(new GetIncomingTransfersQuery(), default));
            Assert.Empty(incoming.Items);
            await Receive(_site2, id, Full);
        }

        [PostgresFact]
        public async Task Distribution_ToUser_ReducesSubStore_AndKeepsNoReceiverStock()
        {
            await DeliverToMirpur(_cable, 20);
            await Assert.ThrowsAsync<ForbiddenAccessException>(() => Distribute(_otherSite, _mirpur, _endUser, null, Line(_cable, 1)));
            var id = await Distribute(_site, _mirpur, _endUser, null, Line(_cable, 8));
            await Dispatch(_site, id);
            Assert.Equal(12, await Stock(_mirpur, _cable));
            await Assert.ThrowsAsync<NotFoundException>(() => Receive(_colleague, id, Full));
            await Receive(_endUser, id, _ => new ReceiptItemInput { GoodQuantity = 5, DamagedQuantity = 1, ShortQuantity = 2, Remarks = "r" });

            Assert.Equal((12m, 1m), (await Stock(_mirpur, _cable), await Stock(_mirpur, _cable, StockCondition.Damaged)));
            var line = await _context.ReceiptItems.AsNoTracking().SingleAsync(r => r.ShortQuantity > 0);
            await Assert.ThrowsAsync<ForbiddenAccessException>(() => ResolveShort(_otherSite,
                new ResolveShortageCommand { ReceiptItemId = line.Id, Action = ShortageAction.WrittenOff, Quantity = 1, Remarks = "r" }));
            await ResolveShort(_site, new ResolveShortageCommand { ReceiptItemId = line.Id, Action = ShortageAction.DeliveredLater, Quantity = 1, Remarks = "r" });
            await ResolveShort(_site, new ResolveShortageCommand { ReceiptItemId = line.Id, Action = ShortageAction.ReturnedToSender, Quantity = 1, Remarks = "r" });
            Assert.Equal(13, await Stock(_mirpur, _cable));
            await AssertLedgerMatchesBalances();
        }

        [PostgresFact]
        public async Task Distribution_ToDepartment_NeedsNoApproval_EvenForActiveItems()
        {
            await DeliverToMirpur(_switch, 4);
            var id = await Distribute(_site, _mirpur, null, _hr, Line(_switch, 3));
            await Assert.ThrowsAsync<BadRequestException>(() => Submit(_site, id));
            await Dispatch(_site, id);
            await Assert.ThrowsAsync<NotFoundException>(() => Receive(_endUser, id, Full));
            await Receive(_colleague, id, Full);
            Assert.Equal(1, await Stock(_mirpur, _switch));

            var other = await As(_otherSite, (_, a, _) => new GetTransfersQueryHandler(a)
                .Handle(new GetTransfersQuery { Type = DocumentType.Distribution }, default));
            Assert.Empty(other.Items);
        }

        [PostgresFact]
        public async Task Serials_FollowEveryStep()
        {
            async Task<string> Where(string serial)
            {
                var s = await _context.ItemSerials.AsNoTracking().Include(x => x.Store).SingleAsync(x => x.SerialNo == serial);
                return $"{s.Store?.Code ?? "-"}/{s.Condition}";
            }

            await Assert.ThrowsAsync<BadRequestException>(() => Issue(Line(_router, 2, "R1")));
            await Assert.ThrowsAsync<BadRequestException>(() => Issue(Line(_router, 1, "NOPE")));
            var id = await Issue(Line(_router, 4, "r1", "R2", "R3", "R4"));
            await Dispatch(_keeper, id);
            Assert.Equal("-/Good", await Where("R1"));
            await Assert.ThrowsAsync<BadRequestException>(() => Receive(_site, id, _ => new ReceiptItemInput { GoodQuantity = 1, GoodSerials = ["X"] }));
            await Receive(_site, id, _ => new ReceiptItemInput
            {
                GoodQuantity = 2, GoodSerials = ["R1", "R2"], DamagedQuantity = 1, DamagedSerials = ["R3"],
                ShortQuantity = 1, ShortSerials = ["R4"], Remarks = "r"
            });
            Assert.Equal(("MIRPUR/Good", "MIRPUR/Damaged", "-/Good"), (await Where("R1"), await Where("R3"), await Where("R4")));

            var line = await _context.ReceiptItems.AsNoTracking().SingleAsync();
            await Assert.ThrowsAsync<BadRequestException>(() => ResolveShort(_keeper, new ResolveShortageCommand
            { ReceiptItemId = line.Id, Action = ShortageAction.ReturnedToSender, Quantity = 1, SerialNumbers = ["R1"], Remarks = "r" }));
            await ResolveShort(_keeper, new ResolveShortageCommand
            { ReceiptItemId = line.Id, Action = ShortageAction.ReturnedToSender, Quantity = 1, SerialNumbers = ["R4"], Remarks = "r" });
            await ResolveDamage(_site, new ResolveDamageCommand
            { StoreId = _mirpur.Id, LotId = _router.Id, Action = DamageAction.Repaired, Quantity = 1, SerialNumbers = ["R3"], Remarks = "r" });
            Assert.Equal(("MIRPUR/Good", "MAIN/Good"), (await Where("R3"), await Where("R4")));

            var give = await Distribute(_site, _mirpur, _endUser, null, Line(_router, 1, "R1"));
            await Dispatch(_site, give);
            await Receive(_endUser, give, Full);
            Assert.Equal("-/Good", await Where("R1"));
            await AssertLedgerMatchesBalances();
        }

        [PostgresFact]
        public async Task Editing_ReplacesLines_AndStaleVersionIsRefused()
        {
            var id = await Issue(Line(_cable, 5), Line(_switch, 1));
            var version = (await Get(id)).Version;
            SaveTransferCommand Edit(int v) => new()
            {
                Type = DocumentType.StockIssue, Id = id, Version = v, ToStoreId = _savar.Id, Items = [Line(_cable, 7)]
            };
            await Save(_keeper, Edit(version));
            Assert.Equal((7m, _savar.Id), ((await Get(id)).Items.Single().Quantity, (await Get(id)).ToStoreId));
            await Assert.ThrowsAsync<BadRequestException>(() => Save(_keeper, Edit(version)));

            var cancel = await Cmd<CancelTransferCommand>(id);
            await As(_keeper, (c, a, _) => new CancelTransferCommandHandler(c, a).Handle(cancel, default));
            await Assert.ThrowsAsync<BadRequestException>(() => Dispatch(_keeper, id));
        }

        [PostgresFact]
        public async Task AvailableLots_FollowStoreAccess()
        {
            await DeliverToMirpur(_router, 1, "R1");
            Task<List<AvailableLotDto>> Lots(User user, DocumentType type, long? store = null) => As(user, (c, a, _) =>
                new GetAvailableLotsQueryHandler(c, a).Handle(new GetAvailableLotsQuery { Type = type, FromStoreId = store }, default));

            var main = await Lots(_keeper, DocumentType.StockIssue);
            Assert.Equal(["R2", "R3", "R4"], main.Single(l => l.LotId == _router.Id).Serials);
            Assert.True(main.Single(l => l.LotId == _switch.Id).RequiresApproval);
            Assert.Equal("R1", (await Lots(_site, DocumentType.Distribution, _mirpur.Id)).Single().Serials.Single());
            await Assert.ThrowsAsync<ForbiddenAccessException>(() => Lots(_otherSite, DocumentType.Distribution, _mirpur.Id));
            await Assert.ThrowsAsync<ForbiddenAccessException>(() => Lots(_site, DocumentType.StockIssue));
            await Assert.ThrowsAsync<BadRequestException>(() => Lots(_site, DocumentType.Distribution, _main.Id));
        }

        [PostgresFact]
        public async Task MonthlyReport_AddsUp()
        {
            var role = NewRole("Reporter", ["REPORTS.VIEW", "MAIN_STORE.VIEW"]);
            var reporter = NewUser("reporter", role);
            await _context.SaveChangesAsync();
            await DeliverToMirpur(_cable, 12);
            var today = LocalTime.Today;
            Task<MonthlyStockReportDto> Report(User user, DateOnly month) => As(user, (c, a, _) => new GetMonthlyStockReportQueryHandler(c, a)
                .Handle(new GetMonthlyStockReportQuery { Year = month.Year, Month = month.Month }, default));

            var row = (await Report(reporter, today)).Rows.Single(r => r.Sku == "CABLE");
            // The stock of these tests is opening stock, which is previous stock and not a purchase.
            Assert.Equal((100m, 0m, 12m, 12m, 88m, 880m),
                (row.Previous, row.Purchased, row.Issued[_mirpur.Id], row.IssuedTotal, row.Closing, row.ClosingValue));
            row = (await Report(reporter, today.AddMonths(1))).Rows.Single(r => r.Sku == "CABLE");
            Assert.Equal((88m, 0m, 88m), (row.Previous, row.IssuedTotal, row.Closing));
            await Assert.ThrowsAsync<ForbiddenAccessException>(() => Report(_site, today));
        }

        [PostgresFact]
        public async Task Voucher_ShowsSenderReceiverAndDelivery()
        {
            var id = await DeliverToMirpur(_cable, 12);
            var dto = await As(_keeper, (c, a, _) => new GetTransferQueryHandler(c, a)
                .Handle(new GetTransferQuery { Type = DocumentType.StockIssue, Id = id }, default));
            Assert.Equal(("Main Store", "Mirpur", "keeper"), (dto.FromStoreName, dto.ToStoreName, dto.DispatchedByName));
            Assert.Equal((12m, 0m, "site"), (dto.Items.Single().GoodQuantity, dto.Items.Single().InTransit, dto.Receipts.Single().ReceivedByName));
            Assert.StartsWith("ISS-", dto.VoucherNo);
            var asReceiver = await As(_site, (c, a, _) => new GetTransferQueryHandler(c, a)
                .Handle(new GetTransferQuery { Id = id, AsReceiver = true }, default));
            Assert.Equal(id, asReceiver.Id);
            await Assert.ThrowsAsync<ForbiddenAccessException>(() => As(_site, (c, a, _) => new GetTransferQueryHandler(c, a)
                .Handle(new GetTransferQuery { Type = DocumentType.StockIssue, Id = id }, default)));
            var shortages = await As(_keeper, (c, a, _) => new GetShortagesQueryHandler(c, a).Handle(new GetShortagesQuery(), default));
            Assert.Empty(shortages.Items);
        }

        // ============= STOCK RETURNS =============
        private Task<long> TakeBack(User user, Store into, ReturnSource source, long? from, params ReturnLineInput[] lines) =>
            As(user, (c, a, u) => new CreateStockReturnCommandHandler(c, a, new StockPostingService(c, u), new DocumentNumberService(c))
                .Handle(new CreateStockReturnCommand
                {
                    StoreId = into.Id, Source = source, Remarks = "Came back",
                    SourceStoreId = source == ReturnSource.SubStore ? from : null,
                    SourceUserId = source == ReturnSource.User ? from : null,
                    SourceDepartmentId = source == ReturnSource.Department ? from : null,
                    SourceName = source == ReturnSource.External ? "Client office" : null,
                    Items = [.. lines]
                }, default));

        private static ReturnLineInput Back(StockLot lot, decimal quantity, StockCondition condition = StockCondition.Good, params string[] serials) =>
            new() { LotId = lot.Id, Quantity = quantity, Condition = condition, SerialNumbers = [.. serials] };

        private async Task<ItemSerial> Serial(string no) => await _context.ItemSerials.AsNoTracking().SingleAsync(s => s.SerialNo == no);

        private Task<IMS.Application.Common.Models.PaginatedList<StockReturnListDto>> ReturnsSeenBy(User user) =>
            As(user, (c, a, _) => new GetStockReturnsQueryHandler(c, a, new PermissionService(c, new MemoryCache(new MemoryCacheOptions())))
                .Handle(new GetStockReturnsQuery(), default));

        [PostgresFact]
        public async Task MainStore_TakesBackFromSubStore_GoodAndDamaged_InOneStep()
        {
            await DeliverToMirpur(_cable, 30);
            await DeliverToMirpur(_router, 2, "R1", "R2");

            var id = await TakeBack(_keeper, _main, ReturnSource.SubStore, _mirpur.Id,
                Back(_cable, 10), Back(_cable, 5, StockCondition.Damaged), Back(_router, 1, StockCondition.Good, "R1"));

            Assert.Equal(15, await Stock(_mirpur, _cable));
            Assert.Equal(80, await Stock(_main, _cable)); // 100 - 30 + 10 good
            Assert.Equal(5, await Stock(_main, _cable, StockCondition.Damaged));
            Assert.Equal((long?)_main.Id, (await Serial("R1")).StoreId);
            Assert.Equal((long?)_mirpur.Id, (await Serial("R2")).StoreId);
            var ledger = await _context.StockLedger.AsNoTracking().Where(e => e.DocumentNo.StartsWith("RET-")).ToListAsync();
            Assert.Equal(3, ledger.Count(e => e.MovementType == StockMovementType.ReturnOut && e.StoreId == _mirpur.Id));
            Assert.Equal(3, ledger.Count(e => e.MovementType == StockMovementType.ReturnIn && e.StoreId == _main.Id));

            // Not more than the sub-store holds, and not a piece it does not hold.
            Assert.False(await Succeeds(() => TakeBack(_keeper, _main, ReturnSource.SubStore, _mirpur.Id, Back(_cable, 16))));
            Assert.False(await Succeeds(() => TakeBack(_keeper, _main, ReturnSource.SubStore, _mirpur.Id, Back(_router, 1, StockCondition.Good, "R3"))));
            Assert.Equal(15, await Stock(_mirpur, _cable));

            // Into the Main Store: open to everyone with the permission.
            var seen = await ReturnsSeenBy(_otherSite);
            Assert.Equal(id, Assert.Single(seen.Items).Id);
            Assert.Equal("Mirpur", seen.Items[0].SourceText);
            await AssertLedgerMatchesBalances();
        }

        [PostgresFact]
        public async Task SubStore_TakesBackFromUser_Department_AndOutside()
        {
            await DeliverToMirpur(_router, 2, "R1", "R2");
            var given = await Distribute(_site, _mirpur, _endUser, null, Line(_router, 1, "R2"));
            await Dispatch(_site, given);
            Assert.Null((await Serial("R2")).StoreId);

            await TakeBack(_site, _mirpur, ReturnSource.User, _endUser.Id, Back(_router, 2, StockCondition.Damaged, "R2", "NEW-9"));
            Assert.Equal(2, await Stock(_mirpur, _router, StockCondition.Damaged));
            Assert.Equal(StockCondition.Damaged, (await Serial("R2")).Condition);
            Assert.Equal((long?)_mirpur.Id, (await Serial("NEW-9")).StoreId);
            // A piece still in a store cannot come back from a person.
            Assert.False(await Succeeds(() => TakeBack(_site, _mirpur, ReturnSource.User, _endUser.Id, Back(_router, 1, StockCondition.Good, "R3"))));

            await TakeBack(_site, _mirpur, ReturnSource.Department, _hr.Id, Back(_cable, 4));
            Assert.Equal(4, await Stock(_mirpur, _cable));

            var external = await TakeBack(_site, _mirpur, ReturnSource.External, null,
                new ReturnLineInput { ItemId = _cable.ItemId, UnitCost = 7.5m, Quantity = 12 });
            var line = await _context.StockReturnItems.AsNoTracking().Include(i => i.Lot).SingleAsync(i => i.ReturnId == external);
            Assert.Equal((StockLotSource.Returned, 7.5m), (line.Lot.Source, line.Lot.UnitCost));
            Assert.Equal(12, await Stock(_mirpur, line.Lot));

            // Who may take what in.
            Assert.False(await Succeeds(() => TakeBack(_keeper, _main, ReturnSource.External, null, new ReturnLineInput { ItemId = _cable.ItemId, UnitCost = 1, Quantity = 1 })));
            Assert.False(await Succeeds(() => TakeBack(_site, _mirpur, ReturnSource.SubStore, _savar.Id, Back(_cable, 1))));
            await Assert.ThrowsAsync<ForbiddenAccessException>(() => TakeBack(_site, _main, ReturnSource.SubStore, _savar.Id, Back(_cable, 1)));
            await Assert.ThrowsAsync<ForbiddenAccessException>(() => TakeBack(_otherSite, _mirpur, ReturnSource.User, _endUser.Id, Back(_cable, 1)));
            Assert.Empty((await ReturnsSeenBy(_otherSite)).Items); // Savar does not see what came into Mirpur
            Assert.Equal(3, (await ReturnsSeenBy(_site)).TotalCount);
            await AssertLedgerMatchesBalances();
        }
    }
}
