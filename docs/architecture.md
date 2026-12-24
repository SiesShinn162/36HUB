# 36HUB · Kiến trúc và hợp đồng API

Ứng dụng web tiếng Việt cho khách, nhân viên quầy và quản trị viên. Khách tự đăng ký, đặt chỗ và gọi món trong phiên của mình. Quầy mở phiên, chuyển máy, nhận đơn, nạp tiền và thu tiền. Admin còn quản lý thiết bị, giá, thành viên, hạng và báo cáo.


1. Project là gì
   Ứng dụng web tiếng Việt quản lý phòng máy gaming: đặt chỗ, tính giờ/chuyển máy, gọi món, ví nội bộ và thanh toán. Ba vai trò: Khách (đặt máy, gọi món, nạp ví demo), Nhân viên quầy (mở phiên, nhận đơn, nạp/thu tiền), Admin (thêm máy, đơn giá, hạng thành viên, doanh thu).
2. Kiến trúc
   React (web) → Gateway YARP (+ SOAP 1.1 đọc số dư ví) → 5 service ASP.NET Core .NET 10
   Identity · Computer · Session · Food · Billing — mỗi service 1 SQL Server DB riêng (EF Core)
   Service chỉ gọi nhau qua API nội bộ có khóa riêng, không dùng chung DB. Chạy bằng Visual Studio (web 5200) hoặc Docker Compose (5100/5120). Hiện 7 container đang Up (SQL healthy).
3. Giao diện — web/src/: Sơ đồ máy (màn hình chính, vừa thêm Bản đồ toàn cảnh + giữ nguyên Bản đồ thông thường), Đặt máy, Phiên chơi, Đơn hàng, Thực đơn, Thành viên, Ví & giao dịch, Doanh thu, Quản lý máy. Dữ liệu demo: 24 máy (Standard PC-01…12 · 8.000đ, VIP-01…06 · 15.000đ, Gaming GM-01…06 · 20.000đ/giờ), 5 tài khoản mẫu, có sẵn phiên đang chơi/đặt trước/bảo trì.

## Kiến trúc

Dùng 5 tiến trình ASP.NET Core Web API .NET 10, 5 DbContext EF Core SQL Server độc lập và gateway YARP. Dùng REST đồng bộ giữa các dịch vụ. Gateway cũng cung cấp SOAP 1.1 để đọc số dư ví. Không cho service truy cập database của nhau. Gọi nội bộ dùng khóa riêng, không công bố qua gateway. LocalDB trên Windows, SQL Server container khi chạy Compose. Máy khách chỉ thấy gateway, làm mới dữ liệu định kỳ. Không điều khiển máy thật, thu tiền ngân hàng hay gửi thông tin ra bên ngoài.

## Hợp đồng chung

