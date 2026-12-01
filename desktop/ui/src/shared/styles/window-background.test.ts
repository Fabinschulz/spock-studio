import { readFileSync } from 'node:fs';
import { resolve as resolvePath } from 'node:path';

import { describe, expect, it } from 'vitest';

// O vitest roda na pasta do pacote (desktop/ui).
const read = (path: string) => readFileSync(resolvePath(process.cwd(), path), 'utf8');

const tokens = read('src/shared/styles/_tokens.scss');
const primitive = (name: string) => tokens.match(new RegExp(`--${name}:\\s*(#[0-9a-fA-F]{6})`))?.[1]?.toLowerCase();

describe('abertura sem piscar', () => {
  // A janela nasce com a cor de `backgroundColor` e a página abre com a do HTML; se qualquer uma delas se afasta do fundo
  // do tema, o branco ou o cinza errado aparece por um instante a cada abertura.
  const background = primitive('charcoal-950');

  it('o fundo do tema escuro é o da aplicação', () => {
    expect(tokens).toMatch(/--color-background:\s*var\(--charcoal-950\)/);
    expect(background).toBeDefined();
  });

  it('o HTML abre com o fundo do tema', () => {
    const html = read('index.html');

    expect(html).toMatch(new RegExp(`background:\\s*${background};`, 'i'));
  });

  it('a janela do host abre com o fundo do tema', () => {
    const config = JSON.parse(read('../host/src-tauri/tauri.conf.json')) as {
      app: { windows: { backgroundColor?: string }[] };
    };

    expect(config.app.windows[0]?.backgroundColor?.toLowerCase()).toBe(background);
  });

  it('a abertura é avisada como estado e não depende de movimento', () => {
    const html = read('index.html');

    expect(html).toContain('role="status"');
    expect(html).toMatch(/prefers-reduced-motion:\s*no-preference[\s\S]*splash-breathe/);
  });
});
