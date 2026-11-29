using System.Text.RegularExpressions;
using POS.Application.Abstractions.AI;
using static POS.Application.UseCases.AI.Retrieval.AiRetrievalText;
using static POS.Application.UseCases.AI.Tools.Common.AiToolNames;

namespace POS.Application.UseCases.AI.Retrieval;

public sealed partial class AiToolRetriever(IAiToolRegistry registry, AiGuideRetriever guides)
{
    internal const int MaxTools = 8;
    private const int MaxHistoryTurns = 4;
    private const int MaxHistoryTurnLength = 800;

    // Phrases are stored in the same unaccented form as normalized queries.
    // Strong phrases identify an intent. Single words are reserved for distinctive terms.
    private static readonly Intent[] Intents =
    [
        new(SearchProducts, ["tim san pham", "tra san pham", "tim mat hang", "ma vach", "barcode", "gia ban", "bao nhieu tien", "gia bao nhieu", "co ban", "co hang khong", "con hang"]),
        new(GetProductDetail, ["chi tiet san pham", "thong tin san pham", "thong tin mat hang", "quy doi", "bien the", "don vi goc", "thuong hieu", "quy cach", "thuoc danh muc"], SearchProducts),
        new(GetInventory, ["ton kho", "so ton", "so luong ton", "dinh muc ton", "ton toi thieu", "con lai bao nhieu", "con may", "con trong kho", "trong kho con"], SearchProducts),
        new(GetStockAlerts, ["canh bao kho", "canh bao ton", "canh bao", "ton thap", "gan het hang", "sap het hang", "duoi muc", "duoi nguong", "sap can hang"]),
        new(ListOrders, ["danh sach don", "liet ke don", "cac don", "don nao", "don da thanh toan", "don dang cho", "don nhap", "nhung don", "bao nhieu don"]),
        new(GetOrderDetail, ["chi tiet don", "noi dung don", "trang thai don", "trong don", "don gom", "don co nhung gi", "tong tien don", "giam gia da luu", "giam tren don"], ListOrders),
        new(SearchInvoices, ["tim hoa don", "tra hoa don", "liet ke hoa don", "nhung hoa don", "danh sach hoa don", "tim bill", "bill nao", "bien lai nao"]),
        new(GetInvoiceDetail, ["chi tiet hoa don", "noi dung hoa don", "hoa don gom", "chi tiet bill", "chi tiet bien lai", "co nhung mon", "in lai"], SearchInvoices),
        new(GetRevenueReport, ["doanh thu", "doanh so", "tien ban hang", "ban duoc bao nhieu tien", "thu ve bao nhieu", "tien ban duoc"]),
        new(GetTopSellingProducts, ["ban chay", "ban nhieu nhat", "ban tot nhat", "tieu thu nhieu", "an khach", "chay hang nhat"]),
        new(SearchCustomers, ["tim khach", "tim thanh vien", "tra khach", "so dien thoai", "so dt", "ma the thanh vien", "tra thanh vien"]),
        new(GetCustomerDetail, ["ho so", "chi tiet khach", "thong tin khach", "thong tin thanh vien", "lich su mua cua khach"], SearchCustomers),
        new(GetCustomerLoyalty, ["diem tich luy", "diem thuong", "hang thanh vien", "bac thanh vien", "quyen loi thanh vien", "so du diem", "bao nhieu diem", "may diem", "the thanh vien hang"], SearchCustomers),
        new(GetCurrentShift, ["ca lam", "ca ban", "ca hien tai", "ca dang mo", "dang trong ca", "dang co ca", "mo ca chua", "vao ca chua", "ca cua toi", "dang truc"]),
        new(ValidateVoucher, ["voucher", "coupon", "ma giam", "ma uu dai", "ma khuyen mai"], ListOrders),
        new(GetDashboardSummary, ["dashboard", "tong quan", "tong hop chi so", "tinh hinh cua hang", "tinh hinh kinh doanh", "chi so van hanh"]),
        new(GetSlowMovingProducts, ["cham luan chuyen", "ban cham", "e hang", "hang e", "nam kho lau", "lau khong ban", "lau khong ra hang", "lau chua ban", "ton lau"]),
        new(GetStockHistory, ["lich su kho", "lich su ton", "lich su nhap", "bien dong kho", "bien dong ton", "nhap xuat", "xuat nhap", "vao ra kho", "bien dong cua", "nhap hang lan nao"], SearchProducts),
        new(GetExpiringBatches, ["sap het han", "gan het han", "can date", "han su dung", "han dung", "lo nao het han", "lo sap", "hang het date", "lo het han"]),
        new(ListActivePromotions, ["khuyen mai", "khuyen mai gi", "uu dai", "uu dai gi", "giam gia", "chuong trinh dang chay", "chuong trinh nao"]),
        new(GetProductPromotions, ["uu dai cho sku", "khuyen mai theo sku", "uu dai san pham", "uu dai theo mat hang"], SearchProducts),
        new(PreviewOrderPromotions, ["tinh thu uu dai", "tinh thu giam", "ap thu", "mua 2 tang 1", "kiem tra dieu kien uu dai"], ListOrders)
    ];

