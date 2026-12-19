import { describe, expect, it } from 'vitest';

import {
  activeFilters,
  ALL,
  DEFAULT_VIEW,
  defaultDirection,
  filterSignature,
  kindsToRead,
  nextSort,
  readRunsView,
  runsPathForProject,
  withConsistentKind,
  writeRunsView
} from '../../domain/runs-view';

describe('a lista de execuções na URL', () => {
  it('uma URL vazia é a visão padrão, e a visão padrão não escreve nada', () => {
    expect(readRunsView(new URLSearchParams())).toEqual(DEFAULT_VIEW);
    expect(writeRunsView(DEFAULT_VIEW).toString()).toBe('');
  });

  it('ida e volta guarda filtros, ordem e forma da lista', () => {
    const view = {
      ...DEFAULT_VIEW,
      layout: 'board' as const,
      period: 'week' as const,
      group: 'settings' as const,
      kind: 'apply',
      state: 'failed',
      effect: 'applied' as const,
      query: 'pix loja',
      onlyProject: true,
      sort: 'duration' as const,
      direction: 'asc' as const
    };
    expect(readRunsView(writeRunsView(view))).toEqual(view);
  });

  it('valor que a tela não conhece volta ao padrão, em vez de derrubar a lista', () => {
    const view = readRunsView(new URLSearchParams('periodo=ano&tipo=outro&estado=x&efeito=y&ordem=z&sentido=w'));
    expect(view).toEqual(DEFAULT_VIEW);
  });

  it('um tipo fora do grupo escolhido não fica valendo', () => {
    expect(readRunsView(new URLSearchParams('grupo=settings&tipo=workflow')).kind).toBe(ALL);
    expect(readRunsView(new URLSearchParams('grupo=settings&tipo=apply')).kind).toBe('apply');
    expect(withConsistentKind({ ...DEFAULT_VIEW, group: 'requests', kind: 'revert' }).kind).toBe(ALL);
  });

  it('o motor recebe o tipo escolhido, ou os do grupo, ou nada', () => {
    expect(kindsToRead({ kind: 'apply', group: ALL })).toEqual(['apply']);
    expect(kindsToRead({ kind: ALL, group: 'settings' })).toEqual(['apply', 'validate', 'revert']);
    expect(kindsToRead({ kind: ALL, group: 'requests' })).not.toContain('apply');
    expect(kindsToRead({ kind: ALL, group: ALL })).toEqual([]);
  });
});

describe('ordem por coluna', () => {
  it('cada coluna começa pela direção natural e clicar de novo inverte', () => {
    expect(defaultDirection('when')).toBe('desc');
    expect(defaultDirection('state')).toBe('asc');
    expect(nextSort({ sort: 'when', direction: 'desc' }, 'duration')).toEqual({ sort: 'duration', direction: 'desc' });
    expect(nextSort({ sort: 'when', direction: 'desc' }, 'what')).toEqual({ sort: 'what', direction: 'asc' });
    expect(nextSort({ sort: 'what', direction: 'asc' }, 'what')).toEqual({ sort: 'what', direction: 'desc' });
  });
});

describe('filtros em vigor', () => {
  it('um chip por filtro, cada um desfaz só o seu', () => {
    const view = { ...DEFAULT_VIEW, period: 'today' as const, state: 'failed', query: ' pix ', onlyProject: true };
    const filters = activeFilters(view, 'Loja');

    expect(filters.map((f) => f.label)).toEqual(['Hoje', 'Falhou', 'Busca: “pix”', 'Só Loja']);
    expect(filters[1]!.clear).toEqual({ state: ALL });
  });

  it('o grupo some quando um tipo dele já foi escolhido; sem projeto aberto não há chip de projeto', () => {
    expect(activeFilters({ ...DEFAULT_VIEW, group: 'settings' }, null).map((f) => f.label)).toEqual(['Configurações']);
    expect(activeFilters({ ...DEFAULT_VIEW, group: 'settings', kind: 'apply' }, null).map((f) => f.label)).toEqual([
      'Configuração aplicada'
    ]);
    expect(activeFilters({ ...DEFAULT_VIEW, onlyProject: true }, null)).toEqual([]);
  });

  it('a assinatura só muda com os filtros, não com a ordem nem com a forma da lista', () => {
    const base = filterSignature(DEFAULT_VIEW);
    expect(filterSignature({ ...DEFAULT_VIEW, sort: 'tokens', direction: 'asc', layout: 'board' })).toBe(base);
    expect(filterSignature({ ...DEFAULT_VIEW, state: 'failed' })).not.toBe(base);
  });
});

describe('o caminho da Central filtrado no projeto', () => {
  it('é aceito pela própria lista: ida e volta liga só o filtro do projeto', () => {
    const [path, query] = runsPathForProject().split('?');
    expect(path).toBe('/execucoes');
    expect(readRunsView(new URLSearchParams(query))).toEqual({ ...DEFAULT_VIEW, onlyProject: true });
  });
});
