using IMS.Domain.Constants;
using IMS.Domain.Entities.Catalog;
using IMS.Domain.Entities.Identity;
using IMS.Domain.Entities.Organization;
using IMS.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace IMS.Infrastructure.Persistence
{
    /// <summary>Applies migrations and idempotent seed data. Run with --migrate-database.</summary>
    public class ApplicationDbContextInitialiser
    {
        private readonly ApplicationDbContext _context;
        private readonly IConfiguration _configuration;
        private readonly ILogger<ApplicationDbContextInitialiser> _logger;

        public ApplicationDbContextInitialiser(
            ApplicationDbContext context, IConfiguration configuration, ILogger<ApplicationDbContextInitialiser> logger)
        {
            _context = context;
            _configuration = configuration;
            _logger = logger;
        }

        public Task MigrateDatabaseAsync() => _context.Database.MigrateAsync();

        public async Task SeedAsync()
        {
            var existing = await _context.Permissions.Select(p => p.Code).ToListAsync();
            foreach (var (module, actions) in PermissionCatalog.All)
            {
                foreach (var action in actions.Where(a => !existing.Contains(PermissionCatalog.Code(module, a))))
                {
                    _context.Permissions.Add(new Permission
                    {
                        Module = module,
                        Resource = module,
                        Action = action,
                        Code = PermissionCatalog.Code(module, action)
                    });
                }
            }

            var superAdmin = await _context.Roles.FirstOrDefaultAsync(r => r.Name == Role.WellKnown.SuperAdmin);
            if (superAdmin == null)
            {
                superAdmin = new Role
                {
                    Name = Role.WellKnown.SuperAdmin,
                    Description = "Full access",
                    IsSystemRole = true
                };
                _context.Roles.Add(superAdmin);
            }

            if (!await _context.Stores.AnyAsync(s => s.Type == StoreType.Main))
                _context.Stores.Add(new Store { Code = "MAIN", Name = "Main Store", Type = StoreType.Main });

            // Only on first run, so later edits and deletions by an admin are kept.
            if (!await _context.Categories.AnyAsync())
            {
                _context.Categories.AddRange(
                    new Category { Code = "ACTIVE", Name = "Active", RequiresDistributionApproval = true },
                    new Category { Code = "PASSIVE", Name = "Passive" },
                    new Category { Code = "ADMIN", Name = "Admin" });
            }

            if (!await _context.Units.AnyAsync())
            {
                _context.Units.AddRange(
                    new Unit { Code = "PCS", Name = "Pcs" },
                    new Unit { Code = "MTR", Name = "Mtr", AllowsDecimal = true },
                    new Unit { Code = "PAIR", Name = "Pair" },
                    new Unit { Code = "BOX", Name = "Box" },
                    new Unit { Code = "SET", Name = "Set" });
            }

            if (!await _context.Users.AnyAsync())
            {
                var username = _configuration["SeedAdmin:Username"]?.Trim().ToLowerInvariant();
                var password = _configuration["SeedAdmin:Password"];
                if (string.IsNullOrEmpty(username) || password is not { Length: >= 8 })
                {
                    _logger.LogWarning("No admin user created: set SeedAdmin:Username and SeedAdmin:Password (8+ characters).");
                }
                else
                {
                    var admin = new User
                    {
                        Username = username,
                        FullName = "System Administrator",
                        PasswordHash = BCrypt.Net.BCrypt.HashPassword(password)
                    };
                    admin.UserRoles.Add(new UserRole { Role = superAdmin });
                    _context.Users.Add(admin);
                }
            }

            await _context.SaveChangesAsync();
            await SeedZonesAsync();
        }

        /// <summary>
        /// The zones Dhaka Cantonment is divided into, in their numbered order (the code keeps the order), with the
        /// username of each zone's in-charge (added by --seed-defaults).
        /// </summary>
        public static readonly (string Code, string Name, string Username)[] CantonmentZones =
        [
            ("DC-Z01", "AHQ Zone", "ahq"),
            ("DC-Z02", "Moinul, Aziz Palli, Rajanigandha Zone", "moinul"),
            ("DC-Z03", "SKS, DGDP, AVN, Captains World & Yousuf Zone", "sks"),
            ("DC-Z04", "Banani, Staff Road Zone", "banani"),
            ("DC-Z05", "Zia Colony Zone", "ziacolony"),
            ("DC-Z06", "Post Office Zone", "postoffice"),
            ("DC-Z07", "Sena Polli/Kochukhet Zone", "senapolli"),
            ("DC-Z08", "Evening Dhaka Cantt Zone", "eveningcantt"),
            ("DC-Z09", "Fiber Complaint Zone", "fiber"),
            ("DC-Z10", "Manikdi Zone", "manikdi"),
            ("DC-Z11", "Monjil City Zone", "monjilcity"),
            ("DC-Z12", "Matikata Zone", "matikata")
        ];

        /// <summary>
        /// Once, when Dhaka Cantonment exists and has no zones yet: adds its zones as sub-stores under it and gives
        /// every user assigned to Dhaka Cantonment the same zones. Later changes by an admin are kept.
        /// </summary>
        private async Task SeedZonesAsync()
        {
            var parent = await _context.Stores.FirstOrDefaultAsync(s => s.Type == StoreType.Sub && s.ParentStoreId == null
                && (s.Code == "DHAKA-CANTONMENT" || s.Name.ToLower() == "dhaka cantonment"));
            if (parent == null || await _context.Stores.AnyAsync(s => s.ParentStoreId == parent.Id)) return;

            var users = await _context.UserStores.Where(u => u.StoreId == parent.Id).Select(u => u.UserId).ToListAsync();
            foreach (var (code, name, _) in CantonmentZones)
            {
                if (await _context.Stores.AnyAsync(s => s.Code == code)) continue;
                var zone = new Store { Code = code, Name = name, Type = StoreType.Sub, ParentStoreId = parent.Id, DepartmentId = parent.DepartmentId };
                _context.Stores.Add(zone);
                foreach (var userId in users)
                    _context.UserStores.Add(new UserStore { UserId = userId, Store = zone });
            }
            await _context.SaveChangesAsync();
            _logger.LogInformation("Added the zones of {Store}.", parent.Name);
        }
    }
}
