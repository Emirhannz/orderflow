using System.Text.RegularExpressions;

namespace Orderflow;

internal static partial class Input
{
    public static string Required(string? value, string field, int maxLength)
    {
        var clean = value?.Trim();
        if (string.IsNullOrEmpty(clean) || clean.Length > maxLength || clean.Any(char.IsControl))
            throw ApiFault.Invalid(field, $"Bu alan 1–{maxLength} karakter olmalıdır.");
        return clean;
    }

    public static string Sku(string? value)
    {
        var sku = Required(value, "sku", 32).ToUpperInvariant();
        if (!SkuPattern().IsMatch(sku))
            throw ApiFault.Invalid("sku", "Ürün kodu harf, rakam, kısa çizgi veya alt çizgi içerebilir.");
        return sku;
    }

    public static int Quantity(int quantity)
    {
        if (quantity is < 1 or > 1_000_000)
            throw ApiFault.Invalid("quantity", "Miktar 1 ile 1.000.000 arasında olmalıdır.");
        return quantity;
    }

    [GeneratedRegex("^[A-Z0-9_-]+$", RegexOptions.CultureInvariant)]
    private static partial Regex SkuPattern();
}
