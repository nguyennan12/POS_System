import { readFileSync, existsSync } from 'node:fs';
import { createHash } from 'node:crypto';
import vm from 'node:vm';
import assert from 'node:assert/strict';

const html = readFileSync('landing/index.html', 'utf8').replace(/\r\n/g, '\n');
const integrity = JSON.parse(readFileSync('landing/design-integrity.json', 'utf8'));
const hash = text => createHash('sha256').update(text).digest('hex');
assert.equal((html.match(/<!doctype html>/gi) || []).length, 1);
const styles = [...html.matchAll(/<style[^>]*>([\s\S]*?)<\/style>/g)].map(match => match[1]);
assert.deepEqual(styles.map(hash), integrity.stylesSha256, 'Original landing CSS changed');
const effects = [...html.matchAll(/<script>([\s\S]*?)<\/script>/g)].map(match => match[1]);
assert.equal(effects.length, 1);
const normalized = effects[0]
  .replace(/const LOGO='[^']*';/, 'const LOGO=ASSET;')
  .replace(/\$\('#fav'\)\.href=[^;]+;/, 'FAVICON;')
  .replace(/const CFG=\{[\s\S]*?\};/, 'const CFG=CONFIG;');
assert.equal(hash(normalized), integrity.effectsSha256, 'Original effects changed');
new vm.Script(effects[0]);
for (const file of ['site-config.js', 'release.js']) new vm.Script(readFileSync(`landing/assets/${file}`, 'utf8'));
const context = { window: {} };
vm.runInNewContext(readFileSync('landing/assets/site-config.js', 'utf8'), context);
const config = context.window.ORAPOS_SITE;
assert.equal(config.url, `https://github.com/${config.repository}/releases/latest/download/${config.installer}`);
for (const path of ['landing/assets/logo.png', 'landing/assets/favicon.ico', 'landing/assets/apple-touch-icon.png']) assert(existsSync(path), path);
assert.equal(hash(readFileSync('landing/assets/logo.png')), hash(readFileSync('src/POS.WinUI/Resources/Assets/logo.png')));
assert.equal(hash(readFileSync('landing/assets/favicon.ico')), hash(readFileSync('src/POS.WinUI/Resources/Assets/logo.ico')));
assert(!html.includes('data:image/png;base64'), 'Embedded logo should use the shared cacheable asset');
assert(!html.includes('support@orapos.vn') && !html.includes('1900 6868'), 'Unconfirmed contact placeholders');
assert(!html.includes('src="logos/'), 'Missing vendor logo requests');
console.log('Landing: original CSS/effects preserved; scripts, assets and download configuration valid.');
