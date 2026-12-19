import { render, screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, expect, it } from 'vitest';

import { AppProviders } from '@/shared/components';
import { expectNoA11yViolations } from '@/test/a11y';

import { SearchMetricsGuide } from '../../../components/search/search-metrics-guide';

const renderGuide = () =>
  render(
    <AppProviders>
      <SearchMetricsGuide />
    </AppProviders>
  );

const topicOf = (title: string) =>
  screen.getByRole('heading', { level: 4, name: title }).closest('li') as HTMLLIElement;

describe('Conhecimento · Busca · Entenda as métricas', () => {
  it('mostra o resumo de cada conceito e onde o número existe, e passa no axe', async () => {
    const { container } = renderGuide();

    // O guia começa recolhido: o resumo diz o que há, e a pessoa abre quando quiser.
    const guide = screen.getByText('Entenda as métricas').closest('details')!;
    expect(guide).not.toHaveAttribute('open');
    await userEvent.click(screen.getByText('Entenda as métricas'));
    const concepts = screen.getByRole('list', { name: 'Conceitos da busca' });
    expect(
      within(concepts)
        .getAllByRole('heading', { level: 4 })
        .map((heading) => heading.textContent)
    ).toEqual([
      'Similaridade',
      'BM25',
      'RRF (Reciprocal Rank Fusion)',
      'Recall@K',
      'Precision@K',
      'Hit Rate@K',
      'MRR (Mean Reciprocal Rank)',
      'NDCG@K'
    ]);

    expect(topicOf('BM25')).toHaveTextContent('Em toda busca');
    for (const title of ['Recall@K', 'Precision@K', 'Hit Rate@K', 'MRR (Mean Reciprocal Rank)', 'NDCG@K']) {
      expect(topicOf(title)).toHaveTextContent('Só com gabarito do projeto');
    }
    expect(topicOf('Similaridade')).toHaveTextContent('O número só tem sentido dentro do método que o calculou');
    await expectNoA11yViolations(container);
  });

  it('a fórmula, o exemplo e o que o Spock faz ficam fechados e abrem a pedido', async () => {
    const user = userEvent.setup();
    const { container } = renderGuide();

    const recall = topicOf('Recall@K');
    const details = within(recall).getByRole('group');
    expect(details).not.toHaveAttribute('open');

    // É um <details> nativo: o navegador já o abre com Enter e Espaço no resumo.
    const summary = within(recall).getByText('Recall@K: fórmula e detalhes');
    expect(summary.closest('summary')).not.toBeNull();
    await user.click(summary);

    expect(details).toHaveAttribute('open');
    expect(recall).toHaveTextContent(
      'Recall@K = relevantes recuperados até a posição K ÷ total de relevantes conhecidos'
    );
    expect(recall).toHaveTextContent('Exemplo didático, com números inventados: Há 10 documentos relevantes');
    expect(recall).toHaveTextContent('No Spock: O Spock calcula Recall@K por pergunta e mostra a média das perguntas');
    expect(recall).toHaveTextContent('o número só existe quando o time escreve o gabarito');
    expect(recall).toHaveTextContent('Sem gabarito, esta tela não mostra este número');
    await expectNoA11yViolations(container);
  });

  it('o BM25 e o RRF explicam o sinal, a posição e a constante k como o Spock os usa', async () => {
    const user = userEvent.setup();
    renderGuide();

    await user.click(screen.getByText('BM25: fórmula e detalhes'));
    const bm25 = topicOf('BM25');
    expect(bm25).toHaveTextContent('é negativo, e quanto menor, melhor');
    expect(bm25).toHaveTextContent('constantes do FTS5: 1,2 e 0,75');
    expect(bm25).not.toHaveTextContent('Exemplo didático');

    await user.click(screen.getByText('RRF (Reciprocal Rank Fusion): fórmula e detalhes'));
    const rrf = topicOf('RRF (Reciprocal Rank Fusion)');
    expect(rrf).toHaveTextContent('No Spock k = 60: o 1º lugar de um canal soma 1 ÷ 61 ≈ 0,016393');
    expect(rrf).toHaveTextContent('A nota não é percentual nem probabilidade');
  });

  it('o glossário lista os termos com a explicação curta à vista e o detalhe técnico fechado', async () => {
    const user = userEvent.setup();
    renderGuide();

    const glossary = screen.getByRole('heading', { level: 4, name: 'Glossário técnico' }).nextElementSibling!;
    expect(glossary.tagName).toBe('DL');
    const terms = within(glossary as HTMLElement).getAllByRole('term');
    expect(terms).toHaveLength(18);
    expect(terms.map((term) => term.textContent)).toEqual(
      expect.arrayContaining(['Busca lexical', 'Tokenização', 'Corpus', 'FTS5', 'Deduplicação', 'Reranking'])
    );

    const reranking = terms.find((term) => term.textContent === 'Reranking')!.parentElement!;
    expect(reranking).toHaveTextContent('Reordenar os candidatos com um segundo critério');
    await user.click(within(reranking).getByText('Detalhe técnico de Reranking'));
    expect(reranking).toHaveTextContent('O Spock não usa modelo de reranking');

    // Recall, Precision, MRR e NDCG já têm o detalhe nos conceitos acima: no glossário ficam só com a explicação curta.
    const recall = terms.find((term) => term.textContent === 'Recall')!.parentElement!;
    expect(within(recall).queryByRole('group')).not.toBeInTheDocument();
  });
});
