# Invoice App — Hóa đơn & Chi tiêu

Webapp gồm 2 phần (2 tab):

- **🧾 Hóa đơn** — quản lý hóa đơn theo **loại**: tạo nhiều loại hóa đơn, trong mỗi
  loại thêm hình hóa đơn nhiều lần (kéo-thả / Ctrl+V / chọn nhiều file), mỗi hình
  được parse thành **1 dòng dữ liệu**, xuất **Excel (.xlsx)** theo loại.
- **💸 Chi tiêu** — quản lý chi tiêu theo **danh mục** (seed sẵn Ăn uống, Mua sắm,
  Đồ gia dụng, Đi lại, Hóa đơn dịch vụ, Khác; tạo thêm/sửa/xóa tùy ý). Nhập khoản
  chi bằng **nhập tay nhanh** (ngày, danh mục, mô tả, số tiền, nơi chi, phương
  thức thanh toán, ghi chú) hoặc **hình ảnh hóa đơn siêu thị/nhà hàng**
  (kéo-thả / Ctrl+V / chọn nhiều ảnh, mỗi hình = 1 dòng chi). Có tổng chi theo
  danh mục + theo tháng, lọc theo tháng/danh mục, xuất **Excel chi tiêu**.

Parse lỗi ở cả hai phần đều báo rõ theo từng ảnh (trạng thái
`pending / parsed / error`, nhập tay là `manual`) kèm thông báo lỗi và nút
**Đọc lại hình ảnh**.

**Tài khoản & đa thiết bị:** đăng ký/đăng nhập bằng email + mật khẩu. Nhiều
thiết bị đăng nhập cùng một tài khoản đồng thời (mỗi thiết bị một phiên riêng,
xem/thu hồi từng phiên trong app), dữ liệu hóa đơn/chi tiêu tách riêng theo
từng tài khoản — tài khoản này không thấy dữ liệu/ảnh của tài khoản khác.

**Quy tắc sửa dữ liệu:** dữ liệu **nhập tay** sửa trực tiếp được. Dữ liệu
**parse từ hình ảnh** không sửa tay trực tiếp — muốn cập nhật phải **đọc lại
hình ảnh** gốc (API trả `409 IMAGE_PARSED_READ_ONLY` nếu cố sửa). Ngoại lệ duy
nhất: **Chi phí thêm** (xem dưới) là trường nhập tay nên sửa trực tiếp được
trên mọi hóa đơn.

**Chi phí thêm (mọi hóa đơn):** mỗi hóa đơn có thêm dòng **Chi phí thêm** nhập
tay (số tiền + ghi chú ngắn), áp dụng cho tất cả các loại hóa đơn, cả hóa đơn
nhập tay lẫn parse từ hình ảnh. **Tổng gồm chi phí thêm = tổng gốc + chi phí
thêm** (nếu có), hiển thị ở giao diện, API (`extraFee`, `extraFeeNote`,
`grandTotal`) và file Excel (cột Chi phí thêm / Ghi chú chi phí thêm / Tổng
gồm chi phí thêm).

## Tech stack

- **Backend:** ASP.NET Core Web API, **.NET 10** (`net10.0`), EF Core + **SQLite**
  (demo; chuyển Postgres chỉ cần đổi provider + connection string), ảnh lưu local
  trong `src/backend/InvoiceApp.Api/uploads/{userId}/...` và chỉ tải qua endpoint có
  auth + kiểm tra chủ sở hữu, xuất Excel bằng ClosedXML.
- **Auth:** mật khẩu hash PBKDF2-HMAC-SHA256 (210.000 vòng, salt riêng từng user);
  JWT access token 30 phút + refresh token 30 ngày riêng từng thiết bị (chỉ lưu
  SHA-256 hash trong DB, xoay vòng mỗi lần refresh, thu hồi được từng phiên).
