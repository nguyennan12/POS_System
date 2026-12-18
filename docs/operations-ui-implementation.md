# Giao diện bổ sung cho API quản trị

Ngày cập nhật: 14/12/2026.

Mỗi phân hệ dùng một thanh tab chung và một vùng nội dung. Các chức năng mới nằm ngay trong thanh tab hiện có; đã bỏ hàng nút riêng phía trên và bỏ overlay/dialog chức năng. Khi chuyển tab, dữ liệu nhập của các form được giữ lại trong phiên làm việc. Quyền của phiên đăng nhập quyết định nút nào được hiển thị; API vẫn kiểm tra quyền và phạm vi dữ liệu.

| Vào từ giao diện | Màn hình / Thao tác | API sử dụng |
| --- | --- | --- |
| Kho → Nhà cung cấp & Thanh toán | Tìm, phân trang, thêm, sửa, xóa nhà cung cấp; xem và ghi nhận thanh toán; chọn phiếu nhập hoàn tất | `/api/v1/suppliers`, `/{id}`, `/{id}/payments`; danh sách phiếu nhập theo nhà cung cấp và chi nhánh |
| Kho → Lô hàng & Lịch sử kho | Chọn sản phẩm/SKU hoặc tất cả; lọc hạn dùng, loại biến động; xem lô và lịch sử có phân trang | API sản phẩm/SKU; `/api/v1/inventory/batches`, `/transactions` |
| Sản phẩm → Bảng giá & Đơn vị | Tạo bảng giá có thời gian hiệu lực và nhóm khách; thêm/sửa đơn vị quy đổi | `/api/v1/skus/{skuId}/price-lists`, `/unit-conversions`, `/unit-conversions/{id}` |
| Nhân viên → Vai trò & Quyền | Xem quyền từ danh mục máy chủ; thêm/sửa vai trò tùy chỉnh; lưu bộ quyền; bảo vệ vai trò hệ thống | `/api/v1/roles`, `/{id}`, `/{id}/permissions`, `/api/v1/permissions` |
| Nhân viên → Lịch sử đăng nhập | Tìm nhân viên; chọn người và tra lịch sử có phân trang | API nhân viên; `/api/v1/employees/{id}/login-history` |
| Cài đặt → Chi nhánh & Quầy | Tạo chi nhánh; thay đổi trạng thái; phân công quản lý; tạo và xem quầy | `/api/v1/stores`, `/{id}/status`, `/{id}/assign-admin`, `/{id}/registers` |
| Cài đặt → Đối soát chuyển khoản | Xem cấu hình không chứa khóa bí mật; lọc/phân trang giao dịch; yêu cầu thử lại hoặc phục hồi đối soát | `/api/v1/payments/sepay/settings`, `/transactions`, `/transactions/{id}/retry`, `/reconcile` |
| Cài đặt → Nội dung ngôn ngữ | Tải tiếng Việt/Anh, sửa bản dịch, thêm khóa, lưu và áp dụng ngôn ngữ đang dùng | GET/PUT `/api/v1/config/i18n/{languageCode}` |
| Cài đặt → Tài khoản & Bảo mật; menu tài khoản chuyển đến cùng tab | Xem tài khoản, đổi mật khẩu/PIN; đăng nhập lại sau khi đổi thành công | `/api/v1/auth/me`, `/change-password`, `/change-pin` |
| Khuyến mãi → Quản lý mã Voucher (tab hiện có) | Tìm mã, sửa giới hạn/hạn dùng/trạng thái, xóa với xác nhận | GET/PUT/DELETE `/api/v1/vouchers`, `/{id}` |
| Đơn hàng → Quản lý đơn hàng | Lọc mọi trạng thái hiện có; xem hàng và khoản đã thu; hủy đơn chưa thu tiền khi đủ quyền | `/api/v1/orders`, `/{id}`, `/{id}/cancel` |
| Báo cáo → các tab Doanh thu / Tồn kho / Bán chạy / Bán chậm / Báo cáo ca | Doanh thu theo nhân viên, tồn theo danh mục, bán chạy, bán chậm, tổng kết ca; xuất Excel theo bộ lọc | `/api/v1/reports/revenue`, `/inventory`, `/top-selling`, `/slow-moving`, `/shift/{id}`, `/export` và API trạng thái/tải file |

## Dữ liệu và hành vi

