# Tổng quan tính năng Trợ lý AI OraPOS

## 1. Mục đích và phạm vi

Trợ lý AI giúp người dùng hỏi dữ liệu POS bằng tiếng Việt, tra cứu theo quyền và chi nhánh đăng nhập, đồng thời chuẩn bị đề xuất đơn hàng để thu ngân kiểm tra và xác nhận.

Các nhóm chức năng chính:

- **Tra cứu:** sản phẩm, giá bán, tồn kho, đơn hàng, hóa đơn, khách hàng và ca bán hàng.
- **Báo cáo:** doanh thu, hàng bán chạy, hàng bán chậm và tổng quan cửa hàng.
- **Khuyến mãi:** xem chương trình, kiểm tra voucher và tính thử ưu đãi.
- **Kho kệ:** tìm vị trí sản phẩm và gợi ý tuyến lấy hàng khi có dữ liệu layout.
- **Chuẩn bị đơn:** hiểu danh sách hàng, tìm SKU, hiển thị giá/tồn/tổng dự kiến và tạo Draft sau khi người dùng xác nhận.
- **Hướng dẫn sử dụng:** trả lời từ các trích đoạn hướng dẫn nghiệp vụ được hệ thống cung cấp.

Implementation hiện dùng **Groq** qua `IAiModelClient`. Model được cấu hình ở backend; các tài liệu cũ ghi Gemini cần được đọc theo kiến trúc và provider hiện tại.

## 2. Danh sách 25 tool

| STT | Tool | Chức năng |
|---:|---|---|
| 1 | `search_products` | Tìm sản phẩm theo tên, thương hiệu, mã SKU hoặc barcode. |
| 2 | `get_product_detail` | Xem thông tin chi tiết sản phẩm. |
| 3 | `get_inventory` | Tra tồn kho và định mức của SKU trong cửa hàng hiện tại. |
| 4 | `get_stock_alerts` | Xem cảnh báo tồn thấp và cảnh báo kho liên quan. |
| 5 | `list_orders` | Liệt kê, lọc đơn hàng trong phạm vi được phép. |
| 6 | `get_order_detail` | Xem mặt hàng, tổng tiền, trạng thái và các khoản thanh toán của đơn. |
| 7 | `search_invoices` | Tìm hóa đơn theo điều kiện tra cứu. |
| 8 | `get_invoice_detail` | Xem chi tiết hóa đơn. |
| 9 | `get_revenue_report` | Tra báo cáo doanh thu theo khoảng thời gian. |
| 10 | `get_top_selling_products` | Tra sản phẩm bán chạy. |
| 11 | `search_customers` | Tìm khách hàng hoặc thành viên. |
| 12 | `get_customer_detail` | Xem thông tin khách hàng theo quyền. |
| 13 | `get_customer_loyalty` | Tra điểm tích lũy, hạng và thông tin thành viên. |
| 14 | `get_current_shift` | Xem ca bán hàng hiện tại. |
| 15 | `validate_voucher` | Kiểm tra voucher với đơn hàng cụ thể. |
| 16 | `get_dashboard_summary` | Tổng hợp các chỉ số vận hành cửa hàng. |
| 17 | `get_slow_moving_products` | Tra sản phẩm bán chậm hoặc chậm luân chuyển. |
| 18 | `get_stock_history` | Tra lịch sử và biến động nhập/xuất kho. |
| 19 | `get_expiring_batches` | Tra các lô hàng sắp hết hạn. |
| 20 | `list_active_promotions` | Liệt kê chương trình khuyến mãi đang hoạt động. |
| 21 | `get_product_promotions` | Tra ưu đãi có thể áp dụng cho SKU. |
| 22 | `preview_order_promotions` | Tính thử ưu đãi cho đơn, không tự áp dụng vào đơn. |
| 23 | `get_product_locations` | Tra vị trí hàng trong layout đang hoạt động. |
| 24 | `preview_picking_route` | Gợi ý tuyến đi lấy hàng từ dữ liệu layout. |
| 25 | `prepare_order_draft` | Lưu đề xuất đơn hàng, chờ người dùng kiểm tra và xác nhận. |

