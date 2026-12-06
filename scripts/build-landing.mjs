import './sync-landing-assets.mjs';
import './check-landing.mjs';
import { cpSync, mkdirSync } from 'node:fs';
mkdirSync('artifacts/site', { recursive: true });
cpSync('landing/index.html', 'artifacts/site/index.html');
cpSync('landing/assets', 'artifacts/site/assets', { recursive: true });
console.log('Static site ready: artifacts/site');
