using IMS.Application.Common.Exceptions;
using IMS.Application.Common.Interfaces;
using IMS.Domain.Entities.Organization;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace IMS.Application.Features.Organization.Departments.Commands
{
    public class SaveDepartmentCommand : SaveOrganizationUnitCommand, IRequest<long>
    {
    }

    public class SaveDepartmentCommandValidator : SaveOrganizationUnitValidator<SaveDepartmentCommand>
    {
    }

    public class SaveDepartmentCommandHandler : IRequestHandler<SaveDepartmentCommand, long>
    {
        private readonly IApplicationDbContext _context;

        public SaveDepartmentCommandHandler(IApplicationDbContext context)
        {
            _context = context;
        }

        public async Task<long> Handle(SaveDepartmentCommand request, CancellationToken cancellationToken)
        {
            Department department;
            if (request.Id == 0)
            {
                var code = request.NormalizedCode;
                if (await _context.Departments.AnyAsync(d => d.Code == code, cancellationToken))
                    throw new BadRequestException("Department code is already in use.");
                department = new Department { Code = code };
                _context.Departments.Add(department);
            }
            else
            {
                department = await _context.Departments.FirstOrDefaultAsync(d => d.Id == request.Id, cancellationToken)
                    ?? throw new NotFoundException(nameof(Department), request.Id);
            }

            department.Name = request.Name.Trim();
            department.IsActive = request.IsActive;
            await _context.SaveChangesAsync(cancellationToken);
            return department.Id;
        }
    }
}