Tool 1–24 phục vụ tra cứu/preview. Tool 25 có ghi dữ liệu **đề xuất**, nhưng không trực tiếp tạo `Order`.

Số tool trong registry phụ thuộc cấu hình:

| Layout AI | AI Order | Số tool |
|---|---|---:|
| Tắt | Tắt | 22 |
| Tắt | Bật | 23 |
| Bật | Tắt | 24 |
| Bật | Bật | 25 |

Registry là danh sách khả năng của hệ thống. Mỗi lượt chỉ gửi các schema liên quan, tối đa 4; có schema không có nghĩa là tài khoản được phép thực thi tool đó.

## 3. Kiến trúc xử lý

```mermaid
flowchart TD
    U[Người dùng trong WPF] --> A[API hỏi đáp AI]
    A --> R[Nhận diện ý định và chọn tool]
    R --> M[Model qua Groq]
    M -->|Yêu cầu gọi tool| E[Executor và kiểm tra quyền]
    E --> S[Query hoặc service nghiệp vụ]
    S --> D[(PostgreSQL)]
    D --> S
    S --> E
    E -->|Kết quả tra cứu| M
    M -->|Câu trả lời| U
    E -->|Đề xuất đơn có cấu trúc| C[Thẻ đề xuất trên WPF]
    C -->|Người dùng bấm xác nhận| F[API xác nhận trực tiếp]
    F --> O[Kiểm tra lại và tạo Draft trong transaction]
```

Các thành phần chính:

- `AiAssistantViewModel`: gửi câu hỏi, lấy lịch sử gần nhất, nhận phản hồi và hiển thị thẻ đề xuất.
- `AiToolRetriever`: nhận diện ý định, dùng ngữ cảnh gần nhất và chọn schema phù hợp.
- `AskAiQueryHandler`: điều phối model/tool, giới hạn vòng gọi và trả phản hồi.
- `GroqClient`: gửi request đến provider, đọc tool calls và ánh xạ lỗi về thông báo an toàn.
- Registry/executor/audit: quản lý tool, kiểm tra đầu vào/quyền và ghi nhận thực thi.
- Các query/service Application: xử lý nghiệp vụ, dùng lại các repository và service POS hiện có.

Tra cứu có thể cần nhiều bước, chẳng hạn tìm khách → tìm đơn → xem chi tiết. Với đề xuất đơn thành công, backend trả thẻ có cấu trúc ngay, không cần thêm lượt model chỉ để viết lại nội dung thẻ.

## 4. Luồng tạo đơn hàng có xác nhận

Ví dụ: **“Tạo cho tui đơn hàng khách lẻ 1 gói mì Samyang.”**

1. Hệ thống nhận diện yêu cầu chuẩn bị đơn và cung cấp tool `prepare_order_draft`.
2. Model chuyển danh sách hàng thành các mục `query` và `quantity`.
3. Backend lấy nhân viên, chi nhánh, quyền và ca đang mở từ phiên đăng nhập; không lấy các giá trị này do model tự cung cấp.
4. Backend tìm SKU, đọc giá/tồn và tính preview bằng service khuyến mãi hiện có.
5. WPF hiển thị thẻ đề xuất. Nếu nhiều SKU hoặc chưa tìm thấy hàng, người dùng tìm/chọn lại sản phẩm.
6. Người dùng kiểm tra quy cách, số lượng, giá và tổng tiền rồi bấm **Xác nhận / Mở đơn**.
7. Backend kiểm tra lại quyền, ca, thời hạn, revision, trạng thái hàng, giá, tồn và tổng tiền; sau đó tạo Draft trong một transaction.
8. WPF nạp Draft vào giỏ bằng `CurrentDraftOrderId`. Checkout dùng lại đơn này thay vì tạo đơn lần hai.
9. Người dùng thanh toán qua quy trình POS. Kho chỉ bị trừ qua luồng thanh toán thành công hiện có.

