# OraPOS — Hệ thống Quản lý Bán hàng Đa chi nhánh (POS System)

Hệ thống quản lý bán hàng (**POS**) đa chi nhánh xây dựng theo kiến trúc **Clean Architecture & CQRS**, tích hợp trợ lý AI (Groq), thanh toán QR chuyển khoản realtime (SePay Webhook + SignalR), quét mã vạch bằng điện thoại (Phone Scanner) và bản đồ kho/quầy hàng thông minh.

- **Landing page tải ứng dụng:** <https://nguyennan12.github.io/POS_System/>
- **Bản phát hành (Releases):** <https://github.com/nguyennan12/POS_System/releases>
- **Tài liệu kỹ thuật bổ sung:** [Kiến trúc hệ thống](docs/pos_system_architecture.md) · [Thiết kế CSDL](docs/pos_database_design.md) · [Trợ lý AI](docs/ai_assistant.md) · [Điện thoại quét mã](docs/phone_scanner_pos.md) · [Deploy Render](docs/deployment_render.md) · [Phân phối Desktop](docs/desktop_distribution.md)

---

## ⚡ Trải nghiệm nhanh (Không cần build hay cài CSDL)

Ứng dụng Desktop đã được đóng gói **self-contained (tích hợp sẵn .NET 10 runtime)** và cấu hình kết nối sẵn tới Backend Production, có thể tải về và chạy ngay trên Windows 10/11 (x64):

