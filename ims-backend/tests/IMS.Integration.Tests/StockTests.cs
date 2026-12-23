using IMS.Application.Common.Exceptions;
using IMS.Application.Common.Interfaces;
using IMS.Application.Features.Approvals;
using IMS.Application.Features.Imports;
using IMS.Application.Features.Inventory;
using IMS.Application.Features.Purchasing.PurchaseApprovals.Commands;
using IMS.Application.Features.Purchasing.Purchases.Commands;
using IMS.Application.Features.Purchasing.Purchases.Queries;
using IMS.Domain.Entities.Approvals;
using IMS.Domain.Entities.Catalog;
using IMS.Domain.Entities.Identity;
using IMS.Domain.Entities.Inventory;
using IMS.Domain.Entities.Purchasing;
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
    /// <summary>
    /// Needs a real PostgreSQL. Set IMS_TEST_DB to a connection string without a database name for a server where
    /// databases may be created; each test creates and drops its own. Without it the tests are skipped.
    /// </summary>
    public sealed class PostgresFactAttribute : FactAttribute
    {
        public PostgresFactAttribute()
        {
            if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable("IMS_TEST_DB")))
                Skip = "IMS_TEST_DB is not set.";
        }
    }

    public class StockTests : IAsyncLifetime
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

        private readonly TestUser _user = new();
        private ApplicationDbContext _context = null!;
        private Item _cable = null!, _router = null!;
        private long _mainId, _adminId;

        private ApplicationDbContext NewContext() => new(new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseNpgsql(_connection).AddInterceptors(new AuditableEntityInterceptor(_user)).Options);

        private StockPostingService Posting(ApplicationDbContext context) => new(context, _user);

        public async Task InitializeAsync()
        {
            _context = NewContext();
            var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["SeedAdmin:Username"] = "admin", ["SeedAdmin:Password"] = "admin-password"
            }).Build();
            var initialiser = new ApplicationDbContextInitialiser(_context, configuration, NullLogger<ApplicationDbContextInitialiser>.Instance);
            await initialiser.MigrateDatabaseAsync();
            await initialiser.SeedAsync();
            _mainId = _context.Stores.Single().Id;
            _adminId = _context.Users.Single().Id;
            _user.UserId = _adminId;

            var category = _context.Categories.First();
            _cable = new Item { Sku = "CABLE", Name = "Cable", Category = category, BaseUnit = _context.Units.Single(u => u.Code == "MTR") };
            _router = new Item { Sku = "ROUTER", Name = "Router", Category = category, BaseUnit = _context.Units.Single(u => u.Code == "PCS"), TrackingMode = TrackingMode.Serial };
            _context.Items.AddRange(_cable, _router);
            await _context.SaveChangesAsync();
        }

        public async Task DisposeAsync()
        {
            await _context.Database.EnsureDeletedAsync();
            await _context.DisposeAsync();
            NpgsqlConnection.ClearAllPools();
        }

        private async Task<StockLot> NewLot(string no, decimal quantity, decimal cost = 1)
        {
            var lot = new StockLot { LotNo = no, ItemId = _cable.Id, Source = StockLotSource.Purchase, ReceivedDate = new DateOnly(2026, 1, 1), UnitCost = cost };
            _context.StockLots.Add(lot);
            await _context.SaveChangesAsync();
            if (quantity > 0) await Post(_context, Move(lot, quantity, lot.Id));
            return lot;
        }

        private StockMovement Move(StockLot lot, decimal quantity, long line, StockMovementType type = StockMovementType.PurchaseIn) =>
            new(_mainId, lot.Id, StockCondition.Good, type, quantity, line, "DOC");

        private Task<int> Post(ApplicationDbContext context, params StockMovement[] movements) =>
            context.ExecuteInTransactionAsync(async () =>
            {
                await Posting(context).PostAsync(movements, default);
                return movements.Length;
            }, default);

        private Task<decimal> Balance(StockLot lot) => _context.StockBalances.AsNoTracking()
            .Where(b => b.LotId == lot.Id).SumAsync(b => b.Quantity);

        private static async Task<bool> Succeeds(Func<Task> action)
        {
            try { await action(); return true; }
            catch (Exception ex) when (ex is BadRequestException or DbUpdateException) { return false; }
        }

        [PostgresFact]
        public async Task ParallelOut_NeverGoesNegative()
        {
            var lot = await NewLot("L1", 10);
            var results = await Task.WhenAll(Enumerable.Range(1, 12).Select(n => Task.Run(async () =>
            {
                await using var context = NewContext();
                return await Succeeds(() => Post(context, Move(lot, -3, 1000 + n)));
            })));

            Assert.Equal(3, results.Count(ok => ok));
            Assert.Equal(1, await Balance(lot));
            Assert.Equal(1, await _context.StockLedger.Where(e => e.LotId == lot.Id).SumAsync(e => e.Quantity));
        }

        [PostgresFact]
        public async Task ParallelPostings_InOppositeOrder_DoNotDeadlock()
        {
            var a = await NewLot("A", 1000);
            var b = await NewLot("B", 1000);
            await Task.WhenAll(Enumerable.Range(1, 20).Select(n => Task.Run(async () =>
            {
                await using var context = NewContext();
                StockMovement[] moves = [Move(a, -1, 2000 + n), Move(b, -1, 2000 + n)];
                await Post(context, n % 2 == 0 ? moves : [.. moves.Reverse()]);
            })));
            Assert.Equal((980m, 980m), (await Balance(a), await Balance(b)));
        }

        [PostgresFact]
        public async Task FailedPosting_ChangesNothing()
        {
            var full = await NewLot("FULL", 10);
            var empty = await NewLot("EMPTY", 0);
            await using var context = NewContext();
            await Assert.ThrowsAsync<BadRequestException>(() => Post(context, Move(full, -5, 1), Move(empty, -1, 2)));
            Assert.Equal(10, await Balance(full));
            Assert.Equal(1, await _context.StockLedger.CountAsync());
        }

        [PostgresFact]
        public async Task SameLine_PostsOnce()
        {
            var lot = await NewLot("L", 10);
            await using var context = NewContext();
            Assert.False(await Succeeds(() => Post(context, Move(lot, 10, lot.Id))));
            Assert.Equal(10, await Balance(lot));
        }

        [PostgresFact]
        public async Task Posting_NeedsTransaction() =>
            await Assert.ThrowsAsync<InvalidOperationException>(async () =>
                await Posting(_context).PostAsync([Move(await NewLot("L", 0), 1, 1)], default));

        [PostgresFact]
        public async Task Ledger_CannotBeChanged()
        {
            await NewLot("L", 10);
            foreach (var sql in new[] { "UPDATE stock_ledger SET \"Quantity\" = 1", "DELETE FROM stock_ledger", "TRUNCATE stock_ledger" })
                await Assert.ThrowsAsync<PostgresException>(() => _context.Database.ExecuteSqlRawAsync(sql));
        }

        // ============= PURCHASE APPROVAL =============
        private async Task<(long Id, User Approver)> SubmittedPurchase(params PurchaseItemInput[] lines)
        {
            var role = new Role { Name = $"Approver {Guid.NewGuid():N}" };
            var approver = new User { Username = $"u{Guid.NewGuid():N}", PasswordHash = "x" };
            approver.UserRoles.Add(new UserRole { Role = role });
            var supplier = new Supplier { Name = $"S{Guid.NewGuid():N}" };
            _context.AddRange(approver, supplier);
            await _context.SaveChangesAsync();
            _context.ApprovalSteps.RemoveRange(_context.ApprovalSteps);
            _context.ApprovalSteps.Add(new ApprovalStep { DocumentType = DocumentType.Purchase, StepNumber = 1, RoleId = role.Id });
            await _context.SaveChangesAsync();

            _user.UserId = _adminId;
            var id = await new SavePurchaseCommandHandler(_context, new DocumentNumberService(_context), _user)
                .Handle(new SavePurchaseCommand { SupplierId = supplier.Id, PurchaseDate = new DateOnly(2026, 3, 1), Items = [.. lines] }, default);
            await new SubmitPurchaseCommandHandler(_context, _user, new ApprovalService(_context, _user))
                .Handle(new SubmitPurchaseCommand { Id = id }, default);
            return (id, approver);
        }

        private async Task Approve(ApplicationDbContext context, long id)
        {
            var version = await context.Purchases.Where(p => p.Id == id).Select(p => p.Version).SingleAsync();
            await new DecidePurchaseCommandHandler(context, new ApprovalService(context, _user), new PurchaseStockPoster(context, Posting(context)))
                .Handle(new DecidePurchaseCommand { Id = id, Version = version, Action = ApprovalAction.Approved }, default);
        }

        private PurchaseItemInput Cable(decimal quantity, decimal price) =>
            new() { ItemId = _cable.Id, UnitId = _cable.BaseUnitId, Quantity = quantity, UnitPrice = price };

        private PurchaseItemInput Router(params string[] serials) => new()
        {
            ItemId = _router.Id, UnitId = _router.BaseUnitId, Quantity = serials.Length, UnitPrice = 5, SerialNumbers = [.. serials]
        };

        [PostgresFact]
        public async Task ParallelApprovals_AddStockOnce()
        {
            var (id, approver) = await SubmittedPurchase(Cable(10, 100), Cable(5, 104));
            _user.UserId = approver.Id;
            var results = await Task.WhenAll(Enumerable.Range(1, 6).Select(_ => Task.Run(async () =>
            {
                await using var context = NewContext();
                return await Succeeds(() => Approve(context, id));
            })));

            Assert.Equal(1, results.Count(ok => ok));
            var lots = await _context.StockBalances.AsNoTracking().Include(b => b.Lot).OrderBy(b => b.Lot.UnitCost).ToListAsync();
            Assert.Equal([(10m, 100m), (5m, 104m)], lots.Select(b => (b.Quantity, b.Lot.UnitCost)));
            Assert.Equal(1520, lots.Sum(b => b.Quantity * b.Lot.UnitCost));

            // The ledger says where the stock came from.
            var supplier = await _context.Purchases.Where(p => p.Id == id).Select(p => p.Supplier!.Name).SingleAsync();
            _user.UserId = _adminId;
            var ledger = await new GetStockLedgerQueryHandler(_context, Access)
                .Handle(new GetStockLedgerQuery { StoreId = _mainId, MovementType = StockMovementType.PurchaseIn }, default);
            Assert.Equal(2, ledger.Items.Count);
            Assert.All(ledger.Items, e => Assert.Equal(supplier, e.Party));
        }

        [PostgresFact]
        public async Task Purchase_WithoutHeaderSupplier_TakesEachLinesSupplier()
        {
            var a = new Supplier { Name = $"A{Guid.NewGuid():N}" };
            var b = new Supplier { Name = $"B{Guid.NewGuid():N}" };
            _context.AddRange(a, b);
            await _context.SaveChangesAsync();
            _user.UserId = _adminId;
            var lineA = Cable(2, 10); lineA.SupplierId = a.Id;
            var lineB = Cable(3, 11); lineB.SupplierId = b.Id;
            var id = await new SavePurchaseCommandHandler(_context, new DocumentNumberService(_context), _user)
                .Handle(new SavePurchaseCommand { PurchaseDate = new DateOnly(2026, 3, 1), Items = [lineA, lineB] }, default);

            var purchase = await new GetPurchaseByIdQueryHandler(_context, _user).Handle(new GetPurchaseByIdQuery { Id = id }, default);
            Assert.Null(purchase.SupplierId);
            Assert.Equal("Several suppliers", purchase.SupplierName);
            Assert.Equal([a.Name, b.Name], purchase.Items.Select(i => i.SupplierName));

            // A line without a supplier needs the purchase's.
            var missing = new SavePurchaseCommandValidator().Validate(new SavePurchaseCommand { PurchaseDate = new DateOnly(2026, 3, 1), Items = [lineA, Cable(1, 1)] });
            Assert.Contains(missing.Errors, e => e.ErrorMessage.Contains("supplier on every line"));
        }

        [PostgresFact]
        public async Task RepeatedSerial_LeavesPurchaseUnapproved()
        {
            var (first, approver) = await SubmittedPurchase(Router("A1", "A2"));
            _user.UserId = approver.Id;
            await Approve(_context, first);
            Assert.Equal(2, await _context.ItemSerials.CountAsync(s => s.StoreId == _mainId));

            var (second, approver2) = await SubmittedPurchase(Cable(1, 1), Router("A2"));
            _user.UserId = approver2.Id;
            await using var context = NewContext();
            await Assert.ThrowsAsync<BadRequestException>(() => Approve(context, second));
            Assert.Equal(PurchaseStatus.Submitted, (await _context.Purchases.AsNoTracking().SingleAsync(p => p.Id == second)).Status);
            Assert.Equal(1, await _context.StockLedger.CountAsync());
        }

        // ============= OPENING STOCK AND QUERIES =============
        private async Task ImportSheet()
        {
            var lines = await File.ReadAllLinesAsync(Path.Combine(AppContext.BaseDirectory, "stock-2026-02.csv"));
            await new ItemCsvImporter(_context).ImportAsync(lines);
            await new OpeningStockImporter(_context, Posting(_context)).ImportAsync(lines, new DateOnly(2026, 2, 28));
        }

        private StoreAccess Access => new(_context, new PermissionService(_context, new MemoryCache(new MemoryCacheOptions())), _user);

        private Task<StockItemDetailDto> Detail(string sku, long storeId) =>
            new GetStoreItemDetailQueryHandler(_context, Access).Handle(new GetStoreItemDetailQuery
            {
                StoreId = storeId, ItemId = _context.Items.Single(i => i.Sku == sku).Id
            }, default);

        [PostgresFact]
        public async Task OpeningStock_MatchesTheSheet()
        {
            await ImportSheet();
            Task<decimal> Value(bool main) => _context.StockBalances
                .Where(b => (b.StoreId == _mainId) == main).SumAsync(b => b.Quantity * b.Lot.UnitCost);

            Assert.Equal(117197.10m + 207858m, await Value(true)); // in store + previous
            Assert.Equal(477464.675m, await Value(false));          // deployed to the 4 sites
            Assert.Equal(5, await _context.Stores.CountAsync());
            await Assert.ThrowsAsync<InvalidOperationException>(ImportSheet);
        }

        [PostgresFact]
        public async Task Details_ShowPreviousAndCurrentBatches()
        {
            await ImportSheet();
            var detail = await Detail("ACT-002", _mainId); // TP Link 16 port Giga: 2 previous + 3 in store
            Assert.Equal(5, detail.Item.Available);
            Assert.Equal((3m, "OPN-CUR-ACT-002"), (detail.CurrentPurchase.Single().Available, detail.CurrentPurchase.Single().LotNo));
            Assert.Equal((2m, "OPN-PREV-ACT-002"), (detail.PreviousPurchases.Single().Available, detail.PreviousPurchases.Single().LotNo));

            // A newer purchase becomes the current one and the opening purchase moves to previous.
            var item = _context.Items.Single(i => i.Sku == "ACT-002");
            var (id, approver) = await SubmittedPurchase(new PurchaseItemInput { ItemId = item.Id, UnitId = item.BaseUnitId, Quantity = 4, UnitPrice = 5100 });
            _user.UserId = approver.Id;
            await Approve(_context, id);
            _user.UserId = _adminId;
            detail = await Detail("ACT-002", _mainId);
            Assert.Equal(9, detail.Item.Available);
            Assert.Equal(5100, detail.CurrentPurchase.Single().UnitCost);
            Assert.Equal(2, detail.PreviousPurchases.Count);

            // Only previous stock exists for FAT.
            detail = await Detail("PAS-039", _mainId);
            Assert.Empty(detail.CurrentPurchase);
            Assert.Equal(87, detail.PreviousPurchases.Single().Available);
        }

        [PostgresFact]
        public async Task StockQueries_Work()
        {
            await ImportSheet();
            var utp = _context.Items.Single(i => i.Sku == "PAS-001");
            utp.MinimumStock = 2000;
            await _context.SaveChangesAsync();
            var stock = new GetStoreStockQueryHandler(_context, Access);

            var low = await stock.Handle(new GetStoreStockQuery { StoreId = _mainId, LowOnly = true }, default);
            Assert.Equal((1, 1220m, true), (low.TotalCount, low.Items[0].Available, low.Items[0].IsLow));
            var all = await stock.Handle(new GetStoreStockQuery { StoreId = _mainId, PageSize = 200 }, default);
            Assert.Equal(58, all.TotalCount);
            var mirpur = _context.Stores.Single(s => s.Code == "MIRPUR").Id;
            var site = await stock.Handle(new GetStoreStockQuery { StoreId = mirpur, InStockOnly = true, PageSize = 200 }, default);
            Assert.Equal(7, site.TotalCount);
            Assert.DoesNotContain(site.Items, i => i.IsLow);

            var categories = await new GetStoreCategoryStockQueryHandler(_context, Access)
                .Handle(new GetStoreCategoryStockQuery { StoreId = _mainId }, default);
            Assert.Equal(325055.10m, categories.Sum(c => c.Value));
            var ledger = await new GetStockLedgerQueryHandler(_context, Access)
                .Handle(new GetStockLedgerQuery { StoreId = _mainId, ItemId = utp.Id, From = new DateTime(2020, 1, 1) }, default);
            Assert.Equal((1220m, 1220m, 1220m), (ledger.Items.Single().Quantity, ledger.Items.Single().LotBalanceAfter, ledger.Items.Single().ItemBalanceAfter));
        }

        // ============= EXCEL IMPORT AND DEFAULTS =============
        private static ImportStockCommand Audit(StockImportPreviewDto preview, long category, bool withStock = true) => new()
        {
            Content = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "store-audit-2026-05.xlsx")),
            WithStock = withStock, Year = 2026, Month = 5,
            Categories = preview.Rows.Where(r => r.ItemId == null).ToDictionary(r => r.Line, _ => category)
        };

        private StockSheetImporter Importer(ApplicationDbContext context) => new(context, Posting(context));

        private async Task<StockImportPreviewDto> PreviewAudit() => await Importer(_context).PreviewAsync(
            StockSheet.Parse(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "store-audit-2026-05.xlsx"))), default);

        [PostgresFact]
        public async Task ExcelImport_AddsOnlyNewItems_AndOpeningStockOnce()
        {
            var lines = await File.ReadAllLinesAsync(Path.Combine(AppContext.BaseDirectory, "stock-2026-02.csv"));
            await new ItemCsvImporter(_context).ImportAsync(lines);
            var preview = await PreviewAudit();
            Assert.False(preview.HasErrors);
            Assert.Equal(["SC-LC Patchcord", "Power Meter"], preview.Rows.Where(r => r.ItemId == null).Select(r => r.Name));
            Assert.All(preview.Rows, r => Assert.Empty(r.Warnings));
            Assert.Equal(4, preview.Stores.Count(s => s.StoreId == null));
            Assert.Equal((19826.275m + 207858m, 592102.05m), (preview.MainValue, preview.SubValue));

            var passive = _context.Categories.Single(c => c.Code == "PASSIVE").Id;
            await Assert.ThrowsAsync<BadRequestException>(() => Importer(_context).ImportAsync(new ImportStockCommand
            {
                Content = Audit(preview, passive).Content, WithStock = true, Year = 2026, Month = 5 // no category for the new items
            }, default));
            _context.ChangeTracker.Clear();

            // Five at the same time: one wins, the rest change nothing.
            var results = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => Task.Run(async () =>
            {
                await using var context = NewContext();
                return await Succeeds(() => Importer(context).ImportAsync(Audit(preview, passive), default));
            })));
            Assert.Equal(1, results.Count(ok => ok));

            Task<decimal> Value(bool main) => _context.StockBalances.Where(b => (b.StoreId == _mainId) == main).SumAsync(b => b.Quantity * b.Lot.UnitCost);
            Assert.Equal((preview.MainValue, preview.SubValue), (await Value(true), await Value(false)));
            Assert.Equal((60, 5), (await _context.Items.CountAsync(), await _context.Stores.CountAsync()));
            Assert.Equal("PAS-047", await _context.Items.Where(i => i.Name == "Power Meter").Select(i => i.Sku).SingleAsync());
            var cantonment = await _context.Stores.Where(s => s.Name == "Dhaka Cantonment").Select(s => s.Id).SingleAsync();
            Assert.Equal(5950, await _context.StockBalances.Where(b => b.StoreId == cantonment && b.Lot.Item.Sku == "PAS-001").SumAsync(b => b.Quantity));

            // Items again: everything exists, nothing is added, and stock is refused.
            var again = await PreviewAudit();
            Assert.True(again.HasOpening);
            Assert.Equal(0, (await Importer(_context).ImportAsync(Audit(again, passive, withStock: false), default)).ItemsAdded);
            await Assert.ThrowsAsync<BadRequestException>(() => Importer(_context).ImportAsync(Audit(again, passive), default));
        }

        [PostgresFact]
        public async Task ExcelImport_OnTopOfOtherStock_NeedsConfirmation()
        {
            var (id, approver) = await SubmittedPurchase(Cable(5, 100));
            _user.UserId = approver.Id;
            await Approve(_context, id);
            var preview = await PreviewAudit();
            Assert.True(preview is { HasOtherMovements: true, HasOpening: false });
            var passive = _context.Categories.Single(c => c.Code == "PASSIVE").Id;
            var command = Audit(preview, passive);
            await Assert.ThrowsAsync<BadRequestException>(() => Importer(_context).ImportAsync(command, default));
            _context.ChangeTracker.Clear();
            command.AcceptExistingStock = true;
            Assert.Equal(4, (await Importer(_context).ImportAsync(command, default)).StoresAdded);
        }

        [PostgresFact]
        public async Task Defaults_AreSeededOnce_AndKeepChanges()
        {
            var first = await new DefaultsSeeder(_context).SeedAsync(null);
            Assert.Equal((7, 4, 2, 10), (first.Roles.Count, first.Stores.Count, first.Approvals.Count, first.Users.Count));
            Assert.Equal(10, first.Users.Select(u => u.Password).Distinct().Count());
            Assert.Equal(["management", "operations"], await _context.ApprovalApprovers.Where(a => a.DocumentType == DocumentType.StockIssue).Select(a => a.User.Username).OrderBy(n => n).ToListAsync());
            var user = await _context.Users.AsNoTracking().SingleAsync(u => u.Username == "operations");
            Assert.True(BCrypt.Net.BCrypt.Verify(first.Users.Single(u => u.Username == "operations").Password, user.PasswordHash));
            Assert.Equal(4, await _context.UserStores.CountAsync(s => s.UserId == user.Id));
            Assert.Equal(1, await _context.UserStores.CountAsync(s => s.User.Username == "mirpur"));
            Assert.Equal(["Operations Head", "Accounts", "Management"], await _context.ApprovalSteps
                .Where(s => s.DocumentType == DocumentType.Purchase).OrderBy(s => s.StepNumber).Select(s => s.Role.Name).ToListAsync());

            var role = await _context.Roles.Include(r => r.RolePermissions).SingleAsync(r => r.Name == "Receiver");
            role.RolePermissions.Clear();
            await _context.SaveChangesAsync();
            await using var context = NewContext();
            var second = await new DefaultsSeeder(context).SeedAsync("another-password");
            Assert.Equal((0, 0, 0, 0), (second.Roles.Count, second.Stores.Count, second.Approvals.Count, second.Users.Count));
            Assert.Equal(0, await context.RolePermissions.CountAsync(p => p.RoleId == role.Id));
        }

        [PostgresFact]
        public async Task StoreAccess_IsRoleAndStoreWise()
        {
            await ImportSheet();
            long Store(string code) => _context.Stores.Single(s => s.Code == code).Id;
            async Task<bool> Can(string code)
            {
                try { await Access.EnsureCanViewAsync(Store(code), default); return true; }
                catch (ForbiddenAccessException) { return false; }
            }

            var role = new Role { Name = "Site" };
            role.RolePermissions.Add(new RolePermission { Permission = _context.Permissions.Single(p => p.Code == "SUB_STORE.VIEW") });
            var user = new User { Username = "site", PasswordHash = "x" };
            user.UserRoles.Add(new UserRole { Role = role });
            user.UserStores.Add(new() { StoreId = Store("MIRPUR") });
            user.UserStores.Add(new() { StoreId = Store("MAIN") });
            _context.Users.Add(user);
            await _context.SaveChangesAsync();
            _user.UserId = user.Id;
            Assert.Equal((true, false, false), (await Can("MIRPUR"), await Can("JOLSHIRI"), await Can("MAIN")));

            role.RolePermissions.Add(new RolePermission { Permission = _context.Permissions.Single(p => p.Code == "SUB_STORE.VIEW_ALL") });
            await _context.SaveChangesAsync();
            Assert.Equal((true, true, false), (await Can("MIRPUR"), await Can("JOLSHIRI"), await Can("MAIN")));
        }
    }
}
