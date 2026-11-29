import { spawnSync } from 'node:child_process';

const summary = [];
const frontend = 'spa/frontend';

function check(name, command, args, cwd = '.') {
  console.log(`\nRunning ${name}…`);
  const { status, signal, stdout, stderr, error } = spawnSync(command, args, {
    cwd, encoding: 'utf8', maxBuffer: 16 * 1024 * 1024,
    env: { ...process.env, DOTNET_CLI_UI_LANGUAGE: 'en-US' },
  });
  if (signal === 'SIGINT') process.exit(130);
  const ok = !error && status === 0;
  if (!ok) {
    process.exitCode = 1;
    console.error(error?.message ?? '', stdout ?? '', stderr ?? '');
  }
  summary.push(`${ok ? 'PASS' : 'FAIL'}  ${name}`);
  return { ok, output: stdout ?? '' };
}

const js = check('SPA frontend tests', process.execPath, ['--test', '--test-reporter=tap'], frontend);
const passed = js.output.match(/^# pass (\d+)/m);
const total = js.output.match(/^# tests (\d+)/m);
if (passed && total) summary.push(`      ${passed[1]}/${total[1]} tests passed`);

check('SPA production build', process.execPath, ['node_modules/vite/bin/vite.js', 'build'], frontend);
if (check('.NET solution build', 'dotnet', ['build', 'ITPE3200.slnx']).ok) {
  // Both acceptance projects pin the same Playwright version and share its Chromium cache.
  const cli = 'tests/subapp1testing/ITPE3200.AcceptanceTests/bin/Debug/net10.0/.playwright/package/cli.js';
  check('Chromium setup', process.execPath, [cli, 'install', 'chromium']);
  const dotnet = check('.NET tests', 'dotnet', ['test', 'ITPE3200.slnx', '--no-build', '-m:1', '--tl:off']);
  for (const line of dotnet.output.split(/\r?\n/)) {
    if (/^(Passed!|Failed!)/.test(line)) summary.push('      ' + line);
  }
} else {
  summary.push('NOT RUN  .NET tests (build failed)');
}
console.log('\nTest summary\n' + summary.join('\n'));