1. **Cách 1 — Tải từ Landing page:** Truy cập **<https://nguyennan12.github.io/POS_System/>**, bấm tải bộ cài **`POS-Setup.exe`**, cài đặt và mở ứng dụng **OraPos** là sử dụng được ngay.
2. **Cách 2 — Tải bản nén `.zip` từ GitHub Releases:** Vào mục [Releases](https://github.com/nguyennan12/POS_System/releases), tải **`OraPos-win-x64-self-contained.zip`**, giải nén và mở trực tiếp **`POS.WinUI.exe`** để chạy ngay không cần cài đặt.
3. Đăng nhập bằng một trong các tài khoản test ở mục [Tài khoản Test theo từng Vai trò](#-tài-khoản-test-theo-từng-vai-trò) bên dưới (VD: `owner` / `Owner@123`).

---

## 🎬 Video Demo 3 Chức năng Đặc trưng (Có thuyết minh)

> **Lưu ý:** Cập nhật link video (YouTube / Google Drive) đã thu âm thuyết minh vào vị trí bên dưới trước khi nộp bài.

- **Link Video Demo (có thuyết minh giải thích):** `[🔗 Dán link Video Demo tại đây]`

| STT | Chức năng đặc trưng | Nội dung trình diễn trong video | Mốc thời gian |
| :---: | :--- | :--- | :---: |
| **1** | **Bán hàng POS, Phone Scanner & Thanh toán QR Realtime** | Mở ca thu ngân, quét mã bằng điện thoại, áp dụng khuyến mãi/tích điểm thành viên, tạo mã VietQR + xác nhận tự động qua SePay Webhook/SignalR và xuất/in hóa đơn. | `00:00 - 01:30` |
| **2** | **Trợ lý AI thông minh (Groq + RBAC Tools)** | Hỏi đáp tiếng Việt tự nhiên để tra cứu sản phẩm/tồn kho/doanh thu theo phân quyền; AI tự động chuẩn bị đề xuất đơn hàng (*Order Proposal*) và gợi ý lộ trình lấy hàng (*Picking Route*) có xác nhận của nhân viên. | `01:30 - 03:00` |
| **3** | **Quản trị chuỗi đa chi nhánh, Kho hàng & Báo cáo** | Phân quyền RBAC (`Owner` / `StoreManager` / `Cashier`), quản lý sơ đồ kệ hàng (*SmartStore Layout*), nhập/kiểm kho hàng loạt qua Excel và theo dõi báo cáo doanh thu/lợi nhuận theo thời gian thực. | `03:00 - 04:30` |

---

## 🛠 Công nghệ sử dụng, Phiên bản & Các Package NuGet

### 1. Môi trường & Phiên bản phần mềm

| Thành phần | Phiên bản yêu cầu / sử dụng | Ghi chú |
| :--- | :--- | :--- |
| **.NET SDK** | **.NET 10.0** (`10.0.x`, target `net10.0` & `net10.0-windows`) | [Tải .NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) |
| **IDE (Visual Studio)** | **Visual Studio 2022 (v17.14+)** hoặc **Visual Studio 2026** | Cài workload *.NET desktop development* và *ASP.NET and web development* |
| **Hệ quản trị CSDL** | **PostgreSQL 17** *(dự án dùng PostgreSQL thay cho SQL Server)* | Chạy qua Docker (`postgres:17-alpine`) hoặc cài đặt trực tiếp trên Windows |
| **Cache & Distributed Lock** | **Redis 7** (`redis:7-alpine`) | Dùng cho cache phân quyền RBAC, phiên thanh toán và khóa phân tán |
| **Hệ điều hành Client** | **Windows 10 / Windows 11 (x64)** | Dành cho ứng dụng Desktop `POS.WinUI` (WPF Fluent UI) |
| **Container (Khuyên dùng)** | **Docker Desktop + Docker Compose v2** | Khởi chạy nhanh toàn bộ PostgreSQL + Redis + Backend API |
| **Công cụ tùy chọn** | `dotnet-ef` (`10.0.x`), pgAdmin 4 / DBeaver / DataGrip | Phục vụ chạy EF Migration hoặc thực thi script SQL trực tiếp |

### 2. Kiến trúc Solution (`POS.sln`)

- `src/POS.Domain`: Entities, Value Objects, Domain Events, hằng số phân quyền RBAC.
- `src/POS.Application`: Use Cases theo mô hình **CQRS** (MediatR), Validation (FluentValidation), Abstractions.
- `src/POS.Infrastructure`: EF Core + Npgsql (PostgreSQL), Migrations, Seeders, Redis, SePay, Groq AI, QuestPDF, ClosedXML, ESC/POS, Serilog.
- `src/POS.Contracts`: Request/Response DTOs phiên bản `V1`.
- `src/POS.Api`: ASP.NET Core Web API, SignalR Hub (`/hubs/payment`), JWT Auth, Scalar OpenAPI, Health Checks, Prometheus Metrics.
- `src/POS.WinUI`: Ứng dụng Desktop Windows xây dựng bằng **WPF + WPF-UI (Fluent Design)** theo mô hình **MVVM**.
- `tests/`: Bộ kiểm thử đơn vị & tích hợp (`POS.Domain.Tests`, `POS.Application.Tests`, `POS.Infrastructure.Tests`, `POS.Api.Tests`, `POS.WinUI.Tests`).
- `database/` & `tools/`: Script tạo schema SQL (`database/schema.sql`) và script nạp dữ liệu mẫu (`tools/seed_data.sql`).

### 3. Các Package NuGet chính

| Layer / Project | Package NuGet | Phiên bản | Vai trò |
| :--- | :--- | :---: | :--- |
| **POS.Api** | `Microsoft.AspNetCore.Authentication.JwtBearer` | `10.0.0` | Xác thực JWT Bearer |
| **POS.Api** | `Microsoft.AspNetCore.OpenApi` & `Scalar.AspNetCore` | `10.0.0` / `2.17.2` | Tài liệu & giao diện test API (Scalar UI) |
| **POS.Api** | `AspNetCore.HealthChecks.Npgsql` & `.Redis` | `8.0.1` | Kiểm tra sức khỏe kết nối PostgreSQL & Redis |
| **POS.Api** | `prometheus-net.AspNetCore` | `8.2.1` | Xuất metrics HTTP/nghiệp vụ cho Prometheus |
| **POS.Application** | `MediatR` | `12.4.1` | Triển khai mô hình CQRS (Commands/Queries) |
| **POS.Application** | `FluentValidation.DependencyInjectionExtensions` | `11.9.2` | Kiểm tra dữ liệu đầu vào (Validation Pipeline) |
| **POS.Infrastructure** | `Microsoft.EntityFrameworkCore` & `.Design` | `10.0.0` | ORM & quản lý Migrations |
| **POS.Infrastructure** | `Npgsql.EntityFrameworkCore.PostgreSQL` | `10.0.0` | Provider kết nối PostgreSQL |
| **POS.Infrastructure** | `StackExchange.Redis` | `2.8.16` | Kết nối Redis cache & lock |
| **POS.Infrastructure** | `BCrypt.Net-Next` & `System.IdentityModel.Tokens.Jwt` | `4.0.3` / `8.14.0` | Băm mật khẩu/PIN (BCrypt) & sinh/xác thực JWT |
| **POS.Infrastructure** | `QuestPDF` | `2026.9.1` | Kết xuất hóa đơn & báo cáo PDF |
| **POS.Infrastructure** | `ClosedXML` | `0.104.2` | Import/Export sản phẩm, kho, báo cáo Excel (`.xlsx`) |
| **POS.Infrastructure** | `ESCPOS_NET` & `QRCoder` | `3.0.0` / `1.9.0` | In hóa đơn nhiệt ESC/POS & sinh mã QR |
| **POS.Infrastructure** | `Serilog.AspNetCore` & `Serilog.Sinks.Grafana.Loki` | `8.0.3` / `8.3.0` | Structured Logging & đẩy log sang Grafana Loki |
| **POS.Infrastructure** | `Microsoft.Extensions.Http.Polly` | `8.0.11` | Retry/Resilience cho HTTP Client |
| **POS.WinUI** | `WPF-UI` | `4.3.0` | Giao diện Fluent Design cho Desktop WPF |
| **POS.WinUI** | `CommunityToolkit.Mvvm` | `8.4.2` | Hỗ trợ MVVM (`ObservableObject`, `RelayCommand`) |
| **POS.WinUI** | `Microsoft.AspNetCore.SignalR.Client` | `9.0.7` | Nhận trạng thái thanh toán QR & quét mã realtime |
| **POS.WinUI** | `Microsoft.Extensions.Hosting` & `.Http.Resilience` | `10.0.0` | DI Container, cấu hình và HTTP resilience cho Desktop |
| **POS.WinUI** | `ZXing.Net.Bindings.Windows.Compatibility` | `0.16.6` | Tạo/đọc mã vạch & QR trên Desktop |
| **POS.WinUI** | `sqlite-net-pcl` & `System.Security.Cryptography.ProtectedData` | `1.9.172` / `9.0.11` | Lưu lịch sử chat/cấu hình cục bộ được mã hóa (DPAPI) |

---

## 🚀 Hướng dẫn Cài đặt, Tạo/Import CSDL, Cấu hình & Chạy Project

### Bước 1: Clone source code và kiểm tra build

```powershell
git clone https://github.com/nguyennan12/POS_System.git
cd POS_System
dotnet restore POS.sln
dotnet build POS.sln
```

---

### Bước 2: Khởi tạo CSDL & Chạy Backend API (Chọn 1 trong 2 cách)

#### Cách 1 (Khuyên dùng): Chạy nhanh bằng Docker Compose (Development)

Docker sẽ tự khởi động **PostgreSQL 17**, **Redis 7** và **POS.Api** (chế độ `Development` tự động chạy toàn bộ EF Core Migrations và nạp dữ liệu mẫu cơ bản gồm 2 chi nhánh, 3 vai trò và tài khoản test).

1. Tạo file cấu hình từ file mẫu:
   ```powershell
   Copy-Item docker/dev/.env.example docker/dev/.env
   ```
2. Mở `docker/dev/.env` và kiểm tra/chỉnh sửa các giá trị quan trọng:
   - `POSTGRES_DB`, `POSTGRES_USER`, `POSTGRES_PASSWORD` (mặc định trong file mẫu: `pos_dev`, `pos_user`, `change_me_strong_password!`)
   - `REDIS_PASSWORD` (mặc định: `change_me_redis_password`)
   - `JWT_SECRET` và `PIN_LOOKUP_SECRET` (chuỗi ngẫu nhiên tối thiểu 32 ký tự)
3. Khởi chạy stack Development:
   ```powershell
   cd docker/dev
   docker compose up -d --build
   ```
4. Xem log để xác nhận migration và API đã sẵn sàng tại `http://localhost:5000`:
   ```powershell
   docker logs -f pos_api_dev
   ```
   *(Tùy chọn chạy kèm cụm Monitoring Grafana Alloy: `docker compose -f docker-compose.yml -f docker-compose.monitoring.yml up -d --build`. Dừng môi trường: `docker compose down`.)*

---

#### Cách 2: Chạy trực tiếp trên Windows bằng Visual Studio / `dotnet CLI` (Không dùng Docker)

1. Cài đặt **PostgreSQL 17** và **Redis 7** trên máy cục bộ, tạo sẵn một database rỗng (ví dụ `pos_dev`).
2. Cấu hình chuỗi kết nối và khóa bí mật cho `src/POS.Api` bằng **.NET User Secrets** (khuyên dùng) hoặc tạo file `src/POS.Api/appsettings.Development.json` *(file này đã nằm trong `.gitignore` để tránh lộ bí mật)*:
   ```powershell
   dotnet user-secrets set "ConnectionStrings:Default" "Host=localhost;Port=5432;Database=pos_dev;Username=pos_user;Password=YOUR_DB_PASSWORD" --project src/POS.Api
   dotnet user-secrets set "Redis:ConnectionString" "localhost:6379,password=YOUR_REDIS_PASSWORD,abortConnect=false" --project src/POS.Api
   dotnet user-secrets set "Jwt:Secret" "change_me_min_32_chars_random_secret_key" --project src/POS.Api
   dotnet user-secrets set "Auth:PinLookupSecret" "change_me_min_32_chars_random_secret_key" --project src/POS.Api
   ```
3. Khởi tạo CSDL theo **Bước 2B** bên dưới (hoặc để `POS.Api` ở môi trường `Development` tự chạy migration + seed khi khởi động).
4. Chạy Backend API:
   ```powershell
   dotnet run --project src/POS.Api
   ```
   *(Hoặc mở `POS.sln` bằng Visual Studio, đặt Startup Project là `POS.Api` và nhấn `F5`.)*

---

### Bước 2B: Tạo & Import CSDL thủ công (EF Core Migrations hoặc Script SQL thuần)

Dự án quản lý lược đồ CSDL bằng **EF Core Migrations** (`src/POS.Infrastructure/Persistence/Migrations/`) và đã xuất sẵn **script SQL tạo toàn bộ bảng** tại [`database/schema.sql`](database/schema.sql) cùng **script dữ liệu demo đầy đủ** tại [`tools/seed_data.sql`](tools/seed_data.sql).

- **Phương án A — Chạy bằng EF Core CLI:**
  ```powershell
  # Cài đặt công cụ EF Core (nếu chưa có)
  dotnet tool install --global dotnet-ef

  # Đặt chuỗi kết nối thiết kế (bắt buộc bởi AppDbContextFactory)
  $env:ConnectionStrings__Default = "Host=localhost;Port=5432;Database=pos_dev;Username=pos_user;Password=YOUR_DB_PASSWORD"

  # Áp dụng toàn bộ migrations vào PostgreSQL
  dotnet ef database update --project src/POS.Infrastructure --startup-project src/POS.Api
  ```
  *(Khi có migration mới, xuất lại file SQL idempotent bằng lệnh: `dotnet ef migrations script --idempotent --project src/POS.Infrastructure --startup-project src/POS.Api --output database/schema.sql`.)*

- **Phương án B — Import trực tiếp bằng Script SQL (`psql` / pgAdmin / DBeaver):**
  1. **Tạo toàn bộ bảng, ràng buộc và chỉ mục** bằng file [`database/schema.sql`](database/schema.sql):
     ```powershell
     psql -h localhost -p 5432 -U pos_user -d pos_dev -f database/schema.sql
     ```
  2. **(Tùy chọn) Nạp bộ dữ liệu demo đầy đủ** (5 chi nhánh, 21 tài khoản, 380 SKU/chi nhánh, lịch sử bán hàng, khuyến mãi, sơ đồ kệ hàng) bằng [`tools/seed_data.sql`](tools/seed_data.sql).
     > **Quan trọng:** Phải đặt `orapos.pin_lookup_secret` **trong cùng phiên SQL** trùng khớp với `Auth:PinLookupSecret` (hoặc `PIN_LOOKUP_SECRET`) của Backend để đăng nhập bằng mã PIN hoạt động:
     ```powershell
     psql -h localhost -p 5432 -U pos_user -d pos_dev `
       -c "SET orapos.pin_lookup_secret = 'change_me_min_32_chars_random_secret_key';" `
       -f tools/seed_data.sql
     ```
     *(Nếu dùng pgAdmin/DBeaver: mở một tab Query mới, chạy dòng `SET orapos.pin_lookup_secret = '<giá_trị_Auth__PinLookupSecret>';` rồi chạy nội dung `tools/seed_data.sql` trong cùng tab đó. Bộ dữ liệu này yêu cầu DB chưa có đơn hàng trước đó.)*

> **Lưu ý Production:** Ở môi trường `Production`, API **không** tự seed dữ liệu mẫu. Schema chỉ tự migrate khi đặt `Database__MigrateOnStartup=true`, hoặc chạy lệnh một lần `dotnet POS.Api.dll --migrate-only` trước khi deploy.

---

### Bước 3: Cấu hình kết nối & Chạy ứng dụng Desktop (`POS.WinUI`)

1. Kiểm tra file cấu hình [`src/POS.WinUI/appsettings.json`](src/POS.WinUI/appsettings.json) (mặc định đã trỏ về Backend cục bộ):
   ```json
   {
     "ApiSettings": {
       "BaseUrl": "http://localhost:5000/",
       "SignalRHubUrl": "http://localhost:5000/hubs/payment"
     }
   }
   ```
2. Sau khi Backend API đang chạy (`http://localhost:5000`), khởi chạy ứng dụng Desktop POS trên Windows:
   ```powershell
   dotnet run --project src/POS.WinUI
   ```
   *(Hoặc mở `POS.sln` trong Visual Studio → thiết lập Multiple Startup Projects cho `POS.Api` và `POS.WinUI`, rồi nhấn `F5`.)*

---

### Bước 4: Chạy môi trường Production Backend (Docker) & Bản Publish Desktop

- **Production Backend (Docker):**
  ```powershell
  Copy-Item docker/production/.env.example docker/production/.env
  # Điền mật khẩu mạnh, JWT_SECRET, PIN_LOOKUP_SECRET và thông tin dịch vụ ngoài
  cd docker/production
  docker compose up -d --build
  ```
- **Bản Publish Desktop (Self-contained Windows x64):**
  - **Tải nhanh tại Landing page:** <https://nguyennan12.github.io/POS_System/> (tải `POS-Setup.exe`, cài đặt và mở lên là chạy được ngay).
  - **Hoặc tải tại mục [Releases](https://github.com/nguyennan12/POS_System/releases):**
    - **`OraPos-win-x64-self-contained.zip`** *(bản portable nén `.zip` đã đóng gói sẵn .NET 10 runtime — giải nén và mở trực tiếp `POS.WinUI.exe` là chạy ngay)*
    - **`POS-Setup.exe`** *(bộ cài đặt Windows Inno Setup self-contained)*
  - Bản phát hành mặc định trỏ tới API production (`https://pos-system-ngxx.onrender.com/`). Nếu muốn chạy với Backend cục bộ, sửa `ApiSettings.BaseUrl` và `ApiSettings.SignalRHubUrl` trong file `appsettings.json` cùng thư mục ứng dụng.

---

## 👤 Tài khoản Test theo từng Vai trò

Các tài khoản dưới đây được khởi tạo tự động bởi `StoreAndEmployeeSeeder` (khi chạy `Development`) và đồng bộ trong [`tools/seed_data.sql`](tools/seed_data.sql):

| Vai trò | Tên đăng nhập (`Username`) | Mật khẩu (`Password`) | Mã PIN nhanh | Phạm vi quyền hạn |
| :--- | :--- | :--- | :---: | :--- |
| **Quản trị viên / Chủ chuỗi (`Owner`)** | `owner` | `Owner@123` | `888888` | Toàn quyền hệ thống trên tất cả chi nhánh: quản trị chi nhánh, phân quyền RBAC, nhân sự, giá/khuyến mãi, kho, báo cáo chuỗi, cài đặt SePay/AI. |
| **Quản lý chi nhánh (`StoreManager`)** | `store_manager` | `Manager@123` | `123456` | Quản lý vận hành tại chi nhánh phụ trách (`CH01`): sản phẩm, nhập/kiểm kho, sơ đồ kệ hàng, khuyến mãi, báo cáo chi nhánh, ghép điện thoại quét mã. |
| **Thu ngân / Người dùng (`Cashier`)** | `cashier01` | `Cashier@123` | `654321` | Mở/đóng ca bán hàng, lập đơn, áp mã giảm giá/tích điểm, thanh toán tiền mặt/QR, in hóa đơn, tra cứu sản phẩm/vị trí kệ và dùng Trợ lý AI theo quyền đọc. |

> **Tài khoản mở rộng (khi nạp `tools/seed_data.sql` cho đủ 5 chi nhánh `CH01`–`CH05`):**
> - Quản lý chi nhánh 2–5: `manager02`..`manager05` / `Manager@123` (PIN: `200002`..`200005`).
> - Thu ngân bổ sung: `cashier02`..`cashier15` / `Cashier@123` (PIN: `300002`..`300015`, mỗi chi nhánh 3 thu ngân).

---

## 🔌 Cấu hình API / Dịch vụ ngoài, AI/ML & Các Lưu ý khác

### 1. Trợ lý AI (Groq LLM)

Mở mục **Trợ lý AI** trong ứng dụng để tra cứu sản phẩm, tồn kho, khách hàng, vị trí kệ và báo cáo theo quyền đăng nhập. AI cũng có thể chuẩn bị đề xuất đơn hàng (*Order Proposal*); thu ngân kiểm tra và bấm **Xác nhận** mới tạo đơn nháp (chưa giữ hoặc trừ tồn kho).

- **Cấu hình trên Backend (User Secrets / Render / môi trường .NET):**
  ```dotenv
  Groq__Enabled=true
  Groq__ApiKey=<YOUR_GROQ_API_KEY>
  Groq__Model=openai/gpt-oss-20b
  ```
- **Cấu hình trên Docker (`docker/dev/.env` hoặc `docker/production/.env`):**
  ```dotenv
  GROQ_ENABLED=true
  GROQ_API_KEY=<YOUR_GROQ_API_KEY>
  GROQ_MODEL=openai/gpt-oss-120b
  ```
- API key chỉ nằm ở Backend, **không** đưa vào ứng dụng Desktop. Khi `Groq__Enabled=false`, toàn bộ tính năng POS khác vẫn hoạt động bình thường.
- Xem chi tiết tại [docs/ai_assistant.md](docs/ai_assistant.md).

### 2. Thanh toán chuyển khoản QR (SePay Webhooks + SignalR)

Hệ thống hỗ trợ sinh mã VietQR động và tự động gạch nợ đơn hàng theo thời gian thực qua **SePay Webhooks** kết hợp **SignalR** (`/hubs/payment`). Mặc định tính năng tắt; thông tin bí mật chỉ cấu hình ở Backend.

- **Endpoint Webhook:** `POST /api/v1/payments/webhook/sepay`
- **Biến cấu hình trong Docker (`docker/dev/.env` / `docker/production/.env`):**
  ```dotenv
  SEPAY_ENABLED=true
  SEPAY_MODE=Sandbox                  # Sandbox hoặc Production
  SEPAY_BANK_CODE=MB                  # Mã ngân hàng (VD: MB, VCB, ACB...)
  SEPAY_ACCOUNT_NO=0123456789         # Số tài khoản nhận tiền
  SEPAY_ACCOUNT_NAME=NGUYEN VAN A     # Tên chủ tài khoản
  SEPAY_WEBHOOK_SECRET=<WEBHOOK_KEY>  # Khóa xác thực webhook từ SePay
  SEPAY_API_TOKEN=<SEPAY_API_TOKEN>   # Token đối soát giao dịch (tùy chọn)
  SEPAY_RECONCILIATION_ENABLED=false  # Bật/tắt đối soát định kỳ
  SEPAY_TRANSFER_PREFIX=ORAPOS        # Tiền tố nội dung chuyển khoản
  ```
  *(Khi chạy trực tiếp không dùng Docker, dùng khóa cấu hình .NET chuẩn `Payments__SePay__Enabled`, `Payments__SePay__BankCode`, `Payments__SePay__WebhookSecret`, ... — xem thêm [`.env.example`](.env.example).)*

### 3. Điện thoại quét mã vạch (Phone Scanner) & Máy in nhiệt (ESC/POS)

- **Phone Scanner:** Đặt `SCANNER_PUBLIC_BASE_URL=http://<IP_LAN_MÁY_POS>:5000` (hoặc URL HTTPS ở production) trong `.env`, sau đó đăng nhập `Owner`/`StoreManager` vào **Cài đặt → Điện thoại quét mã** để ghép thiết bị theo quầy. Xem chi tiết tại [docs/phone_scanner_pos.md](docs/phone_scanner_pos.md).
- **Máy in hóa đơn nhiệt (ESC/POS):** Cấu hình tên máy in tại mục `PrinterSettings` trong `src/POS.WinUI/appsettings.json` hoặc trực tiếp trong giao diện **Cài đặt → Máy in** của ứng dụng Desktop (hỗ trợ khổ giấy 80mm/58mm, chế độ Raster tiếng Việt và xuất PDF).

### 4. Observability (Serilog + Grafana Alloy & Cloud)

Hệ thống thu thập Metrics và Logs theo mô hình Gateway tập trung:
1. **Metrics:** `pos-api` xuất metrics tại `/metrics`, **Grafana Alloy** (`global_alloy`) thu thập mỗi 15s và `remote_write` lên Grafana Cloud Prometheus.
2. **Logs:** Serilog trong `pos-api` đẩy log nội bộ qua `SERILOG_LOKI_URL` (`http://global_alloy:3100`) lên Grafana Cloud Loki kèm thông tin request/response (tự động che dữ liệu nhạy cảm như mật khẩu, PIN, token).

---

## 🌐 Danh sách Dịch vụ, Cổng truy cập & Thông tin kết nối mặc định (Docker Dev)

| Dịch vụ | Địa chỉ / URL | Ghi chú |
| :--- | :--- | :--- |
| **POS Desktop Client (`POS.WinUI`)** | Ứng dụng Windows WPF | Giao diện thu ngân & quản trị chuỗi |
| **API Scalar UI (OpenAPI)** | <http://localhost:5000/scalar/v1> | Tài liệu & kiểm thử API trực tiếp |
| **Health Check tổng quát** | <http://localhost:5000/health> | Kiểm tra tình trạng hoạt động API |
| **Health Check DB & Redis** | <http://localhost:5000/health/db> | Kiểm tra kết nối PostgreSQL & Redis |
| **PostgreSQL 17** | `localhost:5432` | DB: `pos_dev`, User: `pos_user`, Password: theo `POSTGRES_PASSWORD` trong `docker/dev/.env` |
| **Redis 7** | `localhost:6379` | Password: theo `REDIS_PASSWORD` trong `docker/dev/.env` |
| **Grafana Alloy Web UI** | <http://localhost:12345> | Chỉ bật khi chạy kèm `docker-compose.monitoring.yml` |

### Các lưu ý bảo mật & vận hành
- **Không commit** các file chứa bí mật thật (`.env`, `appsettings.Development.json`, `secrets.json`, API Key Groq/SePay) lên Git.
- Giá trị `Auth:PinLookupSecret` (`PIN_LOOKUP_SECRET`) được dùng để băm HMAC-SHA256 mã PIN nhân viên; **giữ cố định giá trị này** với một CSDL đã có dữ liệu để tránh lỗi đăng nhập bằng PIN.
- Mọi thao tác thanh toán QR hoặc đề xuất đơn từ AI đều được xác thực quyền RBAC tại Backend.