    private readonly IReadOnlyDictionary<string, AiToolDefinition> _definitions =
        registry.GetAvailableTools().ToDictionary(tool => tool.Name, StringComparer.Ordinal);

    internal AiRetrievalResult Retrieve(string message, IReadOnlyList<AiConversationTurn> history)
    {
        var normalized = Normalize(message);
        var padded = $" {normalized} ";
        if (IsGreeting(normalized))
            return new([], [], "", IsGreeting: true, IsGuidance: false, ExpandInventory: false);

        var clauses = ClauseSeparator().Split(message)
            .Select(clause => $" {Normalize(clause)} ").ToArray();
        var guidance = clauses.Where(guides.IsGuidance).ToArray();
        var ranked = Rank(clauses.Except(guidance)).ToList();
        var containsId = Identifier().IsMatch(message);

        var context = Array.Empty<AiConversationTurn>();
        if (IsFollowUp(padded, ranked.Count == 0, containsId) ||
            (ranked.Count == 0 && guidance.Length == 0 && AnswersClarification(padded, history)))
        {
            var subjects = ranked.Select(intent => Subject(intent.Name)).Where(subject => subject is not null).ToHashSet();
            if (MatchesAny(padded, "loai lon", "loai chai", "loai hop", "con loai"))
                subjects.Add(SearchProducts);

            var previousUser = history.Select((turn, index) => (turn, index))
                .TakeLast(MaxHistoryTurns)
                .Where(item => item.turn.Role == "user")
                .Reverse();
            foreach (var (turn, index) in previousUser)
            {
                var previousText = $" {Normalize(turn.Content ?? "")} ";
                if (guides.IsGuidance(previousText))
                    continue;

                var previous = Rank([previousText])
                    .Where(intent => subjects.Count == 0 || subjects.Contains(Subject(intent.Name))).ToArray();
                if (previous.Length == 0)
                    continue;

                context = history.Skip(index).Take(2)
                    .TakeWhile((item, position) => position == 0 || item.Role == "assistant")
                    .Select(item => item.Content is { Length: > MaxHistoryTurnLength } content
                        ? item with { Content = content[..MaxHistoryTurnLength] }
                        : item)
                    .ToArray();
                if (ranked.Count == 0 && guidance.Length == 0)
                    ranked.AddRange(previous);
                break;
            }
        }

        var directId = containsId && clauses.Count(clause => !string.IsNullOrWhiteSpace(clause)) == 1;
        var selected = ranked.Select(intent => intent.Name)
            .Concat(ranked.Where(intent => intent.Lookup is not null && !directId).Select(intent => intent.Lookup!))
            .Distinct(StringComparer.Ordinal)
            .Where(_definitions.ContainsKey)
            .Take(MaxTools)
            .Select(name => _definitions[name])
            .ToArray();

        // Availability can usually be answered by search_products alone. Allow the dedicated
        // inventory lookup on the next round if the search resolves a single SKU.
        var expandInventory = clauses.Except(guidance).Any(clause => MatchesAny(clause, "co hang", "con hang"));
        return new(selected, context, guides.Retrieve(guidance), IsGreeting: false,
            IsGuidance: guidance.Length > 0, ExpandInventory: expandInventory);
    }

