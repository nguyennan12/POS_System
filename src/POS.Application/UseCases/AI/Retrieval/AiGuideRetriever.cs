using System.Text.RegularExpressions;
using static POS.Application.UseCases.AI.Retrieval.AiRetrievalText;

namespace POS.Application.UseCases.AI.Retrieval;

public sealed class AiGuideRetriever
{
    private const string Source = "docs/pos_business_logic.md";
    private static readonly (string[] Phrases, string[] Sections)[] Topics =
    [
        (["mo ca", "bat dau ca", "tien dau ca"], ["9.1", "9.2", "9.3"]),
        (["dong ca", "chot ca", "doi soat ket"], ["9.2", "9.3", "9.4"]),
        (["tao voucher", "tao khuyen mai", "cong don voucher", "cong don khuyen mai"], ["6.3", "6.4"]),
        (["hoan tien", "tra hang"], ["8.4", "8.8"])
    ];

    private readonly IReadOnlyDictionary<string, string> _sections = LoadSections();

    internal bool IsGuidance(string clause)
    {
        if (MatchesAny(clause, "lam sao", "lam the nao", "huong dan", "quy trinh", "thao tac",
            "can lam gi", "o dau de", "cac buoc"))
            return true;

        if (Matches(clause, "cach") && !Matches(clause, "cach day"))
            return true;

        return MatchesAny(clause, "nhu the nao", "nhu nao") &&
            Topics.Any(topic => MatchesAny(clause, topic.Phrases));
    }

    internal string Retrieve(IEnumerable<string> clauses)
    {
        var sections = Topics
            .Where(topic => clauses.Any(clause => MatchesAny(clause, topic.Phrases)))
            .SelectMany(topic => topic.Sections)
            .Distinct()
            .Where(_sections.ContainsKey)
            .Take(4)
            .Select(number => _sections[number]);
        var excerpts = string.Join("\n\n", sections);
        return excerpts.Length == 0 ? "" : $"Nguồn: {Source}\n{excerpts}";
    }

    private static Dictionary<string, string> LoadSections()
    {
        using var resource = typeof(AiGuideRetriever).Assembly.GetManifestResourceStream("POS.AI.BusinessGuide");
        if (resource is null)
            return [];

        using var reader = new StreamReader(resource);
        var document = reader.ReadToEnd();
        var sections = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (Match match in Regex.Matches(document, @"(?m)^### (?<number>\d+\.\d+) [^\r\n]+(?:\r?\n)(?:(?!^#{1,3} ).|\n)*"))
        {
            if (Topics.Any(topic => topic.Sections.Contains(match.Groups["number"].Value)))
                sections.Add(match.Groups["number"].Value, match.Value.Trim().TrimEnd('-').TrimEnd());
        }

        return sections;
    }
}
