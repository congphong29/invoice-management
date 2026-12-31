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

Version package chính (theo `.csproj` / `package.json` hiện tại):

| Thành phần | Version |
|---|---|
| ASP.NET Core / EF Core Sqlite / JwtBearer / OpenApi | 10.0.0 (`net10.0`) |
| ClosedXML (xuất Excel) | 0.105.0 |
| Microsoft.OpenApi (pin bản vá bảo mật) | 2.7.5 |
| SQLitePCLRaw.lib.e_sqlite3 (pin bản vá bảo mật) | 2.1.13 |
| System.Security.Cryptography.Pkcs (pin bản vá bảo mật) | 10.0.13 |
| Vue | ^3.5.13 |
| Vite / @vitejs/plugin-vue | ^6.0.7 / ^5.2.1 |
| TypeScript / vue-tsc | ^5.7.2 / ^2.2.0 |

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

## Sơ đồ hệ thống & workflow

### 1. Sơ đồ tổng hợp hệ thống

```mermaid
flowchart LR
    User["Người dùng<br/>(trình duyệt)"] --> Web["Client Vue 3 + Vite<br/>src/clients/web :5173"]
    Web -->|"REST /api + JWT Bearer<br/>(dev: Vite proxy)"| Api["ASP.NET Core API .NET 10<br/>InvoiceApp.Api :5000"]
    Api --> App["Application<br/>use-case services + ports"]
    App --> Dom["Domain<br/>entities + domain rules"]
    App -->|"interface (port)"| Infra["Infrastructure<br/>EF Core, parser, auth, Excel, storage"]
    Infra --> DB[("SQLite<br/>invoice-app.db")]
    Infra --> Files[("uploads/userId/<br/>ảnh hóa đơn + bill")]
    Infra --> Parser{"InvoiceParser:Provider"}
    Parser -->|Mock| Mock["Mock parser<br/>dữ liệu giả lập"]
    Parser -->|OpenAI| OpenAI["OpenAI vision<br/>gpt-4o-mini"]
    Infra --> Excel["ClosedXML<br/>file .xlsx"]
```

### 2. Sơ đồ kiến trúc layer (chiều phụ thuộc)

```mermaid
flowchart TD
    Api["InvoiceApp.Api<br/>controllers, Program.cs composition root,<br/>ExceptionHandlingMiddleware"] --> App
    Api --> Infra
    Infra["InvoiceApp.Infrastructure<br/>AppDbContext, repositories, Mock/OpenAI parser,<br/>PBKDF2 + JWT, LocalImageStorage, ClosedXML"] --> App
    Infra --> Dom
    App["InvoiceApp.Application<br/>IAuthService, IInvoiceService, IExpenseService...,<br/>DTOs, ports, ErrorCodes"] --> Dom
    Dom["InvoiceApp.Domain<br/>AppUser, Invoice, Expense + domain rules<br/>không phụ thuộc framework"]
```

Quy tắc: mũi tên là chiều tham chiếu project. Domain không biết gì về
framework; Application chỉ phụ thuộc Domain và định nghĩa **port**
(interface); Infrastructure implement port; Api là composition root duy nhất
đăng ký DI (`AddApplication()` + `AddInfrastructure()` trong `Program.cs`).

### 3. Workflow đăng ký / đăng nhập đa thiết bị + refresh token

```mermaid
flowchart TD
    A["Đăng ký email + mật khẩu"] --> B["Hash PBKDF2 210.000 vòng<br/>+ seed 6 danh mục chi tiêu riêng"]
    B --> C["Cấp access token 30 phút<br/>+ refresh token 30 ngày (phiên thiết bị này)"]
    D["Đăng nhập ở thiết bị khác"] --> E["Tạo phiên MỚI<br/>không đá phiên thiết bị cũ"]
    E --> C
    C --> F{"Access token hết hạn?"}
    F -->|Chưa| G["Gọi API với Bearer token"]
    F -->|Rồi| H["POST /api/auth/refresh"]
    H --> I["Refresh token xoay vòng:<br/>token cũ vô hiệu, cấp cặp token mới"]
    I --> G
    G --> J["Xem / thu hồi từng phiên<br/>GET + DELETE /api/auth/sessions"]
    G --> K["Đăng xuất: chỉ thu hồi<br/>phiên thiết bị hiện tại"]
```

