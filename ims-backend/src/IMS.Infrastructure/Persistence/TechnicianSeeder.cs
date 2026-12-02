using System.Security.Cryptography;
using System.Text.RegularExpressions;
using IMS.Application.Features.Imports;
using IMS.Domain.Constants;
using IMS.Domain.Entities.Identity;
using IMS.Domain.Entities.Organization;
using Microsoft.EntityFrameworkCore;

namespace IMS.Infrastructure.Persistence
{
    /// <summary>
    /// Technicians from an Excel sheet (--seed-technicians, and --migrate-database from docs/data/technicians.xlsx),
    /// with the columns User name, Full Name, Mobile, Email and Stores. Each gets the Technician role, with the
    /// permissions of Receiver, and the stores named in the sheet; a slightly misspelt store name is still found.
    /// Adds only what is missing: an existing technician keeps everything and only gains a missing store.
    /// </summary>
    public partial class TechnicianSeeder
    {
        public const string RoleName = "Technician";

        /// <summary>First password of every new technician, unless SeedTechnicians:Password says otherwise.</summary>
        public const string DefaultPassword = "Army@1234";

        private readonly ApplicationDbContext _context;

        public TechnicianSeeder(ApplicationDbContext context)
        {
            _context = context;
        }

        public sealed class Result
        {
            public bool RoleAdded { get; set; }

            /// <summary>New users with their first password, which is not stored anywhere else.</summary>
            public List<(string Username, string FullName, string Password)> Users { get; } = [];
            public List<string> Existing { get; } = [];
            public int StoresAssigned { get; set; }

            /// <summary>Rows left out or changed, with the reason.</summary>
            public List<string> Notes { get; } = [];
        }

        [GeneratedRegex("^[a-z0-9._-]{3,100}$")]
        private static partial Regex ValidUsername();

        /// <param name="password">For every new user; the default password when null.</param>
        public Task<Result> SeedAsync(byte[] content, string? password)
        {
            password ??= DefaultPassword;
            if (password is { Length: < 8 or > 72 })
                throw new ArgumentException("SeedDefaults:Password must be 8 to 72 characters.");
            var lines = XlsxReader.Read(content);
            return _context.ExecuteInTransactionAsync(() => SeedCoreAsync(lines, password), default);
        }

