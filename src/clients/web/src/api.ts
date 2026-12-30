const API_BASE = (import.meta.env.VITE_API_BASE_URL as string | undefined)?.replace(/\/$/, '') ?? ''

// ---------- Auth: JWT access token + per-device refresh token ----------

export interface User {
  id: number
  email: string
  displayName: string | null
  createdAt: string
}

export interface AuthResponse {
  accessToken: string
  refreshToken: string
  accessTokenExpiresAt: string
  user: User
}

export interface Session {
  id: number
  deviceName: string | null
  createdAt: string
  lastUsedAt: string
  expiresAt: string
  isCurrent: boolean
}

const ACCESS_KEY = 'invoice-app.accessToken'
const REFRESH_KEY = 'invoice-app.refreshToken'
const USER_KEY = 'invoice-app.user'

export const authStore = {
  get accessToken() { return localStorage.getItem(ACCESS_KEY) },
  get refreshToken() { return localStorage.getItem(REFRESH_KEY) },
  get user(): User | null {
    try { return JSON.parse(localStorage.getItem(USER_KEY) ?? 'null') as User | null } catch { return null }
  },
  save(resp: AuthResponse) {
    localStorage.setItem(ACCESS_KEY, resp.accessToken)
    localStorage.setItem(REFRESH_KEY, resp.refreshToken)
    localStorage.setItem(USER_KEY, JSON.stringify(resp.user))
  },
  clear() {
    localStorage.removeItem(ACCESS_KEY)
    localStorage.removeItem(REFRESH_KEY)
    localStorage.removeItem(USER_KEY)
  }
}

/** App.vue registers this callback to return to the login screen when the session expires. */
let onUnauthorized: (() => void) | null = null
export function setUnauthorizedHandler(fn: () => void) { onUnauthorized = fn }

function deviceName(): string {
  const ua = navigator.userAgent
  const platform = /iPhone|iPad/.test(ua) ? 'iPhone/iPad'
    : /Android/.test(ua) ? 'Android'
    : /Macintosh/.test(ua) ? 'Mac'
    : /Windows/.test(ua) ? 'Windows' : 'Web'
  const browser = /Edg\//.test(ua) ? 'Edge' : /Chrome\//.test(ua) ? 'Chrome'
    : /Firefox\//.test(ua) ? 'Firefox' : /Safari\//.test(ua) ? 'Safari' : 'Browser'
  return `${browser} trên ${platform}`
}

/**
 * The backend always returns English messages with a stable error code:
 * { code, message }. Only the client shows Vietnamese text, mapped from
 * the code here; unmapped codes fall back to the original English message.
 */
const ERROR_MESSAGES_VI: Record<string, string> = {
  VALIDATION_ERROR: 'Dữ liệu không hợp lệ.',
  INVALID_EMAIL: 'Email không hợp lệ.',
  PASSWORD_TOO_SHORT: 'Mật khẩu phải có ít nhất 8 ký tự.',
  EMAIL_ALREADY_REGISTERED: 'Email này đã có tài khoản. Hãy đăng nhập.',
  INVALID_CREDENTIALS: 'Email hoặc mật khẩu không đúng.',
  SESSION_EXPIRED: 'Phiên đăng nhập đã hết hạn hoặc đã bị thu hồi. Hãy đăng nhập lại.',
  ACCOUNT_NOT_FOUND: 'Tài khoản không còn tồn tại.',
  SESSION_NOT_FOUND: 'Không tìm thấy phiên đăng nhập này.',
  INVOICE_TYPE_NOT_FOUND: 'Không tìm thấy loại hóa đơn này.',
  INVOICE_TYPE_NAME_REQUIRED: 'Tên loại hóa đơn không được để trống.',
  INVOICE_TYPE_ALREADY_EXISTS: 'Loại hóa đơn này đã tồn tại.',
  INVOICE_NOT_FOUND: 'Không tìm thấy hóa đơn này.',
  EXPENSE_CATEGORY_NOT_FOUND: 'Không tìm thấy danh mục chi tiêu này. Hãy tạo/chọn danh mục trước.',
  EXPENSE_CATEGORY_NAME_REQUIRED: 'Tên danh mục chi tiêu không được để trống.',
  EXPENSE_CATEGORY_ALREADY_EXISTS: 'Danh mục chi tiêu này đã tồn tại.',
  EXPENSE_NOT_FOUND: 'Không tìm thấy khoản chi này.',
  EXPENSE_DESCRIPTION_REQUIRED: 'Mô tả khoản chi không được để trống.',
  AMOUNT_NEGATIVE: 'Số tiền không được âm.',
  IMAGE_PARSED_READ_ONLY: 'Dữ liệu này được parse từ hình ảnh nên không sửa tay trực tiếp được. Hãy bấm "Đọc lại hình ảnh" để cập nhật từ ảnh gốc.',
  NO_FILES_UPLOADED: 'Chưa chọn ảnh nào.',
  UNSUPPORTED_IMAGE_FILE: 'File không phải ảnh hỗ trợ. Hãy xóa dòng này và upload lại ảnh đúng định dạng.',
  MANUAL_ROW_HAS_NO_IMAGE: 'Dòng nhập tay không có hình ảnh để đọc lại. Hãy sửa trực tiếp.',
  ROW_HAS_NO_VALID_IMAGE: 'Dòng này không có ảnh hợp lệ để đọc lại. Hãy xóa và upload lại ảnh đúng định dạng.',
  IMAGE_NOT_FOUND: 'Không tìm thấy ảnh.',
  PARSE_FAILED: 'Không đọc được dữ liệu từ ảnh. Hãy chụp lại rõ hơn rồi bấm Đọc lại hình ảnh.',
  PARSE_AMOUNT_NOT_FOUND: 'Đọc được ảnh nhưng không tìm thấy tổng tiền. Hãy đọc lại hình ảnh hoặc xóa dòng này và upload lại ảnh rõ hơn.',
  STORED_IMAGE_MISSING: 'File ảnh không còn trên server.',
  PARSER_NOT_CONFIGURED: 'Chưa cấu hình API key cho bộ đọc ảnh. Hãy đặt key rồi đọc lại hình ảnh, hoặc đổi sang chế độ Mock để demo.',
  PARSER_PROVIDER_ERROR: 'Không gọi được dịch vụ đọc ảnh. Hãy thử lại sau.',
  UNEXPECTED_ERROR: 'Đã xảy ra lỗi không mong muốn.'
}

