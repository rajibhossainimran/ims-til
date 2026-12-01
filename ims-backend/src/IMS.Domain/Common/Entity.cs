namespace IMS.Domain.Common
{
    public abstract class Entity
    {
        public long Id { get; set; }
    }

    /// <summary>Filled by AuditableEntityInterceptor; handlers never set these.</summary>
    public interface IAuditableEntity
    {
        DateTime CreatedAt { get; set; }
        long? CreatedBy { get; set; }
        DateTime? UpdatedAt { get; set; }
        long? UpdatedBy { get; set; }
    }
}
