/* Update existing metadata nodes; the original layout and effects are untouched. */
(async function () {
  const config = window.ORAPOS_SITE;
  const button = document.getElementById('dlb');
  if (!config || !button) return;
  // A release page remains usable when GitHub's metadata API is rate limited.
  button.href = config.url;
  document.querySelectorAll('[data-mail]').forEach(link => {
    if (!config.email.includes('@')) {
      link.href = config.help;
      link.setAttribute('aria-label', 'Contact the OraPos developer on GitHub');
    }
  });
  document.querySelectorAll('[data-tel]').forEach(link => {
    if (!/[0-9]{6}/.test(config.hotline.replace(/\s/g, ''))) {
      link.href = config.help;
      link.setAttribute('aria-label', 'OraPos support');
    }
  });
  const controller = new AbortController();
  const timeout = setTimeout(() => controller.abort(), 7000);
  try {
    const response = await fetch(`https://api.github.com/repos/${config.repository}/releases/latest`, {
      headers: { Accept: 'application/vnd.github+json' }, signal: controller.signal
    });
    if (!response.ok) return;
    const release = await response.json();
    const asset = release.assets?.find(item => item.name === config.installer && item.state === 'uploaded');
    if (!asset || release.draft || release.prerelease) return;
    const download = new URL(asset.browser_download_url);
    const notes = new URL(release.html_url);
    if (download.origin !== 'https://github.com' || notes.origin !== 'https://github.com' ||
        !download.pathname.startsWith(`/${config.repository}/releases/download/`) ||
        !notes.pathname.startsWith(`/${config.repository}/releases/tag/`)) return;
    const releaseDate = new Date(release.published_at);
    const metadata = {
      version: String(release.tag_name).replace(/^v/, ''),
      size: `${(asset.size / 1000000).toFixed(1)} MB`,
      date: Number.isNaN(releaseDate.getTime()) ? config.date :
        releaseDate.toLocaleDateString('en-GB', { day: '2-digit', month: 'short', year: 'numeric' })
    };
    for (const [key, value] of Object.entries(metadata)) {
      document.querySelectorAll(`[data-cfg="${key}"]`).forEach(node => { node.textContent = value; });
    }
    button.href = download.href;
    document.querySelectorAll('[data-href="notes"]').forEach(link => { link.href = notes.href; });
  } catch {
    // Keep the permanent latest-release download link on network/API failure.
  } finally {
    clearTimeout(timeout);
  }
})();
