// Para cada parada de Tab: compara a captura focada com a desfocada no mesmo recorte e mede o contraste da mudança.
import { writeFileSync } from 'node:fs';
import { connect } from './cdp.mjs';
import { ROUTES } from './routes.mjs';
const names = process.argv.slice(2).length ? process.argv.slice(2) : Object.keys(ROUTES);
const out = process.env.OUT ?? 'focus-diff.json';
const c = await connect();
await c.send('Page.enable');
const sig = `(() => { const e = document.activeElement; if (!e || e === document.body) return null; window.__f = e; const box = e.closest('.MuiInputBase-root') ?? e; const r = box.getBoundingClientRect(); const pad = 8; const area = (e.closest('main') ?? document.documentElement).getBoundingClientRect(); const vis = e.getBoundingClientRect();
  return { s: e.tagName.toLowerCase() + (e.id && !/^_r_/.test(e.id) ? '#' + e.id : '') + ' "' + (e.getAttribute('aria-label') || e.textContent || e.value || '').trim().slice(0, 30).replace(/\\s+/g, ' ') + '"', role: e.getAttribute('role'),
    clip: { x: Math.max(0, r.x - pad), y: Math.max(0, r.y - pad), width: Math.min(r.width + 2 * pad, innerWidth), height: Math.min(r.height + 2 * pad, innerHeight), scale: 1 }, inView: vis.bottom > Math.max(0, area.top) && vis.top < Math.min(innerHeight, area.bottom) && vis.right > 0 && vis.left < innerWidth && vis.width > 0 }; })()`;
const cmp = (a, b) => `(async () => { const load = (d) => new Promise((res) => { const i = new Image(); i.onload = () => res(i); i.src = 'data:image/png;base64,' + d; });
  const [ia, ib] = await Promise.all([load(${JSON.stringify(a)}), load(${JSON.stringify(b)})]); const w = Math.min(ia.width, ib.width), h = Math.min(ia.height, ib.height);
  const cv = document.createElement('canvas'); cv.width = w; cv.height = h; const g = cv.getContext('2d', { willReadFrequently: true }); g.drawImage(ia, 0, 0); const A = g.getImageData(0, 0, w, h).data; g.clearRect(0, 0, w, h); g.drawImage(ib, 0, 0); const B = g.getImageData(0, 0, w, h).data;
  const L = (r, g2, b) => { const f = (v) => { v /= 255; return v <= 0.03928 ? v / 12.92 : ((v + 0.055) / 1.055) ** 2.4; }; return 0.2126 * f(r) + 0.7152 * f(g2) + 0.0722 * f(b); };
  let px3 = 0, pxAny = 0, best = 1; for (let i = 0; i < A.length; i += 4) { if (A[i] === B[i] && A[i+1] === B[i+1] && A[i+2] === B[i+2]) continue; pxAny++; const la = L(A[i], A[i+1], A[i+2]), lb = L(B[i], B[i+1], B[i+2]); const r = (Math.max(la, lb) + 0.05) / (Math.min(la, lb) + 0.05); if (r > best) best = r; if (r >= 3) px3++; }
  return { changed: pxAny, ge3: px3, best: +best.toFixed(2), w, h }; })()`;
const done = new Set(); const results = []; const offscreen = [];
for (const n of names) {
  await c.evalJs(`location.hash = '#${ROUTES[n]}'`); await c.sleep(1700); await c.evalJs('document.activeElement?.blur()');
  for (let i = 0; i < 50; i++) {
    await c.key('Tab'); await c.sleep(150);
    const s = await c.evalJs(sig); if (!s) continue;
    if (done.has(s.s) ) { if (i > 3 && results.at(-1)?.s === s.s) break; continue; }
    // Controle focado e fora da janela: a captura sairia idêntica e pareceria "sem sinal". É um achado à parte (foco fora da tela).
    if (!s.inView) { offscreen.push({ route: n, s: s.s }); continue; }
    if (s.clip.width < 2) continue;
    done.add(s.s);
    const A = await c.send('Page.captureScreenshot', { format: 'png', clip: s.clip });
    await c.evalJs('window.__f.blur()'); await c.sleep(60);
    const B = await c.send('Page.captureScreenshot', { format: 'png', clip: s.clip });
    await c.evalJs('window.__f.focus({ focusVisible: true })'); await c.sleep(40);
    const m = await c.evalJs(cmp(A.data, B.data));
    results.push({ route: n, s: s.s, role: s.role, ...m });
  }
  console.log(n, results.filter((r) => r.route === n).length);
}
writeFileSync(out, JSON.stringify({ results, offscreen }, null, 1));
const bad = results.filter((r) => r.ge3 < 12);
console.log('\nSem indicador perceptível (≥3:1 em <12 pixels):'); bad.forEach((r) => console.log(' ', r.route.padEnd(12), r.s, 'changed=' + r.changed, 'ge3=' + r.ge3, 'best=' + r.best));
console.log('\nFoco fora da área visível (o navegador não rolou até o controle):'); offscreen.forEach((r) => console.log(' ', r.route.padEnd(12), r.s));
c.close();