### Trạng thái đề xuất

| Trạng thái | Ý nghĩa |
|---|---|
| `NeedsSelection` | Còn mặt hàng chưa được xác định hoặc chưa đủ điều kiện xác nhận. |
| `Pending` | Các mặt hàng đã được xác định, chờ người dùng xác nhận. |
| `Committed` | Đã tạo Draft và lưu `CommittedOrderId`. |
| `Rejected` | Người dùng đã hủy đề xuất. |
| `Expired` | Đề xuất đã hết thời hạn. |

### Nguyên tắc nghiệp vụ

- **Khách lẻ không cần thành viên hoặc UUID khách hàng.** `customerId` là tùy chọn.
- Prepare cần ca Open hợp lệ của nhân viên và quyền `orders:create_own`.
- Đề xuất hiện có thời hạn 10 phút; chưa giữ hoặc trừ tồn kho.
- Giá, tồn, khuyến mãi hoặc tổng tiền thay đổi có thể yêu cầu kiểm tra và xác nhận lại.
- Confirm lặp lại đề xuất đã tạo đơn trả về cùng đơn; revision ngăn xác nhận preview cũ.
- AI không có tool tự xác nhận đơn, checkout, thanh toán hoặc điều chỉnh tồn kho.
- Thiếu vị trí kệ không ngăn tạo Draft khi các điều kiện bán hàng hợp lệ.

## 5. Cách tìm sản phẩm và chọn SKU

Luồng AI dùng lại `ISkuRepository.GetPosCatalogAsync`, không có một catalog riêng cho chatbot.

Thứ tự tìm của đề xuất đơn:

1. Barcode chính xác.
2. Mã SKU chính xác.
3. Tìm tên/thương hiệu trong chi nhánh; trong các kết quả tìm được, ưu tiên tên chuẩn hóa trùng query.

Chế độ tìm AI hỗ trợ không dấu, không phân biệt hoa/thường, nhiều từ khóa, đảo thứ tự và tách chữ/số như `330ml` → `330 ml`. Backend có `search_vector` và chỉ mục GIN; full-text PostgreSQL bổ trợ xếp hạng, còn điều kiện khớp từng từ vẫn quyết định tập kết quả để giữ đúng dung tích và dấu câu. Không nên hiểu đây là cơ chế tự sửa mọi lỗi chính tả hoặc tự suy đoán sản phẩm gần giống.

Ví dụ:

| Nội dung nhập | Cách xử lý |
|---|---|
| `sua Vinamilk` | Có thể khớp tên chứa “sữa” và thương hiệu Vinamilk dù không liền nhau. |
| `330 ml Coca` | Tìm các từ khóa và dung tích, không bắt buộc đúng thứ tự tên hàng. |
| Barcode hoặc SKU đầy đủ | Ưu tiên khớp chính xác. |
| Nhiều loại sữa Vinamilk | Trả ứng viên, người dùng chọn loại cụ thể. |
| Không có quy cách yêu cầu | Báo chưa tìm thấy, không tự đổi 330ml thành 320ml. |

Mỗi lần tìm ứng viên đề xuất trả tối đa 20 kết quả. Khi chưa chọn được SKU, giao diện chưa có giá/tồn đã xác thực; trạng thái này không đồng nghĩa hàng có tồn bằng 0.

Nếu chỉ có một SKU phù hợp, backend có thể tự resolve. Người dùng vẫn cần kiểm tra thẻ trước khi xác nhận, đặc biệt với **lon, lốc, thùng, gói và hộp**. Prompt và policy hiện đã có kiểm tra một số yêu cầu đóng gói; chưa nên coi đó là bộ quy đổi đơn vị bán hàng tổng quát.

