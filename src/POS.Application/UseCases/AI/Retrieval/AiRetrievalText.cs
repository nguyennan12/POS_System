using System.Globalization;
using System.Text;

namespace POS.Application.UseCases.AI.Retrieval;

internal static class AiRetrievalText
{
    public static string Normalize(string value)
    {
        var result = new StringBuilder(value.Length);
        foreach (var rune in value.Normalize(NormalizationForm.FormD).EnumerateRunes())
        {
            if (Rune.GetUnicodeCategory(rune) == UnicodeCategory.NonSpacingMark)
                continue;

            var lower = Rune.ToLowerInvariant(rune);
            if (lower.Value == 'đ')
                result.Append('d');
            else if (Rune.IsLetterOrDigit(lower))
                result.Append(lower.ToString());
            else if (result.Length > 0 && result[^1] != ' ')
                result.Append(' ');
        }

        return result.ToString().TrimEnd();
    }

    public static bool Matches(string paddedText, string phrase) =>
        paddedText.Contains($" {phrase} ", StringComparison.Ordinal);

    public static bool MatchesAny(string paddedText, params string[] phrases) =>
        phrases.Any(phrase => Matches(paddedText, phrase));
}
