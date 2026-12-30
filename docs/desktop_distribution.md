# OraPos: website, installer and releases

## Users: download, install and upgrade

1. Download [POS-Setup.exe](https://github.com/nguyennan12/POS_System/releases/latest/download/POS-Setup.exe) from the latest stable release. Windows x64 is required.
2. Run the installer. It includes the .NET runtime and creates the OraPos shortcut.
3. Your administrator must provision your store account, role, store and register before you sign in. Installing the app does not register an account or populate the backend database.
4. Configure your receipt printer locally. Keep an internet connection for sign-in and operations.
5. To upgrade, close OraPos, download the newest installer and install over the existing application. Keep the existing installation location. User settings are stored under Local AppData/OraPOS.

The current workflow automatically publishes new installers and updates website release metadata. The desktop does not silently install updates in the background. Windows can show an unknown-publisher/SmartScreen warning until distribution is code-signed and has sufficient reputation; do not tell users to disable their security protections.

## Landing page: original design preserved

The supplied HTML is now `landing/index.html`. All original site CSS and animation code are retained. The outer browser-save wrapper was removed to produce one valid HTML document. Only public configuration, missing app information, asset URLs and release metadata were changed.

`landing/design-integrity.json` records hashes of the original CSS and effects; `node scripts/check-landing.mjs` rejects unintentional changes. The original supplied file remains untouched.

Edit `landing/assets/site-config.js` for confirmed public contact information or documentation links. Placeholder telephone/email values were replaced with "Not announced" and support links to the repository. Several existing integration cards are marked Planned or Requires setup rather than promising unavailable integrations. Review example testimonials and product claims before commercial publication.

`assets/release.js` reads the latest public stable GitHub Release to fill the existing version/date/size fields and the actual installer URL. On an API error or rate limit the permanent latest-download link remains. Releases must contain `POS-Setup.exe`; publishing a tag alone is not enough.

The website build synchronizes its logo, favicon and touch icon from the desktop logo files. Update `src/POS.WinUI/Resources/Assets/logo.png` and `logo.ico`; the next website build uses them automatically.

## Live website: GitHub Pages

The project landing page is published at <https://nguyennan12.github.io/POS_System/>.
The `Landing page` workflow builds and checks the site, then deploys pushes on
`develop` to GitHub Pages. Pull requests only validate/build; they do not deploy.
No npm dependencies, extra servers or website credentials are required.

Release metadata updates on page load without a website rebuild. The current
deployment branch is `develop`; change the two deployment conditions in
`.github/workflows/landing.yml` when production moves to `main`.

## Alternative website hosts

### Vercel custom domain

For `https://orapos.static4j.app/`, import this repository with **Production Branch: develop**, **Root Directory: repository root (empty)** and **Framework Preset: Other**. The root `vercel.json` runs `node scripts/build-landing.mjs` and serves `artifacts/site`; leave dashboard build/output overrides unset. Node.js 24 is suitable. Do not upload the original standalone HTML or deploy from the old `main` branch: that file still has placeholder download/version values.

If the Vercel project currently uses `landing` as Root Directory, clear that setting before redeploying: the build needs the shared logo under `src/POS.WinUI`. Redeploy the newest `develop` commit and refresh the page. Public metadata files should be reachable at `/assets/site-config.js` and `/assets/release.js`.

### Render Static Site

Create a **Static Site** from this repository, or use `render.yaml` as a Blueprint. It defines only the website; it doesn't create or replace the existing backend/PostgreSQL/Redis.

| Setting | Value |
| --- | --- |
| Branch | `develop` (until production changes are merged to `main`) |
| Root Directory | Empty (the build needs shared desktop logo assets) |
| Build Command | `node scripts/build-landing.mjs` |
| Publish Directory | `artifacts/site` |
| Auto Deploy | After CI Checks Pass |

The build has no npm dependencies and preserves the supplied inline styles/effects. A custom domain is optional. Do not put database credentials, Groq keys or SePay secrets in the Static Site environment.

Render deployment cannot be triggered from this repository without connecting the site in the Render dashboard first. Once connected, subsequent relevant pushes deploy automatically. GitHub release metadata updates on page load, so a new desktop release does not require rebuilding the website.

## Local installer build

Install .NET 10 SDK and Inno Setup 6/7. Run from the repository root:

```powershell
.\scripts\Build-Installer.ps1 -Version '1.0.1' -ApiBaseUrl 'https://pos-system-ngxx.onrender.com/'
```

The script always publishes fresh desktop binaries before compiling Inno Setup. Outputs:

- `artifacts/installer/POS-Setup.exe`
- `artifacts/installer/OraPos-win-x64-self-contained.zip`
- `artifacts/installer/SHA256SUMS.txt`
- `artifacts/installer/release-manifest.json`

Keep the installer `AppId` unchanged across upgrades. Version is passed from the script/tag using `/DAppVersion`; do not manually edit the default in POS.iss per release.

## Automated release

1. Merge the desired changes, let CI finish, and use a fresh semantic version.
2. Create a tag on that exact commit and push it:

```powershell
git tag v1.0.2
git push origin v1.0.2
```

`Release OraPos desktop` runs on Windows, publishes a self-contained x64 application, compiles the installer and computes its SHA-256. It creates a draft with all three assets, then publishes the completed stable release. A failed build leaves the previous stable release downloadable. Existing release assets are never overwritten by the workflow.

For a preview, run the workflow manually with `draft=true`. A draft is not visible through the public latest-download link; publish it explicitly when ready. If a draft with the same version already exists, inspect it rather than rerunning and overwriting it.

Optional repository **Actions variable** `POS_API_BASE_URL` overrides the default production URL. This is a public endpoint, not a secret. No database/AI/payment secrets are required by desktop CI. GitHub Actions needs permission to write repository contents to create Releases.

The repository is currently public, so the stable asset is downloadable without GitHub login. If source is made private later, move releases to a public distribution repository and update both the workflow destination and site configuration.

Before broad commercial distribution, sign the desktop executable and installer with a trusted code-signing identity. This requires a certificate/signing service not currently configured in this repository. Add signing before checksums and upload; never commit signing credentials.

## CI responsibilities

- Existing backend CI runs for backend-related changes.
- `Desktop build` compiles WPF on Windows for desktop-related changes.
- `Landing page` validates original CSS/effect hashes, assets, release metadata behavior and builds the static site.
- `Release OraPos desktop` runs only for version tags/manual dispatch, so a normal push doesn't accidentally publish an installer.

## Remaining service setup

The production database has schema migrations but, at the last inspection, no employee/owner or store data. Provision the production owner, roles and store before telling users they can sign in. The website explains that accounts are issued by administrators; it does not promise self-registration.
