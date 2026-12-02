// Emula 200% (640 px) e 400% (320 px) de zoom de uma janela de 1280 px e mede estouro horizontal e texto cortado.
import { writeFileSync } from 'node:fs';
import { connect } from './cdp.mjs';
import { ROUTES } from './routes.mjs';
const c = await connect();
const MEASURE = `(() => {
  const main = document.querySelector('main'); const de = document.documentElement;
  const ellipsis = [...document.querySelectorAll('*')].filter((e) => { const s = getComputedStyle(e); return s.textOverflow === 'ellipsis' && e.scrollWidth > e.clientWidth + 1 && e.getBoundingClientRect().width > 0 && !e.title && !e.getAttribute('aria-label'); }).map((e) => (e.textContent || '').trim().slice(0, 40));
  const wide = [...(main?.querySelectorAll('*') ?? [])].filter((e) => { const r = e.getBoundingClientRect(); const s = getComputedStyle(e); return r.width > 0 && r.right > innerWidth + 2 && s.position !== 'fixed' && !e.closest('[style*="overflow"],pre,table,code') ; }).slice(0, 4).map((e) => e.tagName + '.' + String(e.className).split(' ')[0] + ' right=' + Math.round(e.getBoundingClientRect().right));
  const nav = document.querySelector('nav'); const navVisible = nav && nav.getBoundingClientRect().width > 0;
  return { vw: innerWidth, docOverflow: de.scrollWidth - de.clientWidth, mainOverflow: main ? main.scrollWidth - main.clientWidth : null, mainW: Math.round(main?.getBoundingClientRect().width ?? 0), navVisible, navW: Math.round(nav?.getBoundingClientRect().width ?? 0), ellipsis, wide };
})()`;
const res = {};
for (const [label, w, h] of [['200%', 640, 360], ['400%', 320, 180]]) {
  await c.send('Emulation.setDeviceMetricsOverride', { width: w, height: h, deviceScaleFactor: 1, mobile: false });
  for (const [n, p] of Object.entries(ROUTES)) {
    await c.evalJs(`location.hash='#${p}'`); await c.sleep(900);
    (res[n] ??= {})[label] = await c.evalJs(MEASURE);
  }
}
await c.send('Emulation.clearDeviceMetricsOverride');
writeFileSync('reflow.json', JSON.stringify(res, null, 1));
for (const [n, r] of Object.entries(res)) for (const l of ['200%', '400%']) { const m = r[l]; console.log(n.padEnd(13), l, 'docOvf', m.docOverflow, 'mainOvf', m.mainOverflow, 'mainW', m.mainW, 'nav', m.navVisible ? m.navW : 'oculta', 'ell', m.ellipsis.length, 'wide', m.wide.length); }
c.close();
