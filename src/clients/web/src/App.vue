<script setup lang="ts">
import { computed, onMounted, onUnmounted, ref } from 'vue'
import {
  api, authApi, authStore, localizeRowError, setUnauthorizedHandler,
  type Invoice, type InvoiceType, type Session, type User
} from './api'
import AuthView from './AuthView.vue'
import AuthImage from './AuthImage.vue'
import ExpensesView from './ExpensesView.vue'

const currentUser = ref<User | null>(authStore.user)
const sessions = ref<Session[]>([])
const showSessions = ref(false)

const tab = ref<'invoices' | 'expenses'>('invoices')

const types = ref<InvoiceType[]>([])
const selectedTypeId = ref<number | null>(null)
const invoices = ref<Invoice[]>([])
const loading = ref(false)
const uploading = ref(false)
const banner = ref<{ kind: 'ok' | 'error'; text: string } | null>(null)
const dragOver = ref(false)
const fileInput = ref<HTMLInputElement | null>(null)

const newTypeName = ref('')
const newTypeDesc = ref('')
const editingType = ref<InvoiceType | null>(null)

// Manual invoice form (directly editable) + extra fee
const editingInvoice = ref<Invoice | null>(null)
const manualForm = ref({
  vendor: '', invoiceNumber: '', invoiceDate: '',
  subTotal: null as number | null, taxAmount: null as number | null,
  totalAmount: null as number | null,
  extraFee: null as number | null, extraFeeNote: ''
})
// Quick per-row extra fee editing (every invoice)
const extraFeeDraft = ref<Record<number, { amount: number | null; note: string }>>({})

const selectedType = computed(() => types.value.find((t) => t.id === selectedTypeId.value) ?? null)
const errorInvoices = computed(() => invoices.value.filter((i) => i.status === 'error'))

function showBanner(kind: 'ok' | 'error', text: string) {
  banner.value = { kind, text }
}

async function loadTypes() {
  types.value = await api.listTypes()
  if (selectedTypeId.value === null && types.value.length > 0) {
    selectedTypeId.value = types.value[0].id
  }
}

async function loadInvoices() {
  if (selectedTypeId.value === null) {
    invoices.value = []
    return
  }
  loading.value = true
  try {
    invoices.value = await api.listInvoices(selectedTypeId.value)
  } catch (e) {
    showBanner('error', `Không tải được hóa đơn: ${(e as Error).message}`)
  } finally {
    loading.value = false
  }
}

async function selectType(id: number) {
  selectedTypeId.value = id
  banner.value = null
  await loadInvoices()
}

async function submitType() {
  const name = newTypeName.value.trim()
  if (!name) return
  try {
    if (editingType.value) {
      await api.updateType(editingType.value.id, name, newTypeDesc.value.trim() || undefined)
      showBanner('ok', `Đã cập nhật loại hóa đơn "${name}".`)
    } else {
      const created = await api.createType(name, newTypeDesc.value.trim() || undefined)
      selectedTypeId.value = created.id
      showBanner('ok', `Đã tạo loại hóa đơn "${name}".`)
    }
    newTypeName.value = ''
    newTypeDesc.value = ''
    editingType.value = null
    await loadTypes()
    await loadInvoices()
  } catch (e) {
    showBanner('error', (e as Error).message)
  }
}

function startEditType(t: InvoiceType) {
  editingType.value = t
  newTypeName.value = t.name
  newTypeDesc.value = t.description ?? ''
}

async function removeType(t: InvoiceType) {
  if (!confirm(`Xóa loại "${t.name}" và toàn bộ ${t.invoiceCount} hóa đơn trong đó?`)) return
  try {
    await api.deleteType(t.id)
    if (selectedTypeId.value === t.id) selectedTypeId.value = null
    await loadTypes()
    await loadInvoices()
    showBanner('ok', `Đã xóa loại hóa đơn "${t.name}".`)
  } catch (e) {
    showBanner('error', (e as Error).message)
  }
}

