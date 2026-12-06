# Trợ lý AI OraPos

## Cấu hình Groq

Trợ lý AI dùng các tool để tra cứu dữ liệu POS theo quyền và chi nhánh đăng nhập. AI có thể chuẩn bị đề xuất đơn hàng; thu ngân phải kiểm tra và bấm xác nhận trên thẻ đề xuất để tạo Draft. API key chỉ được cấu hình ở backend.

Khi chạy API trực tiếp trên máy phát triển, đặt cấu hình bằng .NET User Secrets:

```powershell
dotnet user-secrets set "Groq:Enabled" "true" --project src/POS.Api
dotnet user-secrets set "Groq:ApiKey" "YOUR_GROQ_API_KEY" --project src/POS.Api
dotnet user-secrets set "Groq:Model" "llama-3.3-70b-versatile" --project src/POS.Api
```

Khi chạy Docker, điền `GROQ_ENABLED`, `GROQ_API_KEY` và `GROQ_MODEL` trong `docker/dev/.env`. Môi trường production nên cấp `GROQ_API_KEY` qua secret store của máy chủ hoặc pipeline deploy.

Các biến `GEMINI_*` cũ không còn được đọc. Khi nâng cấp môi trường đang chạy, phải thêm bộ biến `GROQ_*`; không đổi tên rồi tái sử dụng Gemini key vì Groq yêu cầu API key riêng.

Trong ứng dụng, mở mục **Trợ lý AI** ở thanh điều hướng quản lý. Nếu chưa cấu hình Groq, POS vẫn khởi động bình thường và endpoint AI sẽ báo tính năng chưa bật.

Ngữ cảnh AI mặc định chỉ có **6 tin nhắn gần nhất (3 cặp hỏi/đáp)** và câu hỏi hiện tại. Đặt `Groq:MaxHistoryMessages=4` để giảm còn 2 cặp; chỉ chấp nhận 4 hoặc 6. Lịch sử đầy đủ vẫn lưu mã hóa trên máy để xem lại, nhưng không gửi toàn bộ lên model và không phát sinh lượt AI tóm tắt. Tin nhắn lịch sử gửi từ WPF được giới hạn 1.200 ký tự mỗi tin. Registry có 25 tool nhưng mỗi lượt chỉ gửi các schema liên quan (tối đa 4); luồng tra khách → đơn → hóa đơn chỉ gửi tool của bước đang cần. Luồng tạo proposal thông thường chỉ gửi `prepare_order_draft` và trả thẻ ngay khi tool thành công.

Với `openai/gpt-oss-20b`/`openai/gpt-oss-120b`, backend dùng `Groq:ReasoningEffort=low`, không trả reasoning cho client, giữ trần `Groq:MaxCompletionTokens=1200`. Backend không tự phát lại request khi model trả kết quả bị cắt dở, tránh gọi trùng tool. Các model khác không nhận tham số reasoning không tương thích.

## Đề xuất đơn hàng có xác nhận

`AiOrders:Enabled` trong `src/POS.Api/appsettings.json` bật tool `prepare_order_draft` (mặc định `true`). Có thể tắt riêng tool bằng biến môi trường `AiOrders__Enabled=false`, trong khi các tool tra cứu vẫn hoạt động. `StoreLayouts:AiToolsEnabled` bật hai tool chỉ đọc `get_product_locations` và `preview_picking_route` (mặc định `true`; biến môi trường `StoreLayouts__AiToolsEnabled`). Registry có 22 tool khi cả hai nhóm tắt, 24 khi chỉ layout bật, và 25 khi cả layout lẫn AI order bật.

Tạo đơn mặc định cho khách lẻ, không cần thành viên hoặc UUID khách hàng. `customerId` là tùy chọn; bỏ thuộc tính này khi chưa gắn khách. AI chỉ chuẩn bị đề xuất, người dùng kiểm tra và bấm **Xác nhận** mới tạo Draft.

