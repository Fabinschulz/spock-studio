// Abre cada diálogo, menu e painel pelo teclado: o foco entra? Tab fica preso dentro? Esc fecha e devolve o foco ao gatilho?
import { connect } from './cdp.mjs';
const c = await connect(); await c.send('Page.enable');
const cases = [
  { route: '/', trigger: 'Buscar ou pedir algo', name: 'paleta de comandos (botão)' },
  { route: '/', trigger: 'Projeto:', name: 'seletor de projeto' },
  { route: '/', trigger: 'Atalhos de teclado', name: 'atalhos' },
  { route: '/', trigger: 'Terminal', name: 'painel Terminal' },
  { route: '/', trigger: 'Saída', name: 'painel Saída' },
  { route: '/', trigger: 'Atividade', name: 'painel Atividade' },
  { route: '/gestao', trigger: 'Registrar uma decisão', name: 'registrar decisão' },
  { route: '/gestao', trigger: 'Vincular uma ferramenta', name: 'vincular ferramenta' },
  { route: '/integracoes', trigger: 'Conectar GitHub', name: 'conectar GitHub' },
  { route: '/cloud', trigger: 'Adicionar conexão Amazon', name: 'conexão AWS' },
  { route: '/gestao', trigger: 'Últimas 8 semanas', name: 'select Período' }
];
const STATE = `(() => { const a = document.activeElement; const dlg = document.querySelector('[role=dialog],[role=alertdialog],dialog[open],[role=menu],[role=listbox],[role=presentation] [role=dialog]'); return { active: a?.tagName.toLowerCase() + ' "' + ((a?.getAttribute('aria-label')||a?.textContent||'').trim().slice(0,30)) + '"', inside: dlg ? dlg.contains(a) : null, aside: !!document.querySelector('aside[aria-label],section[role=dialog]'), dlg: dlg ? { role: dlg.getAttribute('role'), modal: dlg.getAttribute('aria-modal'), name: dlg.getAttribute('aria-label') || (dlg.getAttribute('aria-labelledby') ? document.getElementById(dlg.getAttribute('aria-labelledby'))?.textContent?.trim().slice(0,40) : null) } : null, bg: !!document.querySelector('main[aria-hidden=true],#root[aria-hidden=true],body > [aria-hidden=true]') }; })()`;
for (const k of cases) {
  await c.evalJs('location.reload()'); await c.sleep(2500); await c.evalJs(`location.hash='#${k.route}'`); await c.sleep(1200);
  await c.evalJs(`document.activeElement?.blur()`);
  const found = await c.evalJs(`(()=>{const el=[...document.querySelectorAll('button,[role=combobox],a')].find(e=>(e.getAttribute('aria-label')||e.textContent).includes(${JSON.stringify(k.trigger)})&&e.getBoundingClientRect().width>0); if(!el) return false; el.focus({focusVisible:true}); window.__t=el; return true})()`);
  if (!found) { console.log(k.name, 'gatilho não achado'); continue; }
  await c.key(k.trigger.startsWith('Últimas') ? 'ArrowDown' : 'Enter'); await c.sleep(700);
  const open = await c.evalJs(STATE);
  const trap = [];
  for (let i = 0; i < (open.dlg?.role === 'dialog' ? 12 : 0); i++) { await c.key('Tab'); await c.sleep(30); trap.push((await c.evalJs(STATE)).inside); }
  await c.key('Escape'); await c.sleep(600);
  const after = await c.evalJs(`({ back: document.activeElement === window.__t, active: document.activeElement.tagName.toLowerCase() + ' "' + (document.activeElement.getAttribute('aria-label')||document.activeElement.textContent||'').trim().slice(0,30) + '"', dlgOpen: !!document.querySelector('[role=dialog],[role=menu],[role=listbox]') })`);
  console.log(k.name.padEnd(28), 'abre→', JSON.stringify(open), '| Tab dentro:', trap.length ? (trap.every((x) => x === true) ? 'sim' : trap.join(',')) : 'n/a', '| Esc→ fechou:', !after.dlgOpen, 'foco volta ao gatilho:', after.back, after.back ? '' : after.active);
}
c.close();
