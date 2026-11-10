import { defineConfig } from 'vite'
import react from '@vitejs/plugin-react'
import tailwindcss from '@tailwindcss/vite'
import path from 'path'

// https://vite.dev/config/
export default defineConfig({
  plugins: [
    react(),
    tailwindcss(),
    {
      name: 'viewer-html-fallback',
      configureServer(server) {
        server.middlewares.use((req, _res, next) => {
          if (req.url && req.url.startsWith('/Viewer') && !req.url.includes('.html')) {
            req.url = req.url.replace('/Viewer', '/Viewer.html');
          }
          next();
        });
      }
    }
  ],
  build: {
    outDir: path.resolve(import.meta.dirname, '../Server/wwwroot'),
    emptyOutDir: false,
    copyPublicDir: false,
    chunkSizeWarningLimit: 1600,
    rollupOptions: {
      input: {
        main: path.resolve(import.meta.dirname, 'index.html'),
        viewer: path.resolve(import.meta.dirname, 'Viewer.html'),
      },
      output: {
        manualChunks(id) {
          if (id.includes('node_modules')) {
            if (id.includes('react') || id.includes('react-dom') || id.includes('scheduler')) {
              return 'vendor-react';
            }
            if (id.includes('lucide-react')) {
              return 'vendor-icons';
            }
            if (id.includes('@microsoft/signalr')) {
              return 'vendor-signalr';
            }
            return 'vendor';
          }
        }
      }
    },
  },
  server: {
    port: 3000,
    host: true,
    allowedHosts: true,
    proxy: {
      '/api': {
        target: 'http://localhost:5000',
        changeOrigin: true,
      },
      '/hubs': {
        target: 'http://localhost:5000',
        ws: true,
        changeOrigin: true,
      },
      '/lib': {
        target: 'http://localhost:5000',
        changeOrigin: true,
      },
      '/images': {
        target: 'http://localhost:5000',
        changeOrigin: true,
      },
      '/Content': {
        target: 'http://localhost:5000',
        changeOrigin: true,
      },
      '^/src/.*\\.js$': {
        target: 'http://localhost:5000',
        changeOrigin: true,
      },
    },
  },
})
