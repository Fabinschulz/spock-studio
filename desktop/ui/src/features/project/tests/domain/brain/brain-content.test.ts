import { describe, expect, it } from 'vitest';

import {
  contentNodeIds,
  contentOutsideMap,
  locateHits,
  moduleOfPath,
  type ContentHit
} from '../../../domain/brain/brain-content';
import { indexGraph } from '../../../domain/brain/brain-graph';
import { nodeIds } from '../../../domain/brain/brain-model';
import { brain } from '../../support/brain-test-data';

const index = indexGraph(brain());
const hit = (path: string): ContentHit => ({ path, startLine: 5, heading: 'Trecho', stale: false });

describe('busca por conteúdo no mapa', () => {
  it('um arquivo que já é nó fica no mapa, com o módulo dele', () => {
    const [located] = locateHits(index, [hit('src/Loja/Pedidos/Fechamento.cs')]);

    expect(located).toMatchObject({
      place: 'inMap',
      nodeId: nodeIds.file('src/Loja/Pedidos/Fechamento.cs'),
      moduleId: 'src/Loja'
    });
  });

  it('um arquivo de módulo ainda fechado pede para abrir o módulo', () => {
    const [located] = locateHits(index, [hit('web/src/pedido/tela.ts')]);

    expect(located).toMatchObject({ place: 'closedModule', nodeId: null, moduleId: 'web/src' });
  });

  it('um arquivo de módulo aberto que o mapa não trouxe fica fora do recorte', () => {
    const [located] = locateHits(index, [hit('src/Loja/Outro/Novo.cs')]);

    expect(located).toMatchObject({ place: 'outsideCut', nodeId: null, moduleId: 'src/Loja' });
  });

  it('o módulo é o de nome mais longo que abre o caminho, e sem módulo no mapa não há onde abrir', () => {
    expect(moduleOfPath(index, 'tests/Loja.Tests/FechamentoTests.cs')).toBe('tests');
    expect(moduleOfPath(index, 'README.md')).toBeNull();
    expect(moduleOfPath(index, 'src/LojaExtra/a.cs')).toBeNull();
  });

  it('conta os trechos que o mapa não desenha, de módulo fechado ou fora do recorte', () => {
    const located = locateHits(index, [
      hit('src/Loja/Pedidos/Fechamento.cs'),
      hit('web/src/pedido/tela.ts'),
      hit('src/Loja/Outro/Novo.cs')
    ]);

    expect(contentOutsideMap(located)).toBe(2);
    expect(contentOutsideMap([])).toBe(0);
  });

  it('só os arquivos que já são nós acendem no mapa', () => {
    const located = locateHits(index, [hit('src/Loja/Pedidos/Fechamento.cs'), hit('web/src/pedido/tela.ts')]);

    expect([...contentNodeIds(located)]).toEqual([nodeIds.file('src/Loja/Pedidos/Fechamento.cs')]);
  });
});