Các câu như “tạo cho tui đơn hàng khách lẻ 1 gói mì Samyang”, “lập giúp mình một đơn” và “lấy cho tôi 2 Coca” được nhận diện là chuẩn bị đơn mới. “Khách lẻ” trong yêu cầu tạo đơn không chuyển sang luồng tra đơn cũ của khách hàng; lượt tạo đề xuất chỉ cần schema `prepare_order_draft`.

Tra sản phẩm bằng AI hoặc `GET /api/v1/ai/order-proposals/{id}/candidates?search=...` tìm theo mọi từ khóa, không phân biệt dấu và thứ tự; `Coca 330ml` khớp `Coca-Cola lon 330 ml`, `sua Vinamilk` khớp tên chứa “sữa” và thương hiệu “Vinamilk”. Dung tích vẫn phải khớp: không thay 330ml bằng 320ml/3300ml. Barcode/mã SKU chính xác được ưu tiên; chỉ tìm hàng đang bán trong chi nhánh được phép, tối đa 20 ứng viên. Nhiều SKU thì người dùng chọn; chưa xác định hàng thì chưa có giá/tồn kho, không coi là tồn bằng 0. Tìm POS thông thường giữ cách tìm chuỗi liền nhau.

Luồng AI tái sử dụng `ISkuRepository.GetPosCatalogAsync`, bật chế độ tìm linh hoạt sẵn có bằng `matchVietnameseWithoutAccents`. Chế độ này dùng full-text PostgreSQL `simple` trên tên/thương hiệu, chuẩn hóa dấu và tách chữ/số (`330ml` → `330 ml`), hỗ trợ tiền tố (`sua vina`) và xếp hạng kết quả. Migration `AddProductFullTextSearch` thêm `products.search_vector` tự cập nhật và chỉ mục GIN; không cần cài extension, không thêm lượt gọi model. Các từ khóa đều phải khớp; ký tự đặc biệt được xử lý như dữ liệu, không cho nhập toán tử tsquery tùy ý. Cách ánh xạ cột/index theo [tài liệu Npgsql](https://www.npgsql.org/efcore/mapping/full-text-search.html).

Áp dụng migration `AddAiOrderProposals` và `AddStoreLayoutPermissionDefaults` bằng quy trình migration hiện có trước khi dùng API mới. Migration quyền chỉ thêm các mặc định còn thiếu cho system roles: Owner/StoreManager quản lý layout; Cashier chỉ đọc layout/vị trí/tuyến. Nó giữ nguyên role tùy chỉnh và quyền ngoài module. Đăng nhập lại sau cập nhật để WPF nạp quyền mới. Nếu cập nhật DB thủ công:

```powershell
dotnet ef database update --project src/POS.Infrastructure --startup-project src/POS.Api
```

Ví dụ: **“Lấy 2 Coca và 1 sữa Vinamilk”** → thẻ đề xuất → chọn SKU nếu chưa rõ → kiểm tra giá, tồn và tổng dự kiến → **Xác nhận / Mở đơn**. Đề xuất hết hạn sau 10 phút và không giữ/trừ tồn. Giá, ưu đãi hoặc tồn thay đổi sẽ yêu cầu kiểm tra lại. Xác nhận lặp dùng cùng OrderId; thanh toán dùng lại Draft trong cashier và chỉ quy trình Paid mới trừ kho.

API proposal nằm tại `/api/v1/ai/order-proposals`: prepare, get, tìm candidates, select item, reject và confirm. Confirm là endpoint UI trực tiếp, không phải AI tool. Thay đổi số lượng Draft dùng `PUT /api/v1/orders/{id}/items/{skuId}` với số lượng tuyệt đối; `DELETE` xóa item. Các endpoint đều kiểm tra quyền backend; proposal còn kiểm tra owner, chi nhánh, ca, revision và thời hạn. Location là thông tin bổ sung; thiếu layout không chặn tạo Draft.

