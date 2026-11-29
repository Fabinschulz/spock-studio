import { TextField } from '@mariliz/ui-kit';
import { render, screen } from '@testing-library/react';
import { describe, expect, it } from 'vitest';

import { AppProviders } from '@/shared/components';

const RING = /outline:\s*2px solid var\(--color-focus\)/;

/** Regras do tema que valem para o elemento: o jsdom não resolve `outline` com `var()` nem seletores de navegador. */
function rulesFor(element: Element): string[] {
  return [...document.styleSheets]
    .flatMap((sheet) => [...sheet.cssRules])
    .filter((rule): rule is CSSStyleRule => {
      if (!(rule instanceof CSSStyleRule)) return false;
      try {
        return element.matches(rule.selectorText);
      } catch {
        return false;
      }
    })
    .map((rule) => rule.cssText);
}

/** WCAG 2.4.7: o MUI não marca como focado o campo somente leitura, e o prompt de cada fluxo da sessão é um. */
describe('foco do campo somente leitura', () => {
  it('o campo que só se copia mostra o anel quando recebe o foco pelo teclado', () => {
    render(
      <AppProviders>
        <TextField
          label="Pedido para o agente"
          multiline
          defaultValue="Use a ferramenta"
          slotProps={{ input: { readOnly: true } }}
        />
      </AppProviders>
    );
    const field = screen.getByRole('textbox', { name: 'Pedido para o agente' });

    // `:focus-visible` não é simulável no jsdom: a regra é conferida pelo seletor, com o campo somente leitura.
    const root = field.closest('.MuiOutlinedInput-root') as HTMLElement;
    const hasRing = [...document.styleSheets]
      .flatMap((sheet) => [...sheet.cssRules])
      .some((rule) => rule instanceof CSSStyleRule && /readonly/.test(rule.selectorText) && RING.test(rule.cssText));

    expect(field).toHaveAttribute('readonly');
    expect(rulesFor(root).length).toBeGreaterThan(0);
    expect(hasRing).toBe(true);
  });

  it('o campo editável segue sem anel extra (o MUI já destaca a borda dele)', () => {
    render(
      <AppProviders>
        <TextField label="Nome" />
      </AppProviders>
    );

    const root = screen.getByRole('textbox', { name: 'Nome' }).closest('.MuiOutlinedInput-root') as HTMLElement;

    expect(rulesFor(root).some((rule) => RING.test(rule))).toBe(false);
  });
});