## 6. Phân quyền, bảo mật và kiểm soát dữ liệu

- Backend kiểm tra quyền nghiệp vụ và phạm vi chi nhánh tại query/command; model không có quyền vượt các kiểm tra này.
- Proposal được ràng buộc với nhân viên, cửa hàng và ca tạo đề xuất; các thao tác còn kiểm tra thời hạn và revision.
- Executor kiểm tra tool được cung cấp ở lượt đó và validate arguments trước khi chạy.
- API key Groq chỉ cấu hình ở backend, không đưa vào ứng dụng desktop.
- Lịch sử chat trên máy được lưu mã hóa và tách theo tài khoản/chi nhánh.
- Audit ghi metadata thực thi và các thao tác đề xuất như prepare, chọn hàng, confirm, reject, expire và failure; tránh lưu toàn bộ prompt vào audit nghiệp vụ.
- Policy có thể trả lời trực tiếp để từ chối yêu cầu vượt quyền, tiết lộ bí mật hoặc tự thực hiện thao tác thanh toán/xuất kho.
- Dữ liệu hiện tại phải lấy từ tool; lịch sử hội thoại chỉ hỗ trợ xác định ngữ cảnh.

## 7. Tối ưu token và số lần gọi model

| Cơ chế | Hành vi hiện tại |
|---|---|
| Lịch sử | Mặc định 6 tin nhắn gần nhất, tương đương 3 cặp hỏi/đáp, cộng câu hỏi hiện tại; backend còn giới hạn cửa sổ theo kích thước. |
| Cấu hình lịch sử | `Groq:MaxHistoryMessages` nhận 4 hoặc 6. |
| Nội dung lịch sử từ WPF | Giới hạn 1.200 ký tự mỗi tin lịch sử. |
| Tóm tắt lịch sử | Không phát sinh lượt model để tóm tắt. |
| Schema tool | Chọn theo ý định, tối đa 4; các lượt tiếp theo có thể đổi tool theo bước đang cần. |
| Tạo đề xuất | Thông thường một lượt model để phát sinh tool call; trả thẻ ngay khi tool thành công. |
| Output | Mặc định `MaxCompletionTokens = 1200`. |
| GPT-OSS hỗ trợ reasoning | Dùng `ReasoningEffort = low`, không trả reasoning cho client; không gửi tham số này cho model không tương thích. |
| Kết quả bị cắt dở | Không tự phát lại request model để tránh gọi trùng tool. |

Một câu hỏi tra cứu phức tạp vẫn có thể cần nhiều lượt model. Giới hạn lịch sử cũng có nghĩa trợ lý có thể hỏi lại thông tin từ quá nhiều lượt trước; toàn bộ lịch sử xem trên màn hình không đồng nghĩa toàn bộ nội dung được gửi lên model.

## 8. Ví dụ sử dụng

| Nhu cầu | Câu ví dụ |
|---|---|
| Tìm hàng | “Tìm sản phẩm mì Samyang.” |
| Tồn kho | “SKU này còn bao nhiêu trong kho?” |
| Cảnh báo | “Có mặt hàng nào dưới định mức tồn không?” |
| Doanh thu | “Doanh thu hôm nay bao nhiêu?” |
| Đơn hàng | “Cho xem chi tiết đơn có mã …” |
| Khách hàng | “Tìm khách theo số điện thoại …” |
| Khuyến mãi | “Hiện có chương trình khuyến mãi nào?” |
| Vị trí | “Sản phẩm này ở kệ nào?” |
| Tạo đơn | “Tạo cho tui đơn hàng khách lẻ 1 gói mì Samyang.” |

Các ví dụ phụ thuộc danh mục và quyền thực tế. Khi hỏi tiếp “SKU này”, “khách này” hoặc “đơn này”, cần có đối tượng đã được xác định trong ngữ cảnh gần nhất.

