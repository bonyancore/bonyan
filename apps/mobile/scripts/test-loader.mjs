import fs from 'node:fs';
import { registerHooks } from 'node:module';
import path from 'node:path';
import { fileURLToPath, pathToFileURL } from 'node:url';
import ts from 'typescript';

const mobileRoot = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..');
const srcRoot = path.join(mobileRoot, 'src');
const contractsRoot = path.resolve(mobileRoot, '../../contracts');

const VIRTUAL_STUBS = new Map([
  [
    'virtual:react-native',
    `export const Platform = { OS: 'web', select: (o) => o.web ?? o.default }; export default { Platform };`,
  ],
  [
    'virtual:expo-sqlite-kv',
    `const m = new Map(); export default { getItemSync: (k) => m.get(k) ?? null, setItemSync: (k, v) => m.set(k, v), removeItemSync: (k) => m.delete(k) };`,
  ],
  [
    'virtual:expo-constants',
    `export default { expoConfig: { hostUri: null } };`,
  ],
]);

function resolveCandidate(basePath) {
  for (const ext of ['', '.ts', '.tsx', '.js', '.mjs', '/index.ts', '/index.tsx', '/index.js']) {
    const full = basePath + ext;
    if (fs.existsSync(full) && fs.statSync(full).isFile()) {
      return pathToFileURL(full).href;
    }
  }
  return null;
}

registerHooks({
  resolve(specifier, context, nextResolve) {
    if (specifier === 'react-native') {
      return { url: 'virtual:react-native', shortCircuit: true };
    }
    if (specifier === 'expo-sqlite/kv-store') {
      return { url: 'virtual:expo-sqlite-kv', shortCircuit: true };
    }
    if (specifier === 'expo-constants') {
      return { url: 'virtual:expo-constants', shortCircuit: true };
    }
    if (specifier.startsWith('@/')) {
      const target = resolveCandidate(path.join(srcRoot, specifier.slice(2)));
      if (target) return { url: target, shortCircuit: true };
    }
    if (specifier.startsWith('@contracts/')) {
      const target = resolveCandidate(path.join(contractsRoot, specifier.slice('@contracts/'.length)));
      if (target) return { url: target, shortCircuit: true };
    }
    if (
      (specifier.startsWith('./') || specifier.startsWith('../')) &&
      context.parentURL?.startsWith('file:')
    ) {
      const parentDir = path.dirname(fileURLToPath(context.parentURL));
      const target = resolveCandidate(path.resolve(parentDir, specifier));
      if (target) return { url: target, shortCircuit: true };
    }
    return nextResolve(specifier, context);
  },
  load(url, context, nextLoad) {
    if (VIRTUAL_STUBS.has(url)) {
      return {
        format: 'module',
        source: VIRTUAL_STUBS.get(url),
        shortCircuit: true,
      };
    }
    // Some Node builds do not strip TypeScript types. Transpile .ts/.tsx with the
    // repo's TypeScript compiler so the test runner works on every supported Node.
    if (url.startsWith('file:') && /\.(ts|tsx)$/.test(url)) {
      const filePath = fileURLToPath(url);
      const source = fs.readFileSync(filePath, 'utf8');
      const { outputText } = ts.transpileModule(source, {
        fileName: filePath,
        compilerOptions: {
          module: ts.ModuleKind.ESNext,
          target: ts.ScriptTarget.ES2022,
          jsx: ts.JsxEmit.ReactJSX,
          verbatimModuleSyntax: false,
        },
      });
      return { format: 'module', source: outputText, shortCircuit: true };
    }
    return nextLoad(url, context);
  },
});
