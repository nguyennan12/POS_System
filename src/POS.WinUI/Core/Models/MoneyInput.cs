using System.Globalization;
using System.Text.RegularExpressions;

namespace POS.WinUI.Core.Models;

public static class MoneyInput
{
    public static bool TryParse(string? text, out decimal amount)
    {
        amount = 0;
        if (string.IsNullOrWhiteSpace(text) || !Regex.IsMatch(text, @"^[0-9,\.\s]+$")) return false;
        var digits = Regex.Replace(text, @"[,\.\s]", "");
        return decimal.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out amount);
    }
}
