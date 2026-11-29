import { Button } from '@mariliz/ui-kit';
import { render, screen } from '@testing-library/react';
import { describe, expect, it } from 'vitest';

import { AppProviders, Radio } from '@/shared/components';

function applies(element: Element, selector: string): boolean {
  try {
    return element.matches(selector);
  } catch {
    // O jsdom não conhece pseudoelementos de navegador, como `::-moz-focus-inner`: essa regra não vale para o elemento.
    return false;
  }
}

/** O jsdom não resolve o `outline` com `var()`: confere as regras que valem para o elemento focado pelo teclado. */
function focusRules(element: HTMLElement): string[] {
  element.classList.add('Mui-focusVisible');
  return [...document.styleSheets]
    .flatMap((sheet) => [...sheet.cssRules])
    .filter((rule): rule is CSSStyleRule => rule instanceof CSSStyleRule && applies(element, rule.selectorText))
    .map((rule) => rule.cssText);
}

const RING = /outline:\s*2px solid var\(--color-focus\)/;

/** WCAG 2.4.7 e 2.4.11: o MUI tira o `outline` do botão, e a ondulação de foco que sobra tem 1,5:1 de contraste. */
describe('anel de foco dos componentes do MUI', () => {
  it('o botão focado pelo teclado ganha o anel da interface', () => {
    render(
      <AppProviders>
        <Button variant="outlined" color="inherit">
          Copiar
        </Button>
      </AppProviders>
    );

    const rules = focusRules(screen.getByRole('button', { name: 'Copiar' }));

    expect(rules.some((rule) => RING.test(rule))).toBe(true);
  });

  it('o Radio (um ButtonBase) recebe o mesmo anel', () => {
    render(
      <AppProviders>
        <Radio name="x" value="a" label="Opção" />
      </AppProviders>
    );

    const root = screen.getByRole('radio', { name: 'Opção' }).closest('.MuiButtonBase-root') as HTMLElement;

    expect(focusRules(root).some((rule) => RING.test(rule))).toBe(true);
  });
});
