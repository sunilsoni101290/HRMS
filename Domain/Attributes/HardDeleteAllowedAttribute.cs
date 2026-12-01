namespace Domain.Attributes
{
    /// <summary>
    /// Marks a BaseEntity type whose rows may legitimately be physically deleted
    /// (technical/temporary data only). Every other BaseEntity is soft-deleted
    /// centrally by Infrastructure.SoftDelete.SoftDeleteProcessor, even when a
    /// service calls DbSet.Remove(). Do not put business or audit data here.
    /// </summary>
    [AttributeUsage(AttributeTargets.Class, Inherited = true)]
    public sealed class HardDeleteAllowedAttribute : Attribute { }
}
