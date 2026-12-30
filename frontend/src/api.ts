const API_BASE = (import.meta.env.VITE_API_BASE_URL as string | undefined)?.replace(/\/$/, '') ?? ''

// ---------- Auth: JWT access token + refresh token riêng từng thiết bị ----------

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

/** App.vue đăng ký callback này để quay về màn hình đăng nhập khi phiên hết hạn. */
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

async function parseError(resp: Response): Promise<Error> {
  let message = `Lỗi ${resp.status}`
  try {
    const body = await resp.json()
    if (body?.message) message = body.message
  } catch { /* giữ message mặc định */ }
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

/** fetch có gắn access token; gặp 401 thì refresh 1 lần rồi thử lại. */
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

/** Tải file (Excel) có auth rồi kích hoạt download trong trình duyệt. */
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

/** Ảnh hóa đơn/chi tiêu cần token nên tải dạng blob rồi tạo object URL. */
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

// ---------- Hóa đơn ----------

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
  /** true = nhập tay, sửa trực tiếp được; false = parse từ ảnh, phải đọc lại hình ảnh */
  canEdit: boolean
  status: InvoiceStatus
  errorMessage: string | null
  vendor: string | null
  invoiceNumber: string | null
  invoiceDate: string | null
  subTotal: number | null
  taxAmount: number | null
  totalAmount: number | null
  /** Chi phí thêm nhập tay — sửa trực tiếp được trên mọi hóa đơn */
  extraFee: number | null
  extraFeeNote: string | null
  /** Tổng gồm chi phí thêm = totalAmount + extraFee */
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

  /** Chỉ sửa được hóa đơn nhập tay; dòng parse từ ảnh API sẽ trả lỗi 409. */
  updateManualInvoice: (typeId: number, invoiceId: number, input: ManualInvoiceInput) =>
    authFetch(`/api/invoice-types/${typeId}/invoices/${invoiceId}`, jsonInit('PUT', input)).then(handle<Invoice>),

  /** Đọc lại hình ảnh gốc (cách duy nhất cập nhật dòng parse từ ảnh). */
  reparseInvoice: (typeId: number, invoiceId: number) =>
    authFetch(`/api/invoice-types/${typeId}/invoices/${invoiceId}/reparse`, { method: 'POST' })
      .then(handle<Invoice>),

  /** Cập nhật riêng Chi phí thêm nhập tay (mọi hóa đơn, kể cả dòng parse từ ảnh). */
  updateExtraFee: (typeId: number, invoiceId: number, extraFee: number | null, extraFeeNote?: string) =>
    authFetch(`/api/invoice-types/${typeId}/invoices/${invoiceId}/extra-fee`,
      jsonInit('PATCH', { extraFee, extraFeeNote })).then(handle<Invoice>),

  deleteInvoice: (typeId: number, invoiceId: number) =>
    authFetch(`/api/invoice-types/${typeId}/invoices/${invoiceId}`, { method: 'DELETE' }).then(handle<void>),

  exportExcel: (typeId: number) =>
    downloadFile(`/api/invoice-types/${typeId}/invoices/export-excel`, 'hoa-don.xlsx')
}

// ---------- Chi tiêu ----------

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
  /** true = nhập tay, sửa trực tiếp được; false = parse từ ảnh, phải đọc lại hình ảnh */
  canEdit: boolean
  status: ExpenseStatus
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

  /** Chỉ sửa được khoản nhập tay; khoản parse từ ảnh API sẽ trả lỗi 409. */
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

  /** Đọc lại hình ảnh gốc (cách duy nhất cập nhật khoản parse từ ảnh). */
  reparseExpense: (id: number) =>
    authFetch(`/api/expenses/${id}/reparse`, { method: 'POST' }).then(handle<Expense>),

  summary: (month?: string) =>
    authFetch(`/api/expenses/summary${month ? `?month=${month}` : ''}`).then(handle<ExpenseSummary>),

  exportExcel: (month?: string, categoryId?: number | null) =>
    downloadFile(`/api/expenses/export-excel${expenseQuery(month, categoryId)}`, 'chi-tieu.xlsx')
}
