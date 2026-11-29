// Percorre a árvore de acessibilidade (Accessibility.getFullAXTree) atrás de controle sem nome e landmark sem rótulo.
import { writeFileSync } from 'node:fs';
import { connect } from './cdp.mjs';
import { ROUTES } from './routes.mjs';
const c = await connect(); await c.send('Accessibility.enable'); await c.send('Page.enable');
const NAMED = new Set(['button', 'link', 'textbox', 'combobox', 'checkbox', 'radio', 'switch', 'tab', 'menuitem', 'searchbox', 'spinbutton', 'slider', 'listbox', 'option', 'img', 'dialog', 'navigation', 'region', 'form', 'progressbar', 'table', 'treeitem', 'separator']);
const summary = {};
for (const [n, p] of Object.entries(ROUTES)) {
  await c.evalJs(`location.hash='#${p}'`); await c.sleep(1300);
  const { nodes } = await c.send('Accessibility.getFullAXTree');
  const live = nodes.filter((x) => !x.ignored);
  const noName = live.filter((x) => NAMED.has(x.role?.value) && !(x.name?.value || '').trim() && !(x.role.value === 'separator') && !(x.properties || []).some((q) => q.name === 'hidden' && q.value.value)).map((x) => `${x.role.value}${x.properties?.find((q) => q.name === 'focusable')?.value.value ? '(focusable)' : ''}`);
  const landmarks = live.filter((x) => ['banner', 'navigation', 'main', 'complementary', 'contentinfo', 'region', 'form', 'search'].includes(x.role?.value)).map((x) => x.role.value + ':' + (x.name?.value || ''));
  const dupNames = landmarks.filter((l, i) => landmarks.indexOf(l) !== i);
  const roles = {}; live.forEach((x) => (roles[x.role?.value] = (roles[x.role?.value] || 0) + 1));
  summary[n] = { noName, landmarks, dupNames, buttons: roles.button, links: roles.link, regionsNoName: landmarks.filter((l) => l.startsWith('region:') && l === 'region:').length };
  console.log(n.padEnd(13), 'semNome=' + (noName.join(',') || '-'), '| landmarks:', landmarks.join(' ; ').slice(0, 170), dupNames.length ? ' DUP:' + dupNames : '');
}
writeFileSync('ax-names.json', JSON.stringify(summary, null, 1));
c.close();
