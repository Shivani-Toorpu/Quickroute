namespace QuickRoute.Models;

public class ShortUrl
{
    public long Id { get; set; }
    public string OriginalUrl { get; set; } = string.Empty;
    public string ShortCode { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public long HitCount { get; set; }
    public string? Alias { get; set; }
    public DateTime? ExpiresAt { get; set; }
    public DateTime? LastAccessedAt { get; set; }
}

public class DailyClicks
{
    public long LinkId { get; set; }
    public DateOnly Day { get; set; }
    public long Clicks { get; set; }
}
