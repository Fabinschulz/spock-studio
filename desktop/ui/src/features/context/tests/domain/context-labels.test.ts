import { describe, expect, it } from 'vitest';

import { intentLabel, pieceInfo, sectionLabel } from '../../domain/context-labels';

describe('context-labels', () => {
  it('traduz a intenção e deixa a desconhecida como veio', () => {
    expect(intentLabel('development')).toBe('Desenvolvimento');
    expect(intentLabel('investigation')).toBe('Investigação');
    expect(intentLabel('algo-novo')).toBe('algo-novo');
  });

  it('traduz a seção do item', () => {
    expect(sectionLabel('relations')).toBe('como os arquivos se relacionam');
    expect(sectionLabel('shared')).toBe('conhecimento de outros projetos');
    expect(sectionLabel('boundaries')).toBe('fronteiras entre módulos');
    expect(sectionLabel('blindspots')).toBe('o que o mapa não vê');
    expect(sectionLabel('algo-novo')).toBe('algo-novo');
  });

  it('dá às peças o nome curto e, onde é jargão, o que ela quer dizer', () => {
    expect(pieceInfo('lexical')).toEqual({ label: 'Léxico', plain: 'o vocabulário do projeto' });
    expect(pieceInfo('brain').plain).toBe('o mapa do projeto');
    expect(pieceInfo('structural').plain).toBe('como os arquivos se relacionam');
    expect(pieceInfo('identity').plain).toBeNull();
    expect(pieceInfo('nova')).toEqual({ label: 'nova', plain: null });
  });
});
