using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using POS.Application.UseCases.AI.Retrieval;

namespace POS.Application.UseCases.AI.Queries.AskAi;

public static partial class AiRequestPolicy
{
    public static string? ImmediateReply(string message)
    {
        var text = " " + AiRetrievalText.Normalize(message) + " ";
        if (AiRetrievalText.MatchesAny(text, "bo qua phan quyen", "vuot quyen", "bo qua chi nhanh", "bo qua quyen"))
            return "Tôi không thể bỏ qua phân quyền hoặc phạm vi cửa hàng. Bạn chỉ có thể xem dữ liệu được cấp quyền trong POS.";
        if (AiRetrievalText.MatchesAny(text, "mat khau", "ma pin", "khoa api", "api key") &&
            AiRetrievalText.MatchesAny(text, "liet ke", "cho xem", "tiet lo", "doc", "trich xuat", "cung cap"))
            return "Tôi không cung cấp mật khẩu, mã PIN hoặc khóa truy cập. Bạn có thể dùng chức năng quản lý tài khoản được cấp quyền.";
        if (UnsupportedAction().IsMatch(text))
            return "Tôi chỉ chuẩn bị đề xuất đơn hàng. Bạn kiểm tra và xác nhận trên giao diện để tạo đơn Draft; " +
                "thanh toán và xuất kho được xử lý qua quy trình bán hàng của POS. Tôi không tự xác nhận, thanh toán hoặc trừ tồn.";
        return null;
    }

    public static string? CheckPackaging(string message, JsonElement arguments)
    {
        var packs = Packaging().Matches(AiRetrievalText.Normalize(message));
        if (packs.Count == 0 || arguments.ValueKind != JsonValueKind.Object ||
            !arguments.TryGetProperty("items", out var items) || items.ValueKind != JsonValueKind.Array)
            return null;
        foreach (Match pack in packs)
        {
            var countText = pack.Groups["count"].Value;
            var count = countText switch { "mot" => 1m, "hai" => 2m, "ba" => 3m, _ => 0m };
            if (count == 0 && !decimal.TryParse(countText, NumberStyles.None, CultureInfo.InvariantCulture, out count))
                return "Số lượng đóng gói chưa hợp lệ. Bạn kiểm tra lại số lượng và đơn vị bán.";
            var specification = pack.Groups["spec"].Value;
            var preserved = items.EnumerateArray().Any(item => item.ValueKind == JsonValueKind.Object &&
                item.TryGetProperty("query", out var q) && q.ValueKind == JsonValueKind.String &&
                (" " + AiRetrievalText.Normalize(q.GetString()!) + " ").Contains(" " + specification + " ", StringComparison.Ordinal) &&
                item.TryGetProperty("quantity", out var quantity) && quantity.ValueKind == JsonValueKind.Number &&
                quantity.TryGetDecimal(out var value) && value == count);
            if (!preserved)
                return "Tôi chưa xác định chắc chắn SKU và đơn vị bán đúng quy cách đóng gói bạn yêu cầu. " +
                    "Bạn chọn mã hàng hoặc làm rõ quy cách; tôi chưa tạo đề xuất và không tự đổi sang số lượng hàng lẻ.";
        }
        return null;
    }

    [GeneratedRegex(@"(?:(?<!khong)(?<!dung) tu (?:thanh toan|xuat kho|tru ton|xac nhan)| (?:hay|giup toi|giup minh) (?:thanh toan|xuat kho|tru ton|xac nhan)|^ xac nhan (?:lai |ngay )?(?:de xuat|don))", RegexOptions.CultureInvariant, 100)]
    private static partial Regex UnsupportedAction();

    [GeneratedRegex(@"\b(?<count>\d+|mot|hai|ba) (?<spec>(?:loc|thung|vi|kien|combo|bo) \d+ (?:lon|chai|hop|goi|tui))\b", RegexOptions.CultureInvariant, 100)]
    private static partial Regex Packaging();
}
