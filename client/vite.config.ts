import { defineConfig } from 'vite';

export default defineConfig({
  base: './',
  build: {
    outDir: '../server/wwwroot',
    emptyOutDir: true,
    sourcemap: false,
  },
  server: {
    port: 5173,
    proxy: {
      '/ws': {
        target: 'ws://127.0.0.1:5000',
        ws: true,
      },
      '/api': {
        target: 'http://127.0.0.1:5000',
      },
    },
  },
});
