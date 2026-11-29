// Uso: node audit.mjs [rota ...]   (sem argumentos: todas). Grava <OUT_DIR>/<rota>.json e imprime um resumo por tela.
// Mede: landmarks, headings, regiões vivas, axe-core (WCAG 2.2 AA + boas práticas, com contraste real), alvos < 24px e a
// ordem de foco com Tab de teclado.
import { readFileSync, mkdirSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { fileURLToPath } from 'node:url';
import { connect } from './cdp.mjs';
import { ROUTES } from './routes.mjs';

const ROOT = fileURLToPath(new URL('../../desktop/ui', import.meta.url));
const axeSrc = readFileSync(`${ROOT}/node_modules/axe-core/axe.min.js`, 'utf8');
const OUT = join(process.env.OUT_DIR ?? join(tmpdir(), 'spock-a11y'), '/');
mkdirSync(OUT, { recursive: true });


// Roda dentro da página.
const PAGE_AUDIT = `(() => {
  const vis = (el) => { const r = el.getBoundingClientRect(); const s = getComputedStyle(el); return r.width > 0 && r.height > 0 && s.visibility !== 'hidden' && s.display !== 'none'; };
  const desc = (el) => el.tagName.toLowerCase() + (el.id ? '#' + el.id : '') + (el.getAttribute('role') ? '[role=' + el.getAttribute('role') + ']' : '') + (typeof el.className === 'string' && el.className ? '.' + el.className.split(' ')[0] : '') + ' "' + (el.getAttribute('aria-label') || el.textContent || '').trim().replace(/\\s+/g, ' ').slice(0, 40) + '"';
  const landmarks = [...document.querySelectorAll('header,nav,main,aside,footer,section[aria-label],section[aria-labelledby],form[aria-label],[role=banner],[role=navigation],[role=main],[role=complementary],[role=contentinfo],[role=region],[role=search]')].filter(vis).map((el) => ({ el: desc(el), label: el.getAttribute('aria-label') || el.getAttribute('aria-labelledby') || null }));
  const headings = [...document.querySelectorAll('h1,h2,h3,h4,h5,h6,[role=heading]')].filter(vis).map((h) => ({ level: +(h.getAttribute('aria-level') || h.tagName[1]), text: h.textContent.trim().replace(/\\s+/g, ' ').slice(0, 60) }));
  const headingIssues = [];
  let prev = 0; headings.forEach((h) => { if (prev && h.level > prev + 1) headingIssues.push('salto h' + prev + ' -> h' + h.level + ' em "' + h.text + '"'); prev = h.level; });
  if (headings.filter((h) => h.level === 1).length !== 1) headingIssues.push('h1 count = ' + headings.filter((h) => h.level === 1).length);
  const live = [...document.querySelectorAll('[aria-live],[role=status],[role=alert],[role=log]')].map((el) => ({ el: desc(el), live: el.getAttribute('aria-live'), role: el.getAttribute('role'), empty: !el.textContent.trim() }));
  const sel = 'a[href],button,input,select,textarea,summary,[tabindex],[role=button],[role=link],[role=tab],[role=menuitem],[role=checkbox],[role=switch],[role=option]';
  const interactive = [...document.querySelectorAll(sel)].filter(vis).filter((el) => !el.disabled);
  const small = interactive.map((el) => { const r = el.getBoundingClientRect(); return { el: desc(el), w: Math.round(r.width), h: Math.round(r.height) }; }).filter((x) => x.w < 24 || x.h < 24);
  const posTab = interactive.filter((el) => el.tabIndex > 0).map(desc);
  const imgNoAlt = [...document.querySelectorAll('img:not([alt])')].map(desc);
  const svgNoHide = [...document.querySelectorAll('svg')].filter(vis).filter((s) => !s.closest('[aria-hidden=true]') && !s.getAttribute('aria-hidden') && !s.getAttribute('role') && !s.querySelector('title')).filter((s) => !s.closest('button,a') || !(s.closest('button,a').getAttribute('aria-label') || s.closest('button,a').textContent.trim())).map((s) => desc(s.parentElement));
  const overflowX = document.documentElement.scrollWidth - document.documentElement.clientWidth;
  return { url: location.hash, title: document.title, lang: document.documentElement.lang, landmarks, headings, headingIssues, live, small, posTab, imgNoAlt, svgNoHide, overflowX, interactiveCount: interactive.length };
})()`;

const AXE = `(async () => { ${axeSrc}; const r = await axe.run(document, { runOnly: { type: 'tag', values: ['wcag2a','wcag2aa','wcag21a','wcag21aa','wcag22aa','best-practice'] }, rules: { 'target-size': { enabled: true } } }); return r.violations.map(v => ({ id: v.id, impact: v.impact, help: v.help, nodes: v.nodes.slice(0,6).map(n => n.target.join(' ') + ' :: ' + (n.failureSummary||'').split('\\n').slice(1,3).join(' ').slice(0,200)), total: v.nodes.length })); })()`;

const FOCUS_PROBE = `(() => { const el = document.activeElement; if (!el || el === document.body) return null; const s = getComputedStyle(el); const r = el.getBoundingClientRect();
  return { el: el.tagName.toLowerCase() + (el.id ? '#' + el.id : '') + ' "' + ((el.getAttribute('aria-label') || el.textContent || el.value || '').trim().replace(/\\s+/g, ' ').slice(0, 35)) + '"', role: el.getAttribute('role'), outline: s.outlineStyle + ' ' + s.outlineWidth + ' ' + s.outlineColor, shadow: s.boxShadow === 'none' ? '' : s.boxShadow.slice(0, 80), inView: r.bottom > 0 && r.right > 0 && r.top < innerHeight && r.left < innerWidth, w: Math.round(r.width), h: Math.round(r.height), fv: el.matches(':focus-visible') }; })()`;

export async function auditRoute(c, name, path, { maxTabs = 45 } = {}) {
  await c.evalJs(`location.hash = '#${path}'`);
  await c.sleep(1800);
  await c.evalJs(`document.activeElement && document.activeElement.blur && document.activeElement.blur()`);
  const res = { name, path };
  res.page = await c.evalJs(PAGE_AUDIT);
  res.axe = await c.evalJs(AXE);
  // Ordem de foco com Tab real.
  const stops = [];
  const seen = new Set();
  for (let i = 0; i < maxTabs; i++) {
    await c.key('Tab');
    await c.sleep(40);
    const p = await c.evalJs(FOCUS_PROBE);
    if (!p) { stops.push({ el: '(body)' }); continue; }
    const k = p.el + p.w + p.h;
    if (seen.has(k) && stops.length > 3 && stops.slice(-3).some((s) => s.el === p.el)) break;
    seen.add(k);
    stops.push(p);
  }
  res.focus = stops;
  res.focusNoIndicator = stops.filter((s) => s.el !== '(body)' && s.outline.startsWith('none') && !s.shadow).map((s) => s.el);
  res.focusOutOfView = stops.filter((s) => s.inView === false).map((s) => s.el);
  // Volta Shift+Tab até a origem para conferir reversibilidade (amostra).
  const back = [];
  for (let i = 0; i < 3; i++) { await c.key('Tab', { shift: true }); await c.sleep(40); back.push((await c.evalJs(FOCUS_PROBE))?.el); }
  res.shiftTabSample = back;
  writeFileSync(`${OUT}${name}.json`, JSON.stringify(res, null, 1));
  return res;
}

if (process.argv[1].endsWith('audit.mjs')) {
  const c = await connect();
  await c.send('Page.enable'); await c.send('Runtime.enable');
  const want = process.argv.slice(2);
  const names = want.length ? want : Object.keys(ROUTES);
  for (const n of names) {
    try {
      const r = await auditRoute(c, n, ROUTES[n]);
      console.log(`${n.padEnd(14)} h1/hd=${r.page.headings.length} land=${r.page.landmarks.length} live=${r.page.live.length} axe=${r.axe.map((v) => v.id + 'x' + v.total).join(',') || '-'} small=${r.page.small.length} focusNoInd=${r.focusNoIndicator.length} stops=${r.focus.length} ovfX=${r.page.overflowX}`);
    } catch (e) { console.log(n, 'ERRO', e.message); }
  }
  c.close();
}
