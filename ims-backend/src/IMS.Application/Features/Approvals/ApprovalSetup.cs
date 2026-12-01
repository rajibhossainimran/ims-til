using FluentValidation;
using IMS.Application.Common.Exceptions;
using IMS.Application.Common.Interfaces;
using IMS.Domain.Constants;
using IMS.Domain.Entities.Approvals;
using IMS.Domain.Entities.Identity;
using IMS.Domain.Enums;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace IMS.Application.Features.Approvals
{
    public class ApprovalStepDto
    {
        public int StepNumber { get; set; }
        public long RoleId { get; set; }
        public string RoleName { get; set; } = string.Empty;
    }

    // ============= GET STEPS =============
    public class GetApprovalStepsQuery : IRequest<List<ApprovalStepDto>>
    {
        public DocumentType DocumentType { get; set; }
    }

    public class GetApprovalStepsQueryHandler : IRequestHandler<GetApprovalStepsQuery, List<ApprovalStepDto>>
    {
        private readonly IApplicationDbContext _context;

        public GetApprovalStepsQueryHandler(IApplicationDbContext context)
        {
            _context = context;
        }

        public Task<List<ApprovalStepDto>> Handle(GetApprovalStepsQuery request, CancellationToken cancellationToken) =>
            _context.ApprovalSteps.AsNoTracking()
                .Where(s => s.DocumentType == request.DocumentType)
                .OrderBy(s => s.StepNumber)
                .Select(s => new ApprovalStepDto { StepNumber = s.StepNumber, RoleId = s.RoleId, RoleName = s.Role.Name })
                .ToListAsync(cancellationToken);
    }

    // ============= SET STEPS =============
    /// <summary>Replaces all steps of a document type; the order of RoleIds is the approval order.</summary>
    public class SetApprovalStepsCommand : IRequest<bool>
    {
        public DocumentType DocumentType { get; set; }
        public List<long> RoleIds { get; set; } = new();
    }

    public class SetApprovalStepsCommandValidator : AbstractValidator<SetApprovalStepsCommand>
    {
        public SetApprovalStepsCommandValidator()
        {
            RuleFor(x => x.DocumentType).IsInEnum();
            RuleFor(x => x.RoleIds).NotEmpty().Must(ids => ids == null || ids.Distinct().Count() == ids.Count)
                .WithMessage("A role can be used in one step only.");
        }
    }

    public class SetApprovalStepsCommandHandler : IRequestHandler<SetApprovalStepsCommand, bool>
    {
        // An approver who cannot open the document would leave it stuck.
        private static readonly Dictionary<DocumentType, string> ViewModules = new()
        {
            [DocumentType.Purchase] = PermissionModules.Purchase,
            [DocumentType.StockIssue] = PermissionModules.StockIssue,
            [DocumentType.Distribution] = PermissionModules.Distribution
        };

        private readonly IApplicationDbContext _context;

        public SetApprovalStepsCommandHandler(IApplicationDbContext context)
        {
            _context = context;
        }

        public async Task<bool> Handle(SetApprovalStepsCommand request, CancellationToken cancellationToken)
        {
            var viewCode = PermissionCatalog.Code(ViewModules[request.DocumentType], PermissionActions.View);
            var roles = await _context.Roles
                .Where(r => request.RoleIds.Contains(r.Id))
                .Select(r => new
                {
                    r.Name,
                    CanView = r.Name == Role.WellKnown.SuperAdmin || r.RolePermissions.Any(p => p.Permission.Code == viewCode)
                })
                .ToListAsync(cancellationToken);
            if (roles.Count != request.RoleIds.Count)
                throw new BadRequestException("One or more roles do not exist.");
            var blind = roles.FirstOrDefault(r => !r.CanView);
            if (blind != null)
                throw new BadRequestException($"Role {blind.Name} needs the permission {viewCode} to approve.");

            var existing = await _context.ApprovalSteps
                .Where(s => s.DocumentType == request.DocumentType)
                .ToListAsync(cancellationToken);
            for (var i = 0; i < request.RoleIds.Count; i++)
            {
                var step = existing.FirstOrDefault(s => s.StepNumber == i + 1);
                if (step == null)
                {
                    step = new ApprovalStep { DocumentType = request.DocumentType, StepNumber = i + 1 };
                    _context.ApprovalSteps.Add(step);
                }
                step.RoleId = request.RoleIds[i];
            }
            _context.ApprovalSteps.RemoveRange(existing.Where(s => s.StepNumber > request.RoleIds.Count));

            await _context.SaveChangesAsync(cancellationToken);
            return true;
        }
    }
}
