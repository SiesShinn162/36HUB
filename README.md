# 36HUB

Quản lý phòng máy gaming: đặt chỗ, tính giờ, gọi món, ví nội bộ. Giao diện React gọi 5 dịch vụ ASP.NET Core (.NET 10) qua Gateway YARP; mỗi dịch vụ một cơ sở dữ liệu SQL Server riêng.

## Chạy nhanh — Docker (khuyến nghị)

Cần: Docker Desktop (chế độ Linux containers). Mở PowerShell tại thư mục project:

```powershell
.\start-docker.ps1 -Build
```

Mở địa chỉ script in ra (mặc định <http://127.0.0.1:5100>). Lần đầu script tự tạo file `.env` chứa mật khẩu SQL và khóa riêng của máy — giữ file này ngoài Git. Lần đầu cần mạng để tải image và thư viện.

- Chạy lại: `.\start-docker.ps1`
- Dừng: `.\start-docker.ps1 -Stop`

## Chạy bằng Visual Studio (Windows)

Cần: Visual Studio 2026 (workload **ASP.NET and web development**), Node.js 24, SQL Server LocalDB.

1. Mở `36HUB.slnx`, chọn cấu hình **Debug**, profile **36HUB - Web + 5 services**, nhấn **F5**.
2. Mở <http://127.0.0.1:5200/>, nhấn **Shift+F5** để dừng.

Không dùng Visual Studio thì ở PowerShell chạy `.\start.ps1` (tự build, tạo khóa, khởi động 6 dịch vụ tại cổng 5100) và dừng bằng `.\stop.ps1`.

## Tài khoản mẫu

Mật khẩu `36HUB@123` cho `admin`, `staff`, `huyhoang`, `ngochieu`, `trunganh`. Ở chế độ demo, app tự đăng nhập `admin`; chọn **Đăng xuất** để đổi tài khoản. Khách nạp tiền tại **Ví & giao dịch → Nạp tiền**.

## API

- REST + Swagger tại `/swagger/index.html`.
- SOAP 1.1 đọc số dư ví, WSDL tại `/soap/wallet?wsdl`.
- Kiến trúc và hợp đồng API: [docs/architecture.md](docs/architecture.md)
