using IMS.Application.Common.Exceptions;
using IMS.Application.Common.Interfaces;
using IMS.Application.Contracts.Identity;
using IMS.Application.Features.Catalog.Categories.Commands;
using IMS.Application.Features.Catalog.Items;
using IMS.Application.Features.Catalog.Items.Commands;
using IMS.Application.Features.Catalog.Items.Queries;
using IMS.Application.Features.Catalog.Units.Commands;
using IMS.Domain.Enums;
using IMS.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace IMS.Application.Tests.Handlers
{
    public class CatalogTests : IDisposable
    {
        private readonly ApplicationDbContext _context = new(new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);

        private readonly Mock<IPermissionService> _permissions = new();

        public CatalogTests() => Seed().GetAwaiter().GetResult();

        public void Dispose() => _context.Dispose();

        private Task Seed() => new ApplicationDbContextInitialiser(_context, new ConfigurationBuilder().Build(),
            NullLogger<ApplicationDbContextInitialiser>.Instance).SeedAsync();

        private long Unit(string code) => _context.Units.Single(u => u.Code == code).Id;
        private long Category(string code) => _context.Categories.Single(c => c.Code == code).Id;

        private SaveItemCommand Command(string? sku = null, string unit = "PCS") => new()
        {
            Sku = sku, Name = "Test", CategoryId = Category("PASSIVE"), BaseUnitId = Unit(unit)
        };

        private Task<long> Save(SaveItemCommand command) => new SaveItemCommandHandler(_context, Mock.Of<ICurrentUserService>(), _permissions.Object).Handle(command, default);
        private Task<BadRequestException> Rejected(SaveItemCommand command) =>
            Assert.ThrowsAsync<BadRequestException>(() => Save(command));

        [Fact]
        public void Seed_OnlyActiveNeedsApproval() =>
            Assert.Equal(["ACTIVE"], _context.Categories.Where(c => c.RequiresDistributionApproval).Select(c => c.Code).ToArray());

        [Fact]
        public async Task Seed_DoesNotUndoAdminChanges()
        {
            var category = _context.Categories.Single(c => c.Code == "ADMIN");
            category.RequiresDistributionApproval = true;
            _context.Units.Remove(_context.Units.Single(u => u.Code == "SET"));
            await _context.SaveChangesAsync();
            await Seed();
            Assert.True(_context.Categories.Single(c => c.Code == "ADMIN").RequiresDistributionApproval);
            Assert.DoesNotContain(_context.Units, u => u.Code == "SET");
        }

        [Fact]
        public async Task Sku_IsUniqueIgnoringCase_AndGeneratedWhenEmpty()
        {
            await Save(Command("abc-1"));
            await Rejected(Command(" ABC-1 "));
            var id = await Save(Command());
            Assert.Equal($"ITM-{id:D6}", _context.Items.Single(i => i.Id == id).Sku);
        }

        [Fact]
        public async Task Update_KeepsSku_AndReplacesUnits()
        {
            var create = Command("UTP", "MTR");
            create.AlternateUnits = [new ItemUnitInput { UnitId = Unit("BOX"), Factor = 305 }];
            var id = await Save(create);

            var update = Command("OTHER", "MTR");
            update.Id = id;
            update.AlternateUnits = [new ItemUnitInput { UnitId = Unit("SET"), Factor = 2.5m }];
            await Save(update);

            var dto = await new GetItemByIdQueryHandler(_context).Handle(new GetItemByIdQuery { Id = id }, default);
            Assert.Equal("UTP", dto.Sku);
            Assert.Equal((Unit("SET"), 2.5m), (dto.AlternateUnits.Single().UnitId, dto.AlternateUnits.Single().Factor));
        }

        [Fact]
        public async Task ChangingCategory_NeedsItsOwnPermission()
        {
            var update = Command();
            update.Id = await Save(Command("A"));
            update.CategoryId = Category("ACTIVE");
            await Assert.ThrowsAsync<ForbiddenAccessException>(() => Save(update));

            _permissions.Setup(p => p.HasPermissionAsync(It.IsAny<long>(), "ITEM", "CHANGE_CATEGORY")).ReturnsAsync(true);
            await Save(update);
        }

        [Fact]
        public async Task WholeUnits_RejectFractions()
        {
            var minimum = Command();
            minimum.MinimumStock = 1.5m;
            await Rejected(minimum);

            var factor = Command();
            factor.AlternateUnits = [new ItemUnitInput { UnitId = Unit("BOX"), Factor = 1.5m }];
            await Rejected(factor);

            var serial = Command(unit: "MTR");
            serial.TrackingMode = TrackingMode.Serial;
            await Rejected(serial);
        }

        [Theory]
        [InlineData(TrackingMode.None, true, false)]
        [InlineData(TrackingMode.Serial, true, false)]
        [InlineData(TrackingMode.Batch, true, true)]
        [InlineData(TrackingMode.Serial, false, true)]
        public void Expiry_NeedsBatch(TrackingMode mode, bool expiry, bool valid)
        {
            var command = Command();
            command.TrackingMode = mode;
            command.HasExpiry = expiry;
            Assert.Equal(valid, new SaveItemCommandValidator().Validate(command).IsValid);
        }

        [Fact]
        public void BadAlternateUnits_FailValidation()
        {
            var validator = new SaveItemCommandValidator();
            var command = Command();
            command.AlternateUnits = [new ItemUnitInput { UnitId = command.BaseUnitId, Factor = 2 }];
            Assert.False(validator.Validate(command).IsValid);
            command.AlternateUnits = [new ItemUnitInput { UnitId = Unit("BOX"), Factor = 0 }];
            Assert.False(validator.Validate(command).IsValid);
            command.AlternateUnits = [new() { UnitId = Unit("BOX"), Factor = 1 }, new() { UnitId = Unit("BOX"), Factor = 2 }];
            Assert.False(validator.Validate(command).IsValid);
        }

        [Fact]
        public async Task InactiveCategory_RejectsNewItems_ButKeepsExisting()
        {
            var id = await Save(Command("A"));
            _context.Categories.Single(c => c.Code == "PASSIVE").IsActive = false;
            await _context.SaveChangesAsync();

            await Rejected(Command("B"));
            var update = Command();
            update.Id = id;
            update.Name = "Renamed";
            Assert.Equal(id, await Save(update));
        }

        [Fact]
        public async Task UsedCategoryAndUnit_CannotBeDeleted()
        {
            await Save(Command("A"));
            await Assert.ThrowsAsync<BadRequestException>(() => new DeleteCategoryCommandHandler(_context)
                .Handle(new DeleteCategoryCommand { Id = Category("PASSIVE") }, default));
            await Assert.ThrowsAsync<BadRequestException>(() => new DeleteUnitCommandHandler(_context)
                .Handle(new DeleteUnitCommand { Id = Unit("PCS") }, default));
        }

        [Fact]
        public async Task Import_AddsAllSheetItemsOnce()
        {
            var lines = File.ReadAllLines(Path.Combine(AppContext.BaseDirectory, "stock-2026-02.csv"));
            var importer = new ItemCsvImporter(_context);
            Assert.Equal(56, await importer.ImportAsync(lines));
            Assert.Equal(0, await importer.ImportAsync(lines));

            int Count(string code) => _context.Items.Count(i => i.Category.Code == code);
            Assert.Equal((8, 3, 45), (Count("ACTIVE"), Count("ADMIN"), Count("PASSIVE")));
        }

        [Fact]
        public async Task Import_IsAllOrNothing()
        {
            var lines = new[] { "Serial,Sku,Name,Unit,Category,X", "1,A,Good,PCS,ACTIVE,0", "2,B,Bad,NOPE,ACTIVE,0" };
            await Assert.ThrowsAsync<InvalidDataException>(() => new ItemCsvImporter(_context).ImportAsync(lines));
            Assert.Empty(_context.Items);
        }
    }
}
