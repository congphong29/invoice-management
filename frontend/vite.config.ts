import { defineConfig } from 'vite'
import vue from '@vitejs/plugin-vue'

export default defineConfig({
  plugins: [vue()],
  server: {
    port: 5173,
    proxy: {
      // Dev: gọi /api qua proxy tới backend .NET (dotnet run mặc định 5000/5001;
      // nếu backend chạy port khác, sửa target ở đây hoặc đặt VITE_API_BASE_URL)
      '/api': 'http://localhost:5000'
    }
  }
})