/** Maps a backend error code to a friendly Vietnamese message. */
export function localizeError(code: string | null | undefined, fallbackMessage?: string | null): string {
  if (code && ERROR_MESSAGES_VI[code]) return ERROR_MESSAGES_VI[code]
  return fallbackMessage ?? 'Đã xảy ra lỗi.'
}

/** Vietnamese text for a row's stored parse error (code + English message). */
export function localizeRowError(row: { errorCode?: string | null; errorMessage?: string | null }): string {
  return localizeError(row.errorCode, row.errorMessage)
}

async function parseError(resp: Response): Promise<Error> {
  let message = `Lỗi ${resp.status}`
  try {
    const body = await resp.json()
    if (body?.code || body?.message) message = localizeError(body.code, body.message)
  } catch { /* keep the default message */ }
  return new Error(message)
}

let refreshing: Promise<boolean> | null = null
async function tryRefresh(): Promise<boolean> {
  const refreshToken = authStore.refreshToken
  if (!refreshToken) return false
  refreshing ??= (async () => {
    try {
      const resp = await fetch(`${API_BASE}/api/auth/refresh`, {
        method: 'POST',
        headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify({ refreshToken, deviceName: deviceName() })
      })
      if (!resp.ok) return false
      authStore.save((await resp.json()) as AuthResponse)
      return true
    } catch {
      return false
    } finally {
      refreshing = null
    }
  })()
  return refreshing
}

/** fetch with the access token attached; on 401, refresh once and retry. */
async function authFetch(path: string, init: RequestInit = {}): Promise<Response> {
  const send = () => fetch(`${API_BASE}${path}`, {
    ...init,
    headers: {
      ...(init.headers ?? {}),
      ...(authStore.accessToken ? { Authorization: `Bearer ${authStore.accessToken}` } : {})
    }
  })
  let resp = await send()
  if (resp.status === 401 && authStore.refreshToken && await tryRefresh()) {
    resp = await send()
  }
  if (resp.status === 401) {
    authStore.clear()
    onUnauthorized?.()
  }
  return resp
}

async function handle<T>(resp: Response): Promise<T> {
  if (!resp.ok) throw await parseError(resp)
  if (resp.status === 204) return undefined as T
  return resp.json() as Promise<T>
}

function jsonInit(method: string, body: unknown): RequestInit {
  return { method, headers: { 'Content-Type': 'application/json' }, body: JSON.stringify(body) }
}

/** Downloads an authenticated file (Excel) and triggers the browser download. */
export async function downloadFile(path: string, fallbackName: string) {
  const resp = await authFetch(path)
  if (!resp.ok) throw await parseError(resp)
  const blob = await resp.blob()
  const disposition = resp.headers.get('Content-Disposition') ?? ''
  const match = /filename\*?=(?:UTF-8'')?"?([^";]+)"?/i.exec(disposition)
  const url = URL.createObjectURL(blob)
  const a = document.createElement('a')
  a.href = url
  a.download = match ? decodeURIComponent(match[1]) : fallbackName
  a.click()
  URL.revokeObjectURL(url)
}

