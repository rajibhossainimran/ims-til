using IMS.Application.Common.Exceptions;
using IMS.Application.Common.Interfaces;
using IMS.Application.Features.Approvals;
using IMS.Application.Features.Inventory;
using IMS.Application.Features.Purchasing.PurchaseApprovals.Commands;
using IMS.Application.Features.Purchasing.Purchases.Commands;
using IMS.Application.Features.Purchasing.Purchases.Queries;
using IMS.Domain.Entities.Catalog;
using IMS.Domain.Entities.Identity;
using IMS.Domain.Entities.Purchasing;
using IMS.Domain.Enums;
using IMS.Infrastructure.Identity;
using IMS.Infrastructure.Persistence;
using IMS.Infrastructure.Persistence.Interceptors;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace IMS.Application.Tests.Handlers
{
    public class PurchaseTests : IDisposable
    {
        private readonly Mock<ICurrentUserService> _currentUser = new();
        private readonly Mock<IDocumentNumberService> _numbers = new();
        private readonly ApplicationDbContext _context;
        private readonly User _officer, _manager, _director;
        private readonly Role _managerRole, _directorRole;
        private readonly Supplier _supplier = new() { Name = "ACME" };
        private readonly Item _cable, _battery, _router;

        public PurchaseTests()
        {
            _context = new ApplicationDbContext(new DbContextOptionsBuilder<ApplicationDbContext>()
                .UseInMemoryDatabase(Guid.NewGuid().ToString())
                .AddInterceptors(new AuditableEntityInterceptor(_currentUser.Object)).Options);
            new ApplicationDbContextInitialiser(_context, new ConfigurationBuilder().Build(),
                NullLogger<ApplicationDbContextInitialiser>.Instance).SeedAsync().GetAwaiter().GetResult();

            var number = 0;
            _numbers.Setup(n => n.NextAsync("PUR", It.IsAny<int>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(() => $"PUR-{++number}");

            _managerRole = NewRole("Manager");
            _directorRole = NewRole("Director");
            _officer = NewUser("officer");
            _manager = NewUser("manager", _managerRole);
            _director = NewUser("director", _directorRole);

            var category = _context.Categories.First();
            Unit U(string code) => _context.Units.Single(u => u.Code == code);
            _cable = new Item { Sku = "C", Name = "Cable", Category = category, BaseUnit = U("MTR") };
            _cable.AlternateUnits.Add(new ItemUnit { Unit = U("BOX"), Factor = 305 });
            _battery = new Item { Sku = "B", Name = "Battery", Category = category, BaseUnit = U("PCS"), TrackingMode = TrackingMode.Batch, HasExpiry = true };
            _router = new Item { Sku = "R", Name = "Router", Category = category, BaseUnit = U("PCS"), TrackingMode = TrackingMode.Serial };
            _context.AddRange(_supplier, _cable, _battery, _router);
            _context.SaveChanges();
            SetSteps(_managerRole.Id, _directorRole.Id).GetAwaiter().GetResult();
            ActAs(_officer);
        }

        public void Dispose() => _context.Dispose();

        private Role NewRole(string name)
        {
            var role = new Role { Name = name };
            role.RolePermissions.Add(new RolePermission { Permission = _context.Permissions.Single(p => p.Code == "PURCHASE.VIEW") });
            _context.Roles.Add(role);
            return role;
        }

        private User NewUser(string name, params Role[] roles)
        {
            var user = new User { Username = name, PasswordHash = "x" };
            foreach (var role in roles) user.UserRoles.Add(new UserRole { Role = role });
            _context.Users.Add(user);
            return user;
        }

        private void ActAs(User user) => _currentUser.Setup(x => x.UserId).Returns(user.Id);
        private Task SetSteps(params long[] roles) => new SetApprovalStepsCommandHandler(_context)
            .Handle(new SetApprovalStepsCommand { DocumentType = DocumentType.Purchase, RoleIds = [.. roles] }, default);

        private static PurchaseItemInput Line(Item item, decimal quantity, decimal price = 1, long? unitId = null) =>
            new() { ItemId = item.Id, UnitId = unitId ?? item.BaseUnitId, Quantity = quantity, UnitPrice = price };

        private SavePurchaseCommand Command(params PurchaseItemInput[] lines) => new()
        {
            SupplierId = _supplier.Id, PurchaseDate = new DateOnly(2026, 2, 1), Items = [.. lines]
        };

        private Task<long> Save(SavePurchaseCommand command) =>
            new SavePurchaseCommandHandler(_context, _numbers.Object, _currentUser.Object).Handle(command, default);
        private Task<long> Draft() => Save(Command(Line(_cable, 10)));
        private Task Submit(long id) => new SubmitPurchaseCommandHandler(_context, _currentUser.Object, Approvals)
            .Handle(new SubmitPurchaseCommand { Id = id }, default);
        private Task<PurchaseStatus> Decide(long id, ApprovalAction action = ApprovalAction.Approved, int? version = null) =>
            new DecidePurchaseCommandHandler(_context, Approvals, new PurchaseStockPoster(_context, Mock.Of<IStockPostingService>())).Handle(new DecidePurchaseCommand
            {
                Id = id, Action = action, Remarks = "r", Version = version ?? Get(id).Version
            }, default);
        private ApprovalService Approvals => new(_context, _currentUser.Object);
        private Purchase Get(long id) => _context.Purchases.Include(p => p.Items).Single(p => p.Id == id);
        private async Task<int> Pending() => (await new GetMyPendingPurchasesQueryHandler(_context, _currentUser.Object)
            .Handle(new GetMyPendingPurchasesQuery(), default)).Count;

        [Fact]
        public async Task Box_IsConvertedToBaseUnit()
        {
            var box = _cable.AlternateUnits.Single().UnitId;
            var line = Get(await Save(Command(Line(_cable, 21, 3646.275m, box)))).Items.Single();
            Assert.Equal((6405m, 76571.78m), (line.BaseQuantity, line.LineTotal));
        }

        [Fact]
        public async Task Lines_FollowUnitAndTrackingRules()
        {
            Task Bad(PurchaseItemInput line) => Assert.ThrowsAsync<BadRequestException>(() => Save(Command(line)));

            await Bad(Line(_router, 1.5m));
            await Bad(Line(_router, 2));
            await Bad(Line(_battery, 1));
            await Bad(Line(_cable, 1, 1, _router.BaseUnitId));
            var repeated = Line(_router, 2);
            repeated.SerialNumbers = ["a1", " A1 "];
            await Bad(repeated);
            var extra = Line(_cable, 1);
            extra.BatchNo = "B";
            await Bad(extra);

            var battery = Line(_battery, 3);
            (battery.BatchNo, battery.ExpiryDate) = ("B1", new DateOnly(2027, 1, 1));
            var router = Line(_router, 2);
            router.SerialNumbers = ["a1", "a2"];
            Assert.Equal(2, Get(await Save(Command(battery, router))).Items.Count);
        }

        [Fact]
        public async Task Approval_GoesStepByStep()
        {
            var id = await Draft();
            await Submit(id);

            ActAs(_director);
            Assert.Equal(0, await Pending());
            await Assert.ThrowsAsync<ForbiddenAccessException>(() => Decide(id));

            ActAs(_manager);
            Assert.Equal(1, await Pending());
            Assert.Equal(PurchaseStatus.Submitted, await Decide(id));
            Assert.Equal(0, await Pending());

            ActAs(_director);
            Assert.Equal(1, await Pending());
            Assert.Equal(PurchaseStatus.Approved, await Decide(id));
            await Assert.ThrowsAsync<BadRequestException>(() => Decide(id));
            Assert.Equal(3, _context.ApprovalHistories.Count());
            Assert.Single(_context.StockLots.Where(l => l.PurchaseItem!.PurchaseId == id));
        }

        [Fact]
        public async Task Returned_CanBeEditedAndResubmitted_FromTheFirstStep()
        {
            var id = await Draft();
            await Submit(id);
            ActAs(_manager);
            await Decide(id);
            ActAs(_director);
            Assert.Equal(PurchaseStatus.Returned, await Decide(id, ApprovalAction.Returned));

            ActAs(_officer);
            var edit = Command(Line(_cable, 5));
            (edit.Id, edit.Version) = (id, Get(id).Version);
            await Save(edit);
            Assert.Equal(5, Get(id).Items.Single().Quantity);
            await Submit(id);

            ActAs(_director);
            await Assert.ThrowsAsync<ForbiddenAccessException>(() => Decide(id));
            ActAs(_manager);
            await Decide(id);
            ActAs(_director);
            Assert.Equal(PurchaseStatus.Approved, await Decide(id));
        }

        [Fact]
        public async Task Submitted_Approved_AndRejected_AreLocked()
        {
            var id = await Draft();
            await Submit(id);
            var edit = Command(Line(_cable, 5));
            (edit.Id, edit.Version) = (id, Get(id).Version);
            await Assert.ThrowsAsync<BadRequestException>(() => Save(edit));

            ActAs(_manager);
            Assert.Equal(PurchaseStatus.Rejected, await Decide(id, ApprovalAction.Rejected));
            await Assert.ThrowsAsync<BadRequestException>(() => Submit(id));
        }

        [Fact]
        public async Task Preparer_CannotApprove()
        {
            ActAs(_manager);
            var id = await Draft();
            ActAs(_officer);
            await Submit(id);
            ActAs(_manager);
            await Assert.ThrowsAsync<ForbiddenAccessException>(() => Decide(id));
            Assert.Equal(0, await Pending());
        }

        [Fact]
        public async Task OnePerson_CannotApproveTwoSteps()
        {
            var both = NewUser("both", _managerRole, _directorRole);
            await _context.SaveChangesAsync();
            var id = await Draft();
            await Submit(id);
            ActAs(both);
            await Decide(id);
            await Assert.ThrowsAsync<ForbiddenAccessException>(() => Decide(id));
        }

        [Fact]
        public async Task ApproverRole_CannotBeGrantedByNonHolder()
        {
            var plain = NewRole("Plain"); // same permissions as the approver roles
            var admin = NewUser("useradmin", plain);
            await _context.SaveChangesAsync();
            ActAs(admin);
            var guard = new AccessGuard(_context,
                new PermissionService(_context, new MemoryCache(new MemoryCacheOptions())), _currentUser.Object);
            await guard.EnsureCanGrantRolesAsync([plain.Id]);
            await Assert.ThrowsAsync<ForbiddenAccessException>(() => guard.EnsureCanGrantRolesAsync([_directorRole.Id]));
            await Assert.ThrowsAsync<ForbiddenAccessException>(() => guard.EnsureCanManageUserAsync(_director.Id));
        }

        [Fact]
        public async Task DeactivatedApprover_CannotApprove()
        {
            var id = await Draft();
            await Submit(id);
            _manager.IsActive = false;
            await _context.SaveChangesAsync();
            ActAs(_manager);
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => Decide(id));
        }

        [Fact]
        public async Task ChangingSteps_DoesNotAffectSubmittedPurchases()
        {
            var id = await Draft();
            await Submit(id);
            await SetSteps(_directorRole.Id);
            ActAs(_director);
            await Assert.ThrowsAsync<ForbiddenAccessException>(() => Decide(id));
            ActAs(_manager);
            Assert.Equal(PurchaseStatus.Submitted, await Decide(id));
        }

        [Fact]
        public async Task Submit_NeedsConfiguredSteps_AndStepsNeedViewPermission()
        {
            var blind = new Role { Name = "Blind" };
            _context.Roles.Add(blind);
            _context.ApprovalSteps.RemoveRange(_context.ApprovalSteps);
            await _context.SaveChangesAsync();
            var id = await Draft();
            await Assert.ThrowsAsync<BadRequestException>(() => Submit(id));
            await Assert.ThrowsAsync<BadRequestException>(() => SetSteps(blind.Id));
        }

        [Fact]
        public async Task StaleVersion_IsRefused()
        {
            var id = await Draft();
            var edit = Command(Line(_cable, 5));
            (edit.Id, edit.Version) = (id, Get(id).Version - 1);
            await Assert.ThrowsAsync<BadRequestException>(() => Save(edit));
            await Submit(id);
            ActAs(_manager);
            await Assert.ThrowsAsync<BadRequestException>(() => Decide(id, version: 0));
        }

        [Fact]
        public async Task SupplierInvoice_CanBeEnteredOnce_UnlessRejected()
        {
            var first = Command(Line(_cable, 1));
            first.SupplierInvoiceNo = "inv-1";
            var id = await Save(first);
            var second = Command(Line(_cable, 1));
            second.SupplierInvoiceNo = " INV-1 ";
            await Assert.ThrowsAsync<BadRequestException>(() => Save(second));

            await Submit(id);
            ActAs(_manager);
            await Decide(id, ApprovalAction.Rejected);
            ActAs(_officer);
            await Save(second);
        }

        [Fact]
        public void Attachment_MustBePdfOrImage()
        {
            var validator = new UploadPurchaseInvoiceCommandValidator();
            bool Valid(byte[] content) => validator.Validate(new UploadPurchaseInvoiceCommand { FileName = "a.pdf", Content = content }).IsValid;
            Assert.True(Valid("%PDF-1.7"u8.ToArray()));
            Assert.True(Valid([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0]));
            Assert.True(Valid([0xFF, 0xD8, 0xFF, 0xE0]));
            Assert.False(Valid("PK\u0003\u0004 word"u8.ToArray()));
            Assert.False(Valid("<html>"u8.ToArray()));
            Assert.False(Valid([]));
        }

        [Fact]
        public void ReturnAndReject_NeedRemarks()
        {
            bool Valid(ApprovalAction action) => new DecidePurchaseCommandValidator()
                .Validate(new DecidePurchaseCommand { Action = action }).IsValid;
            Assert.True(Valid(ApprovalAction.Approved));
            Assert.False(Valid(ApprovalAction.Returned));
            Assert.False(Valid(ApprovalAction.Rejected));
            Assert.False(Valid(ApprovalAction.Submitted));
        }

        [Fact]
        public async Task UnitPrice_AllowsEightDecimals_AndRejectsNine()
        {
            var validator = new SavePurchaseCommandValidator();
            Assert.True(validator.Validate(Command(Line(_cable, 50, 1000.66666666m))).IsValid);
            Assert.False(validator.Validate(Command(Line(_cable, 50, 1000.666666666m))).IsValid);

            var id = await Save(Command(Line(_cable, 50, 1000.66666666m)));
            Assert.Equal(1000.66666666m, Get(id).Items.Single().UnitPrice);

            await Submit(id);
            ActAs(_manager);
            await Decide(id);
            ActAs(_director);
            Assert.Equal(PurchaseStatus.Approved, await Decide(id));
            Assert.Equal(1000.66666666m, _context.StockLots.Single().UnitCost);
        }
    }
}
