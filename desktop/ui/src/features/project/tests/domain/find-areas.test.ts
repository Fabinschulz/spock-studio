import { describe, expect, it } from 'vitest';

import type { KnowledgeSearchHit } from '@/shared/schema';

import {
  filterByFindArea,
  FIND_AREA_KINDS,
  findAreaCounts,
  findAreaLabel,
  findAreaOpensIn,
  findHitTitle
} from '../../domain/find-areas';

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

  it('uma área que a interface ainda não conhece aparece com o próprio nome, nunca escondida', () => {
    expect(findAreaLabel('futura')).toBe('futura');
    expect(findAreaCounts([hit('futura', 'x'), hit('file', 'a.cs')]).map((item) => item.kind)).toEqual([
      'file',
      'futura'
    ]);
  });

  it('conta por área na ordem das áreas, só as que têm trecho, e filtra sem mudar a ordem recebida', () => {
    const hits = [hit('decision', '@decision/a.md', 'Fechar'), hit('file', 'a.cs'), hit('file', 'b.cs')];

    expect(findAreaCounts(hits).map((item) => [item.kind, item.count])).toEqual([
      ['file', 2],
      ['decision', 1]
    ]);
    expect(filterByFindArea(hits, null)).toHaveLength(3);
    expect(filterByFindArea(hits, 'file').map((item) => item.path)).toEqual(['a.cs', 'b.cs']);
  });

  it('o título é o caminho nos arquivos e o título do trecho nas outras áreas, com o caminho de reserva', () => {
    expect(findHitTitle(hit('file', 'src/a.cs', 'Classe'))).toBe('src/a.cs');
    expect(findHitTitle(hit('decision', '@decision/a.md', 'Decisão registrada: Fechar'))).toBe(
      'Decisão registrada: Fechar'
    );
    expect(findHitTitle(hit('decision', '@decision/a.md', ' '))).toBe('@decision/a.md');
  });
});