### 4. Workflow upload ảnh hóa đơn, parse, lỗi/thử lại, Excel

```mermaid
flowchart TD
    A["Chọn loại hóa đơn"] --> B["Kéo-thả / Ctrl+V / chọn nhiều ảnh"]
    B --> C["POST multipart files<br/>mỗi ảnh = 1 dòng, trạng thái pending"]
    C --> D["Lưu ảnh uploads/userId/<br/>+ gọi IInvoiceParser"]
    D --> E{"Parse thành công?"}
    E -->|Có| F["parsed: ngày, số HĐ, nhà cung cấp,<br/>MST, trước thuế, VAT, tổng tiền"]
    E -->|Không| G["error + errorCode + lý do<br/>hiện rõ trên từng dòng"]
    G --> H["Đọc lại hình ảnh gốc<br/>POST reparse"]
    H --> D
    F --> I["Nhập Chi phí thêm nếu có<br/>tổng gồm = tổng gốc + chi phí thêm"]
    I --> J["Xuất Excel theo loại<br/>mỗi hình 1 dòng"]
```

### 5. Sequence diagram: luồng upload - parse một ảnh

```mermaid
sequenceDiagram
    actor U as Người dùng
    participant W as Client Vue
    participant C as InvoicesController
    participant S as IInvoiceService
    participant P as IInvoiceParser
    participant R as Repository + SQLite
    U->>W: Kéo-thả ảnh vào loại hóa đơn
    W->>C: POST /api/invoice-types/typeId/invoices (multipart)
    C->>S: UploadAsync(userId, typeId, files)
    S->>R: Lưu dòng pending + đường dẫn ảnh
    S->>P: ParseAsync(ảnh)
    alt Parse thành công
        P-->>S: ParsedInvoice (số HĐ, tổng tiền...)
        S->>R: Cập nhật dòng parsed
    else Parse lỗi
        P-->>S: ParseException (error code tiếng Anh)
        S->>R: Cập nhật dòng error + errorCode
    end
    S-->>C: parsedCount / errorCount + từng dòng
    C-->>W: JSON kết quả
    W-->>U: Bảng hóa đơn, dòng lỗi tô đỏ + nút Đọc lại
```

### 6. Workflow nhập tay + Chi phí thêm

```mermaid
flowchart TD
    A["Nhập tay hóa đơn<br/>POST invoices/manual"] --> B["Trạng thái manual<br/>sửa trực tiếp bằng PUT bất cứ lúc nào"]
    C["Hóa đơn parse từ ảnh<br/>trạng thái parsed/error"] --> D{"Muốn sửa trường đã parse?"}
    D -->|Sửa tay| E["API chặn 409<br/>IMAGE_PARSED_READ_ONLY"]
    D -->|Đúng cách| F["Đọc lại hình ảnh gốc<br/>POST reparse"]
    B --> G["Chi phí thêm nhập tay<br/>PATCH extra-fee"]
    C --> G
    G --> H["grandTotal = totalAmount + extraFee<br/>hiện ở UI, API và Excel"]
```

### 7. Workflow chi tiêu: nhập tay / ảnh bill, tổng tháng

```mermaid
flowchart TD
    A["Chọn danh mục chi tiêu<br/>(seed sẵn hoặc tự tạo)"] --> B{"Cách nhập"}
    B -->|Nhập tay nhanh| C["Ngày, mô tả, số tiền, nơi chi,<br/>phương thức thanh toán"]
    B -->|Ảnh bill siêu thị/nhà hàng| D["Upload nhiều ảnh, mỗi ảnh 1 dòng<br/>parse nơi chi, tổng tiền, món chính"]
    D --> E{"Parse lỗi?"}
    E -->|Có| F["error + lý do, Đọc lại hình ảnh"]
    E -->|Không| G["parsed"]
    C --> H["Danh sách khoản chi<br/>lọc theo tháng / danh mục"]
    G --> H
    H --> I["GET /api/expenses/summary<br/>tổng theo danh mục + theo tháng"]
    H --> J["Xuất Excel chi tiêu"]
```

