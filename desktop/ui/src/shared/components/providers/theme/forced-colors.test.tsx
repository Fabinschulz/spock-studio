import { Button } from '@mariliz/ui-kit';
import { render, screen } from '@testing-library/react';
import { describe, expect, it } from 'vitest';

import { AppProviders } from '@/shared/components';

/** Declarações que valem para o elemento dentro de `@media (forced-colors: active)`. */
function forcedColorsRules(element: Element): string[] {
  const rules = [...document.styleSheets].flatMap((sheet) => [...sheet.cssRules]);
  return rules
    .filter(
      (rule): rule is CSSMediaRule => rule instanceof CSSMediaRule && rule.conditionText.includes('forced-colors')
    )
    .flatMap((media) => [...media.cssRules])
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

/** No alto contraste o preenchimento do botão principal some: só a borda o mantém reconhecível como botão. */
describe('botão preenchido no alto contraste do Windows', () => {
  it('ganha uma borda de sistema', () => {
    render(
      <AppProviders>
        <Button variant="contained">Analisar projeto</Button>
      </AppProviders>
    );

    const rules = forcedColorsRules(screen.getByRole('button', { name: 'Analisar projeto' }));

    expect(rules.some((rule) => /border:\s*1px solid buttontext/i.test(rule))).toBe(true);
  });

  it('o botão de contorno já tem borda e não muda', () => {
    render(
      <AppProviders>
        <Button variant="outlined">Cancelar</Button>
      </AppProviders>
    );

    expect(forcedColorsRules(screen.getByRole('button', { name: 'Cancelar' }))).toEqual([]);
  });
});
