using FluentValidation;
using IMS.Application.Common.Exceptions;
using IMS.Application.Common.Interfaces;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Unit = IMS.Domain.Entities.Catalog.Unit;

namespace IMS.Application.Features.Catalog.Units.Commands
{
    // ============= SAVE (create when Id is 0; code is fixed afterwards) =============
    public class SaveUnitCommand : IRequest<long>
    {
        public long Id { get; set; }
        public string Code { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public bool AllowsDecimal { get; set; }
        public bool IsActive { get; set; } = true;
    }

    public class SaveUnitCommandValidator : AbstractValidator<SaveUnitCommand>
    {
        public SaveUnitCommandValidator()
        {
            RuleFor(x => x.Code).NotEmpty().MaximumLength(30).When(x => x.Id == 0);
            RuleFor(x => x.Name).NotEmpty().MaximumLength(200);
        }
    }

    public class SaveUnitCommandHandler : IRequestHandler<SaveUnitCommand, long>
    {
        private readonly IApplicationDbContext _context;

        public SaveUnitCommandHandler(IApplicationDbContext context)
        {
            _context = context;
        }

        public async Task<long> Handle(SaveUnitCommand request, CancellationToken cancellationToken)
        {
            Unit unit;
            if (request.Id == 0)
            {
                var code = request.Code.Trim().ToUpperInvariant();
                if (await _context.Units.AnyAsync(u => u.Code == code, cancellationToken))
                    throw new BadRequestException("Unit code is already in use.");
                unit = new Unit { Code = code };
                _context.Units.Add(unit);
            }
            else
            {
                unit = await _context.Units.FirstOrDefaultAsync(u => u.Id == request.Id, cancellationToken)
                    ?? throw new NotFoundException(nameof(Unit), request.Id);
                // Existing fractional quantities would become invalid.
                if (unit.AllowsDecimal && !request.AllowsDecimal &&
                    await _context.Items.AnyAsync(i => i.BaseUnitId == unit.Id, cancellationToken))
                    throw new BadRequestException("Unit is in use and must keep allowing decimals.");
            }

            unit.Name = request.Name.Trim();
            unit.AllowsDecimal = request.AllowsDecimal;
            unit.IsActive = request.IsActive;
            await _context.SaveChangesAsync(cancellationToken);
            return unit.Id;
        }
    }

    // ============= DELETE =============
    public class DeleteUnitCommand : IRequest<bool>
    {
        public long Id { get; set; }
    }

    public class DeleteUnitCommandHandler : IRequestHandler<DeleteUnitCommand, bool>
    {
        private readonly IApplicationDbContext _context;

        public DeleteUnitCommandHandler(IApplicationDbContext context)
        {
            _context = context;
        }

        public async Task<bool> Handle(DeleteUnitCommand request, CancellationToken cancellationToken)
        {
            var unit = await _context.Units.FirstOrDefaultAsync(u => u.Id == request.Id, cancellationToken)
                ?? throw new NotFoundException(nameof(Unit), request.Id);
            if (await _context.Items.AnyAsync(i => i.BaseUnitId == unit.Id, cancellationToken) ||
                await _context.ItemUnits.AnyAsync(i => i.UnitId == unit.Id, cancellationToken))
                throw new BadRequestException("Unit is used by items. Deactivate it instead.");

            _context.Units.Remove(unit);
            await _context.SaveChangesAsync(cancellationToken);
            return true;
        }
    }
}