## Chạy local

Yêu cầu môi trường:

| Công cụ | Version | Kiểm tra |
|---|---|---|
| .NET SDK | 10.x (project `net10.0`) | `dotnet --list-sdks` |
| Node.js | 20+ (kèm npm) | `node --version` |
| Git | bất kỳ bản mới | `git --version` |

Clone và build toàn bộ backend trước (build ở thư mục chứa solution để kiểm
tra cả 4 project):

```bash
git clone https://github.com/congphong29/invoice-management.git
cd invoice-management/src/backend
dotnet build InvoiceApp.sln
```

Backend (terminal 1):

```bash
cd src/backend/InvoiceApp.Api
dotnet run --urls http://localhost:5000
# API: http://localhost:5000  |  OpenAPI: http://localhost:5000/openapi/v1.json
# Health check: http://localhost:5000/health
# DB SQLite (invoice-app.db) + thư mục uploads/ tự tạo cạnh project Api
# khi chạy lần đầu.
```

Windows PowerShell chạy tương tự, chỉ khác dấu đường dẫn (`src\backend\...`)
và cách đặt biến môi trường (`$env:Jwt__Key = "..."` trước lệnh `dotnet run`).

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

1. Code đã có trên GitHub tại `congphong29/invoice-management` (nhánh `main`).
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

## Troubleshooting

- **`dotnet build` lỗi restore: `Cannot create a file when that file already
  exists`** (NuGet.targets) — thư mục `obj` bị khóa/hỏng sau lần restore
  trước, không phải lỗi code. Đóng Visual Studio nếu đang mở solution, xóa
  `bin`/`obj` của cả 4 project rồi build lại. PowerShell:

  ```powershell
  cd src\backend
  Get-ChildItem -Recurse -Directory -Include bin,obj | Remove-Item -Recurse -Force
  dotnet build InvoiceApp.sln
  ```

  Vẫn lỗi thì xóa cache NuGet: `dotnet nuget locals all --clear` rồi build lại.
- **Warning NU1902/NU1903 (package có lỗ hổng bảo mật)** — các package phụ
  thuộc dễ tổn thương đã được pin trực tiếp lên bản vá trong `.csproj`
  (`SQLitePCLRaw.lib.e_sqlite3` 2.1.13, `System.Security.Cryptography.Pkcs`
  10.0.13, `Microsoft.OpenApi` 2.7.5 — xem bảng version ở trên). Nếu sau này
  NuGet báo advisory mới, pin package đó lên version đã vá tương tự thay vì
  tắt audit.
- **Backend không khởi động ở production, log thiếu Jwt key** — đặt biến môi
  trường `Jwt__Key` (chuỗi ngẫu nhiên ≥ 32 ký tự). Local Development không
  đặt thì dùng key dev mặc định kèm cảnh báo log, chỉ dùng cho máy dev.
- **Client gọi API lỗi CORS / không kết nối được** — kiểm tra backend đang
  chạy ở `http://localhost:5000` (Vite proxy `/api` trỏ về đó); chạy backend
  cổng khác thì sửa `server.proxy` trong `src/clients/web/vite.config.ts`
  hoặc đặt `VITE_API_BASE_URL`. Deploy static thì thêm origin của client vào
  `Cors__AllowedOrigins__0` phía backend.
- **Upload ảnh nào cũng parse lỗi** — đang dùng parser `Mock` thì tên file
  chứa `error`/`loi` cố tình lỗi để demo; dùng parser `OpenAI` thì kiểm tra
  `InvoiceParser__Provider=OpenAI` và `OPENAI_API_KEY` đã đặt chưa. Lý do cụ
  thể luôn hiện trên từng dòng lỗi.
- **Sửa hóa đơn/khoản chi bị `409 IMAGE_PARSED_READ_ONLY`** — đúng thiết kế:
  dòng parse từ ảnh không sửa tay, bấm **Đọc lại hình ảnh**; chỉ dòng nhập
  tay và trường **Chi phí thêm** mới sửa trực tiếp được.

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