- Danh sách nghiệp vụ lấy qua HTTP client có JWT và `X-Store-Id`. Không sinh dữ liệu mẫu khi API lỗi hoặc trả danh sách rỗng. Các lựa chọn tĩnh chỉ là nhãn của enum, ngôn ngữ và giá trị cấu hình mặc định.
- Dùng màu, font, nút và thành phần mật khẩu sẵn có; khung form dùng chung token của theme. Có trạng thái tải, rỗng, lỗi, xác nhận thao tác và cảnh báo đóng khi chưa lưu.
- Khóa việc đổi danh sách/SKU khi có nội dung chưa lưu; hủy request cũ khi đổi cửa hàng hoặc kết thúc phiên. Đổi chi nhánh, đăng xuất hoặc hủy phân hệ giải phóng phạm vi DI và đăng ký sự kiện. Chuyển tab trong cùng phân hệ giữ nguyên form đang nhập.
- Tắt tự động retry HTTP với phương thức thay đổi dữ liệu để tránh gửi lại POST khi kết nối gặp lỗi. Không thể bảo đảm idempotency cho lần người dùng chủ động gửi lại nếu API chưa có cơ chế idempotency.
- Khi đã tạo vai trò nhưng lưu quyền lỗi, lần lưu tiếp cập nhật cùng ID. Khi thanh toán nhà cung cấp hoặc tạo chi nhánh đã thành công, form được kết thúc/xóa trước khi tải lại danh sách để tránh gửi lại chỉ vì tải danh sách lỗi.
- API bản dịch được sửa sang quyền `config:manage_global` có trong danh mục hiện tại. Báo cáo bán chạy/bán chậm nhận thêm `storeId`, chuyển đúng bộ lọc giao diện xuống query.

## Kiểm chứng

- `dotnet test tests/POS.WinUI.Tests/POS.WinUI.Tests.csproj --no-restore -m:1 -nr:false -p:BuildInParallel=false`: 70/70 qua sau khi tích hợp tab; xem `artifacts/inline-tabs-tests.log`.
- Kiểm thử `ReportsControllerTests`: 9/9 qua, gồm truyền chi nhánh vào hai báo cáo sản phẩm.
- Kiểm thử `CommandPermissionMappingTests`: 1/1 qua.
- Host QA với `POS_SMOKE_SCREEN=operations-layout`: dựng các form nội dung trực tiếp và 7 phân hệ có thanh tab chung, mỗi phân hệ đúng một thanh tab; dựng 12 form ở 1000×680 và 1366×768, chụp đầu/cuối trang; kiểm tra binding và cột bảng với DTO API. Kết quả nằm trong `artifacts/operations-layout-result.log`, ảnh ở `artifacts/operations-ui/`.

Các kiểm thử HTTP dùng handler kiểm soát phản hồi trong dự án test; ứng dụng không dùng handler này. Chưa chạy kiểm thử nghiệp vụ với máy chủ/database thật: API local chưa hoạt động, Docker chưa chạy và chưa có thông tin đăng nhập QA trong môi trường.

## Giới hạn do API hiện có

- Bảng giá hiện chỉ có API tạo, chưa có API liệt kê lịch sử. Giao diện ghi rõ bảng bên dưới chỉ gồm kết quả máy chủ xác nhận trong lần làm việc hiện tại.
- Chưa có API danh sách toàn bộ ca. Bộ chọn ca lấy ca từ các trang đơn hàng trong khoảng ngày, cộng ca đang mở; ca đã đóng không có đơn sẽ không xuất hiện ở bộ chọn này.
- API xuất báo cáo hiện hỗ trợ Excel; giao diện xuất `.xlsx`.

## Kiểm tra thủ công với backend chạy thật

1. Đăng nhập Owner và StoreManager, kiểm tra các tab được cấp quyền trong bảng trên. Chuyển chi nhánh rồi mở lại danh sách để đối chiếu dữ liệu máy chủ.
2. Với từng form thêm/sửa, thử dữ liệu hợp lệ, bỏ trống trường bắt buộc, số âm, ngày đảo ngược; kiểm tra thông báo API và tải lại để xác nhận dữ liệu được lưu.
3. Kiểm tra hủy/xóa với cả chọn Hủy và Xác nhận; với đơn có khoản thanh toán thành công, nút hủy phải không cho thao tác.
4. Thử tắt backend trong lúc tải/lưu, bấm lặp khi đang xử lý; kiểm tra không có dữ liệu mẫu, không gửi thêm request từ nút bị khóa và nội dung đang sửa không bị làm mới mất.
5. Kiểm tra lọc nhân viên/danh mục/chi nhánh và đối chiếu file Excel với cùng bộ lọc; đối soát chỉ báo nhận tiền theo trạng thái máy chủ xác nhận.
6. Đổi PIN/mật khẩu bằng tài khoản QA, đăng nhập lại; kiểm tra thông tin cũ không còn dùng được theo quy tắc backend.

Bản build kiểm tra nằm ở `artifacts/inline-build/bin/Debug/net10.0-windows/POS.WinUI.exe`. Build ở thư mục riêng vì ứng dụng đang mở giữ khóa file trong `src/POS.WinUI/bin/`; phiên ứng dụng hiện tại được giữ nguyên.
