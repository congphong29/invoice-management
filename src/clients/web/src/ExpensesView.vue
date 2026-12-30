<script setup lang="ts">
import { computed, onMounted, onUnmounted, ref } from 'vue'
import {
  expenseApi, localizeRowError,
  type Expense,
  type ExpenseCategory,
  type ExpenseSummary
} from './api'
import AuthImage from './AuthImage.vue'

const categories = ref<ExpenseCategory[]>([])
const expenses = ref<Expense[]>([])
const summary = ref<ExpenseSummary | null>(null)
const loading = ref(false)
const uploading = ref(false)
const banner = ref<{ kind: 'ok' | 'error'; text: string } | null>(null)
const dragOver = ref(false)
const fileInput = ref<HTMLInputElement | null>(null)

const now = new Date()
const month = ref(`${now.getFullYear()}-${String(now.getMonth() + 1).padStart(2, '0')}`)
const filterCategoryId = ref<number | null>(null)
const uploadCategoryId = ref<number | null>(null)

// Category form
const catName = ref('')
const catIcon = ref('')
const editingCategory = ref<ExpenseCategory | null>(null)

// Manual entry / edit form
const editingExpense = ref<Expense | null>(null)
const form = ref({
  categoryId: null as number | null,
  date: now.toISOString().slice(0, 10),
  description: '',
  amount: null as number | null,
  merchant: '',
  paymentMethod: 'Tiền mặt',
  note: ''
})
const paymentMethods = ['Tiền mặt', 'Thẻ', 'Chuyển khoản', 'Ví điện tử', 'Khác']

const errorExpenses = computed(() => expenses.value.filter((e) => e.status === 'error'))
const monthTotal = computed(() => summary.value?.totalAmount ?? 0)

function showBanner(kind: 'ok' | 'error', text: string) {
  banner.value = { kind, text }
}

function fmtMoney(v: number | null, currency = 'VND') {
  if (v === null || v === undefined) return '—'
  return v.toLocaleString('vi-VN') + (currency ? ` ${currency}` : '')
}

async function loadAll() {
  loading.value = true
  try {
    categories.value = await expenseApi.listCategories()
    if (form.value.categoryId === null && categories.value.length > 0) {
      form.value.categoryId = categories.value[0].id
    }
    if (uploadCategoryId.value === null && categories.value.length > 0) {
      uploadCategoryId.value = categories.value[0].id
    }
    expenses.value = await expenseApi.listExpenses(month.value, filterCategoryId.value)
    summary.value = await expenseApi.summary(month.value)
  } catch (e) {
    showBanner('error', `Không tải được dữ liệu chi tiêu: ${(e as Error).message}. Backend đã chạy chưa (dotnet run)?`)
  } finally {
    loading.value = false
  }
}

async function submitCategory() {
  const name = catName.value.trim()
  if (!name) return
  try {
    if (editingCategory.value) {
      await expenseApi.updateCategory(editingCategory.value.id, name, catIcon.value.trim() || undefined)
      showBanner('ok', `Đã cập nhật danh mục "${name}".`)
    } else {
      const created = await expenseApi.createCategory(name, catIcon.value.trim() || undefined)
      form.value.categoryId = created.id
      uploadCategoryId.value = created.id
      showBanner('ok', `Đã tạo danh mục "${name}".`)
    }
    catName.value = ''
    catIcon.value = ''
    editingCategory.value = null
    await loadAll()
  } catch (e) {
    showBanner('error', (e as Error).message)
  }
}

function startEditCategory(c: ExpenseCategory) {
  editingCategory.value = c
  catName.value = c.name
  catIcon.value = c.icon ?? ''
}

async function removeCategory(c: ExpenseCategory) {
  if (!confirm(`Xóa danh mục "${c.name}" và toàn bộ ${c.expenseCount} khoản chi trong đó?`)) return
  try {
    await expenseApi.deleteCategory(c.id)
    if (filterCategoryId.value === c.id) filterCategoryId.value = null
    if (form.value.categoryId === c.id) form.value.categoryId = null
    if (uploadCategoryId.value === c.id) uploadCategoryId.value = null
    await loadAll()
    showBanner('ok', `Đã xóa danh mục "${c.name}".`)
  } catch (e) {
    showBanner('error', (e as Error).message)
  }
}

