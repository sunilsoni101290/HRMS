namespace Infrastructure.Interfaces
{
    /// <summary>Optional capability of the tenant service: who is performing the current request.</summary>
    public interface ICurrentUserProvider
    {
        string? GetUserId();
    }
}