- JSON camelCase, tiền nguyên VND. Thời gian UTC ISO 8601, giao diện và ngày kinh doanh UTC+7. Lỗi HTTP 4xx/5xx kèm {message}. GET danh sách trả thẳng mảng. Phân quyền ngay tại API. Chuỗi role Admin, Staff, Customer. Các phần tử có id. Không định danh người gọi bằng dữ liệu tự khai. API ghi trả object hoặc 204. Giá và số dư tính phía server.
- Cổng LocalDB của Identity, Computer, Session, Food, Billing lần lượt là 5101–5105. Gateway dùng 5100, riêng Docker trên ổ D truy cập từ Windows qua 5120. Từng API có GET /health. PeerClient gọi /internal/* bằng X-Internal-Key. Chỉ tự đăng nhập admin khi GET /api/auth/config trả {demo:true}.

## Người 1 · Identity

- JWT POST /api/auth/login {username,password}, /api/auth/register {username,password,name,phone} -> {token,user}. GET /api/auth/me, /api/members/{id}, GET /api/members -> user {id,username,name,phone,role,tierId,tierName,discount}. Khách chỉ xem mình. PUT /api/members/{id} {name,phone,role,tierId} kiểm soát quyền. GET /api/tiers, PUT /api/tiers/{id} {name,discount}. discount % áp dụng cho giờ chơi. GET /internal/members/{id} -> user.
- Năm tài khoản mẫu theo ID 1–5 gồm Đặng Duy Anh (admin), Hoàng Mạnh Huy (staff), Phan Đào Huy Hoàng (huyhoang), Trần Ngọc Hiếu (ngochieu) và Phạm Hữu Trung Anh (trunganh). Khách ID 3 hạng Đồng, số dư đầu 0đ.

## Người 2 · Computer

- GET /api/computers -> [{id:"PC-01",zone:"Standard",rate:8000,spec,status:"Available"|"Playing"|"Reserved"|"Maintenance",note}]. Phân khu Standard PC-01..12, VIP VIP-01..06, Gaming GM-01..06. VIP 15000, Gaming là mức Premium 20000. POST /api/computers, PUT /api/computers/{id} {id,zone,spec}, DELETE /api/computers/{id}. PATCH /api/computers/{id}/status {status,note} cho bảo trì. GET /api/computers/available?start=ISO&end=ISO. GET và POST /api/bookings {computerId,memberId,start,end}, trả {id,computerId,memberId,start,end,status}, DELETE /api/bookings/{id} hủy. Lịch dài từ 15 đến 1440 phút. Chặn trùng lịch và máy bảo trì.

## Người 3 · Session

- GET /api/sessions -> [{id:int,computerId,memberId,startedAt,endedAt:null|ISO,minutes,cost,plan,segments:[{computerId,rate,startedAt,endedAt,cost}]}], GET /api/sessions/{id}/cost. POST /api/sessions/start {computerId,memberId,plan:"Hourly"|"Night"} -> session. POST /api/sessions/transfer {sessionId,computerId,expectedSegmentCount?:int}, /api/sessions/stop {sessionId,simulateMinutes?:int,expectedSegmentCount?:int} -> {cost,...}. Chỉ nhân viên trong Demo được mô phỏng. Tính theo từng đoạn khi chuyển máy, kiểm tra ví, hạng, tránh trùng. GET /internal/sessions/active/{memberId} -> {id:int,memberId,computerId,cost} hoặc lỗi nếu chưa chơi. Gói Night giảm 30% trong 22h–06h UTC+7. GET /api/sessions/{id}/eligibility kiểm tra điều kiện tiếp tục. GET /api/sessions/{id}/cost?simulateMinutes=120 cung cấp dự toán cho nhân viên trong chế độ demo.
- Seed nhất quán với Computer khi Demo. Khách 4 đang chơi PC-01 và khách 5 đang chơi VIP-01. Hai khách này đặt trước PC-05 và VIP-02 cho giờ sau. Bảo trì PC-08, GM-06. Còn lại trống gồm VIP-05. Lịch đặt hiển thị ngay. Chỉ nhận máy từ 15 phút trước giờ hẹn. Chơi sớm hơn không dùng mất lịch trong tương lai. Khi mở phiên phải kiểm tra khách, trùng lịch và trạng thái máy.

## Người 4 · Food

- GET /api/products [{id,name,category,price,stock}], POST /api/products, PUT /api/products/{id} {name,category,price,stock,expectedStock}, DELETE /api/products/{id}. GET /api/orders và POST /api/orders {memberId,sessionId?:int,requestId?:UUID,items:[{productId,quantity,expectedPrice?:int}]} -> {id,sessionId,memberId,computerId,total,createdAt,status,items:[{productId,name,quantity,price}]}. PATCH /api/orders/{id}/status {status}, Pending -> Preparing -> Delivered, Cancelled trước khi giao hoàn tiền và kho. GET /api/products/top?from=YYYY-MM-DD&to=YYYY-MM-DD theo cùng khoảng ngày với doanh thu. Kiểm tra phiên thực, số dư, tồn kho. Gửi lại cùng requestId trả đơn đã lưu khi phiên và món khớp. Mì 25000, combo mì + nước 35000, thêm món khác.

## Người 5 · Billing

- GET /api/wallets -> [{memberId,balance}], /api/wallets/{memberId} -> {memberId,balance}, POST /api/wallets/topup {memberId,amount,requestId?} dành cho quầy. POST /api/wallets/me/topup {amount,requestId?} dành cho khách khi Demo=true, lấy mã thành viên từ JWT. Khi gửi lại một giao dịch nạp, giữ nguyên UUID requestId và số tiền để ví chỉ được cộng một lần. Khách 3 có số dư đầu 0đ. GET /api/transactions -> [{id,memberId,type,amount,description,createdAt}], GET /api/invoices gồm chi tiết. GET /api/reports/revenue?from=YYYY-MM-DD&to=YYYY-MM-DD -> {gaming,food,total,days:[{date,gaming,food,total}]}. Nạp tiền không tính doanh thu. POST /api/payments {memberId,sessionId} chỉ nhân viên và admin. Session kiểm tra chủ phiên và tính tiền, đối chiếu mã phiên để tránh thu trùng. GET /internal/wallets/{memberId} -> {memberId,balance}. POST /internal/payments {memberId:int,amount:int,type:"Gaming"|"Food"|"Refund",reference:string,description:string} -> {balance:int}, chống thu trùng theo reference; thiếu tiền trả 409. Khi hủy Food dùng reference hoàn tiền riêng.

## SOAP 1.1

- GET /soap/wallet?wsdl công bố WSDL. POST /soap/wallet nhận GetBalance với MemberId trong không gian tên urn:36hub:wallet. Bearer JWT qua HTTP Authorization. Gateway gọi GET /api/wallets/{memberId} của Billing. Khách chỉ đọc ví của mình.

## Giao diện

Sơ đồ máy là màn hình vào quầy. Lọc theo khu vực và trạng thái, chuyển sang bảng khi tra cứu. Dùng hình màn hình máy tính riêng, mã máy, trạng thái viết rõ và đồng hồ cho phiên. Nền xám xanh #f5f7fa, navy #101d31, giấy #fff, xanh ngọc #087b67, xanh lam #2166ce, cam #ae5806. Be Vietnam Pro hỗ trợ dấu Việt, số tabular, 12/14/16/20/28px, nhịp 4/8/12/16/24/32px, góc 6–12px, bóng chỉ ở lớp nổi, nét Lucide, 140ms chuyển trạng thái, giảm chuyển động. Thanh bên thu gọn ở màn hẹp, lưới co còn hai cột. Dùng nhãn, focus, Esc và trạng thái lỗi rõ.

```
Logo   |                                       Đồng hồ   Tài khoản
       | Sơ đồ máy                            Nạp tiền   Đặt máy
       | Tổng máy    Trống     Đang chơi    Đặt trước    Bảo trì
       | Tất cả khu   Standard   VIP    Gaming    Tìm máy  Lưới/Bảng
       | Khu Standard     8.000 đ/giờ
       | PC-01    PC-02    PC-03    PC-04    PC-05    PC-06
```

Nghiệm thu bằng đăng nhập và thao tác thật qua gateway. Khách mới 100000 - 25000 - 30000 = 45000. Thử đặt trùng, thiếu tiền, hủy đơn, xem lịch sử, kiểm tra phân quyền.
