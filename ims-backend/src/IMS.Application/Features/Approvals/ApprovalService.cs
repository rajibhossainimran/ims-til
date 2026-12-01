using IMS.Application.Common.Exceptions;
using IMS.Application.Common.Interfaces;
using IMS.Domain.Entities.Approvals;
using IMS.Domain.Entities.Identity;
using IMS.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace IMS.Application.Features.Approvals
{
    /// <summary>
    /// Role-wise, step-by-step approval shared by all document types. It only adds changes to the context;
    /// the calling handler saves them together with the document.
    /// </summary>
    public class ApprovalService
    {
        private readonly IApplicationDbContext _context;
        private readonly ICurrentUserService _currentUser;

        public ApprovalService(IApplicationDbContext context, ICurrentUserService currentUser)
        {
            _context = context;
            _currentUser = currentUser;
        }

        public async Task StartAsync(DocumentType type, long documentId, int round, string? remarks, CancellationToken cancellationToken)
        {
            var user = await GetActorAsync(cancellationToken);
            var steps = await _context.ApprovalSteps
                .Where(s => s.DocumentType == type)
                .OrderBy(s => s.StepNumber)
                .ToListAsync(cancellationToken);
            if (steps.Count == 0)
                throw new BadRequestException($"No approval steps are configured for {type}.");

            _context.DocumentApprovalSteps.AddRange(steps.Select(s => new DocumentApprovalStep
            {
                DocumentType = type,
                DocumentId = documentId,
                Round = round,
                StepNumber = s.StepNumber,
                RoleId = s.RoleId
            }));
            AddHistory(type, documentId, round, null, ApprovalAction.Submitted, user, remarks);
        }

        /// <param name="preparers">Users who entered, edited or submitted the document; they may not decide on it.</param>
        /// <returns>True when the last step was approved.</returns>
        public async Task<bool> DecideAsync(DocumentType type, long documentId, int round, ApprovalAction action,
            string? remarks, IEnumerable<long?> preparers, CancellationToken cancellationToken)
        {
            var user = await GetActorAsync(cancellationToken);
            var steps = await _context.DocumentApprovalSteps
                .Include(s => s.Role)
                .Where(s => s.DocumentType == type && s.DocumentId == documentId && s.Round == round)
                .OrderBy(s => s.StepNumber)
                .ToListAsync(cancellationToken);
            var current = steps.FirstOrDefault(s => s.Action == null)
                ?? throw new BadRequestException("This document is not waiting for approval.");

            // Roles come from the database, not the token, so a removed role stops working at once.
            if (!user.UserRoles.Any(r => r.RoleId == current.RoleId || r.Role.Name == Role.WellKnown.SuperAdmin))
                throw new ForbiddenAccessException($"This step must be decided by the role {current.Role.Name}.");
            if (preparers.Contains(user.Id))
                throw new ForbiddenAccessException("You cannot decide on a document you prepared.");
            if (steps.Any(s => s.ActedBy == user.Id))
                throw new ForbiddenAccessException("You have already decided an earlier step of this document.");

            current.Action = action;
            current.ActedBy = user.Id;
            AddHistory(type, documentId, round, current, action, user, remarks);
            return action == ApprovalAction.Approved && current == steps[^1];
        }

        private async Task<User> GetActorAsync(CancellationToken cancellationToken) =>
            await _context.Users
                .Include(u => u.UserRoles).ThenInclude(r => r.Role)
                .FirstOrDefaultAsync(u => u.Id == _currentUser.UserId && u.IsActive, cancellationToken)
            ?? throw new UnauthorizedAccessException();

        private void AddHistory(DocumentType type, long documentId, int round, DocumentApprovalStep? step,
            ApprovalAction action, User user, string? remarks) =>
            _context.ApprovalHistories.Add(new ApprovalHistory
            {
                DocumentType = type,
                DocumentId = documentId,
                Round = round,
                StepNumber = step?.StepNumber,
                RoleName = step?.Role.Name,
                Action = action,
                UserId = user.Id,
                UserName = user.FullName ?? user.Username,
                Remarks = string.IsNullOrWhiteSpace(remarks) ? null : remarks.Trim(),
                ActedAt = DateTime.UtcNow
            });
    }
}
