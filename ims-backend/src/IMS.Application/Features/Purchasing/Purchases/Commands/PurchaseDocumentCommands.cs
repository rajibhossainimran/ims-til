using FluentValidation;
using IMS.Application.Common.Exceptions;
using IMS.Application.Common.Interfaces;
using IMS.Domain.Entities.Purchasing;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace IMS.Application.Features.Purchasing.Purchases.Commands
{
    // ============= UPLOAD INVOICE =============
    public class UploadPurchaseInvoiceCommand : IRequest<long>
    {
        public const int MaxBytes = 10 * 1024 * 1024;

        public long PurchaseId { get; set; }
        public string FileName { get; set; } = string.Empty;
        public byte[] Content { get; set; } = [];
    }

    public class UploadPurchaseInvoiceCommandValidator : AbstractValidator<UploadPurchaseInvoiceCommand>
    {
        public UploadPurchaseInvoiceCommandValidator()
        {
            RuleFor(x => x.FileName).NotEmpty().MaximumLength(255);
            RuleFor(x => x.Content).Must(c => c.Length <= UploadPurchaseInvoiceCommand.MaxBytes)
                .WithMessage("The file is larger than 10 MB.");
            // The content decides, not the extension or the content type sent by the client.
            RuleFor(x => x.Content).Must(c => c.AsSpan().StartsWith("%PDF-"u8)).WithMessage("Only PDF files are allowed.");
        }
    }

    public class UploadPurchaseInvoiceCommandHandler : IRequestHandler<UploadPurchaseInvoiceCommand, long>
    {
        private readonly IApplicationDbContext _context;
        private readonly IFileStorage _storage;
        private readonly ICurrentUserService _currentUser;

        public UploadPurchaseInvoiceCommandHandler(
            IApplicationDbContext context, IFileStorage storage, ICurrentUserService currentUser)
        {
            _context = context;
            _storage = storage;
            _currentUser = currentUser;
        }

        public async Task<long> Handle(UploadPurchaseInvoiceCommand request, CancellationToken cancellationToken)
        {
            var purchase = await PurchaseLoader.GetEditableAsync(_context, request.PurchaseId, cancellationToken);
            if (purchase.Documents.Count >= 10)
                throw new BadRequestException("At most 10 files are allowed.");

            var storedName = await _storage.SaveAsync(request.Content, ".pdf", cancellationToken);
            var document = new PurchaseDocument
            {
                Purchase = purchase,
                FileName = Path.GetFileName(request.FileName),
                StoredName = storedName,
                Size = request.Content.Length,
                UploadedAt = DateTime.UtcNow,
                UploadedBy = _currentUser.UserId
            };
            _context.PurchaseDocuments.Add(document);
            purchase.LastEditedBy = _currentUser.UserId;
            purchase.Version++;
            try
            {
                await _context.SaveChangesAsync(cancellationToken);
            }
            catch
            {
                _storage.Delete(storedName);
                throw;
            }
            return document.Id;
        }
    }

    // ============= DELETE INVOICE =============
    public class DeletePurchaseInvoiceCommand : IRequest<bool>
    {
        public long PurchaseId { get; set; }
        public long DocumentId { get; set; }
    }

    public class DeletePurchaseInvoiceCommandHandler : IRequestHandler<DeletePurchaseInvoiceCommand, bool>
    {
        private readonly IApplicationDbContext _context;
        private readonly IFileStorage _storage;
        private readonly ICurrentUserService _currentUser;

        public DeletePurchaseInvoiceCommandHandler(
            IApplicationDbContext context, IFileStorage storage, ICurrentUserService currentUser)
        {
            _context = context;
            _storage = storage;
            _currentUser = currentUser;
        }

        public async Task<bool> Handle(DeletePurchaseInvoiceCommand request, CancellationToken cancellationToken)
        {
            var purchase = await PurchaseLoader.GetEditableAsync(_context, request.PurchaseId, cancellationToken);
            var document = purchase.Documents.FirstOrDefault(d => d.Id == request.DocumentId)
                ?? throw new NotFoundException(nameof(PurchaseDocument), request.DocumentId);

            _context.PurchaseDocuments.Remove(document);
            purchase.LastEditedBy = _currentUser.UserId;
            purchase.Version++;
            await _context.SaveChangesAsync(cancellationToken);
            _storage.Delete(document.StoredName);
            return true;
        }
    }

    // ============= DELETE DRAFT =============
    public class DeletePurchaseCommand : IRequest<bool>
    {
        public long Id { get; set; }
    }

    public class DeletePurchaseCommandHandler : IRequestHandler<DeletePurchaseCommand, bool>
    {
        private readonly IApplicationDbContext _context;
        private readonly IFileStorage _storage;

        public DeletePurchaseCommandHandler(IApplicationDbContext context, IFileStorage storage)
        {
            _context = context;
            _storage = storage;
        }

        public async Task<bool> Handle(DeletePurchaseCommand request, CancellationToken cancellationToken)
        {
            var purchase = await PurchaseLoader.GetEditableAsync(_context, request.Id, cancellationToken);
            if (purchase.Round > 0)
                throw new BadRequestException("A purchase that was submitted once cannot be deleted.");

            _context.Purchases.Remove(purchase);
            await _context.SaveChangesAsync(cancellationToken);
            foreach (var document in purchase.Documents)
                _storage.Delete(document.StoredName);
            return true;
        }
    }

    internal static class PurchaseLoader
    {
        public static async Task<Purchase> GetEditableAsync(
            IApplicationDbContext context, long id, CancellationToken cancellationToken)
        {
            var purchase = await context.Purchases.Include(p => p.Items).Include(p => p.Documents)
                .FirstOrDefaultAsync(p => p.Id == id, cancellationToken)
                ?? throw new NotFoundException(nameof(Purchase), id);
            if (!purchase.IsEditable)
                throw new BadRequestException($"A purchase in status {purchase.Status} cannot be changed.");
            return purchase;
        }
    }
}
