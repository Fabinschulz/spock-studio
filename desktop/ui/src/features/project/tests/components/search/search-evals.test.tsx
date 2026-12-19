import invalidFixture from '@contracts/fixtures/engineering/search-evals-dataset-invalid.json';
import missingFixture from '@contracts/fixtures/engineering/search-evals-dataset-missing.json';
import datasetFixture from '@contracts/fixtures/engineering/search-evals-dataset.json';
import runFixture from '@contracts/fixtures/engineering/search-evals-run.json';
import { lineClasses } from '@mui/x-charts/LineChart';
import { render, screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, expect, it } from 'vitest';

import { EngineError, type EngineClient } from '@/shared/api';
import { AppProviders } from '@/shared/components';
import { expectNoA11yViolations } from '@/test/a11y';

import { SearchEvalsSection } from '../../../components/search/search-evals';

const PROJECT = 'p-000000000001';
const RUN = runFixture.run;
const OLDER_ID = 'sev-20261206T120000000Z-000000aa';

type Run = typeof RUN;

/** Uma medição anterior, de outro gabarito: os números são outros e a impressão do arquivo também. */
const OLDER: Run = {
  ...RUN,
  id: OLDER_ID,
  measuredAt: '2026-12-06T09:00:00.000Z',
  datasetHash: 'a'.repeat(64),
  summary: { ...RUN.summary, mrr: 0.3333, reciprocalSum: 1, answered: 1 }
};

const summaryOf = ({ questions: _questions, ...rest }: Run) => rest;

interface Fake {
  dataset?: unknown;
  runs?: Run[];
  failOn?: string;
}

/** Um motor de mentira só no transporte: as respostas são as que o motor de verdade devolveu no teste de contrato. */
function clientFor({ dataset = datasetFixture.dataset, runs = [], failOn }: Fake = {}) {
  const calls: { method: string; params: Record<string, unknown> }[] = [];
  const state = { runs: [...runs] };
  const client: EngineClient = {
    async request(method, params, schema) {
      calls.push({ method, params });
      if (method === failOn) {
        throw new EngineError(
          'SEARCH_EVALS_NOT_INDEXED',
          'O projeto ainda não tem índice: atualize o índice antes de medir.'
        );
      }
      switch (method) {
        case 'search.evals.dataset':
          return schema.parse({ dataset });
        case 'search.evals.runs.list':
          return schema.parse({ runs: state.runs.map(summaryOf), retention: 20 });
        case 'search.evals.runs.get':
          return schema.parse({ run: state.runs.find((run) => run.id === params.runId) });
        case 'search.evals.run':
          state.runs = [RUN, ...state.runs];
          return schema.parse({ run: RUN });
        case 'search.evals.clear': {
          const removed = state.runs.length;
          state.runs = [];
          return schema.parse({ removed });
        }
        default:
          throw new Error(method);
      }
    },
    async onEvent() {
      return () => undefined;
    }
  };
  return { client, calls };
}

const renderSection = (client: EngineClient) =>
  render(
    <AppProviders>
      <SearchEvalsSection client={client} projectId={PROJECT} />
    </AppProviders>
  );

const methods = (calls: { method: string }[]) => calls.map((call) => call.method);

