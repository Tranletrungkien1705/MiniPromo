import { defineConfig } from 'vite'
import react from '@vitejs/plugin-react'

// SPA build ra thẳng ../wwwroot để ASP.NET serve tĩnh. emptyOutDir=false để giữ file khác trong wwwroot.
export default defineConfig({
  plugins: [react()],
  base: '/',
  build: {
    sourcemap: false,
    outDir: '../wwwroot',
    emptyOutDir: false,
    assetsDir: 'assets',
    rollupOptions: {
      output: {
        manualChunks(id) {
          if (id.includes('node_modules')) return 'vendor'
          if (id.includes('/vinacore-ui/') || id.includes('\\vinacore-ui\\')) return 'vinacore-ui'
        }
      }
    }
  },
  server: {
    proxy: { '/api': 'http://localhost:5080' }
  }
})
