namespace Orderflow.Dispatches;

public sealed class WarehouseSettings
{
    public string? BaseUrl { get; init; }
    public string? Key { get; init; }
    public int TimeoutMs { get; init; } = 2_000;
    public int LeaseMs { get; init; } = 15_000;
    public bool Enabled => !string.IsNullOrWhiteSpace(BaseUrl);

    public void Validate()
    {
        if (!Enabled)
            return;
        if (!Uri.TryCreate(BaseUrl, UriKind.Absolute, out var uri) || uri.Scheme is not ("http" or "https") ||
            !string.IsNullOrEmpty(uri.UserInfo) || uri.PathAndQuery != "/" || uri.Fragment.Length != 0 || string.IsNullOrWhiteSpace(Key))
            throw new InvalidOperationException("Warehouse:BaseUrl must be an HTTP origin and Warehouse:Key is required.");
        if (TimeoutMs is < 100 or > 30_000 || LeaseMs < TimeoutMs + 500 || LeaseMs > 120_000)
            throw new InvalidOperationException("Warehouse timeout and lease settings are invalid.");
    }
}