    internal AiToolDefinition? Find(string name) => _definitions.GetValueOrDefault(name);

    private static IEnumerable<Intent> Rank(IEnumerable<string> clauses)
    {
        return clauses.SelectMany(clause => RankClause(clause))
            .GroupBy(match => match.Intent.Name, StringComparer.Ordinal)
            .OrderByDescending(group => group.Max(match => match.Score))
            .Select(group => group.First().Intent);
    }

    private static IEnumerable<(Intent Intent, int Score)> RankClause(string clause)
    {
        var order = MatchesAny(clause, "don", "gio hang", "order");
        var invoice = MatchesAny(clause, "hoa don", "bill", "bien lai");
        var promotion = MatchesAny(clause, "khuyen mai", "uu dai", "giam gia", "tang 1");
        var voucher = MatchesAny(clause, "voucher", "coupon", "ma giam", "ma uu dai", "ma khuyen mai");
        var product = MatchesAny(clause, "sku", "san pham", "mat hang", "mon nay", "loai nay", "loai lon", "loai chai") ||
            MatchesAny(clause, "uu dai cho", "khuyen mai cho", "duoc uu dai", "duoc khuyen mai", "duoc giam") ||
            NamedProductPromotion().IsMatch(clause);
        var store = MatchesAny(clause, "cua hang", "chi nhanh", "hom nay", "dang co");
        var stockQuantity = MatchesAny(clause, "con bao nhieu", "het chua", "con khong");
        var matches = new List<(Intent Intent, int Score)>();
        foreach (var intent in Intents)
        {
            var score = intent.Phrases.Where(phrase => Matches(clause, phrase))
                .Select(phrase => 2 + phrase.Count(character => character == ' '))
                .DefaultIfEmpty().Max();

            score = intent.Name switch
            {
                SearchProducts when order || invoice ||
                    (MatchesAny(clause, "doanh thu", "doanh so", "tien ban duoc") && !product) => 0,
                GetInventory when stockQuantity && !order && !invoice &&
                    !MatchesAny(clause, "diem", "doanh thu", "tien", "voucher", "coupon", "ngay", "ca lam", "ca ban", "khach", "khuyen mai", "uu dai") => Math.Max(score, 3),
                PreviewOrderPromotions when order && promotion && !voucher &&
                    !MatchesAny(clause, "da luu", "da ap dung", "da giam", "hoa don") => Math.Max(score, 4),
                GetOrderDetail when order && !invoice &&
                    (MatchesAny(clause, "gom", "mat hang", "mon gi", "da luu", "da giam", "da ap dung") ||
                     Matches(clause, "chi tiet")) => Math.Max(score, 4),
                GetInvoiceDetail when invoice && MatchesAny(clause, "gom", "nhung gi", "mon gi", "chi tiet", "tung dong", "hang gi") => Math.Max(score, 4),
                GetProductPromotions when promotion && product && !order && !voucher => Math.Max(score, 4),
                ListActivePromotions when order || voucher || (product && !store) => 0,
                SearchCustomers when invoice => 0,
                _ => score
            };

            if (score > 0)
                matches.Add((intent, score));
        }

        if (matches.Count == 0)
        {
            var fallback = invoice ? SearchInvoices
                : order ? GetOrderDetail
                : MatchesAny(clause, "khach hang", "thanh vien") ? SearchCustomers
                : MatchesAny(clause, "tim", "sku", "san pham", "mat hang", "gia", "dang ban") ? SearchProducts
                : null;
            if (fallback is not null)
                matches.Add((Intents.Single(intent => intent.Name == fallback), 1));
        }

        return matches.OrderByDescending(match => match.Score).Take(3);
    }

