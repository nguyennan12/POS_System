using System.Globalization;
using System.Text.RegularExpressions;

namespace POS.Application.UseCases.AI.Orders;

public static partial class AiOrderInputNormalizer
{
    // Remove only a duplicated purchase count, never the inner pack size ("lốc 6 lon").
    public static string NormalizeQuery(string query, decimal quantity)
    {
        var match = CountBeforePackage().Match(query);
        if (!match.Success) return query;
        var text = match.Groups["count"].Value.ToLowerInvariant();
        var count = text switch { "một" => 1m, "hai" => 2m, "ba" => 3m, _ => -1m };
        if (count < 0 && !decimal.TryParse(text.Replace(',', '.'), NumberStyles.AllowDecimalPoint,
            CultureInfo.InvariantCulture, out count)) return query;
        return count == quantity ? match.Groups["query"].Value.Trim() : query;
    }

    [GeneratedRegex(@"^\s*(?<count>\d+(?:[.,]\d+)?|một|hai|ba)\s+(?<query>(?:lốc|loc|thùng|thung|vỉ|vi|kiện|kien|combo|bộ|bo)\s+.+)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, 100)]
    private static partial Regex CountBeforePackage();
}
