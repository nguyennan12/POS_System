import { copyFileSync, mkdirSync } from 'node:fs';
import { fileURLToPath } from 'node:url';
const root = new URL('../', import.meta.url);
mkdirSync(new URL('landing/assets/', root), { recursive: true });
for (const [source, target] of [
  ['logo.png', 'logo.png'], ['logo.ico', 'favicon.ico'], ['logo.png', 'apple-touch-icon.png']
]) copyFileSync(new URL(`src/POS.WinUI/Resources/Assets/${source}`, root), new URL(`landing/assets/${target}`, root));
console.log(`Shared OraPos logo synchronized: ${fileURLToPath(new URL('landing/assets/', root))}`);