## 9. Cấu hình và API liên quan

### Cấu hình backend

| Khóa | Mục đích |
|---|---|
| `Groq:Enabled` | Bật kết nối AI. |
| `Groq:ApiKey` | Khóa truy cập provider, cấp qua secret store hoặc biến môi trường. |
| `Groq:Model` | Model đang sử dụng, ví dụ `openai/gpt-oss-20b` nếu được môi trường hỗ trợ. |
| `Groq:MaxHistoryMessages` | Cửa sổ lịch sử: 4 hoặc 6. |
| `Groq:MaxCompletionTokens` | Trần output, mặc định 1200. |
| `Groq:ReasoningEffort` | Mức reasoning cho các model GPT-OSS được adapter hỗ trợ. |
| `AiOrders:Enabled` | Bật tool chuẩn bị đề xuất đơn. |
| `StoreLayouts:AiToolsEnabled` | Bật hai tool vị trí/tuyến lấy hàng. |

Biến môi trường .NET thay dấu `:` bằng `__`, ví dụ `Groq__Enabled=true`. Docker Compose có thể ánh xạ từ các biến `GROQ_ENABLED`, `GROQ_API_KEY`, `GROQ_MODEL`. Không đưa khóa thật vào tài liệu hoặc source được chia sẻ.

### API chính

| Method | Endpoint | Mục đích |
|---|---|---|
| POST | `/api/v1/ai/ask` | Gửi câu hỏi và ngữ cảnh gần nhất. |
| POST | `/api/v1/ai/order-proposals` | Chuẩn bị đề xuất qua API. |
| GET | `/api/v1/ai/order-proposals/{id}` | Lấy/cập nhật trạng thái đề xuất. |
| GET | `/api/v1/ai/order-proposals/{id}/candidates?search=...` | Tìm ứng viên SKU. |
| PUT | `/api/v1/ai/order-proposals/{id}/items/{itemId}/selection` | Chọn SKU cho một dòng hàng. |
| POST | `/api/v1/ai/order-proposals/{id}/confirm` | Người dùng xác nhận tạo Draft. |
| POST | `/api/v1/ai/order-proposals/{id}/reject` | Hủy đề xuất. |
| PUT | `/api/v1/orders/{id}/items/{skuId}` | Đặt số lượng tuyệt đối cho mặt hàng trong Draft. |
| DELETE | `/api/v1/orders/{id}/items/{skuId}` | Xóa mặt hàng khỏi Draft. |

Confirm là endpoint giao diện gọi trực tiếp, không phải tool của model. Các thay đổi schema liên quan gồm migration proposal, quyền layout mặc định và full-text sản phẩm; hướng dẫn triển khai chi tiết nằm trong [tài liệu AI hiện có](ai_assistant.md).

## 10. Kiểm thử và các điểm cần hoàn thiện

### Checklist nghiệm thu

- [ ] Các câu tạo đơn tự nhiên được nhận diện đúng, không nhầm với tra đơn cũ của khách.
- [ ] SKU chính xác được resolve đúng; nhiều kết quả bắt người dùng chọn.
- [ ] Không được chọn SKU của cửa hàng khác hoặc hàng ngừng bán.
- [ ] Chưa mở ca/không có quyền thì không tạo được đề xuất hoặc Draft.
- [ ] Đề xuất hết hạn, revision cũ, giá/tồn/tổng tiền thay đổi được xử lý đúng.
- [ ] Double-click/retry không tạo hai Draft; lỗi transaction không để lại đơn dở dang.
- [ ] Thẻ đề xuất hiển thị đúng trong lịch sử chat và nút xác nhận có thể nhìn thấy.
- [ ] Sửa giỏ sau khi mở Draft đồng bộ đúng; checkout dùng cùng `OrderId`.
- [ ] Chỉ thanh toán thành công mới ghi nhận các side effect bán hàng theo luồng POS.
- [ ] Không có layout vẫn dùng được luồng tạo Draft.

