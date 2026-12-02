using IMS.Domain.Common;
using IMS.Domain.Entities.Identity;
using IMS.Domain.Enums;

namespace IMS.Domain.Entities.Approvals
{
    /// <summary>Configuration: which role approves which step of a document type.</summary>
    public class ApprovalStep : Entity
    {
        public DocumentType DocumentType { get; set; }
        public int StepNumber { get; set; }
        public long RoleId { get; set; }
        public Role Role { get; set; } = null!;
    }

    /// <summary>The steps of one submission, copied from the configuration so later changes do not affect it.</summary>
    public class DocumentApprovalStep : Entity
    {
        public DocumentType DocumentType { get; set; }
        public long DocumentId { get; set; }
        public int Round { get; set; }
        public int StepNumber { get; set; }
        public long RoleId { get; set; }
        public Role Role { get; set; } = null!;

        /// <summary>Null while nobody has acted.</summary>
        public ApprovalAction? Action { get; set; }
        public long? ActedBy { get; set; }
    }

    /// <summary>Append-only record of every submit and decision.</summary>
    public class ApprovalHistory : Entity
    {
        public DocumentType DocumentType { get; set; }
        public long DocumentId { get; set; }
        public int Round { get; set; }
        public int? StepNumber { get; set; }
        public string? RoleName { get; set; }
        public ApprovalAction Action { get; set; }
        public long UserId { get; set; }
        public string UserName { get; set; } = string.Empty;
        public string? Remarks { get; set; }
        public DateTime ActedAt { get; set; }
    }

    /// <summary>A person the issuer of a stock issue may choose to approve its Active lines.</summary>
    public class ApprovalApprover : Entity
    {
        public DocumentType DocumentType { get; set; }
        public long UserId { get; set; }
        public User User { get; set; } = null!;
    }
}
