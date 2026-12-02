import { readFileSync } from 'node:fs';
import { resolve as resolvePath } from 'node:path';

import { describe, expect, it } from 'vitest';

/**
 * WCAG 2.5.8 (AA): um alvo de ponteiro tem pelo menos 24 por 24 pixels CSS. O jsdom não calcula layout, então o piso fica
 * garantido no próprio SCSS dos controles que a auditoria por CDP achou com menos de 24px (22px e 20px de altura).
 * Link no meio de um texto é exceção da própria norma e não entra aqui.
 */
const read = (file: string): string => readFileSync(resolvePath(process.cwd(), 'src', file), 'utf8');

function block(source: string, selector: string): string {
  const start = source.indexOf(selector);
  if (start < 0) throw new Error(`seletor não encontrado: ${selector}`);
  const open = source.indexOf('{', start);
  let depth = 0;
  for (let i = open; i < source.length; i++) {
    if (source[i] === '{') depth++;
    if (source[i] === '}' && --depth === 0) return source.slice(open, i);
  }
  throw new Error(`bloco sem fim: ${selector}`);
}

/** Valor mínimo declarado em `min-height`, em pixels (1rem = 16px). */
function minHeightPx(css: string): number {
  const match = /min-height:\s*([\d.]+)(px|rem)/.exec(css);
  if (!match) return 0;
  return Number(match[1]) * (match[2] === 'rem' ? 16 : 1);
}

describe('alvos de ponteiro de 24px (WCAG 2.5.8)', () => {
  it('os botões da barra de status (Terminal, Registro, Atalhos, Configurações)', () => {
    const css = block(read('app/layouts/app-shell/AppShell.module.scss'), 'button.statusButton,');

    expect(minHeightPx(css)).toBeGreaterThanOrEqual(24);
  });

  it('o link de ação de cada passo da lista de primeiros passos', () => {
    const css = block(read('features/home/setup-checklist/setup-checklist.module.scss'), '.stepLink {');

    expect(minHeightPx(css)).toBeGreaterThanOrEqual(24);
  });
});
