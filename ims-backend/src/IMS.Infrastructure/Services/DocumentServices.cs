using IMS.Application.Common.Interfaces;
using IMS.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;

namespace IMS.Infrastructure.Services
{
    public class DocumentNumberService : IDocumentNumberService
    {
        private readonly ApplicationDbContext _context;

        public DocumentNumberService(ApplicationDbContext context)
        {
            _context = context;
        }

        public async Task<string> NextAsync(string prefix, int year, CancellationToken cancellationToken)
        {
            // One atomic statement, so parallel requests never get the same number.
            var value = (await _context.Database.SqlQuery<long>($"""
                INSERT INTO number_sequences ("Prefix", "Year", "LastValue") VALUES ({prefix}, {year}, 1)
                ON CONFLICT ("Prefix", "Year") DO UPDATE SET "LastValue" = number_sequences."LastValue" + 1
                RETURNING "LastValue" AS "Value"
                """).ToListAsync(cancellationToken)).Single();
            return $"{prefix}-{year}-{value:D6}";
        }
    }

    public class LocalFileStorage : IFileStorage
    {
        private readonly string _root;

        public LocalFileStorage(IConfiguration configuration, IHostEnvironment environment)
        {
            var root = configuration["Storage:Root"];
            // App_Data is never served as static files.
            _root = Path.GetFullPath(string.IsNullOrWhiteSpace(root) ? Path.Combine("App_Data", "uploads") : root,
                environment.ContentRootPath);
        }

        private string PathOf(string storedName) => Path.Combine(_root, Path.GetFileName(storedName));

        public async Task<string> SaveAsync(byte[] content, string extension, CancellationToken cancellationToken)
        {
            Directory.CreateDirectory(_root);
            var storedName = $"{Guid.NewGuid():N}{extension}";
            await File.WriteAllBytesAsync(PathOf(storedName), content, cancellationToken);
            return storedName;
        }

        public async Task<byte[]?> ReadAsync(string storedName, CancellationToken cancellationToken)
        {
            var path = PathOf(storedName);
            return File.Exists(path) ? await File.ReadAllBytesAsync(path, cancellationToken) : null;
        }

        public void Delete(string storedName) => File.Delete(PathOf(storedName));
    }
}
