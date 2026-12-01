using FluentValidation;
using IMS.Application.Common.Exceptions;
using IMS.Application.Common.Interfaces;
using IMS.Domain.Entities.Catalog;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace IMS.Application.Features.Catalog.Categories.Commands
{
    // ============= SAVE (create when Id is 0; code is fixed afterwards) =============
    public class SaveCategoryCommand : IRequest<long>
    {
        public long Id { get; set; }
        public string Code { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public bool RequiresDistributionApproval { get; set; }
        public bool IsActive { get; set; } = true;
    }

    public class SaveCategoryCommandValidator : AbstractValidator<SaveCategoryCommand>
    {
        public SaveCategoryCommandValidator()
        {
            RuleFor(x => x.Code).NotEmpty().MaximumLength(30).When(x => x.Id == 0);
            RuleFor(x => x.Name).NotEmpty().MaximumLength(200);
        }
    }

    public class SaveCategoryCommandHandler : IRequestHandler<SaveCategoryCommand, long>
    {
        private readonly IApplicationDbContext _context;

        public SaveCategoryCommandHandler(IApplicationDbContext context)
        {
            _context = context;
        }

        public async Task<long> Handle(SaveCategoryCommand request, CancellationToken cancellationToken)
        {
            Category category;
            if (request.Id == 0)
            {
                var code = request.Code.Trim().ToUpperInvariant();
                if (await _context.Categories.AnyAsync(c => c.Code == code, cancellationToken))
                    throw new BadRequestException("Category code is already in use.");
                category = new Category { Code = code };
                _context.Categories.Add(category);
            }
            else
            {
                category = await _context.Categories.FirstOrDefaultAsync(c => c.Id == request.Id, cancellationToken)
                    ?? throw new NotFoundException(nameof(Category), request.Id);
            }

            category.Name = request.Name.Trim();
            category.RequiresDistributionApproval = request.RequiresDistributionApproval;
            category.IsActive = request.IsActive;
            await _context.SaveChangesAsync(cancellationToken);
            return category.Id;
        }
    }

    // ============= DELETE =============
    public class DeleteCategoryCommand : IRequest<bool>
    {
        public long Id { get; set; }
    }

    public class DeleteCategoryCommandHandler : IRequestHandler<DeleteCategoryCommand, bool>
    {
        private readonly IApplicationDbContext _context;

        public DeleteCategoryCommandHandler(IApplicationDbContext context)
        {
            _context = context;
        }

        public async Task<bool> Handle(DeleteCategoryCommand request, CancellationToken cancellationToken)
        {
            var category = await _context.Categories.FirstOrDefaultAsync(c => c.Id == request.Id, cancellationToken)
                ?? throw new NotFoundException(nameof(Category), request.Id);
            if (await _context.Items.AnyAsync(i => i.CategoryId == category.Id, cancellationToken))
                throw new BadRequestException("Category has items. Deactivate it instead.");

            _context.Categories.Remove(category);
            await _context.SaveChangesAsync(cancellationToken);
            return true;
        }
    }
}