- **Client:** **Vue 3 + Vite + TypeScript** (`src/clients/web`).
- **Kiến trúc backend:** DDD + N-layer (Domain → Application → Infrastructure → Api),
  DI qua constructor injection, SOLID/clean code. Mọi service đăng ký theo
  **interface** tại composition root (`AddApplication()` / `AddInfrastructure()`):
  controller và service chỉ phụ thuộc abstraction (`IAuthService`, `IInvoiceService`,
  repository/parser/storage ports...), không `new` concrete service, không đọc
  `IConfiguration` rải rác (bind một lần thành `IOptions<JwtOptions>` /
  `IOptions<ParserOptions>`), không dùng `DateTime.UtcNow`/`Guid.NewGuid` trực tiếp
  trong logic (inject `TimeProvider` / `IIdGenerator`). Lifetime: DbContext +
  repository + unit of work + use-case service = **Scoped**; service stateless
  (parser, Excel exporter, image storage, password hasher, signing-key provider,
  clock) = **Singleton**. `new` chỉ còn cho domain entity/DTO/exception và object
  của thư viện (Claim, XLWorkbook...). **Quy ước ngôn ngữ:** mọi message
  phía backend (API error, log, exception), comment/ghi chú trong code đều bằng
  **tiếng Anh**; API trả `{ code, message }` với error code ổn định
  (vd `IMAGE_PARSED_READ_ONLY`). Chỉ **client** mới hiển thị message/lỗi bằng
  **tiếng Việt** (map từ error code trong `src/clients/web/src/api.ts`,
  code chưa có bản dịch thì hiện message tiếng Anh gốc).
- **Parse hóa đơn/chi tiêu:** interface `IInvoiceParser` + `IExpenseParser`
  (hóa đơn siêu thị/nhà hàng) — cắm provider qua config chung:
  - `Mock` (mặc định): dữ liệu giả lập, không cần API key. Tên file chứa `error`
    hoặc `loi` sẽ cố tình parse lỗi để demo luồng báo lỗi/retry.
  - `OpenAI`: vision thật (gpt-4o-mini), cần `OPENAI_API_KEY`.

## Cấu trúc

```
invoice-app/
├── src/
│   ├── backend/                       # .NET 10, DDD + N-layer
│   │   ├── InvoiceApp.sln
│   │   ├── Dockerfile                 # build + chạy API bằng Docker
│   │   ├── InvoiceApp.Domain/         # entities + domain rules, không phụ thuộc framework
│   │   │                              # (Identity / Invoices / Expenses)
│   │   ├── InvoiceApp.Application/    # use cases (Auth/Invoice/Expense services),
│   │   │                              # DTOs, ports (IInvoiceParser, repositories,
│   │   │                              # ITokenService, IImageStorage, IExcelExporter),
│   │   │                              # error codes + AppException
│   │   ├── InvoiceApp.Infrastructure/ # EF Core DbContext + repositories, Mock/OpenAI
│   │   │                              # parser, PBKDF2 + JWT token service, local image
│   │   │                              # storage, ClosedXML Excel export
│   │   └── InvoiceApp.Api/            # controllers mỏng, Program.cs (composition root),
│   │                                  # middleware map lỗi -> { code, message } tiếng Anh
│   └── clients/
│       └── web/                       # Vue 3 + Vite + TypeScript
│           └── src/                   # App.vue (tab Hóa đơn), ExpensesView.vue
│                                      # (tab Chi tiêu), AuthView.vue, AuthImage.vue,
│                                      # api.ts (auth + refresh + map error code -> tiếng Việt)
├── render.yaml                        # Blueprint deploy free trên Render
└── README.md
```

## Chạy local

Yêu cầu: .NET 10 SDK, Node.js 20+.

Backend (terminal 1):

```bash
cd src/backend/InvoiceApp.Api
dotnet run --urls http://localhost:5000
# API: http://localhost:5000  |  OpenAPI: http://localhost:5000/openapi/v1.json
# DB SQLite + uploads tự tạo khi chạy lần đầu.
```

Client web (terminal 2):

```bash
cd src/clients/web
npm install
npm run dev
# Mở http://localhost:5173 (Vite proxy /api -> localhost:5000)
# Lần đầu: bấm Đăng ký tạo tài khoản (danh mục chi tiêu mặc định tự seed riêng cho bạn).
# Local dev không đặt Jwt__Key thì backend dùng key dev mặc định + cảnh báo log.
```

Parse thật bằng OpenAI thay vì Mock:

```bash
# Cách 1: biến môi trường
InvoiceParser__Provider=OpenAI OPENAI_API_KEY=sk-... dotnet run --urls http://localhost:5000
# Cách 2: sửa "InvoiceParser:Provider" trong appsettings.json thành "OpenAI"
#         và đặt key qua user-secrets / biến môi trường OPENAI_API_KEY (đừng commit key).
```

## Biến môi trường

