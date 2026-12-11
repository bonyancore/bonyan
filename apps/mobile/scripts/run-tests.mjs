import { spawn } from 'node:child_process';
import { readdirSync, statSync } from 'node:fs';
import { join, relative } from 'node:path';

const root = process.cwd();
const testDir = join(root, 'src');

function collect(dir) {
  const found = [];
  for (const entry of readdirSync(dir)) {
    const full = join(dir, entry);
    if (statSync(full).isDirectory()) {
      found.push(...collect(full));
      continue;
    }
    if (entry.endsWith('.test.ts')) {
      found.push(relative(root, full));
    }
  }
  return found;
}

const files = collect(testDir).sort();

if (files.length === 0) {
  console.error('No test files found under src/.');
  process.exit(1);
}

const child = spawn(
  process.execPath,
  ['--import', 'jiti/register', '--test', ...files],
  {
    stdio: 'inherit',
    env: {
      ...process.env,
      JITI_ALIAS: JSON.stringify({ '@': join(root, 'src') }),
    },
  },
);

child.on('exit', (code, signal) => {
  if (signal) {
    process.kill(process.pid, signal);
    return;
  }
  process.exit(code ?? 1);
});
