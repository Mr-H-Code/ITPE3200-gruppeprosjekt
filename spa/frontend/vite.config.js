import { defineConfig } from 'vite';
import react from '@vitejs/plugin-react';

// Only Vite reads this variable; it is never sent to browser JavaScript.
const target = process.env.API_PROXY_TARGET || 'http://127.0.0.1:5080';

export default defineConfig({
  plugins: [react()],
  server: {
    port: 5173,
    strictPort: true,
    // The browser calls its own origin; Vite forwards /api to ASP.NET.
    proxy: { '/api': { target, changeOrigin: true } },
  },
});
