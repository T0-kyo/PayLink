using System.Net;


namespace PayLink.Host.Persistence;

public enum IdempotencyStatus
{
    Started,
    Completed,
    Failed
}

public class IdempotencyRecord
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public string Key { get; set; } = string.Empty;
    public string BodyHash { get; set; } = string.Empty;
    public IdempotencyStatus Status { get; set; }
    public string? ResponseBody { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}