describe('Conhecimento · Busca · Qualidade da busca', () => {
  it('sem gabarito não mostra número nenhum, diz como criar o arquivo e passa no axe', async () => {
    const { client, calls } = clientFor({ dataset: missingFixture.dataset });
    const { container } = renderSection(client);

    const notice = (await screen.findByText('Sem gabarito para este projeto')).closest('div')!.parentElement!;
    expect(notice).toHaveTextContent('.spock/search-evals.json');
    expect(notice).toHaveTextContent('rag.ide-questions.external.v1');
    expect(notice).toHaveTextContent('O Spock só lê esse arquivo');
    expect(screen.getByRole('button', { name: 'Medir agora' })).toBeDisabled();
    expect(screen.getByText('Este projeto ainda não foi medido neste computador.')).toBeInTheDocument();
    expect(screen.queryByRole('list', { name: 'Qualidade da busca nesta medição' })).not.toBeInTheDocument();
    expect(screen.queryByText(/Recall@\d/)).not.toBeInTheDocument();
    expect(methods(calls)).toEqual(['search.evals.dataset', 'search.evals.runs.list']);

    await userEvent.click(screen.getByText('Exemplo do arquivo e regras'));
    expect(screen.getByText(/Até 200 perguntas, cada uma com até 300 caracteres/)).toBeInTheDocument();
    expect(screen.getByText(/Os caminhos do exemplo são inventados/)).toBeInTheDocument();
    await expectNoA11yViolations(container);
  });

  it('gabarito com problema lista os problemas e não deixa medir', async () => {
    const { client } = clientFor({ dataset: { ...invalidFixture.dataset, problemsTotal: 4 } });
    const { container } = renderSection(client);

    expect(await screen.findByText('O gabarito tem 4 problemas e não pode ser medido')).toBeInTheDocument();
    const problems = screen.getByRole('list', { name: 'Problemas do gabarito' });
    expect(within(problems).getByText(/o tipo 'library' depende de documentos que o motor monta/)).toBeInTheDocument();
    expect(screen.getByText(/Mostrando 1 de 4/)).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Medir agora' })).toBeDisabled();
    await expectNoA11yViolations(container);
  });

  it('com gabarito e sem medição mostra o arquivo e deixa medir; a medição aparece com cada conta', async () => {
    const { client, calls } = clientFor();
    const { container } = renderSection(client);

    const facts = await screen.findByLabelText('Gabarito do projeto');
    expect(facts).toHaveTextContent('.spock/search-evals.json');
    expect(facts).toHaveTextContent(datasetFixture.dataset.hash.slice(0, 8));
    expect(screen.queryByRole('list', { name: 'Qualidade da busca nesta medição' })).not.toBeInTheDocument();

    await userEvent.click(screen.getByRole('button', { name: 'Medir agora' }));

    const metrics = await screen.findByRole('list', { name: 'Qualidade da busca nesta medição' });
    expect(methods(calls)).toContain('search.evals.run');
    // O botão fica desligado enquanto mede e solta o foco: ele vai para o título do resultado, não para o início da página.
    expect(screen.getByRole('heading', { name: /^Medição mais recente/ })).toHaveFocus();
    expect(await screen.findByText('Medição gravada: 3 perguntas. Os números estão abaixo.')).toBeInTheDocument();
    const glance = screen.getByText(/Recall médio/);
    expect(glance).toHaveTextContent(/2 de 3 perguntas tiveram ao menos um arquivo esperado/);
    expect(glance).toHaveTextContent(/não se a resposta final da IA/i);
    const recall = within(metrics).getByText('Recall@5').closest('li')!;
    expect(recall).toHaveTextContent('0,667');
    expect(recall).toHaveTextContent('Média das perguntas: 2 ÷ 3.');
    expect(recall).toHaveTextContent('3 de 4 arquivos esperados apareceram até a posição 5; essa é outra conta.');
    const precision = within(metrics).getByText('Precision@5').closest('li')!;
    expect(precision).toHaveTextContent(/Como ler/);
    const hitRate = within(metrics).getByText('Hit Rate@5').closest('li')!;
    expect(hitRate).toHaveTextContent('0,667');
    expect(hitRate).toHaveTextContent('2 de 3 perguntas com ao menos um arquivo esperado até a posição 5.');
    const mrr = within(metrics).getByText('MRR').closest('li')!;
    expect(mrr).toHaveTextContent('0,667');
    expect(mrr).toHaveTextContent('2 ÷ 3');
    // Nenhuma média vira percentual.
    expect(metrics).not.toHaveTextContent('%');
    expect(screen.getByText(/São 3 perguntas: cada uma pesa 0,333 em cada média/)).toBeInTheDocument();
    expect(screen.getByText(/Em "Como ler", cada métrica explica/)).toBeInTheDocument();

    await expectNoA11yViolations(container);
  });

  it('as tabelas trazem cada K, o piso de Precision e NDCG e a lista de cada pergunta', async () => {
    const { client } = clientFor({ runs: [RUN] });
    renderSection(client);

    const byK = (await screen.findByText('Recall e Hit Rate por posição de corte')).parentElement!;
    const rowOne = within(byK).getByRole('row', { name: /^1 / });
    expect(rowOne).toHaveTextContent('0,500');
    expect(rowOne).toHaveTextContent('2 de 4');
    expect(rowOne).toHaveTextContent('2 de 3');

    const floor = screen.getByText('Precision e NDCG (piso)').parentElement!;
    expect(floor).toHaveTextContent('São piso: o gabarito lista o que precisa aparecer, não tudo o que serve.');
    expect(floor).toHaveTextContent('versão binária');
    expect(within(floor).getByRole('row', { name: /^5 / })).toHaveTextContent('0,200');
    expect(within(floor).getByRole('row', { name: /^5 / })).toHaveTextContent('0,667');

    const perQuestion = screen.getByRole('region', { name: 'Medição por pergunta' });
    const frete = within(perQuestion).getByRole('row', { name: /qual é a tabela padrão de frete/ });
    expect(frete).toHaveTextContent('frete-padrao');
    expect(frete).toHaveTextContent('Convenção');
    expect(frete).toHaveTextContent('src/Loja/Frete/Tabela.cs: 1ª');
    expect(frete).toHaveTextContent('docs/frete.md: 2ª');
    expect(frete).toHaveTextContent('Nenhum');
    const empty = within(perQuestion).getByRole('row', { name: /xilofone zarabatana/ });
    expect(empty).toHaveTextContent('docs/frete.md: não apareceu');
    expect(empty).toHaveTextContent('Nenhum documento');
    expect(empty).toHaveTextContent('Sem arquivo recusado');

    await userEvent.click(within(frete).getByText('8 documentos de frete-padrao'));
    expect(within(frete).getByText('@reference/architecture-reference-catalog/backend-net.md')).toBeInTheDocument();

    expect(screen.getByText(/1 de 3 perguntas$/)).toBeInTheDocument();
    expect(screen.getByText(/0 de 3 perguntas \(arquivo recusado nas 5 primeiras posições\)/)).toBeInTheDocument();
  });

  it('quando o gabarito mudou, a medição antiga avisa e não mostra o texto das perguntas', async () => {
    const { client } = clientFor({ dataset: { ...datasetFixture.dataset, hash: 'b'.repeat(64) }, runs: [RUN] });
    const { container } = renderSection(client);

    expect(await screen.findByText('O gabarito de agora não é o desta medição')).toBeInTheDocument();
    expect(screen.getByText(/impressão atual bbbbbbbb/)).toBeInTheDocument();
    const perQuestion = screen.getByRole('region', { name: 'Medição por pergunta' });
    expect(within(perQuestion).queryByText('qual é a tabela padrão de frete')).not.toBeInTheDocument();
    expect(within(perQuestion).getByRole('row', { name: /frete-padrao/ })).toBeInTheDocument();
    await expectNoA11yViolations(container);
  });

  it('a medição guardada abre pela tabela, e a tabela diz qual gabarito é o de agora', async () => {
    const { client, calls } = clientFor({ runs: [RUN, OLDER] });
    renderSection(client);

    const history = await screen.findByRole('region', { name: 'Medições guardadas' });
    expect(history).toHaveTextContent(
      'Só se comparam medições com a mesma impressão do gabarito. Ficam as 20 mais recentes'
    );
    const rows = within(history).getAllByRole('row').slice(1);
    expect(rows).toHaveLength(2);
    expect(rows[0]).toHaveTextContent('(o de agora)');
    expect(rows[0]).toHaveTextContent('Aberta acima');
    expect(rows[1]).toHaveTextContent('aaaaaaaa');
    expect(rows[1]).not.toHaveTextContent('(o de agora)');
    expect(rows[1]).toHaveTextContent('0,333');
    expect(screen.getByRole('heading', { name: /^Medição mais recente/ })).toBeInTheDocument();

    await userEvent.click(within(rows[1]!).getByRole('button', { name: /^Abrir a medição de/ }));

    const title = await screen.findByRole('heading', { name: /^Medição anterior/ });
    expect(title).toHaveFocus();
    expect(calls.at(-1)).toEqual({ method: 'search.evals.runs.get', params: { projectId: PROJECT, runId: OLDER_ID } });
    expect(screen.getByText('O gabarito de agora não é o desta medição')).toBeInTheDocument();
  });

  it('com duas medições do mesmo gabarito desenha a evolução, com resumo em texto e tabela', async () => {
    const earlier: Run = {
      ...RUN,
      id: 'sev-20261206T180000000Z-000000bb',
      measuredAt: '2026-12-06T18:00:00.000Z',
      indexGeneration: 'gen-anterior',
      summary: {
        ...RUN.summary,
        mrr: 0.5,
        at: RUN.summary.at.map((item) => (item.k === 5 ? { ...item, recall: 0.5, hitRate: 0.333 } : item))
      }
    };
    const { client } = clientFor({ runs: [RUN, earlier, OLDER] });
    const { container } = renderSection(client);

    const heading = await screen.findByRole('heading', { name: 'Evolução entre medições' });
    const block = heading.parentElement!;
    const figure = within(block).getByRole('figure');
    expect(figure).toHaveAccessibleName(/Evolução da qualidade da busca em 2 medições do mesmo gabarito/);
    expect(figure).toHaveAccessibleName(/MRR foi de 0,500 para 0,667/);
    expect(figure).toHaveAccessibleName(/Os números estão na tabela abaixo/);
    // O traço de cada linha vem de um seletor sobre o desenho da biblioteca: se ela mudar a marcação, o teste avisa.
    for (const id of ['recall', 'hitRate', 'mrr']) {
      expect(block.querySelector(`path.${lineClasses.line}[data-series-id="${id}"]`)).not.toBeNull();
    }
    expect(block).toHaveTextContent('Uma pergunta muda cada média em 0,333');
    expect(block).not.toHaveTextContent('%');

    // A medição de outro gabarito não entra e não conta como excluída: o motivo da exclusão é outro.
    await userEvent.click(within(block).getByText('Medições do gráfico em tabela (2)'));
    const table = within(block).getByRole('region', { name: 'Medições do gráfico de evolução' });
    const rows = within(table).getAllByRole('row').slice(1);
    expect(rows).toHaveLength(2);
    expect(rows[0]).toHaveTextContent('gen-anterior');
    expect(rows[0]).toHaveTextContent('0,500');
    expect(rows[1]).toHaveTextContent('0,667');
    expect(table).toHaveTextContent('não tem causa atribuída');
    await expectNoA11yViolations(container);
  });

  it('com uma medição só, ou com outras de outro gabarito, diz que a evolução pede duas', async () => {
    const { client } = clientFor({ runs: [RUN, OLDER] });
    renderSection(client);

    expect(await screen.findByRole('heading', { name: 'Evolução entre medições' })).toBeInTheDocument();
    expect(
      screen.getByText(/Só há uma medição deste gabarito com este limite e este filtro de stack/)
    ).toBeInTheDocument();
    expect(screen.queryByRole('figure')).not.toBeInTheDocument();
  });

  it('avisa quantas medições do mesmo gabarito ficaram fora por outro limite ou filtro de stack', async () => {
    const otherLimit: Run = {
      ...RUN,
      id: 'sev-20261207T120000000Z-000000cc',
      measuredAt: '2026-12-07T12:00:00.000Z',
      limit: RUN.limit + 5
    };
    const sameScope: Run = { ...RUN, id: 'sev-20261206T120000000Z-000000dd', measuredAt: '2026-12-06T12:00:00.000Z' };
    const { client } = clientFor({ runs: [RUN, otherLimit, sameScope] });
    renderSection(client);

    const heading = await screen.findByRole('heading', { name: 'Evolução entre medições' });
    expect(heading.parentElement).toHaveTextContent(
      '1 medição do mesmo gabarito ficou fora do gráfico por ter outro limite de trechos ou outro filtro de stack.'
    );
  });

  it('a recusa do motor ao medir aparece com o motivo, e nada é mostrado como número', async () => {
    const { client } = clientFor({ failOn: 'search.evals.run' });
    renderSection(client);

    await userEvent.click(await screen.findByRole('button', { name: 'Medir agora' }));

    expect(
      await screen.findByText('O projeto ainda não tem índice: atualize o índice antes de medir.')
    ).toBeInTheDocument();
    expect(screen.queryByRole('list', { name: 'Qualidade da busca nesta medição' })).not.toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Medir agora' })).toHaveFocus();
  });

  it('apagar as medições pede confirmação e deixa o gabarito como está', async () => {
    const { client, calls } = clientFor({ runs: [RUN, OLDER] });
    renderSection(client);

    await userEvent.click(await screen.findByRole('button', { name: 'Apagar medições' }));
    expect(screen.getByText(/2 medições guardadas saem deste computador e não há como desfazer/)).toBeInTheDocument();
    expect(methods(calls)).not.toContain('search.evals.clear');
    const dialog = screen.getByRole('group', { name: 'Apagar medições' });
    await userEvent.click(within(dialog).getByRole('button', { name: 'Apagar medições' }));

    expect(await screen.findByText('2 medições apagadas.')).toBeInTheDocument();
    expect(screen.getByRole('heading', { name: 'O que fica guardado da medição' })).toHaveFocus();
    expect(await screen.findByText('Este projeto ainda não foi medido neste computador.')).toBeInTheDocument();
    expect(screen.getByLabelText('Gabarito do projeto')).toHaveTextContent('.spock/search-evals.json');
    expect(screen.getByRole('button', { name: 'Medir agora' })).toBeEnabled();
  });

  it('falha ao ler o gabarito aparece como erro, com nova tentativa', async () => {
    const { client } = clientFor({ failOn: 'search.evals.dataset' });
    renderSection(client);

    expect(
      await screen.findByText('O projeto ainda não tem índice: atualize o índice antes de medir.')
    ).toBeInTheDocument();
    expect(screen.getByRole('button', { name: /Tentar de novo/ })).toBeInTheDocument();
  });
});