async function uploadFiles(files: File[]) {
  const images = files.filter((f) => f.type.startsWith('image/'))
  if (images.length === 0) {
    showBanner('error', 'Không có file ảnh nào hợp lệ để upload.')
    return
  }
  if (selectedTypeId.value === null) {
    showBanner('error', 'Hãy tạo/chọn một loại hóa đơn trước khi thêm hình.')
    return
  }
  uploading.value = true
  banner.value = null
  try {
    const result = await api.uploadInvoices(selectedTypeId.value, images)
    await loadTypes()
    await loadInvoices()
    if (result.errorCount > 0) {
      showBanner(
        'error',
        `Parse xong: ${result.parsedCount} ảnh thành công, ${result.errorCount} ảnh LỖI — xem chi tiết lỗi ở từng dòng bên dưới và bấm "Đọc lại hình ảnh".`
      )
    } else {
      showBanner('ok', `Đã parse thành công ${result.parsedCount} hóa đơn.`)
    }
  } catch (e) {
    showBanner('error', `Upload/parse thất bại: ${(e as Error).message}`)
  } finally {
    uploading.value = false
  }
}

function onFileChange(e: Event) {
  const input = e.target as HTMLInputElement
  if (input.files) void uploadFiles([...input.files])
  input.value = ''
}

function onDrop(e: DragEvent) {
  dragOver.value = false
  if (e.dataTransfer?.files) void uploadFiles([...e.dataTransfer.files])
}

function onPaste(e: ClipboardEvent) {
  if (tab.value !== 'invoices') return
  const files = [...(e.clipboardData?.files ?? [])]
  if (files.length > 0) void uploadFiles(files)
}

async function submitManualInvoice() {
  if (selectedTypeId.value === null) {
    showBanner('error', 'Hãy tạo/chọn một loại hóa đơn trước.')
    return
  }
  const input = {
    vendor: manualForm.value.vendor.trim() || undefined,
    invoiceNumber: manualForm.value.invoiceNumber.trim() || undefined,
    invoiceDate: manualForm.value.invoiceDate || null,
    subTotal: manualForm.value.subTotal,
    taxAmount: manualForm.value.taxAmount,
    totalAmount: manualForm.value.totalAmount,
    extraFee: manualForm.value.extraFee,
    extraFeeNote: manualForm.value.extraFeeNote.trim() || undefined
  }
  try {
    if (editingInvoice.value) {
      await api.updateManualInvoice(selectedTypeId.value, editingInvoice.value.id, input)
      showBanner('ok', 'Đã lưu hóa đơn nhập tay.')
    } else {
      await api.createManualInvoice(selectedTypeId.value, input)
      showBanner('ok', 'Đã thêm hóa đơn nhập tay.')
    }
    cancelEditInvoice()
    await loadTypes()
    await loadInvoices()
  } catch (e) {
    showBanner('error', (e as Error).message)
  }
}

function startEditInvoice(inv: Invoice) {
  if (!inv.canEdit) return
  editingInvoice.value = inv
  manualForm.value = {
    vendor: inv.vendor ?? '', invoiceNumber: inv.invoiceNumber ?? '',
    invoiceDate: inv.invoiceDate ?? '',
    subTotal: inv.subTotal, taxAmount: inv.taxAmount, totalAmount: inv.totalAmount,
    extraFee: inv.extraFee, extraFeeNote: inv.extraFeeNote ?? ''
  }
  window.scrollTo({ top: 0, behavior: 'smooth' })
}

function cancelEditInvoice() {
  editingInvoice.value = null
  manualForm.value = {
    vendor: '', invoiceNumber: '', invoiceDate: '',
    subTotal: null, taxAmount: null, totalAmount: null, extraFee: null, extraFeeNote: ''
  }
}

function extraDraft(inv: Invoice) {
  extraFeeDraft.value[inv.id] ??= { amount: inv.extraFee, note: inv.extraFeeNote ?? '' }
  return extraFeeDraft.value[inv.id]
}

async function saveExtraFee(inv: Invoice) {
  const draft = extraDraft(inv)
  try {
    const updated = await api.updateExtraFee(
      inv.invoiceTypeId, inv.id, draft.amount, draft.note.trim() || undefined)
    const idx = invoices.value.findIndex((i) => i.id === inv.id)
    if (idx >= 0) invoices.value[idx] = updated
    showBanner('ok', `Đã cập nhật Chi phí thêm. Tổng gồm chi phí thêm: ${fmtMoney(updated.grandTotal, updated.currency)}`)
  } catch (e) {
    showBanner('error', (e as Error).message)
  }
}

