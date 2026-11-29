// Emula prefers-reduced-motion e forced-colors (alto contraste do Windows) e mede o que muda; salva capturas em OUT_DIR.
import { mkdirSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { connect } from './cdp.mjs';
const out = process.env.OUT_DIR ?? join(tmpdir(), 'spock-a11y');
mkdirSync(out, { recursive: true });
const c = await connect(); await c.send('Page.enable');
const routes = { inicio: '/', gestao: '/gestao', configurar: '/configurar', ideia: '/ideia', infra: '/infraestrutura', diagnostico: '/configuracoes/diagnostico', modelos: '/conexoes/modelos' };
const ANIM = `(() => { const a = document.getAnimations().map((x) => ({ n: x.animationName || x.transitionProperty || 'web', d: x.effect?.getComputedTiming().duration, it: x.effect?.getComputedTiming().iterations, state: x.playState, t: (x.effect?.target?.className || '').toString().split(' ')[0] })); const sm = [...document.querySelectorAll('*')].filter((e) => getComputedStyle(e).scrollBehavior === 'smooth').length; return { anims: a.filter((x) => x.state === 'running').slice(0, 6), total: a.length, smooth: sm }; })()`;
const setMedia = (f) => c.send('Emulation.setEmulatedMedia', { features: f });
console.log('--- reduced motion ---');
for (const rm of ['no-preference', 'reduce']) {
  await setMedia([{ name: 'prefers-reduced-motion', value: rm }]);
  for (const [n, p] of Object.entries(routes)) { await c.evalJs(`location.hash='#${p}'`); await c.sleep(1200); const r = await c.evalJs(ANIM); console.log(rm.padEnd(14), n.padEnd(12), JSON.stringify(r)); }
}
await setMedia([{ name: 'prefers-reduced-motion', value: 'no-preference' }]);
console.log('--- forced colors ---');
await setMedia([{ name: 'forced-colors', value: 'active' }]);
const FC = `(() => { const sel = 'button,a[href],input,select,textarea,[role=button],[role=tab],[role=combobox]'; const els = [...document.querySelectorAll(sel)].filter((e) => { const r = e.getBoundingClientRect(); return r.width > 0 && r.height > 0; });
  const noBorder = els.filter((e) => { const s = getComputedStyle(e); return parseFloat(s.borderTopWidth) === 0 && parseFloat(s.borderBottomWidth) === 0 && parseFloat(s.outlineWidth) === 0 && e.tagName !== 'A' && !(e.textContent||'').trim() ; }).map((e) => e.tagName + '.' + String(e.className).split(' ')[0] + ' [' + (e.getAttribute('aria-label')||'') + ']').slice(0, 6);
  return { total: els.length, iconOnlyNoBorder: noBorder, bodyColor: getComputedStyle(document.body).color, bodyBg: getComputedStyle(document.body).backgroundColor, forced: matchMedia('(forced-colors: active)').matches }; })()`;
for (const [n, p] of Object.entries(routes)) {
  await c.evalJs(`location.hash='#${p}'`); await c.sleep(1200);
  console.log(n.padEnd(12), JSON.stringify(await c.evalJs(FC)));
  if (['inicio', 'gestao', 'configurar'].includes(n)) { const s = await c.send('Page.captureScreenshot', { format: 'png' }); writeFileSync(join(out, `forced-colors-${n}.png`), Buffer.from(s.data, 'base64')); }
}
await setMedia([]);
c.close();