/** Invoice/expense images need a token, so fetch as a blob and create an object URL. */
const imageUrlCache = new Map<string, Promise<string>>()
export function fetchImageObjectUrl(path: string): Promise<string> {
  let cached = imageUrlCache.get(path)
  if (!cached) {
    cached = authFetch(path).then(async (resp) => {
      if (!resp.ok) throw await parseError(resp)
      return URL.createObjectURL(await resp.blob())
    })
    imageUrlCache.set(path, cached)
  }
  return cached
}

export const authApi = {
  register: (email: string, password: string, displayName?: string) =>
    fetch(`${API_BASE}/api/auth/register`, jsonInit('POST', { email, password, displayName, deviceName: deviceName() }))
      .then(handle<AuthResponse>),
  login: (email: string, password: string) =>
    fetch(`${API_BASE}/api/auth/login`, jsonInit('POST', { email, password, deviceName: deviceName() }))
      .then(handle<AuthResponse>),
  me: () => authFetch('/api/auth/me').then(handle<User>),
  sessions: () => authFetch('/api/auth/sessions').then(handle<Session[]>),
  revokeSession: (id: number) =>
    authFetch(`/api/auth/sessions/${id}`, { method: 'DELETE' }).then(handle<void>),
  logout: async () => {
    const refreshToken = authStore.refreshToken
    try {
      if (refreshToken) await authFetch('/api/auth/logout', jsonInit('POST', { refreshToken }))
    } finally {
      authStore.clear()
      imageUrlCache.clear()
    }
  }
}

// ---------- Invoices ----------

export interface InvoiceType {
  id: number
  name: string
  description: string | null
  invoiceCount: number
  createdAt: string
}

export type InvoiceStatus = 'manual' | 'pending' | 'parsed' | 'error'
export type InvoiceSource = 'manual' | 'image'

export interface Invoice {
  id: number
  invoiceTypeId: number
  originalFileName: string | null
  imageUrl: string | null
  source: InvoiceSource
  /** true = manual entry, directly editable; false = image-parsed, the image must be re-read */
  canEdit: boolean
  status: InvoiceStatus
  errorCode: string | null
  errorMessage: string | null
  vendor: string | null
  invoiceNumber: string | null
  invoiceDate: string | null
  subTotal: number | null
  taxAmount: number | null
  totalAmount: number | null
  /** Manually entered extra fee; directly editable on every invoice */
  extraFee: number | null
  extraFeeNote: string | null
  /** Grand total including the extra fee = totalAmount + extraFee */
  grandTotal: number | null
  currency: string | null
  createdAt: string
  parsedAt: string | null
}

export interface ManualInvoiceInput {
  vendor?: string
  invoiceNumber?: string
  invoiceDate?: string | null
  subTotal?: number | null
  taxAmount?: number | null
  totalAmount?: number | null
  extraFee?: number | null
  extraFeeNote?: string
  currency?: string
}

export interface UploadResult {
  invoices: Invoice[]
  parsedCount: number
  errorCount: number
}

export const api = {
  listTypes: () => authFetch('/api/invoice-types').then(handle<InvoiceType[]>),

  createType: (name: string, description?: string) =>
    authFetch('/api/invoice-types', jsonInit('POST', { name, description })).then(handle<InvoiceType>),

  updateType: (id: number, name: string, description?: string) =>
    authFetch(`/api/invoice-types/${id}`, jsonInit('PUT', { name, description })).then(handle<InvoiceType>),

  deleteType: (id: number) =>
    authFetch(`/api/invoice-types/${id}`, { method: 'DELETE' }).then(handle<void>),

  listInvoices: (typeId: number) =>
    authFetch(`/api/invoice-types/${typeId}/invoices`).then(handle<Invoice[]>),

  uploadInvoices: (typeId: number, files: File[]) => {
    const form = new FormData()
    for (const f of files) form.append('files', f)
    return authFetch(`/api/invoice-types/${typeId}/invoices`, { method: 'POST', body: form })
      .then(handle<UploadResult>)
  },

  createManualInvoice: (typeId: number, input: ManualInvoiceInput) =>
    authFetch(`/api/invoice-types/${typeId}/invoices/manual`, jsonInit('POST', input)).then(handle<Invoice>),

  /** Only manual invoices can be edited; image-parsed rows return 409. */
  updateManualInvoice: (typeId: number, invoiceId: number, input: ManualInvoiceInput) =>
    authFetch(`/api/invoice-types/${typeId}/invoices/${invoiceId}`, jsonInit('PUT', input)).then(handle<Invoice>),

  /** Re-reads the original image (the only way to update an image-parsed row). */
  reparseInvoice: (typeId: number, invoiceId: number) =>
    authFetch(`/api/invoice-types/${typeId}/invoices/${invoiceId}/reparse`, { method: 'POST' })
      .then(handle<Invoice>),

  /** Updates only the manual extra fee (every invoice, including image-parsed rows). */
  updateExtraFee: (typeId: number, invoiceId: number, extraFee: number | null, extraFeeNote?: string) =>
    authFetch(`/api/invoice-types/${typeId}/invoices/${invoiceId}/extra-fee`,
      jsonInit('PATCH', { extraFee, extraFeeNote })).then(handle<Invoice>),

  deleteInvoice: (typeId: number, invoiceId: number) =>
    authFetch(`/api/invoice-types/${typeId}/invoices/${invoiceId}`, { method: 'DELETE' }).then(handle<void>),

  exportExcel: (typeId: number) =>
    downloadFile(`/api/invoice-types/${typeId}/invoices/export-excel`, 'hoa-don.xlsx')
}