| Biến | Ý nghĩa | Mặc định |
|---|---|---|
| `PORT` | Port API lắng nghe (Render/Railway tự cấp) | theo `--urls`/launchSettings |
| `ConnectionStrings__Default` | Chuỗi kết nối SQLite | `Data Source=invoice-app.db` |
| `InvoiceParser__Provider` | `Mock` hoặc `OpenAI` | `Mock` |
| `OPENAI_API_KEY` | Key cho parser OpenAI | — |
| `InvoiceParser__OpenAiModel` | Model vision | `gpt-4o-mini` |
| `Cors__AllowedOrigins__0` | Origin client được phép gọi API | `http://localhost:5173` |
| `Jwt__Key` | **Bắt buộc khi deploy**: khóa ký JWT, chuỗi ngẫu nhiên ≥ 32 ký tự | dev: key mặc định (chỉ Development); production thiếu key sẽ từ chối khởi động |
| `Jwt__Issuer` / `Jwt__Audience` | Issuer/audience của JWT | `InvoiceApp.Api` / `InvoiceApp.Web` |
| `Jwt__AccessTokenMinutes` / `Jwt__RefreshTokenDays` | Hạn access/refresh token | `30` phút / `30` ngày |
| `VITE_API_BASE_URL` (client web, lúc build) | URL backend khi deploy static | rỗng = dùng proxy dev |

## API chính

Mọi endpoint dưới đây (trừ auth đăng ký/đăng nhập/refresh và `/health`) đều
cần header `Authorization: Bearer <accessToken>` và chỉ trả dữ liệu của tài
khoản hiện tại. Lỗi trả về dạng `{ code, message }`: `code` ổn định để client
map sang tiếng Việt, `message` luôn bằng tiếng Anh.

| Method | Đường dẫn | Mô tả |
|---|---|---|
| POST | `/api/auth/register` | Tạo tài khoản (email + mật khẩu ≥ 8 ký tự), seed danh mục chi tiêu riêng, trả access + refresh token |
| POST | `/api/auth/login` | Đăng nhập (thiết bị mới = phiên mới, không đá thiết bị cũ) |
| POST | `/api/auth/refresh` | Đổi refresh token lấy access token mới (refresh token xoay vòng) |
| POST | `/api/auth/logout` | Đăng xuất thiết bị hiện tại (thu hồi refresh token) |
| GET | `/api/auth/me` | Thông tin tài khoản hiện tại |
| GET/DELETE | `/api/auth/sessions`, `/api/auth/sessions/{id}` | Xem / thu hồi phiên đăng nhập từng thiết bị |
| GET/POST | `/api/invoice-types` | Danh sách / tạo loại hóa đơn |
| PUT/DELETE | `/api/invoice-types/{id}` | Sửa / xóa loại (cascade xóa hóa đơn + ảnh) |
| GET | `/api/invoice-types/{typeId}/invoices` | Danh sách hóa đơn của loại |
| POST | `/api/invoice-types/{typeId}/invoices` | Upload nhiều ảnh (`multipart`, field `files`), parse ngay, trả `parsedCount`/`errorCount` + lỗi từng ảnh |
| POST | `/api/invoice-types/{typeId}/invoices/manual` | Nhập tay 1 hóa đơn (kèm Chi phí thêm nếu có) |
| PUT | `/api/invoice-types/{typeId}/invoices/{invoiceId}` | Sửa trực tiếp hóa đơn **nhập tay**; dòng parse từ ảnh trả `409 IMAGE_PARSED_READ_ONLY` |
| PATCH | `/api/invoice-types/{typeId}/invoices/{invoiceId}/extra-fee` | Cập nhật **Chi phí thêm** nhập tay (mọi hóa đơn, kể cả dòng parse từ ảnh) |
| POST | `/api/invoice-types/{typeId}/invoices/{invoiceId}/reparse` | Đọc lại hình ảnh gốc (alias cũ `/retry` vẫn dùng được) |
| GET | `/api/invoices/{id}/image` | Tải ảnh hóa đơn (auth + chỉ chủ sở hữu) |
| DELETE | `/api/invoice-types/{typeId}/invoices/{invoiceId}` | Xóa 1 hóa đơn + ảnh |
| GET | `/api/invoice-types/{typeId}/invoices/export-excel` | Tải Excel của loại (mỗi hình 1 dòng) |
| GET/POST | `/api/expense-categories` | Danh sách (kèm tổng tiền) / tạo danh mục chi tiêu |
| PUT/DELETE | `/api/expense-categories/{id}` | Sửa / xóa danh mục (cascade xóa khoản chi + ảnh) |
| GET | `/api/expenses?month=yyyy-MM&categoryId=` | Danh sách khoản chi, lọc tháng/danh mục |
| POST | `/api/expenses` | Nhập tay khoản chi |
| PUT/DELETE | `/api/expenses/{id}` | Sửa trực tiếp khoản **nhập tay** (dòng parse từ ảnh trả `409 IMAGE_PARSED_READ_ONLY`) / xóa khoản chi |
| POST | `/api/expenses/upload` | Upload nhiều ảnh hóa đơn siêu thị/nhà hàng (`multipart`: `categoryId` + `files`), parse ngay, trả `parsedCount`/`errorCount` |
| POST | `/api/expenses/{id}/reparse` | Đọc lại hình ảnh gốc (alias cũ `/retry` vẫn dùng được) |
| GET | `/api/expenses/{id}/image` | Tải ảnh khoản chi (auth + chỉ chủ sở hữu) |
| GET | `/api/expenses/summary?month=yyyy-MM` | Tổng chi theo danh mục (trong tháng) + theo tháng |
| GET | `/api/expenses/export-excel?month=&categoryId=` | Tải Excel chi tiêu |
| GET | `/health` | Health check |