async function submitExpense() {
  if (form.value.categoryId === null) {
    showBanner('error', 'Hãy chọn danh mục chi tiêu.')
    return
  }
  if (!form.value.description.trim()) {
    showBanner('error', 'Hãy nhập mô tả khoản chi.')
    return
  }
  if (form.value.amount === null || form.value.amount < 0) {
    showBanner('error', 'Hãy nhập số tiền hợp lệ.')
    return
  }
  const input = {
    categoryId: form.value.categoryId,
    date: form.value.date,
    description: form.value.description.trim(),
    amount: form.value.amount,
    merchant: form.value.merchant.trim() || undefined,
    paymentMethod: form.value.paymentMethod || undefined,
    note: form.value.note.trim() || undefined
  }
  try {
    if (editingExpense.value) {
      await expenseApi.updateExpense(editingExpense.value.id, input)
      showBanner('ok', 'Đã lưu khoản chi.')
      editingExpense.value = null
    } else {
      await expenseApi.createExpense(input)
      showBanner('ok', `Đã thêm khoản chi ${fmtMoney(input.amount)}.`)
    }
    form.value.description = ''
    form.value.amount = null
    form.value.merchant = ''
    form.value.note = ''
    await loadAll()
  } catch (e) {
    showBanner('error', (e as Error).message)
  }
}

function startEditExpense(e: Expense) {
  if (!e.canEdit) return // khoản parse từ ảnh: chỉ đọc lại hình ảnh
  editingExpense.value = e
  form.value = {
    categoryId: e.categoryId,
    date: e.date,
    description: e.description,
    amount: e.amount || null,
    merchant: e.merchant ?? '',
    paymentMethod: e.paymentMethod ?? 'Tiền mặt',
    note: e.note ?? ''
  }
  window.scrollTo({ top: 0, behavior: 'smooth' })
}

function cancelEditExpense() {
  editingExpense.value = null
  form.value.description = ''
  form.value.amount = null
  form.value.merchant = ''
  form.value.note = ''
}

async function removeExpense(e: Expense) {
  if (!confirm(`Xóa khoản chi "${e.description}" (${fmtMoney(e.amount, e.currency)})?`)) return
  try {
    await expenseApi.deleteExpense(e.id)
    await loadAll()
  } catch (err) {
    showBanner('error', (err as Error).message)
  }
}

