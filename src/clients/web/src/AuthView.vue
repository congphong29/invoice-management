<script setup lang="ts">
import { ref } from 'vue'
import { authApi, authStore, type User } from './api'

const emit = defineEmits<{ (e: 'logged-in', user: User): void }>()

const mode = ref<'login' | 'register'>('login')
const email = ref('')
const password = ref('')
const displayName = ref('')
const busy = ref(false)
const error = ref<string | null>(null)

async function submit() {
  error.value = null
  busy.value = true
  try {
    const resp = mode.value === 'register'
      ? await authApi.register(email.value.trim(), password.value, displayName.value.trim() || undefined)
      : await authApi.login(email.value.trim(), password.value)
    authStore.save(resp)
    emit('logged-in', resp.user)
  } catch (e) {
    error.value = (e as Error).message
  } finally {
    busy.value = false
  }
}
</script>

<template>
  <div class="auth-wrap">
    <form class="auth-card" @submit.prevent="submit">
      <h1>🧾 Hóa đơn &amp; Chi tiêu</h1>
      <p class="muted">
        {{ mode === 'login'
          ? 'Đăng nhập để xem hóa đơn và chi tiêu của bạn. Nhiều thiết bị đăng nhập cùng một tài khoản được.'
          : 'Tạo tài khoản mới. Dữ liệu của bạn tách riêng, thiết bị khác đăng nhập cùng tài khoản vẫn thấy.' }}
      </p>

      <div v-if="error" class="banner error">{{ error }}</div>

      <label>
        Email
        <input v-model="email" type="email" autocomplete="email" placeholder="ban@example.com" required />
      </label>
      <label v-if="mode === 'register'">
        Tên hiển thị (không bắt buộc)
        <input v-model="displayName" autocomplete="name" placeholder="Tên của bạn" />
      </label>
      <label>
        Mật khẩu
        <input
          v-model="password"
          type="password"
          :autocomplete="mode === 'register' ? 'new-password' : 'current-password'"
          :placeholder="mode === 'register' ? 'Ít nhất 8 ký tự' : 'Mật khẩu của bạn'"
          required
        />
      </label>

      <button type="submit" class="primary auth-submit" :disabled="busy">
        {{ busy ? 'Đang xử lý…' : mode === 'login' ? 'Đăng nhập' : 'Tạo tài khoản' }}
      </button>

      <p class="auth-switch">
        <template v-if="mode === 'login'">
          Chưa có tài khoản?
          <a href="#" @click.prevent="mode = 'register'; error = null">Đăng ký</a>
        </template>
        <template v-else>
          Đã có tài khoản?
          <a href="#" @click.prevent="mode = 'login'; error = null">Đăng nhập</a>
        </template>
      </p>
    </form>
  </div>
</template>