## Deploy free (demo)

Khuyến nghị **Render** (https://render.com): uy tín, free tier có Docker web
service + static site, tên miền dạng `*.onrender.com` (xấu cũng không sao vì demo).
Repo đã kèm `render.yaml` (Blueprint) + `src/backend/Dockerfile`:

1. Push code lên GitHub (chỉ khi bạn quyết định — hiện tại **chưa push**).
2. Render Dashboard → New → Blueprint → chọn repo → Apply.
3. Render tạo `invoice-app-api` (Docker, free) + `invoice-app-web` (static, free).
   Nếu đổi tên service, sửa lại `VITE_API_BASE_URL` và `Cors__AllowedOrigins__0`
   trong `render.yaml` cho khớp domain thật.
4. **Bắt buộc:** đặt `Jwt__Key` trong dashboard Render (chuỗi ngẫu nhiên
   ≥ 32 ký tự, `render.yaml` đã khai `sync: false` để bạn tự điền).
5. Muốn parse thật: trong dashboard đặt `InvoiceParser__Provider=OpenAI` và
   `OPENAI_API_KEY`.

Giới hạn free tier cần biết:

- Service ngủ khi không dùng → request đầu tiên chậm khoảng 30–60 giây.
- Disk ephemeral: SQLite + ảnh upload **mất khi redeploy/restart**. Demo thì ok;
  dùng thật nên chuyển Postgres (Neon/Supabase free) + object storage (Cloudflare R2/S3)
  cho ảnh — code đã tách DbContext/parser nên đổi không khó.
- Lựa chọn free khác: client web Cloudflare Pages/Vercel/Netlify (static, rất tốt),
  backend Railway/Fly.io (free credit/hạn mức thay đổi theo thời gian) hoặc
  Azure App Service F1 (không hỗ trợ Docker/Linux container ở F1, cân nhắc kỹ).

## Ghi chú phát triển

- DB demo dùng `EnsureCreated()` cho gọn; DB cũ được nâng cấp khi khởi động
  (tạo bảng `Users`/`RefreshTokens`/chi tiêu, thêm cột `UserId`/`Source`/
  `ExtraFee`/`ExtraFeeNote`/`ErrorCode`, đổi index tên duy nhất thành duy nhất theo user).
  **Dữ liệu có trước khi có auth nhận `UserId = 0`** nên không tài khoản nào
  thấy nữa (an toàn hơn gán bừa); muốn giữ, sau khi đăng ký hãy tự chạy
  `UPDATE InvoiceTypes SET UserId = <id của bạn>;` (tương tự `Invoices`,
  `ExpenseCategories`, `Expenses`) trong file SQLite. Ảnh cũ nằm ở
  `uploads/{typeId}/...` vẫn tải được qua endpoint ảnh vì đường dẫn lưu trong
  DB không đổi; ảnh mới lưu ở `uploads/{userId}/...`. Khi cần schema thay đổi
  theo thời gian, chuyển sang EF Core migrations.
- Dòng parse từ ảnh cố ý **không** có đường sửa tay (kể cả khi parse lỗi): chỉ
  đọc lại hình ảnh hoặc xóa/upload lại. Riêng **Chi phí thêm** của hóa đơn là
  trường nhập tay nên sửa trực tiếp được. Nếu sau này muốn "chuyển dòng ảnh
  thành nhập tay để sửa", đó là tính năng riêng cần quyết định thêm.
- Thêm provider parse khác (Azure Document Intelligence, Google Vision, OCR local…):
  implement `IInvoiceParser`/`IExpenseParser` (Application layer) trong
  Infrastructure, throw `ParseException` với error code ổn định + message
  **tiếng Anh** khi lỗi, đăng ký trong `InvoiceApp.Infrastructure/DependencyInjection.cs`
  theo config; thêm bản dịch tiếng Việt cho code mới trong
  `src/clients/web/src/api.ts` (`ERROR_MESSAGES_VI`).
