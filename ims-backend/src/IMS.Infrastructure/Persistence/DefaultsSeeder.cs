using System.Security.Cryptography;
using IMS.Domain.Constants;
using IMS.Domain.Entities.Approvals;
using IMS.Domain.Entities.Identity;
using IMS.Domain.Entities.Organization;
using IMS.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace IMS.Infrastructure.Persistence
{
    /// <summary>
    /// Starting roles, sub-stores (with the zones of Dhaka Cantonment and their in-charges), users and approval steps (--seed-defaults). Adds only what is missing and never
    /// changes what exists, so it is safe to run again.
    /// </summary>
    public class DefaultsSeeder
    {
        private static readonly string[] Voucher = ["VIEW", "CREATE", "UPDATE", "DELETE", "SUBMIT", "DISPATCH"];

        private static IEnumerable<string> Of(string module, params string[] actions) => actions.Select(a => PermissionCatalog.Code(module, a));

        private sealed record RoleSeed(string Name, string Description, IEnumerable<string>[] Permissions);

        private static readonly RoleSeed[] Roles =
        [
            new("Purchase Officer", "Enters purchases and suppliers",
            [
                Of(PermissionModules.Purchase, "VIEW", "CREATE", "UPDATE", "DELETE", "SUBMIT"), Of(PermissionModules.Supplier, "VIEW", "CREATE", "UPDATE"),
                Of(PermissionModules.Item, "VIEW"), Of(PermissionModules.Dashboard, "VIEW")
            ]),
            new("Store Manager", "Runs the Main Store and issues to sub-stores",
            [
                Of(PermissionModules.MainStore, "VIEW"), Of(PermissionModules.StockIssue, Voucher), Of(PermissionModules.StockReturn, "VIEW", "CREATE"), Of(PermissionModules.Item, "VIEW", "CREATE", "UPDATE"),
                Of(PermissionModules.Shortage, "VIEW"), Of(PermissionModules.DamagedStock, "VIEW"), Of(PermissionModules.Reports, "VIEW", "EXPORT"),
                Of(PermissionModules.Dashboard, "VIEW")
            ]),
            new("Sub-Store In-charge", "Receives and distributes for the assigned sub-stores",
            [
                Of(PermissionModules.SubStore, "VIEW"), Of(PermissionModules.Receiving, "VIEW", "RECEIVE"), Of(PermissionModules.Distribution, Voucher),
                Of(PermissionModules.StockReturn, "VIEW", "CREATE"), Of(PermissionModules.DamagedStock, "VIEW"), Of(PermissionModules.Dashboard, "VIEW")
            ]),
            new("Receiver", "Confirms own deliveries", [Of(PermissionModules.Receiving, "VIEW", "RECEIVE")]),
            new("Operations Head", "Approves, and settles shortages and damage",
            [
                Of(PermissionModules.Purchase, "VIEW"), Of(PermissionModules.StockIssue, "VIEW"), Of(PermissionModules.Distribution, "VIEW"),
                Of(PermissionModules.MainStore, "VIEW"), Of(PermissionModules.SubStore, "VIEW", "VIEW_ALL"), Of(PermissionModules.Shortage, "VIEW", "RESOLVE"),
                Of(PermissionModules.DamagedStock, "VIEW", "RESOLVE"), Of(PermissionModules.Reports, "VIEW", "EXPORT"), Of(PermissionModules.Dashboard, "VIEW")
            ]),
            new("Accounts", "Checks purchase prices and invoices",
            [
                Of(PermissionModules.Purchase, "VIEW"), Of(PermissionModules.Supplier, "VIEW"), Of(PermissionModules.MainStore, "VIEW"),
                Of(PermissionModules.Reports, "VIEW", "EXPORT"), Of(PermissionModules.Dashboard, "VIEW")
            ]),
            new("Management", "Final approval, sees everything",
            [
                Of(PermissionModules.Purchase, "VIEW"), Of(PermissionModules.StockIssue, "VIEW"), Of(PermissionModules.Distribution, "VIEW"),
                Of(PermissionModules.MainStore, "VIEW"), Of(PermissionModules.SubStore, "VIEW", "VIEW_ALL"), Of(PermissionModules.Shortage, "VIEW"),
                Of(PermissionModules.DamagedStock, "VIEW"), Of(PermissionModules.Reports, "VIEW", "EXPORT"), Of(PermissionModules.Dashboard, "VIEW")
            ])
        ];

        private static readonly (string Code, string Name, string Username)[] SubStores =
        [
            ("DHAKA-CANTONMENT", "Dhaka Cantonment", "cantonment"), ("MIRPUR", "Mirpur", "mirpur"),
            ("JOLSHIRI", "Jolshiri", "jolshiri"), ("SAVAR-DOHS", "Savar DOHS", "savar")
        ];

        private static readonly (string Username, string Role)[] Users =
        [
            ("purchase", "Purchase Officer"), ("store", "Store Manager"), ("receiver", "Receiver"),
            ("operations", "Operations Head"), ("accounts", "Accounts"), ("management", "Management")
        ];

        private static readonly (DocumentType Type, string[] Roles)[] Approvals =
        [
            (DocumentType.Purchase, ["Operations Head", "Accounts", "Management"])
        ];

        public sealed class Result
        {
            public List<string> Roles { get; } = [];
            public List<string> Stores { get; } = [];
            public List<DocumentType> Approvals { get; } = [];

            /// <summary>New users with their first password, which is not stored anywhere else.</summary>
            public List<(string Username, string Role, string Password)> Users { get; } = [];
        }

        private readonly ApplicationDbContext _context;

        public DefaultsSeeder(ApplicationDbContext context)
        {
            _context = context;
        }

        /// <param name="password">For every new user; a random one each when null.</param>
        public Task<Result> SeedAsync(string? password)
        {
            if (password is { Length: < 8 or > 72 })
                throw new ArgumentException("SeedDefaults:Password must be 8 to 72 characters.");
            return _context.ExecuteInTransactionAsync(() => SeedCoreAsync(password), default);
        }

        private async Task<Result> SeedCoreAsync(string? password)
        {
            var result = new Result();
            var permissions = await _context.Permissions.ToDictionaryAsync(p => p.Code, p => p.Id);
            var roles = await _context.Roles.ToDictionaryAsync(r => r.Name);
            foreach (var seed in Roles.Where(s => !roles.ContainsKey(s.Name)))
            {
                var role = new Role { Name = seed.Name, Description = seed.Description };
                foreach (var code in seed.Permissions.SelectMany(p => p))
                    role.RolePermissions.Add(new RolePermission { PermissionId = permissions[code] });
                _context.Roles.Add(role);
                roles[role.Name] = role;
                result.Roles.Add(role.Name);
            }

            var stores = await _context.Stores.Where(s => s.Type == StoreType.Sub).ToListAsync();
            var subStores = new List<(Store Store, string Username)>();
            foreach (var (code, name, username) in SubStores)
            {
                var store = stores.FirstOrDefault(s => s.Code == code || string.Equals(s.Name, name, StringComparison.OrdinalIgnoreCase));
                if (store == null)
                {
                    store = new Store { Code = code, Name = name, Type = StoreType.Sub };
                    _context.Stores.Add(store);
                    result.Stores.Add(name);
                }
                subStores.Add((store, username));
            }

            // The zones of Dhaka Cantonment, each with its own in-charge. --migrate-database adds the zones when
            // Dhaka Cantonment already exists; on a new database they are added here with it.
            var cantonment = subStores.Single(s => s.Store.Code == "DHAKA-CANTONMENT" || s.Username == "cantonment").Store;
            var zones = new List<(Store Store, string Username)>();
            foreach (var (code, name, username) in ApplicationDbContextInitialiser.CantonmentZones)
            {
                var zone = stores.FirstOrDefault(s => s.Code == code);
                if (zone == null)
                {
                    zone = new Store { Code = code, Name = name, Type = StoreType.Sub, ParentStore = cantonment, DepartmentId = cantonment.DepartmentId };
                    _context.Stores.Add(zone);
                    result.Stores.Add(name);
                }
                zones.Add((zone, username));
            }

            var taken = (await _context.Users.Select(u => u.Username).ToListAsync()).ToHashSet();
            void AddUser(string username, string fullName, string roleName, IEnumerable<Store> assigned)
            {
                if (!taken.Add(username)) return;
                var first = password ?? RandomNumberGenerator.GetString("abcdefghjkmnpqrstuvwxyzABCDEFGHJKLMNPQRSTUVWXYZ23456789", 12);
                var user = new User { Username = username, FullName = fullName, PasswordHash = BCrypt.Net.BCrypt.HashPassword(first) };
                user.UserRoles.Add(new UserRole { Role = roles[roleName] });
                foreach (var store in assigned) user.UserStores.Add(new UserStore { Store = store });
                _context.Users.Add(user);
                result.Users.Add((username, roleName, first));
            }

            // Only the head may settle shortages and damage of every sub-store.
            foreach (var (username, role) in Users)
                AddUser(username, role, role, role == "Operations Head" ? subStores.Concat(zones).Select(s => s.Store) : []);
            // The Dhaka Cantonment in-charge also looks after every zone under it.
            foreach (var (store, username) in subStores)
                AddUser(username, $"{store.Name} In-charge", "Sub-Store In-charge", store == cantonment ? [store, .. zones.Select(z => z.Store)] : [store]);
            foreach (var (zone, username) in zones)
                AddUser(username, $"{zone.Name} In-charge", "Sub-Store In-charge", [zone]);

            var configured = await _context.ApprovalSteps.Select(s => s.DocumentType).Distinct().ToListAsync();
            foreach (var (type, names) in Approvals.Where(a => !configured.Contains(a.Type)))
            {
                _context.ApprovalSteps.AddRange(names.Select((name, i) => new ApprovalStep { DocumentType = type, StepNumber = i + 1, Role = roles[name] }));
                result.Approvals.Add(type);
            }

            // A stock issue's Active lines go to one of these, chosen by the issuer. A distribution needs no approval.
            if (!await _context.ApprovalApprovers.AnyAsync(a => a.DocumentType == DocumentType.StockIssue))
            {
                var approvers = _context.Users.Local.Where(u => u.Username is "operations" or "management").ToList();
                approvers.AddRange(await _context.Users.Where(u => u.Username == "operations" || u.Username == "management").ToListAsync());
                foreach (var user in approvers.DistinctBy(u => u.Username))
                    _context.ApprovalApprovers.Add(new ApprovalApprover { DocumentType = DocumentType.StockIssue, User = user });
                if (approvers.Count > 0) result.Approvals.Add(DocumentType.StockIssue);
            }

            await _context.SaveChangesAsync();
            return result;
        }
    }
}
