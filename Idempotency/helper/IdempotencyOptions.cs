namespace Idempotency.helper;

public class IdempotencyOptions
{
    public string HeaderName { get; set; } = "Idempotency-Key";
    public TimeSpan? Ttl { get; set; } = TimeSpan.FromHours(24);
    public string[] Methods { get; set; } = new[] { "POST", "PUT", "PATCH", "DELETE" };

    public bool AppliesTo(string method) => Methods.Contains(method, StringComparer.OrdinalIgnoreCase);
}
