import { build } from 'esbuild';
import { copyFile, mkdir } from 'node:fs/promises';
import { fileURLToPath } from 'node:url';
const root = fileURLToPath(new URL('.', import.meta.url));
process.chdir(root);
await mkdir('dist', { recursive: true });
await build({ absWorkingDir: root, entryPoints: ['./editor.js'], bundle: true, format: 'esm', minify: true,
  outfile: 'dist/editor.js', loader: { '.ttf': 'file' }, legalComments: 'external' });
await build({ absWorkingDir: root, entryPoints: ['./node_modules/monaco-editor/esm/vs/editor/editor.worker.js'],
  bundle: true, format: 'esm', minify: true, outfile: 'dist/editor.worker.js', legalComments: 'external' });
await copyFile('index.html', 'dist/index.html');
await copyFile('node_modules/monaco-editor/LICENSE', 'dist/LICENSE.monaco.txt');
