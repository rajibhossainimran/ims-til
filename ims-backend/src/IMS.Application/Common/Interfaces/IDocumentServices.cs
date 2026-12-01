namespace IMS.Application.Common.Interfaces
{
    public interface IDocumentNumberService
    {
        /// <summary>Next unique number, for example PUR-2026-000001. Failed saves may leave gaps.</summary>
        Task<string> NextAsync(string prefix, int year, CancellationToken cancellationToken);
    }

    /// <summary>Private files, reachable only through authorised endpoints.</summary>
    public interface IFileStorage
    {
        Task<string> SaveAsync(byte[] content, string extension, CancellationToken cancellationToken);
        Task<byte[]?> ReadAsync(string storedName, CancellationToken cancellationToken);
        void Delete(string storedName);
    }
}
