using System.Text.RegularExpressions;
using POS.Application.Abstractions.AI;
using static POS.Application.UseCases.AI.Retrieval.AiRetrievalText;
using static POS.Application.UseCases.AI.Tools.Common.AiToolNames;

namespace POS.Application.UseCases.AI.Retrieval;

public sealed partial class AiToolRetriever(IAiToolRegistry registry, AiGuideRetriever guides)
{
    internal const int MaxTools = 4;

    // Phrases are stored in the same unaccented form as normalized queries.
    // Strong phrases identify an intent. Single words are reserved for distinctive terms.
    private static readonly Intent[] Intents =
    [
        new("prepare_order_draft", ["tao don", "lap don", "len don", "chuan bi don", "them vao gio", "lay cho", "lay 1", "lay 2", "lay 3", "lay 4", "lay 5", "mua giup"]),
        new(GetProductLocations, ["vi tri san pham", "vi tri sku", "hang o dau", "san pham o dau", "o dau", "nam o ke", "ke nao", "tang ke nao", "tim vi tri", "o ke nao"], SearchProducts),
        new(PreviewPickingRoute, ["duong lay hang", "tuyen lay hang", "lo trinh lay", "chi duong lay", "lay hang tren ban do", "duong di lay"], SearchProducts),
        new(SearchProducts, ["tim san pham", "tra san pham", "tim mat hang", "ma vach", "barcode", "gia ban", "bao nhieu tien", "gia bao nhieu", "co ban", "co hang khong", "con hang"]),
        new(GetProductDetail, ["chi tiet san pham", "thong tin san pham", "thong tin mat hang", "quy doi", "bien the", "don vi goc", "thuong hieu", "quy cach", "thuoc danh muc"], SearchProducts),
        new(GetInventory, ["ton kho", "so ton", "so luong ton", "dinh muc ton", "ton toi thieu", "con lai bao nhieu", "con may", "con trong kho", "trong kho con"], SearchProducts),
        new(GetStockAlerts, ["canh bao kho", "canh bao ton", "canh bao", "ton thap", "gan het hang", "sap het hang", "sap het ton", "gan het ton", "duoi muc", "duoi nguong", "sap can hang"]),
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

    internal AiRetrievalResult Retrieve(string message, IReadOnlyList<AiConversationTurn> history, string? summary)
    {
        var normalized = Normalize(message);
        var padded = $" {normalized} ";
        if (IsGreeting(normalized))
            return new([], "", IsGreeting: true, IsGuidance: false, ExpandInventory: false, CustomerOrderLookup: false);

        var clauses = ClauseSeparator().Split(message)
            .Select(clause => $" {Normalize(clause)} ").ToArray();
        var guidance = clauses.Where(guides.IsGuidance).ToArray();
        var ranked = Rank(clauses.Except(guidance)).ToList();
        var containsId = Identifier().IsMatch(message);

        var goal = padded;
        var followUp = IsFollowUp(padded, ranked.Count == 0, containsId)
            || (guidance.Length == 0 && AnswersClarification(padded, history, ranked.Count == 0));
        if (followUp && (history.Count > 0 || !string.IsNullOrWhiteSpace(summary)))
        {
            var subjects = ranked.Select(intent => Subject(intent.Name)).Where(subject => subject is not null).ToHashSet();
            if (MatchesAny(padded, "loai lon", "loai chai", "loai hop", "con loai"))
                subjects.Add(SearchProducts);
            if (MatchesAny(padded, "duoi so", "duoi dien thoai", "so cuoi", "theo ten", "bang ten", "khach nay", "khach do", "khach ay"))
                subjects.Add(SearchCustomers);
            if (MatchesAny(padded, "don nay", "don do", "don tren", "phuong thuc thanh toan"))
                subjects.Add(ListOrders);

            var previousRequests = history.Where(turn => turn.Role == "user").Reverse().Select(turn => turn.Content);
            foreach (var request in previousRequests.Append(summary))
            {
                var previousText = $" {Normalize(request ?? "")} ";
                var priorClauses = ClauseSeparator().Split(request ?? "")
                    .Select(clause => $" {Normalize(clause)} ").Where(clause => !guides.IsGuidance(clause));
                var previous = Rank(priorClauses).ToArray();
                if (previous.Length == 0 ||
                    (subjects.Count > 0 && !previous.Any(intent => subjects.Contains(Subject(intent.Name)))))
                    continue;

                goal += previousText;
                if (guidance.Length == 0 && (ranked.Count == 0 || IsCustomerOrderLookup(previousText)))
                    ranked.AddRange(previous.Where(intent => subjects.Count == 0 ||
                        subjects.Contains(Subject(intent.Name)) || IsCustomerOrderLookup(previousText)));
                break;
            }
        }

        var directId = containsId && clauses.Count(clause => !string.IsNullOrWhiteSpace(clause)) == 1;
        var preparingOrder = ranked.Any(intent => intent.Name == "prepare_order_draft");
        var customerOrderLookup = !preparingOrder && !directId && IsCustomerOrderLookup(goal);
        var selected = ranked.Select(intent => intent.Name)
            .Concat(ranked.Where(intent => intent.Lookup is not null && !directId).Select(intent => intent.Lookup!))
            .Where(name => !customerOrderLookup || name is not (ListOrders or GetOrderDetail or SearchInvoices or GetInvoiceDetail))
            .Concat(customerOrderLookup ? new[] { SearchCustomers } : [])
            .Distinct(StringComparer.Ordinal)
            .Where(_definitions.ContainsKey)
            .Take(MaxTools)
            .Select(name => _definitions[name])
            .ToArray();

        // Availability can usually be answered by search_products alone. Allow the dedicated
        // inventory lookup on the next round if the search resolves a single SKU.
        var expandInventory = clauses.Except(guidance).Any(clause => MatchesAny(clause, "co hang", "con hang"));
        return new(selected, guides.Retrieve(guidance), IsGreeting: false,
            IsGuidance: guidance.Length > 0, ExpandInventory: expandInventory, CustomerOrderLookup: customerOrderLookup,
            OrderDetail: ranked.Any(intent => intent.Name == GetOrderDetail) || MatchesAny(goal, "thanh toan", "tra tien"),
            InvoiceSearch: ranked.Any(intent => intent.Name is SearchInvoices or GetInvoiceDetail),
            InvoiceDetail: ranked.Any(intent => intent.Name == GetInvoiceDetail),
            ItemsAndPaymentMethodsOnly: MatchesAny(goal, "phuong thuc thanh toan", "thanh toan bang", "tra bang") &&
                !MatchesAny(goal, "bao nhieu tien", "so tien", "gia", "giam gia", "thue", "phu phi", "tong tien",
                    "tong cong", "thanh tien", "chi tiet don", "tra lai", "tra thua",
                    "khi nao", "thoi diem", "luc may", "thanh toan luc"));
    }

    internal AiToolDefinition? Find(string name) => _definitions.GetValueOrDefault(name);

    private static bool IsCustomerOrderLookup(string text) =>
        MatchesAny(text, "don", "order", "hoa don", "bill", "bien lai")
        && MatchesAny(text, "khach", "thanh vien", "nguoi mua");

    private static IEnumerable<Intent> Rank(IEnumerable<string> clauses)
    {
        return clauses.SelectMany(clause => RankClause(clause))
            .GroupBy(match => match.Intent.Name, StringComparer.Ordinal)
            .OrderByDescending(group => group.Max(match => match.Score))
            .Select(group => group.First().Intent);
    }

    private static IEnumerable<(Intent Intent, int Score)> RankClause(string clause)
    {
        // Creation takes precedence over customer-order lookup. In particular,
        // "khách lẻ" describes the new order, not a customer whose old orders to search.
        var declinedCreation = MatchesAny(clause, "khong tao", "dung tao", "khong can tao", "khong lap", "dung lap", "khong len don",
            "khong mua", "dung mua", "khong lay", "dung lay", "khong ban cho", "dung ban cho");
        var promotionPreview = MatchesAny(clause, "tinh thu", "ap thu", "kiem tra dieu kien", "thu xem") ||
            BuyGetPromotion().IsMatch(clause);
        if (!declinedCreation && !promotionPreview &&
            (CreateOrderRequest().IsMatch(clause) || PurchaseItemsRequest().IsMatch(clause) ||
             MatchesAny(clause, "them vao gio", "mua giup", "lay cho")))
            return [(Intents[0], 10)];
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
                "prepare_order_draft" when declinedCreation || promotionPreview => 0,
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
                SearchCustomers when order && MatchesAny(clause, "khach", "thanh vien", "nguoi mua") => Math.Max(score, 4),
                GetOrderDetail when order && !invoice &&
                    MatchesAny(clause, "phuong thuc thanh toan", "thanh toan bang", "tra bang") => Math.Max(score, 4),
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
        SearchProducts or GetProductDetail or GetInventory or GetProductPromotions or GetStockHistory or GetProductLocations or PreviewPickingRoute => SearchProducts,
        SearchCustomers or GetCustomerDetail or GetCustomerLoyalty => SearchCustomers,
        ListOrders or GetOrderDetail or ValidateVoucher or PreviewOrderPromotions => ListOrders,
        SearchInvoices or GetInvoiceDetail => SearchInvoices,
        _ => null
    };

    private static bool IsFollowUp(string padded, bool hasNoIntent, bool containsId) =>
        MatchesAny(padded, "thi sao", "vua roi", "luc nay", "loai lon", "loai chai", "loai hop",
            "cai nay", "cai do", "san pham nay", "don nay", "don do", "don tren", "ma tren",
            "khach nay", "khach do", "khach ay", "nguoi do", "con loai", "voucher do", "voucher nay",
            "theo ten", "bang ten", "duoi so", "duoi dien thoai", "so cuoi", "ten do", "ten tren", "phuong thuc thanh toan nao") ||
        (hasNoIntent && padded.Length <= 80 &&
         (padded.StartsWith(" con ", StringComparison.Ordinal) || padded.StartsWith(" loai ", StringComparison.Ordinal) ||
          padded is " lon " or " chai " or " hop " or " goi " ||
          containsId || ShortCode().IsMatch(padded)));

    private static bool AnswersClarification(string padded, IReadOnlyList<AiConversationTurn> history, bool hasNoIntent)
    {
        if (padded.Length > 80 || padded.Count(character => character == ' ') > 9 ||
            history.LastOrDefault() is not { Role: "assistant", Content: { } text } || !text.Contains('?'))
            return false;

        var question = $" {Normalize(text)} ";
        if (hasNoIntent)
            return MatchesAny(question, "ma", "sku", "so dien thoai", "sdt", "so cuoi", "ten", "loai",
                "khach", "don", "voucher", "hoa don");

        return MatchesAny(question, "don", "hoa don") &&
            MatchesAny(padded, "hom nay", "hom qua", "ngay", "luc", "gio", "buoi sang", "buoi chieu", "ma don") &&
            !MatchesAny(padded, "khach", "nguoi mua", "doanh thu", "doanh so");
    }

    [GeneratedRegex(@"[?!;\r\n]+|(?<!\w)(?:và|va|đồng thời|dong thoi|kèm theo|kem theo)(?!\w)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex ClauseSeparator();

    [GeneratedRegex(@"(?:^| )(?:tao|lap|len|chuan bi)(?: (?:cho|giup|dum|ho|toi|tui|minh|em|anh|chi|ban|mot|cai))* don(?: hang)?(?: |$)", RegexOptions.CultureInvariant, 100)]
    private static partial Regex CreateOrderRequest();

    [GeneratedRegex(@"(?:^| )(?:lay|mua|ban cho)(?: (?:cho|giup|dum|ho|toi|tui|minh|em|anh|chi|ban))* (?:\d+|mot|hai|ba|bon|nam|sau|bay|tam|chin|muoi)(?: |$)", RegexOptions.CultureInvariant, 100)]
    private static partial Regex PurchaseItemsRequest();

    [GeneratedRegex(@"(?:^| )mua (?:\d+|mot|hai|ba) tang (?:\d+|mot|hai|ba)(?: |$)", RegexOptions.CultureInvariant, 100)]
    private static partial Regex BuyGetPromotion();

    [GeneratedRegex(@"(?<![\da-f])[\da-f]{8}(?:-[\da-f]{4}){3}-[\da-f]{12}(?![\da-f])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Identifier();

    [GeneratedRegex(@"^ (?:\d{8,15}|[a-f0-9]{8}|[a-z]{1,8} \d{1,12}|[a-z]{1,8}\d{1,12}) $", RegexOptions.CultureInvariant)]
    private static partial Regex ShortCode();

    [GeneratedRegex(@"^ (?!(?:co|hom nay|hien tai|cua hang|chi nhanh|dang|pos|shop) )\S+(?: \S+){0,5} (?:co|con) (?:khuyen mai|uu dai) ", RegexOptions.CultureInvariant)]
    private static partial Regex NamedProductPromotion();

    private sealed record Intent(string Name, string[] Phrases, string? Lookup = null);
}

internal sealed record AiRetrievalResult(
    IReadOnlyList<AiToolDefinition> Tools,
    string Guide,
    bool IsGreeting,
    bool IsGuidance,
    bool ExpandInventory,
    bool CustomerOrderLookup,
    bool OrderDetail = false,
    bool InvoiceSearch = false,
    bool InvoiceDetail = false,
    bool ItemsAndPaymentMethodsOnly = false);
