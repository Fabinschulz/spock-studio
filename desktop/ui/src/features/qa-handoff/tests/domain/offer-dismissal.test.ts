import { beforeEach, describe, expect, it } from 'vitest';

import { dismissProfileSuggestion, isProfileSuggestionDismissed } from '../../domain/offer-dismissal';

beforeEach(() => window.localStorage.clear());

describe('dispensa da sugestão do perfil', () => {
  it('começa sem dispensa e vale só para a tarefa (projeto e branch) dispensada', () => {
    expect(isProfileSuggestionDismissed('p1', 'feat/a')).toBe(false);
    dismissProfileSuggestion('p1', 'feat/a');
    expect(isProfileSuggestionDismissed('p1', 'feat/a')).toBe(true);
    expect(isProfileSuggestionDismissed('p1', 'feat/b')).toBe(false);
    expect(isProfileSuggestionDismissed('p2', 'feat/a')).toBe(false);
  });

  it('guarda só as últimas 50 e ignora texto guardado inválido', () => {
    for (let index = 0; index < 55; index += 1) dismissProfileSuggestion('p', `b${index}`);
    expect(isProfileSuggestionDismissed('p', 'b0')).toBe(false);
    expect(isProfileSuggestionDismissed('p', 'b54')).toBe(true);

    window.localStorage.setItem('spock.qa-offer-dismissed.v1', '{não é json');
    expect(isProfileSuggestionDismissed('p', 'b54')).toBe(false);
  });
});
