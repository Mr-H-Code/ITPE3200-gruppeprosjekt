import { spawn, spawnSync } from 'node:child_process';
import { randomBytes } from 'node:crypto';

const mvc = 'mvc/ITPE3200.Web';
const api = 'spa/backend/ITPE3200.Api';
const frontend = 'spa/frontend';
const mvcDatabase = 'itpe3200-development.db';
const apiDatabase = 'subapp2-automated.db';
const servers = new Set();
let stopping = false;

function stop(code, consoleInterrupt = false) {
  if (stopping) return;
  stopping = true;
  process.exitCode = code;
  // Windows delivers Ctrl+C to the whole console. Its SIGTERM would force-kill
  // those same servers before ASP.NET and Vite finish shutting down.
  if (!(consoleInterrupt && process.platform === 'win32')) {
    for (const server of servers) server.kill('SIGTERM');
  }
  setTimeout(() => {
    for (const server of servers) server.kill('SIGKILL');
  }, 5000).unref();
}

function serve(command, args, cwd, env = {}) {
  const server = spawn(command, args, { cwd, env: { ...process.env, ...env }, stdio: 'inherit' });
  servers.add(server);
  server.on('error', error => console.error(error.message));
  server.on('close', (code, signal) => {
    servers.delete(server);
    if (!stopping) {
      console.error(`${cwd} stopped (${signal ?? code}). Stopping both applications.`);
      stop(code || 1);
    }
  });
}

process.on('SIGINT', () => stop(130, true));
process.on('SIGTERM', () => stop(143));

// Launch the built hosts directly so each child is the server we need to stop.
for (const project of [mvc, api]) {
  const build = spawnSync('dotnet', ['build', project], { stdio: 'inherit' });
  if (build.error) console.error(build.error.message);
  if (build.status !== 0) process.exit(build.status ?? 1);
}

const setupKey = process.env.InitialSetup__Key ?? randomBytes(32).toString('base64url');
console.log('MVC: https://localhost:7207\nSPA: http://localhost:5173');
console.log(`SPA first-administrator setup key: ${setupKey}`);
serve('dotnet', ['bin/Debug/net10.0/ITPE3200.Web.dll'], mvc, {
  ASPNETCORE_ENVIRONMENT: 'Development',
  ASPNETCORE_URLS: 'https://localhost:7207;http://localhost:5175',
  ConnectionStrings__DefaultConnection: `Data Source=${mvcDatabase}`,
});
serve('dotnet', ['bin/Debug/net10.0/ITPE3200.Api.dll'], api, {
  ASPNETCORE_ENVIRONMENT: 'Development',
  ASPNETCORE_URLS: 'http://127.0.0.1:5080',
  ConnectionStrings__DefaultConnection: `Data Source=${apiDatabase}`,
  InitialSetup__Key: setupKey,
  Frontend__Origin: 'http://localhost:5173',
  Jwt__Issuer: 'ITPE3200.Subapp2',
  Jwt__Audience: 'ITPE3200.Subapp2.Frontend',
  Jwt__Key: process.env.Jwt__Key ?? randomBytes(48).toString('base64url'),
});
serve(process.execPath, ['node_modules/vite/bin/vite.js'], frontend, {
  API_PROXY_TARGET: 'http://127.0.0.1:5080',
});