    private static bool IsGreeting(string normalized) =>
        normalized is "chao" or "xin chao" or "chao ban" or "chao tro ly" or "hello" or "hi" or "helo"
            or "cam on" or "cam on ban" or "chao ad" or "xin chao ban" or "chao buoi sang"
            or "chao buoi trua" or "chao buoi chieu" or "chao buoi toi";

    private static string? Subject(string tool) => tool switch
    {
        SearchProducts or GetProductDetail or GetInventory or GetProductPromotions or GetStockHistory => SearchProducts,
        SearchCustomers or GetCustomerDetail or GetCustomerLoyalty => SearchCustomers,
        ListOrders or GetOrderDetail or ValidateVoucher or PreviewOrderPromotions => ListOrders,
        SearchInvoices or GetInvoiceDetail => SearchInvoices,
        _ => null
    };

    private static bool IsFollowUp(string padded, bool hasNoIntent, bool containsId) =>
        MatchesAny(padded, "thi sao", "vua roi", "luc nay", "loai lon", "loai chai", "loai hop",
            "cai nay", "cai do", "san pham nay", "don nay", "don do", "don tren", "ma tren",
            "khach nay", "khach do", "khach ay", "nguoi do", "con loai", "voucher do", "voucher nay") ||
        (hasNoIntent && padded.Length <= 80 &&
         (padded.StartsWith(" con ", StringComparison.Ordinal) || padded.StartsWith(" loai ", StringComparison.Ordinal) ||
          padded is " lon " or " chai " or " hop " or " goi " ||
          containsId || ShortCode().IsMatch(padded)));

    private static bool AnswersClarification(string padded, IReadOnlyList<AiConversationTurn> history)
    {
        if (padded.Length > 80 || padded.Count(character => character == ' ') > 9 ||
            history.LastOrDefault() is not { Role: "assistant", Content: { } text } || !text.Contains('?'))
            return false;

        var question = $" {Normalize(text)} ";
        return MatchesAny(question, "ban hoi", "ban can", "ban muon", "cho toi", "vui long", "ban chon", "ban co the") &&
            MatchesAny(question, "ma", "sku", "so dien thoai", "ten", "loai", "khach", "don", "voucher", "hoa don");
    }

    [GeneratedRegex(@"[?!;\r\n]+|(?<!\w)(?:và|va|đồng thời|dong thoi|kèm theo|kem theo)(?!\w)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex ClauseSeparator();

    [GeneratedRegex(@"(?<![\da-f])[\da-f]{8}(?:-[\da-f]{4}){3}-[\da-f]{12}(?![\da-f])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Identifier();

    [GeneratedRegex(@"^ (?:\d{8,15}|[a-z]{1,8} \d{1,12}|[a-z]{1,8}\d{1,12}) $", RegexOptions.CultureInvariant)]
    private static partial Regex ShortCode();

    [GeneratedRegex(@"^ (?!(?:co|hom nay|hien tai|cua hang|chi nhanh|dang|pos|shop) )\S+(?: \S+){0,5} (?:co|con) (?:khuyen mai|uu dai) ", RegexOptions.CultureInvariant)]
    private static partial Regex NamedProductPromotion();

    private sealed record Intent(string Name, string[] Phrases, string? Lookup = null);
}

internal sealed record AiRetrievalResult(
    IReadOnlyList<AiToolDefinition> Tools,
    IReadOnlyList<AiConversationTurn> History,
    string Guide,
    bool IsGreeting,
    bool IsGuidance,
    bool ExpandInventory);
