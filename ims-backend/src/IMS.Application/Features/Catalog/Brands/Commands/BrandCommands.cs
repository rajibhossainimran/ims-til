using FluentValidation;
using IMS.Application.Common.Exceptions;
using IMS.Application.Common.Interfaces;
using IMS.Domain.Entities.Catalog;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace IMS.Application.Features.Catalog.Brands.Commands
{
    public class SaveBrandCommand : IRequest<long>
    {
        public long Id { get; set; }
        public string Name { get; set; } = string.Empty;
        public bool IsActive { get; set; } = true;
    }

    public class SaveBrandCommandValidator : AbstractValidator<SaveBrandCommand>
    {
        public SaveBrandCommandValidator() => RuleFor(x => x.Name).NotEmpty().MaximumLength(200);
    }

    public class SaveBrandCommandHandler : IRequestHandler<SaveBrandCommand, long>
    {
        private readonly IApplicationDbContext _context;
        public SaveBrandCommandHandler(IApplicationDbContext context) => _context = context;

        public async Task<long> Handle(SaveBrandCommand request, CancellationToken cancellationToken)
        {
            var name = request.Name.Trim();
            if (await _context.Brands.AnyAsync(b => b.Id != request.Id && b.Name.ToLower() == name.ToLower(), cancellationToken))
                throw new BadRequestException("Brand name is already in use.");

            Brand brand;
            if (request.Id == 0)
            {
                brand = new Brand();
                _context.Brands.Add(brand);
            }
            else
                brand = await _context.Brands.FirstOrDefaultAsync(b => b.Id == request.Id, cancellationToken)
                    ?? throw new NotFoundException(nameof(Brand), request.Id);

            brand.Name = name;
            brand.IsActive = request.IsActive;
            await _context.SaveChangesAsync(cancellationToken);
            return brand.Id;
        }
    }

    public class DeleteBrandCommand : IRequest<bool>
    {
        public long Id { get; set; }
    }

    public class DeleteBrandCommandHandler : IRequestHandler<DeleteBrandCommand, bool>
    {
        private readonly IApplicationDbContext _context;
        public DeleteBrandCommandHandler(IApplicationDbContext context) => _context = context;

        public async Task<bool> Handle(DeleteBrandCommand request, CancellationToken cancellationToken)
        {
            var brand = await _context.Brands.FirstOrDefaultAsync(b => b.Id == request.Id, cancellationToken)
                ?? throw new NotFoundException(nameof(Brand), request.Id);
            _context.Brands.Remove(brand);
            await _context.SaveChangesAsync(cancellationToken);
            return true;
        }
    }
}
