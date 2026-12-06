import { test } from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import vm from 'node:vm';

const configSource = readFileSync('landing/assets/site-config.js', 'utf8');
const source = readFileSync('landing/assets/release.js', 'utf8');
async function run(fetchResponse) {
  const button = { href: '' };
  const fields = Object.fromEntries(['version', 'date', 'size'].map(key => [key, { textContent: 'fallback' }]));
  const notes = { href: '' };
  const contact = { href: '', setAttribute() {} };
  const document = {
    getElementById: () => button,
    querySelectorAll: selector => {
      const match = selector.match(/^\[data-cfg="(.*)"\]$/);
      if (match) return [fields[match[1]]];
      if (selector === '[data-href="notes"]') return [notes];
      return [contact];
    }
  };
  const context = vm.createContext({ window: {}, document, URL, AbortController, setTimeout, clearTimeout,
    fetch: async () => fetchResponse instanceof Error ? Promise.reject(fetchResponse) : fetchResponse });
  vm.runInContext(configSource, context);
  await vm.runInContext(source, context);
  return { button, fields, notes, contact };
}
function release(overrides = {}) {
  return { draft: false, prerelease: false, tag_name: 'v1.2.3', published_at: '2026-12-06T00:00:00Z',
    html_url: 'https://github.com/nguyennan12/POS_System/releases/tag/v1.2.3',
    assets: [{ name: 'POS-Setup.exe', state: 'uploaded', size: 104857600,
      browser_download_url: 'https://github.com/nguyennan12/POS_System/releases/download/v1.2.3/POS-Setup.exe' }], ...overrides };
}
test('Published release updates download, version, date and file size in existing nodes', async () => {
  const result = await run({ ok: true, json: async () => release() });
  assert.equal(result.fields.version.textContent, '1.2.3');
  assert.equal(result.fields.size.textContent, '104.9 MB');
  assert.match(result.fields.date.textContent, /2026/);
  assert.equal(result.button.href, release().assets[0].browser_download_url);
  assert.equal(result.notes.href, release().html_url);
});
test('Rate limits, no release and network errors preserve permanent download fallback', async () => {
  for (const response of [{ ok: false }, new Error('offline')]) {
    const result = await run(response);
    assert.match(result.button.href, /releases\/latest\/download\/POS-Setup.exe$/);
    assert.equal(result.fields.version.textContent, 'fallback');
  }
});
test('Drafts, prereleases and releases without an installer do not replace metadata', async () => {
  for (const override of [{ draft: true }, { prerelease: true }, { assets: [] }]) {
    const result = await run({ ok: true, json: async () => release(override) });
    assert.equal(result.fields.version.textContent, 'fallback');
  }
});
test('Unexpected download origins are rejected and unconfirmed contact links use support', async () => {
  const bad = release();
  bad.assets[0].browser_download_url = 'https://example.invalid/installer.exe';
  const result = await run({ ok: true, json: async () => bad });
  assert.equal(result.fields.version.textContent, 'fallback');
  assert.equal(result.contact.href, 'https://github.com/nguyennan12/POS_System/issues');
});