        private async Task<Result> SeedCoreAsync(List<SheetLine> lines, string? password)
        {
            var result = new Result();
            var header = lines.FirstOrDefault(l => l.Cells.Values.Any(v => Is(v, "user name")))
                ?? throw new InvalidDataException("No header row with a \"User name\" column.");
            int Column(string name) => header.Cells.Where(c => Is(c.Value, name)).Select(c => c.Key).DefaultIfEmpty(-1).First();
            var (userColumn, nameColumn, mobileColumn, emailColumn) = (Column("user name"), Column("full name"), Column("mobile"), Column("email"));
            var storeColumn = Column("stores") >= 0 ? Column("stores") : Column("store");
            var stores = await _context.Stores.Where(s => s.IsActive).ToListAsync();
            List<long> StoresOf(SheetLine line, string username)
            {
                var found = new List<long>();
                if (storeColumn < 0) return found;
                foreach (var name in line[storeColumn].Split([',', ';', '/'], StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
                {
                    var store = FindStore(stores, name);
                    if (store == null) result.Notes.Add($"{username}: no store named \"{name}\", left without it.");
                    else if (!found.Contains(store.Id)) found.Add(store.Id);
                }
                return found;
            }

            var role = await _context.Roles.FirstOrDefaultAsync(r => r.Name == RoleName);
            if (role == null)
            {
                role = new Role { Name = RoleName, Description = "Field technician: confirms what is delivered to them" };
                foreach (var code in new[] { PermissionActions.View, PermissionActions.Receive }.Select(a => PermissionCatalog.Code(PermissionModules.Receiving, a)))
                    role.RolePermissions.Add(new RolePermission { PermissionId = await _context.Permissions.Where(p => p.Code == code).Select(p => p.Id).SingleAsync() });
                _context.Roles.Add(role);
                result.RoleAdded = true;
            }

            var usernames = (await _context.Users.Select(u => u.Username).ToListAsync()).ToHashSet();
            var technicians = await _context.Users.Include(u => u.UserStores)
                .Where(u => u.UserRoles.Any(r => r.Role.Name == RoleName)).ToDictionaryAsync(u => u.Username);
            var emails = (await _context.Users.Where(u => u.Email != null).Select(u => u.Email!).ToListAsync()).ToHashSet();
            foreach (var line in lines.Where(l => l.Number > header.Number))
            {
                var username = line[userColumn].ToLowerInvariant();
                var fullName = nameColumn < 0 ? "" : Regex.Replace(line[nameColumn], @"\s+", " ");
                if (username.Length == 0 && fullName.Length == 0) continue;
                if (!ValidUsername().IsMatch(username))
                {
                    result.Notes.Add($"Row {line.Number}: \"{line[userColumn]}\" is not a valid user name, left out.");
                    continue;
                }
                var storeIds = StoresOf(line, username);
                if (!usernames.Add(username))
                {
                    result.Existing.Add(username);
                    if (technicians.TryGetValue(username, out var existing))
                        foreach (var id in storeIds.Where(id => existing.UserStores.All(s => s.StoreId != id)))
                        {
                            existing.UserStores.Add(new UserStore { StoreId = id });
                            result.StoresAssigned++;
                        }
                    continue;
                }

                var email = emailColumn < 0 ? null : line[emailColumn].ToLowerInvariant();
                if (string.IsNullOrEmpty(email)) email = null;
                else if (email.Length > 200 || !email.Contains('@'))
                {
                    result.Notes.Add($"{username}: email \"{email}\" is not valid, saved without email.");
                    email = null;
                }
                else if (!emails.Add(email))
                {
                    result.Notes.Add($"{username}: email {email} is already in use, saved without email.");
                    email = null;
                }
                var mobile = mobileColumn < 0 ? null : line[mobileColumn];

                var first = password ?? RandomNumberGenerator.GetString("abcdefghjkmnpqrstuvwxyzABCDEFGHJKLMNPQRSTUVWXYZ23456789", 12);
                var user = new User
                {
                    Username = username,
                    FullName = fullName.Length == 0 ? null : fullName[..Math.Min(fullName.Length, 200)],
                    Email = email,
                    Mobile = string.IsNullOrEmpty(mobile) ? null : mobile[..Math.Min(mobile.Length, 30)],
                    PasswordHash = BCrypt.Net.BCrypt.HashPassword(first)
                };
                user.UserRoles.Add(new UserRole { Role = role });
                foreach (var id in storeIds)
                    user.UserStores.Add(new UserStore { StoreId = id });
                result.StoresAssigned += storeIds.Count;
                _context.Users.Add(user);
                result.Users.Add((username, fullName, first));
            }

            await _context.SaveChangesAsync();
            return result;
        }

        /// <summary>By name or code, ignoring case, spaces and punctuation; else the one name at most two letters off.</summary>
        private static Store? FindStore(List<Store> stores, string name)
        {
            static string Key(string s) => new(s.ToLowerInvariant().Where(char.IsLetterOrDigit).ToArray());
            var key = Key(name);
            if (key.Length == 0) return null;
            var exact = stores.FirstOrDefault(s => Key(s.Name) == key || Key(s.Code) == key);
            if (exact != null) return exact;
            var close = stores.Select(s => (Store: s, Distance: Distance(Key(s.Name), key))).Where(x => x.Distance <= 2).OrderBy(x => x.Distance).ToList();
            return close.Count == 1 || (close.Count > 1 && close[0].Distance < close[1].Distance) ? close[0].Store : null;
        }

        private static int Distance(string a, string b)
        {
            var row = Enumerable.Range(0, b.Length + 1).ToArray();
            for (var i = 1; i <= a.Length; i++)
            {
                var previous = row[0];
                row[0] = i;
                for (var j = 1; j <= b.Length; j++)
                {
                    var current = row[j];
                    row[j] = Math.Min(Math.Min(row[j] + 1, row[j - 1] + 1), previous + (a[i - 1] == b[j - 1] ? 0 : 1));
                    previous = current;
                }
            }
            return row[b.Length];
        }

        private static bool Is(string value, string name) =>
            string.Equals(Regex.Replace(value.Trim(), @"\s+", " "), name, StringComparison.OrdinalIgnoreCase);
    }
}
