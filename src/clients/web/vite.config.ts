import { defineConfig } from 'vite'
import vue from '@vitejs/plugin-vue'

export default defineConfig({
  plugins: [vue()],
  server: {
    port: 5173,
    proxy: {
      // Dev: proxy /api to the .NET backend (dotnet run defaults to 5000;
      // if the backend runs on another port, change the target or set VITE_API_BASE_URL)
      '/api': 'http://localhost:5000'
    }
  }
})