async function uploadFiles(files: File[]) {
  const images = files.filter((f) => f.type.startsWith('image/'))
  if (images.length === 0) {
    showBanner('error', 'Không có file ảnh nào hợp lệ để upload.')
    return
  }
  if (uploadCategoryId.value === null) {
    showBanner('error', 'Hãy chọn danh mục cho ảnh hóa đơn trước.')
    return
  }
  uploading.value = true
  banner.value = null
  try {
    const result = await expenseApi.uploadExpenses(uploadCategoryId.value, images)
    await loadAll()
    if (result.errorCount > 0) {
      showBanner(
        'error',
        `Parse xong: ${result.parsedCount} ảnh thành công, ${result.errorCount} ảnh LỖI — xem lý do ở từng dòng và bấm "Đọc lại hình ảnh".`
      )
    } else {
      showBanner('ok', `Đã thêm ${result.parsedCount} khoản chi từ hình ảnh.`)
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
  const target = e.target as HTMLElement | null
  if (target && (target.tagName === 'INPUT' || target.tagName === 'TEXTAREA' || target.tagName === 'SELECT')) return
  const files = [...(e.clipboardData?.files ?? [])]
  if (files.length > 0) void uploadFiles(files)
}

async function retry(e: Expense) {
  try {
    const updated = await expenseApi.reparseExpense(e.id)
    await loadAll()
    if (updated.status === 'error') {
      showBanner('error', `Đọc lại hình ảnh vẫn lỗi (${e.originalFileName}): ${localizeRowError(updated)}`)
    } else {
      showBanner('ok', `Đã đọc lại hình ảnh: ${e.originalFileName} — ${fmtMoney(updated.amount, updated.currency)}`)
    }
  } catch (err) {
    showBanner('error', (err as Error).message)
  }
}

async function exportExcel() {
  try {
    await expenseApi.exportExcel(month.value, filterCategoryId.value)
  } catch (e) {
    showBanner('error', `Xuất Excel thất bại: ${(e as Error).message}`)
  }
}

function statusLabel(e: Expense) {
  switch (e.status) {
    case 'manual': return '✍️ Nhập tay'
    case 'parsed': return '✅ Từ ảnh'
    case 'error': return '❌ Lỗi parse'
    default: return '⏳ Đang chờ'
  }
}

onMounted(() => {
  window.addEventListener('paste', onPaste)
  void loadAll()
})
onUnmounted(() => window.removeEventListener('paste', onPaste))
</script>

<template>
  <div class="layout">
    <aside class="sidebar">
      <h1>💸 Chi tiêu</h1>

      <form class="type-form" @submit.prevent="submitCategory">
        <h2>{{ editingCategory ? 'Sửa danh mục' : 'Tạo danh mục chi tiêu' }}</h2>
        <div class="row">
          <input v-model="catIcon" placeholder="Icon" style="width: 70px; flex: none" maxlength="4" />
          <input v-model="catName" placeholder="Tên danh mục, vd: Ăn uống…" required />
        </div>
        <div class="row">
          <button type="submit" class="primary">{{ editingCategory ? 'Lưu' : '＋ Tạo danh mục' }}</button>
          <button v-if="editingCategory" type="button" @click="editingCategory = null; catName = ''; catIcon = ''">
            Hủy
          </button>
        </div>
      </form>

      <ul class="type-list">
        <li :class="{ active: filterCategoryId === null }" @click="filterCategoryId = null; loadAll()">
          <div class="type-main">
            <strong>📊 Tất cả danh mục</strong>
            <small>Tổng tháng này: {{ fmtMoney(monthTotal) }}</small>
          </div>
        </li>
        <li
          v-for="c in categories"
          :key="c.id"
          :class="{ active: filterCategoryId === c.id }"
          @click="filterCategoryId = c.id; loadAll()"
        >
          <div class="type-main">
            <strong>{{ c.icon ?? '🧾' }} {{ c.name }}</strong>
            <small>{{ c.expenseCount }} khoản · {{ fmtMoney(c.totalAmount) }}</small>
          </div>
          <div class="type-actions" @click.stop>
            <button title="Sửa" @click="startEditCategory(c)">✏️</button>
            <button title="Xóa" @click="removeCategory(c)">🗑️</button>
          </div>
        </li>
        <li v-if="categories.length === 0" class="muted">Chưa có danh mục nào.</li>
      </ul>

      <div v-if="summary && summary.byMonth.length > 0" class="summary-box">
        <h2>Tổng theo tháng</h2>
        <ul>
          <li v-for="m in summary.byMonth" :key="m.month">
            <span>{{ m.month }} ({{ m.count }} khoản)</span>
            <strong>{{ fmtMoney(m.totalAmount) }}</strong>
          </li>
        </ul>
      </div>
    </aside>

    <main class="content">
      <div v-if="banner" :class="['banner', banner.kind]">{{ banner.text }}</div>

      <header class="content-head">
        <h2>Quản lý chi tiêu</h2>
        <div class="row" style="align-items: center">
          <input v-model="month" type="month" style="width: 170px" @change="loadAll" />
          <button class="primary" :disabled="expenses.length === 0" @click="exportExcel">
            ⬇️ Xuất Excel (.xlsx)
          </button>
        </div>
      </header>

      <div v-if="summary" class="summary-cards">
        <div class="summary-card total">
          <small>Tổng chi {{ month }}</small>
          <strong>{{ fmtMoney(summary.totalAmount) }}</strong>
          <small>{{ summary.totalCount }} khoản</small>
        </div>
        <div v-for="c in summary.byCategory" :key="c.categoryId" class="summary-card">
          <small>{{ c.icon ?? '🧾' }} {{ c.categoryName }}</small>
          <strong>{{ fmtMoney(c.totalAmount) }}</strong>
          <small>{{ c.count }} khoản</small>
        </div>
      </div>

      <form class="expense-form" @submit.prevent="submitExpense">
        <h3>{{ editingExpense ? '✏️ Sửa khoản chi' : '✍️ Nhập tay nhanh' }}</h3>
        <div class="form-grid">
          <label>Ngày<input v-model="form.date" type="date" required /></label>
          <label>
            Danh mục
            <select v-model="form.categoryId" required>
              <option v-for="c in categories" :key="c.id" :value="c.id">{{ c.icon ?? '🧾' }} {{ c.name }}</option>
            </select>
          </label>
          <label>Mô tả<input v-model="form.description" placeholder="Vd: Ăn trưa, mua rau…" required /></label>
          <label>Số tiền (VND)<input v-model.number="form.amount" type="number" min="0" step="1000" placeholder="150000" required /></label>
          <label>Nơi chi<input v-model="form.merchant" placeholder="Siêu thị, nhà hàng…" /></label>
          <label>
            Thanh toán
            <select v-model="form.paymentMethod">
              <option v-for="p in paymentMethods" :key="p" :value="p">{{ p }}</option>
            </select>
          </label>
          <label>Ghi chú<input v-model="form.note" placeholder="Không bắt buộc" /></label>
        </div>
        <div class="row">
          <button type="submit" class="primary">{{ editingExpense ? 'Lưu thay đổi' : '＋ Thêm khoản chi' }}</button>
          <button v-if="editingExpense" type="button" @click="cancelEditExpense">Hủy sửa</button>
        </div>
      </form>

      <div class="upload-row">
        <label>
          Danh mục cho ảnh hóa đơn:
          <select v-model="uploadCategoryId">
            <option v-for="c in categories" :key="c.id" :value="c.id">{{ c.icon ?? '🧾' }} {{ c.name }}</option>
          </select>
        </label>
      </div>
      <div
        :class="['dropzone', { over: dragOver }]"
        @dragover.prevent="dragOver = true"
        @dragleave="dragOver = false"
        @drop.prevent="onDrop"
        @click="fileInput?.click()"
      >
        <p v-if="uploading">⏳ Đang upload &amp; parse hóa đơn…</p>
        <p v-else>
          Kéo-thả ảnh hóa đơn siêu thị/nhà hàng vào đây, dán bằng <strong>Ctrl+V</strong>, hoặc bấm để chọn nhiều ảnh.<br />
          <small>Mỗi hình = 1 dòng chi. Parse lỗi báo rõ lý do; khoản từ ảnh chỉ cập nhật bằng "Đọc lại hình ảnh", khoản nhập tay sửa trực tiếp được.</small>
        </p>
        <input ref="fileInput" type="file" accept="image/*" multiple hidden @change="onFileChange" />
      </div>

      <div v-if="errorExpenses.length > 0" class="banner error">
        ⚠️ Có {{ errorExpenses.length }} khoản chi parse lỗi. Xem cột "Ảnh / Lỗi" và bấm "Đọc lại hình ảnh".
      </div>

      <p v-if="loading">Đang tải…</p>
      <table v-else-if="expenses.length > 0" class="invoice-table">
        <thead>
          <tr>
            <th>Ngày</th>
            <th>Danh mục</th>
            <th>Mô tả</th>
            <th class="num">Số tiền</th>
            <th>Nơi chi</th>
            <th>Thanh toán</th>
            <th>Nguồn</th>
            <th>Ảnh / Lỗi</th>
            <th></th>
          </tr>
        </thead>
        <tbody>
          <tr v-for="e in expenses" :key="e.id" :class="{ 'row-error': e.status === 'error' }">
            <td>{{ e.date }}</td>
            <td>{{ e.categoryName ?? '—' }}</td>
            <td>
              {{ e.description }}
              <small v-if="e.note" class="filename">{{ e.note }}</small>
            </td>
            <td class="num"><strong>{{ fmtMoney(e.amount, e.currency) }}</strong></td>
            <td>{{ e.merchant ?? '—' }}</td>
            <td>{{ e.paymentMethod ?? '—' }}</td>
            <td>{{ statusLabel(e) }}</td>
            <td>
              <AuthImage v-if="e.imageUrl" :src="e.imageUrl" :alt="e.originalFileName ?? ''" />
              <small v-if="e.originalFileName" class="filename">{{ e.originalFileName }}</small>
              <div v-if="e.errorMessage" class="error-text">{{ localizeRowError(e) }}</div>
            </td>
            <td class="row-actions">
              <button v-if="e.source === 'image' && e.imageUrl" @click="retry(e)">🔁 Đọc lại hình ảnh</button>
              <button v-if="e.canEdit" @click="startEditExpense(e)">✏️ Sửa</button>
              <button @click="removeExpense(e)">🗑️</button>
            </td>
          </tr>
        </tbody>
      </table>
      <p v-else class="muted">Tháng này chưa có khoản chi nào. Nhập tay ở form trên hoặc thêm ảnh hóa đơn.</p>
    </main>
  </div>
</template>