Các nhóm test liên quan nằm tại `tests/POS.Application.Tests/AI`, `tests/POS.Api.Tests/AI`, `tests/POS.Infrastructure.Tests/AI` và `tests/POS.WinUI.Tests/AI`. Checklist là tiêu chí kiểm tra, không phải cam kết rằng mọi biến thể ngôn ngữ hoặc mọi tình huống vận hành đã được nghiệm thu.

### Giới hạn hiện tại

| Điểm cần lưu ý | Ảnh hưởng |
|---|---|
| Ý định dựa một phần vào các mẫu nhận diện | Một số cách nói mới hoặc mơ hồ có thể cần hỏi lại. |
| Quy cách và đơn vị bán | Đã có hướng dẫn/policy cho đóng gói, nhưng vẫn cần kiểm tra lon/lốc/thùng và SKU thực tế trước khi xác nhận. |
| Đồng bộ Draft khi request đang chạy | Có cơ chế chặn thao tác đồng thời; các lần sửa liên tiếp có thể bị bỏ qua thay vì xếp hàng. Cần kiểm thử trên mạng chậm. |
| Hết hạn | Thời hạn đang cố định 10 phút; UI chưa có bộ đếm tự cập nhật đầy đủ theo thời gian. Backend vẫn kiểm tra khi thao tác. |
| Nội dung preview | Đã có SKU, số lượng, giá, tồn, tổng và vị trí; barcode của dòng đã resolve và chi tiết tên/điều kiện khuyến mãi chưa được trình bày đầy đủ. |
| Hợp đồng trạng thái hết hạn | GET có thể trả 200 cùng trạng thái `Expired`; cần thống nhất với tài liệu yêu cầu ghi 409. Confirm vẫn chặn đề xuất hết hạn. |
| Tuyến lấy hàng | Có tool riêng; thẻ đề xuất hiện chủ yếu bổ sung vị trí, chưa phải một quy trình picking tích hợp hoàn chỉnh. |
| Mốc thời gian báo cáo | Prompt dùng ngày hệ thống UTC; cần đối chiếu khoảng ngày/múi giờ khi so sánh báo cáo thực tế. |

## 11. Tài liệu và mã nguồn tham chiếu

- [Hướng dẫn cấu hình và vận hành AI](ai_assistant.md).
- [Danh sách tên tool](../src/POS.Application/UseCases/AI/Tools/Common/AiToolNames.cs).
- [Nhận diện ý định và chọn tool](../src/POS.Application/UseCases/AI/Retrieval/AiToolRetriever.cs).
- [Điều phối model và tool](../src/POS.Application/UseCases/AI/Queries/AskAi/AskAiQueryHandler.cs).
- [Policy yêu cầu và kiểm tra đóng gói](../src/POS.Application/UseCases/AI/Queries/AskAi/AiRequestPolicy.cs).
- [System prompt](../src/POS.Application/UseCases/AI/Prompts/AiSystemPrompt.cs).
- [Service đề xuất/xác nhận đơn](../src/POS.Application/UseCases/AI/Orders/AiOrderProposalService.cs).
- [Hợp đồng dữ liệu đề xuất](../src/POS.Contracts/V1/AI/AiOrderProposalContracts.cs).
- [Tìm kiếm catalog](../src/POS.Infrastructure/Persistence/Repositories/SkuRepository.cs).
- [Cấu hình Groq](../src/POS.Infrastructure/AI/Groq/GroqOptions.cs).
- [ViewModel và thẻ đề xuất](../src/POS.WinUI/ViewModels/AiAssistant/AiOrderProposalViewModel.cs).
- [Đồng bộ Draft trong cashier](../src/POS.WinUI/ViewModels/Cashier/PosCashierMainViewModel.Draft.cs).