// ---------- Expenses ----------

export interface ExpenseCategory {
  id: number
  name: string
  icon: string | null
  description: string | null
  isSeeded: boolean
  expenseCount: number
  totalAmount: number
  createdAt: string
}

export type ExpenseStatus = 'manual' | 'pending' | 'parsed' | 'error'
export type ExpenseSource = 'manual' | 'image'

export interface Expense {
  id: number
  categoryId: number
  categoryName: string | null
  date: string
  description: string
  amount: number
  merchant: string | null
  paymentMethod: string | null
  note: string | null
  currency: string
  source: ExpenseSource
  /** true = manual entry, directly editable; false = image-parsed, the image must be re-read */
  canEdit: boolean
  status: ExpenseStatus
  errorCode: string | null
  errorMessage: string | null
  originalFileName: string | null
  imageUrl: string | null
  createdAt: string
  parsedAt: string | null
}

export interface ExpenseInput {
  categoryId: number
  date: string
  description: string
  amount: number
  merchant?: string
  paymentMethod?: string
  note?: string
  currency?: string
}

export interface ExpenseUploadResult {
  expenses: Expense[]
  parsedCount: number
  errorCount: number
}

export interface ExpenseSummary {
  month: string | null
  totalCount: number
  totalAmount: number
  byCategory: { categoryId: number; categoryName: string; icon: string | null; count: number; totalAmount: number }[]
  byMonth: { month: string; count: number; totalAmount: number }[]
}

function expenseQuery(month?: string, categoryId?: number | null): string {
  const params = new URLSearchParams()
  if (month) params.set('month', month)
  if (categoryId) params.set('categoryId', String(categoryId))
  const qs = params.toString()
  return qs ? `?${qs}` : ''
}

export const expenseApi = {
  listCategories: () => authFetch('/api/expense-categories').then(handle<ExpenseCategory[]>),

  createCategory: (name: string, icon?: string, description?: string) =>
    authFetch('/api/expense-categories', jsonInit('POST', { name, icon, description }))
      .then(handle<ExpenseCategory>),

  updateCategory: (id: number, name: string, icon?: string, description?: string) =>
    authFetch(`/api/expense-categories/${id}`, jsonInit('PUT', { name, icon, description }))
      .then(handle<ExpenseCategory>),

  deleteCategory: (id: number) =>
    authFetch(`/api/expense-categories/${id}`, { method: 'DELETE' }).then(handle<void>),

  listExpenses: (month?: string, categoryId?: number | null) =>
    authFetch(`/api/expenses${expenseQuery(month, categoryId)}`).then(handle<Expense[]>),

  createExpense: (input: ExpenseInput) =>
    authFetch('/api/expenses', jsonInit('POST', input)).then(handle<Expense>),

  /** Only manual expenses can be edited; image-parsed rows return 409. */
  updateExpense: (id: number, input: ExpenseInput) =>
    authFetch(`/api/expenses/${id}`, jsonInit('PUT', input)).then(handle<Expense>),

  deleteExpense: (id: number) =>
    authFetch(`/api/expenses/${id}`, { method: 'DELETE' }).then(handle<void>),

  uploadExpenses: (categoryId: number, files: File[]) => {
    const form = new FormData()
    form.append('categoryId', String(categoryId))
    for (const f of files) form.append('files', f)
    return authFetch('/api/expenses/upload', { method: 'POST', body: form })
      .then(handle<ExpenseUploadResult>)
  },

  /** Re-reads the original image (the only way to update an image-parsed row). */
  reparseExpense: (id: number) =>
    authFetch(`/api/expenses/${id}/reparse`, { method: 'POST' }).then(handle<Expense>),

  summary: (month?: string) =>
    authFetch(`/api/expenses/summary${month ? `?month=${month}` : ''}`).then(handle<ExpenseSummary>),

  exportExcel: (month?: string, categoryId?: number | null) =>
    downloadFile(`/api/expenses/export-excel${expenseQuery(month, categoryId)}`, 'chi-tieu.xlsx')
}
