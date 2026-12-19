import { describe, expect, it } from 'vitest';

import type { KnowledgeSearchCounts, KnowledgeSearchHit } from '@/shared/schema';

import {
  FIND_AREA_KINDS,
  findAreaCounts,
  findAreaLabel,
  findAreaOpensIn,
  findCountsNote,
  findCountText,
  findHitTitle,
  findResultsNote,
  findWithheldNote
} from '../../domain/find-areas';

const counts = (...areas: [string, number, boolean?][]): KnowledgeSearchCounts => ({
  window: 50,
  areas: areas.map(([area, count, atLeast = false]) => ({ area, count, atLeast }))
});

const hit = (kind: string, path: string, heading = ''): KnowledgeSearchHit => ({
  kind,
  path,
  heading,
  startLine: 3,
  stale: false
});

describe('áreas da busca no conhecimento', () => {
  it('pede ao motor todas as áreas que ele conhece, com o nome que ele dá em kind', () => {
    expect(FIND_AREA_KINDS).toEqual([
      'file',
      'decision',
      'knowledge',
      'shared',
      'reference',
      'analysis',
      'activity',
      'work'
    ]);
  });

  it('traduz cada área e leva à tela dela só quando ela existe', () => {
    expect(findAreaLabel('decision')).toBe('Decisões');
    expect(findAreaOpensIn('decision')).toBe('decisions');
    expect(findAreaOpensIn('knowledge')).toBe('approved');
    expect(findAreaOpensIn('shared')).toBe('library');
    expect(findAreaOpensIn('activity')).toBeNull();
    expect(findAreaOpensIn('file')).toBeNull();
  });

  it('uma área que a interface ainda não conhece aparece com o próprio nome, depois das outras, nunca escondida', () => {
    expect(findAreaLabel('futura')).toBe('futura');
    expect(findAreaCounts(counts(['futura', 2], ['file', 4])).map((item) => item.kind)).toEqual(['file', 'futura']);
  });

  it('os números dos chips são os que o índice contou, na ordem das áreas, só as que têm trecho', () => {
    const found = findAreaCounts(
      counts(['decision', 2], ['file', 50, true], ['reference', 0], ['work', 1], ['knowledge', 3])
    );

    expect(found.map((item) => [item.kind, item.label, item.count, item.atLeast])).toEqual([
      ['file', 'Arquivos', 50, true],
      ['decision', 'Decisões', 2, false],
      ['knowledge', 'Conhecimento aprovado', 3, false],
      ['work', 'Trabalho do Spock', 1, false]
    ]);
  });

  it('sem contagem do motor, não há chips: nada é calculado sobre os dez trechos recebidos', () => {
    expect(findAreaCounts(undefined)).toEqual([]);
  });

  it('a contagem que parou na janela ganha o sinal de mais e a nota diz até onde o índice contou', () => {
    expect(findCountText({ count: 50, atLeast: true })).toBe('50+');
    expect(findCountText({ count: 7, atLeast: false })).toBe('7');
    expect(findCountsNote(50)).toContain('até 50');
    expect(findCountsNote(50)).toContain('sinal de mais');
  });

  it('diz o que a lista mostra: o teto vale para a área escolhida, e todas juntas dividem os dez', () => {
    const base = { limit: 10, area: null, areas: 3, hasHistory: false };

    expect(findResultsNote({ ...base, shown: 10 })).toBe(
      'Mostrando os 10 melhores trechos de todas as áreas juntas. Escolha uma área para ver os 10 melhores só dela.'
    );
    expect(findResultsNote({ ...base, shown: 10, hasHistory: true })).toContain('histórico do git só aparece');
    expect(findResultsNote({ ...base, shown: 10, areas: 1 })).toBe(
      'Mostrando os 10 melhores trechos de todas as áreas juntas.'
    );
    expect(findResultsNote({ ...base, shown: 10, area: 'decision' })).toBe(
      'Mostrando os 10 melhores trechos de Decisões. Um texto mais específico mostra outros.'
    );
    expect(findResultsNote({ ...base, shown: 4 })).toBe('4 trechos com esse texto.');
    expect(findResultsNote({ ...base, shown: 1, area: 'decision' })).toBe('1 trecho em Decisões com esse texto.');
  });

  it('com trecho retido a busca chegou ao teto, então a lista diz que mostra parte dos melhores em vez de contar o que casa', () => {
    const base = { limit: 10, areas: 3, hasHistory: false };

    expect(findResultsNote({ ...base, shown: 8, area: null, withheld: 2 })).toBe(
      'Mostrando 8 dos 10 melhores trechos de todas as áreas juntas. Escolha uma área para ver os 10 melhores só dela.'
    );
    expect(findResultsNote({ ...base, shown: 8, area: 'file', withheld: 2 })).toBe(
      'Mostrando 8 dos 10 melhores trechos de Arquivos. Um texto mais específico mostra outros.'
    );
    expect(findResultsNote({ ...base, shown: 6, area: 'file', withheld: 2 })).toBe(
      '6 trechos em Arquivos com esse texto.'
    );
    expect(findResultsNote({ ...base, shown: 4, area: null, withheld: 2 })).toBe('4 trechos com esse texto.');
    expect(findResultsNote({ ...base, shown: 10, area: null, withheld: 0 })).toContain('Mostrando os 10 melhores');
  });

  it('sem trecho, diz se é a área ou o índice que não tem o texto, e manda para as áreas que têm', () => {
    const base = { limit: 10, shown: 0, hasHistory: false };

    expect(findResultsNote({ ...base, area: 'work', areas: 2 })).toBe('Nada em Trabalho do Spock tem esse texto.');
    expect(findResultsNote({ ...base, area: null, areas: 0 })).toBe('Nada no índice tem esse texto.');
    expect(findResultsNote({ ...base, area: null, areas: 1 })).toContain('Escolha uma área');
  });

  it('a nota dos trechos retidos some sem retido, concorda em número e lista todos os motivos possíveis sem afirmar um', () => {
    expect(findWithheldNote(0)).toBe('');
    expect(findWithheldNote(-1)).toBe('');

    const one = findWithheldNote(1);
    expect(one).toMatch(/^1 trecho entre os melhores resultados não aparece na lista/);
    expect(one).toMatch(/Os números das áreas podem incluí-lo\.$/);

    const many = findWithheldNote(4);
    expect(many).toMatch(/^4 trechos entre os melhores resultados não aparecem na lista/);
    expect(many).toMatch(/Os números das áreas podem incluí-los\.$/);

    for (const text of [one, many]) {
      expect(text).toContain('por um destes motivos');
      expect(text).toContain('saiu das regras do projeto');
      expect(text).toContain('não existe mais');
      expect(text).toContain('possível segredo');
      expect(text).toContain('fonte externa');
    }
  });

  it('o título é o caminho nos arquivos e o título do trecho nas outras áreas, com o caminho de reserva', () => {
    expect(findHitTitle(hit('file', 'src/a.cs', 'Classe'))).toBe('src/a.cs');
    expect(findHitTitle(hit('decision', '@decision/a.md', 'Decisão registrada: Fechar'))).toBe(
      'Decisão registrada: Fechar'
    );
    expect(findHitTitle(hit('decision', '@decision/a.md', ' '))).toBe('@decision/a.md');
  });
});