async function retry(inv: Invoice) {
  try {
    const updated = await api.reparseInvoice(inv.invoiceTypeId, inv.id)
    const idx = invoices.value.findIndex((i) => i.id === inv.id)
    if (idx >= 0) invoices.value[idx] = updated
    if (updated.status === 'error') {
      showBanner('error', `Đọc lại hình ảnh vẫn lỗi (${inv.originalFileName}): ${localizeRowError(updated)}`)
    } else {
      showBanner('ok', `Đã đọc lại hình ảnh: ${inv.originalFileName}`)
    }
  } catch (e) {
    showBanner('error', (e as Error).message)
  }
}

async function removeInvoice(inv: Invoice) {
  if (!confirm(`Xóa hóa đơn "${inv.originalFileName}"?`)) return
  try {
    await api.deleteInvoice(inv.invoiceTypeId, inv.id)
    invoices.value = invoices.value.filter((i) => i.id !== inv.id)
    await loadTypes()
  } catch (e) {
    showBanner('error', (e as Error).message)
  }
}

async function exportExcel() {
  if (selectedTypeId.value === null) return
  try {
    await api.exportExcel(selectedTypeId.value)
  } catch (e) {
    showBanner('error', `Xuất Excel thất bại: ${(e as Error).message}`)
  }
}

function fmtMoney(v: number | null, currency: string | null) {
  if (v === null) return '—'
  return v.toLocaleString('vi-VN') + (currency ? ` ${currency}` : '')
}

function statusLabel(inv: Invoice) {
  switch (inv.status) {
    case 'manual': return '✍️ Nhập tay'
    case 'parsed': return '✅ Từ ảnh'
    case 'error': return '❌ Lỗi'
    default: return '⏳ Đang chờ'
  }
}

async function onLoggedIn(user: User) {
  currentUser.value = user
  try {
    await loadTypes()
    await loadInvoices()
  } catch (e) {
    showBanner('error', `Không tải được dữ liệu: ${(e as Error).message}`)
  }
}

async function logout() {
  await authApi.logout()
  currentUser.value = null
  types.value = []
  invoices.value = []
  selectedTypeId.value = null
  showSessions.value = false
}

async function toggleSessions() {
  showSessions.value = !showSessions.value
  if (showSessions.value) {
    try {
      sessions.value = await authApi.sessions()
    } catch (e) {
      showBanner('error', (e as Error).message)
    }
  }
}

async function revokeSession(session: Session) {
  if (!confirm(`Thu hồi phiên "${session.deviceName ?? 'thiết bị'}"? Thiết bị đó sẽ phải đăng nhập lại.`)) return
  try {
    await authApi.revokeSession(session.id)
    sessions.value = await authApi.sessions()
    if (session.isCurrent) await logout()
  } catch (e) {
    showBanner('error', (e as Error).message)
  }
}

onMounted(async () => {
  window.addEventListener('paste', onPaste)
  setUnauthorizedHandler(() => { currentUser.value = null })
  if (!currentUser.value) return
  try {
    currentUser.value = await authApi.me()
    await loadTypes()
    await loadInvoices()
  } catch (e) {
    if (currentUser.value) {
      showBanner('error', `Không kết nối được backend: ${(e as Error).message}. Backend đã chạy chưa (dotnet run)?`)
    }
  }
})
onUnmounted(() => window.removeEventListener('paste', onPaste))
</script>

