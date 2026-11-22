import path from 'node:path';
import { pathToFileURL } from 'node:url';

const frontend = process.argv[2];
const { createServer } = await import(pathToFileURL(path.join(frontend, 'node_modules/vite/dist/node/index.js')));
const server = await createServer({
  root: frontend,
  configFile: path.join(frontend, 'vite.config.js'),
  logLevel: 'warn',
  server: { host: '127.0.0.1', port: 0, strictPort: true, open: false, hmr: false },
});
await server.listen(0);
console.log(`SPA_TEST_READY ${server.resolvedUrls.local[0].replace(/\/$/, '')}`);

// Closing the parent process's input pipe also shuts down Vite after a test host crash.
process.stdin.resume();
process.stdin.once('end', async () => {
  await server.close();
  process.exit(0);
});
