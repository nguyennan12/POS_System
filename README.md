# POS System — Core Backend & Applications

Hệ thống quản lý bán hàng (POS) xây dựng theo kiến trúc Clean Architecture & CQRS:

- **Backend:** ASP.NET Core (.NET 10) Web API + MediatR (CQRS) + FluentValidation + JWT Bearer
- **Client App:** .NET 10 Desktop Application (WPF Fluent UI / MVVM)
- **Database & Cache:** PostgreSQL 17 + Redis 7
- **Observability:** Serilog → Grafana Alloy Collector → Grafana Cloud (Loki Logs + Prometheus Metrics + APM Dashboard)
- **Deployment:** Docker Compose (dev & production)

---

## 🛠 Yêu cầu môi trường

- [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0)
- Windows 10/11 (để chạy ứng dụng Desktop UI)
- Docker Desktop + Docker Compose v2
- (Tùy chọn) EF Core CLI tools: `dotnet tool install --global dotnet-ef`
- (Tùy chọn) DBeaver / pgAdmin / DataGrip

---

## 🚀 Khởi chạy dự án

Hướng dẫn deploy API lên Render với PostgreSQL/Redis có sẵn, đóng gói WPF và hosting landing page: [Deployment guide](docs/deployment_render.md).

Landing page HTML, phát hành bộ cài tự động theo tag và hướng dẫn tải/cập nhật: [OraPos distribution](docs/desktop_distribution.md).

### Cấu hình Trợ lý AI Groq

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

### AI chuẩn bị đơn hàng có xác nhận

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

### 1. Khởi chạy môi trường Backend Development (Docker)

Mỗi môi trường đã có sẵn file cấu hình `.env` riêng biệt:

- File mẫu: `docker/dev/.env.example`
- File cấu hình: `docker/dev/.env`

Chế độ này tự động mount source code từ máy vào container hỗ trợ hot reload:

```bash
cd docker/dev
docker compose up -d --build
```

*(Tùy chọn) Nếu máy có chạy cụm Monitoring (Grafana Alloy / Prometheus):*
```bash
docker compose -f docker-compose.yml -f docker-compose.monitoring.yml up -d --build
```

**Xem log Hot Reload theo thời gian thực:**

```bash
docker logs -f pos_api_dev
```

**Dừng môi trường Dev:**

```bash
cd docker/dev
docker compose down
```

---

### 2. Khởi chạy Giao diện Desktop POS Client (WPF / WinUI)

Sau khi backend API đã chạy (`http://localhost:5000`), khởi chạy ứng dụng bán hàng máy POS trên Windows:

```bash
# Chạy từ thư mục gốc của project:
dotnet run --project src/POS.WinUI/POS.WinUI
```


---

### 3. Khởi chạy môi trường Production Backend 

- File mẫu: `docker/production/.env.example`
- File cấu hình: `docker/production/.env`

Chế độ này build toàn bộ source code thành image tối ưu cho production:

```bash
cd docker/production
docker compose up -d --build
```

*(Tùy chọn) Chạy kèm Monitoring trên Production / Staging:*
```bash
docker compose -f docker-compose.yml -f docker-compose.monitoring.yml up -d --build
```

**Dừng môi trường Production:**

```bash
cd docker/production
docker compose down
```

---

> **Migration:** Development tự chạy migration và dữ liệu mẫu. Production chỉ chạy migration schema khi đặt `Database__MigrateOnStartup=true`, hoặc chạy riêng `dotnet POS.Api.dll --migrate-only` trước deploy; không tự seed dữ liệu mẫu. Xem deployment guide ở trên.

---

## 🌐 Danh sách dịch vụ & Cổng truy cập

| Dịch vụ | Địa chỉ / URL | Ghi chú |
| :--- | :--- | :--- |
| **Giao diện POS Desktop Client** | Ứng dụng Windows (`POS.WinUI`) | Giao diện thu ngân / quầy bán hàng |
| **API Scalar UI** | http://localhost:5000/scalar/v1 | Tài liệu & Test API trực tiếp |
| **Health Check tổng quát** | http://localhost:5000/health | Kiểm tra tình trạng API |
| **Health Check DB & Redis** | http://localhost:5000/health/db | Kiểm tra kết nối PostgreSQL & Redis |
| **Grafana Alloy Web UI** | http://localhost:12345 | Giao diện quản lý & Debug luồng dữ liệu Alloy |
| **Grafana Cloud APM Dashboard** | [Mở Dashboard trên Cloud](https://bigcherry2726.grafana.net/d/pos-apm-cloud/708c2ab) | Giám sát toàn diện Metrics & Logs 24/7 |
| **PostgreSQL** | `localhost:5432` | Xem thông tin kết nối bên dưới |
| **Redis** | `localhost:6379` | Cache & Distributed lock |

---

## 🔑 Thông tin Kết nối

### 1. Kết nối PostgreSQL

- **Host:** `localhost`
- **Port:** `5432`
- **User:** `pos_user`
- **Password:** `Postgres_pos` (theo `.env`)
- **Database:** `pos_dev` (hoặc `pos_prod`)

### 2. Kết nối Redis

- **Host:** `localhost`
- **Port:** `6379`
- **Password:** `redis_pos` (theo `.env`)

---

## 📊 Kiến trúc Observability (Grafana Alloy & Cloud)

Hệ thống sử dụng mô hình Gateway tập trung để thu thập Metrics và Logs:

1. **Metrics:** `pos-api` và `cAdvisor` xuất metrics tại `/metrics`, **Grafana Alloy** (`global_alloy`) định kỳ cào mỗi 15s và `remote_write` lên Grafana Cloud Prometheus.
2. **Logs:** Serilog trong `pos-api` đẩy log nội bộ qua `http://global_alloy:3100`, Alloy tự động gom cụm, nén và chuyển tiếp lên Grafana Cloud Loki kèm `RequestBody` và `ResponseBody`.

## Thanh toán SePay

Chuyển khoản mới dùng SePay Webhooks (không dùng Payment Gateway). Mặc định tính năng tắt; credentials chỉ cấu hình ở backend.