<template>
  <AuthView v-if="!currentUser" @logged-in="onLoggedIn" />

  <template v-else>
  <header class="app-header">
    <nav class="app-tabs">
      <button :class="{ active: tab === 'invoices' }" @click="tab = 'invoices'">🧾 Hóa đơn</button>
      <button :class="{ active: tab === 'expenses' }" @click="tab = 'expenses'">💸 Chi tiêu</button>
    </nav>
    <div class="user-box">
      <span>👤 {{ currentUser.displayName ?? currentUser.email }}</span>
      <button @click="toggleSessions">📱 Thiết bị</button>
      <button @click="logout">Đăng xuất</button>
    </div>
  </header>

  <div v-if="showSessions" class="sessions-panel">
    <h3>Thiết bị đang đăng nhập ({{ sessions.length }})</h3>
    <ul>
      <li v-for="s in sessions" :key="s.id">
        <span>
          {{ s.deviceName ?? 'Thiết bị không tên' }}
          <strong v-if="s.isCurrent">(thiết bị này)</strong>
          <small>· hoạt động gần nhất {{ new Date(s.lastUsedAt).toLocaleString('vi-VN') }}</small>
        </span>
        <button @click="revokeSession(s)">Thu hồi</button>
      </li>
      <li v-if="sessions.length === 0" class="muted">Không có phiên nào.</li>
    </ul>
  </div>

  <ExpensesView v-if="tab === 'expenses'" />

  <div v-else class="layout">
    <aside class="sidebar">
      <h1>🧾 Hóa đơn</h1>

      <form class="type-form" @submit.prevent="submitType">
        <h2>{{ editingType ? 'Sửa loại hóa đơn' : 'Tạo loại hóa đơn' }}</h2>
        <input v-model="newTypeName" placeholder="Tên loại, vd: Điện nước, Ăn uống…" required />
        <input v-model="newTypeDesc" placeholder="Mô tả (không bắt buộc)" />
        <div class="row">
          <button type="submit" class="primary">{{ editingType ? 'Lưu' : '＋ Tạo loại' }}</button>
          <button v-if="editingType" type="button" @click="editingType = null; newTypeName = ''; newTypeDesc = ''">
            Hủy
          </button>
        </div>
      </form>

      <ul class="type-list">
        <li
          v-for="t in types"
          :key="t.id"
          :class="{ active: t.id === selectedTypeId }"
          @click="selectType(t.id)"
        >
          <div class="type-main">
            <strong>{{ t.name }}</strong>
            <small>{{ t.invoiceCount }} hóa đơn</small>
            <small v-if="t.description" class="muted">{{ t.description }}</small>
          </div>
          <div class="type-actions" @click.stop>
            <button title="Sửa" @click="startEditType(t)">✏️</button>
            <button title="Xóa" @click="removeType(t)">🗑️</button>
          </div>
        </li>
        <li v-if="types.length === 0" class="muted">Chưa có loại hóa đơn nào. Tạo loại đầu tiên ở trên.</li>
      </ul>
    </aside>

    <main class="content">
      <div v-if="banner" :class="['banner', banner.kind]">{{ banner.text }}</div>

      <template v-if="selectedType">
        <header class="content-head">
          <h2>{{ selectedType.name }}</h2>
          <button class="primary" :disabled="invoices.length === 0" @click="exportExcel">
            ⬇️ Xuất Excel (.xlsx)
          </button>
        </header>

        <form class="expense-form" @submit.prevent="submitManualInvoice">
          <h3>{{ editingInvoice ? '✏️ Sửa hóa đơn nhập tay' : '✍️ Nhập tay hóa đơn' }}</h3>
          <div class="form-grid">
            <label>Nhà cung cấp<input v-model="manualForm.vendor" placeholder="Tên nhà cung cấp" /></label>
            <label>Số HĐ<input v-model="manualForm.invoiceNumber" placeholder="Số hóa đơn" /></label>
            <label>Ngày<input v-model="manualForm.invoiceDate" type="date" /></label>
            <label>Trước thuế<input v-model.number="manualForm.subTotal" type="number" min="0" step="1000" /></label>
            <label>Thuế<input v-model.number="manualForm.taxAmount" type="number" min="0" step="1000" /></label>
            <label>Tổng tiền<input v-model.number="manualForm.totalAmount" type="number" min="0" step="1000" /></label>
            <label>Chi phí thêm<input v-model.number="manualForm.extraFee" type="number" min="0" step="1000" placeholder="0" /></label>
            <label>Ghi chú chi phí thêm<input v-model="manualForm.extraFeeNote" placeholder="Vd: phí vận chuyển" /></label>
          </div>
          <div class="row">
            <button type="submit" class="primary">{{ editingInvoice ? 'Lưu thay đổi' : '＋ Thêm hóa đơn' }}</button>
            <button v-if="editingInvoice" type="button" @click="cancelEditInvoice">Hủy sửa</button>
          </div>
          <small class="muted">Hóa đơn nhập tay sửa trực tiếp được. Hóa đơn parse từ hình ảnh chỉ cập nhật bằng "Đọc lại hình ảnh" — riêng Chi phí thêm là nhập tay nên sửa trực tiếp ở từng dòng.</small>
        </form>

        <div
          :class="['dropzone', { over: dragOver }]"
          @dragover.prevent="dragOver = true"
          @dragleave="dragOver = false"
          @drop.prevent="onDrop"
          @click="fileInput?.click()"
        >
          <p v-if="uploading">⏳ Đang upload &amp; parse…</p>
          <p v-else>
            Kéo-thả ảnh hóa đơn vào đây, dán bằng <strong>Ctrl+V</strong>, hoặc bấm để chọn nhiều ảnh.<br />
            <small>Mỗi hình = 1 dòng dữ liệu. Parse lỗi sẽ báo rõ ở từng dòng.</small>
          </p>
          <input ref="fileInput" type="file" accept="image/*" multiple hidden @change="onFileChange" />
        </div>

        <div v-if="errorInvoices.length > 0" class="banner error">
          ⚠️ Có {{ errorInvoices.length }} hóa đơn parse lỗi trong loại này. Xem cột "Lỗi" và bấm "Đọc lại hình ảnh".
        </div>

        <p v-if="loading">Đang tải…</p>
        <table v-else-if="invoices.length > 0" class="invoice-table">
          <thead>
            <tr>
              <th>Ảnh</th>
              <th>Trạng thái</th>
              <th>Nhà cung cấp</th>
              <th>Số HĐ</th>
              <th>Ngày</th>
              <th class="num">Trước thuế</th>
              <th class="num">Thuế</th>
              <th class="num">Tổng</th>
              <th>Chi phí thêm (nhập tay)</th>
              <th class="num">Tổng gồm chi phí thêm</th>
              <th>Lỗi</th>
              <th></th>
            </tr>
          </thead>
          <tbody>
            <tr v-for="inv in invoices" :key="inv.id" :class="{ 'row-error': inv.status === 'error' }">
              <td>
                <AuthImage v-if="inv.imageUrl" :src="inv.imageUrl" :alt="inv.originalFileName ?? ''" />
                <small class="filename">{{ inv.originalFileName ?? '(nhập tay)' }}</small>
              </td>
              <td>{{ statusLabel(inv) }}</td>
              <td>{{ inv.vendor ?? '—' }}</td>
              <td>{{ inv.invoiceNumber ?? '—' }}</td>
              <td>{{ inv.invoiceDate ?? '—' }}</td>
              <td class="num">{{ fmtMoney(inv.subTotal, null) }}</td>
              <td class="num">{{ fmtMoney(inv.taxAmount, null) }}</td>
              <td class="num">{{ fmtMoney(inv.totalAmount, inv.currency) }}</td>
              <td>
                <div class="extra-fee-edit">
                  <input v-model.number="extraDraft(inv).amount" type="number" min="0" step="1000" placeholder="0" />
                  <input v-model="extraDraft(inv).note" placeholder="Ghi chú" />
                  <button @click="saveExtraFee(inv)">Lưu</button>
                </div>
                <small v-if="inv.extraFee" class="filename">
                  {{ fmtMoney(inv.extraFee, inv.currency) }}{{ inv.extraFeeNote ? ` · ${inv.extraFeeNote}` : '' }}
                </small>
              </td>
              <td class="num"><strong>{{ fmtMoney(inv.grandTotal, inv.currency) }}</strong></td>
              <td class="error-text">{{ inv.errorMessage ? localizeRowError(inv) : '' }}</td>
              <td class="row-actions">
                <button v-if="inv.canEdit" @click="startEditInvoice(inv)">✏️ Sửa</button>
                <button v-if="inv.source === 'image' && inv.imageUrl" @click="retry(inv)">🔁 Đọc lại hình ảnh</button>
                <button @click="removeInvoice(inv)">🗑️</button>
              </td>
            </tr>
          </tbody>
        </table>
        <p v-else class="muted">Loại này chưa có hóa đơn. Thêm hình ở ô phía trên.</p>
      </template>

      <p v-else class="muted">Chọn hoặc tạo một loại hóa đơn ở cột trái để bắt đầu.</p>
    </main>
  </div>
  </template>
</template>
