import { render, screen, within } from '@testing-library/react';
import { MemoryRouter } from 'react-router';
import { describe, expect, it, vi } from 'vitest';

import { AppProviders } from '@/shared/components';
import { expectNoA11yViolations } from '@/test/a11y';

import { BrainPanel } from '../../../components/brain/brain-panel';
import { indexGraph } from '../../../domain/brain/brain-graph';
import { nodeIds } from '../../../domain/brain/brain-model';
import { brain, lojaModule, overview } from '../../support/brain-test-data';

const FECHAMENTO = 'src/Loja/Pedidos/Fechamento.cs';
const TABELA = 'src/Loja/Frete/Tabela.cs';

function panelFor(path: string, { ambiguous = false, dropped = 0 } = {}) {
  const graph = brain({
    overview: {
      ...overview,
      modules: overview.modules.map((item) =>
        item.id === 'src/Loja' ? { ...item, edgesCut: dropped > 0 ? 1 : 0 } : item
      )
    },
    modules: new Map([
      [
        'src/Loja',
        {
          ...lojaModule,
          files: lojaModule.files.map((file) => ({ ...file, edgesDropped: file.path === path ? dropped : 0 })),
          links: lojaModule.links.map((link) =>
            ambiguous
              ? {
                  ...link,
                  confidence: 'ambiguous',
                  candidates: [TABELA, 'src/Loja/Frete/Tabela.Cache.cs'],
                  candidatesTotal: 4
                }
              : link
          )
        }
      ]
    ])
  });
  const index = indexGraph(graph);
  const node = index.byId.get(nodeIds.file(path))!;
  return render(
    <AppProviders>
      <MemoryRouter>
        <BrainPanel
          index={index}
          node={node}
          onSelect={vi.fn()}
          onOpenArea={vi.fn()}
          modules={{ open: vi.fn(), close: vi.fn(), opening: new Set() }}
          neighborhood={{ isolated: false, toggle: vi.fn() }}
        />
      </MemoryRouter>
    </AppProviders>
  );
}

describe('o painel do arquivo e a confiança da relação', () => {
  it('a relação ambígua diz em texto que é ambígua e quais arquivos podem ser o destino', async () => {
    const { container } = panelFor(FECHAMENTO, { ambiguous: true });

    expect(screen.getByText('Relação ambígua')).toBeInTheDocument();
    expect(screen.getByText(/Pode ser Tabela\.cs, Tabela\.Cache\.cs e mais 2\./)).toBeInTheDocument();
    await expectNoA11yViolations(container);
  });

  it('a relação firme diz a classe que o índice deu, sem alarme', () => {
    panelFor(FECHAMENTO);

    expect(screen.getByText(/inferida/)).toBeInTheDocument();
    expect(screen.queryByText('Relação ambígua')).not.toBeInTheDocument();
  });

  it('o arquivo cortado mostra o aviso de arestas cortadas entre o que o Spock não sabe', async () => {
    const { container } = panelFor(FECHAMENTO, { dropped: 37 });

    expect(screen.getByText('Com lacuna')).toBeInTheDocument();
    const section = screen.getByRole('heading', { name: 'O que o Spock não sabe' }).parentElement!;
    expect(within(section).getByText(/37 arestas cortadas/)).toBeInTheDocument();
    await expectNoA11yViolations(container);
  });

  it('o arquivo que não foi cortado não traz o aviso', () => {
    panelFor(TABELA, { dropped: 0 });

    expect(screen.queryByText(/arestas cortadas/)).not.toBeInTheDocument();
  });
});
