import react from '@vitejs/plugin-react';
import { defineConfig } from 'vitest/config';

export default defineConfig({
  plugins: [react()],
  server: {
    port: 5173,
    strictPort: true,
    // The browser talks to one origin only, as in production. No CORS needed.
    proxy: { '/api': 'http://localhost:5080' },
  },
  // ASP.NET Core serves this folder, so one deployment contains both halves.
  build: { outDir: '../src/WealthPortal.Api/wwwroot', emptyOutDir: true },
  test: { environment: 'jsdom', globals: true, setupFiles: './src/test/setup.ts' },
});
