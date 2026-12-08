import evalsMissingFixture from '@contracts/fixtures/engineering/search-evals-dataset-missing.json';
import executionFixture from '@contracts/fixtures/engineering/search-execution.json';
import withheldFixture from '@contracts/fixtures/engineering/search-execution-withheld.json';
import listFixture from '@contracts/fixtures/engineering/search-executions-list.json';
import summaryFixture from '@contracts/fixtures/engineering/search-executions-summary.json';
import { render, screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, expect, it } from 'vitest';

import { type EngineClient } from '@/shared/api';
import { AppProviders } from '@/shared/components';
import { expectNoA11yViolations } from '@/test/a11y';

import { SearchIntelligenceSection } from './components/search/search-intelligence-section';

const PROJECT = 'p-000000000001';
const DELIVERED = 'srch-20261207T120000000Z-00000003';
const WITHHELD = 'srch-20261207T120000000Z-00000001';

const EMPTY_SUMMARY = {
  executions: 0,
  retention: 300,
  since: null,
  until: null,
  outcomes: { delivered: 0, empty: 0, withheld: 0, notIndexed: 0, failed: 0 },
  origins: [],
  noResult: { executions: 0, searched: 0 },
  durationMs: null,
  chunks: { retrieved: 0, delivered: 0, withheld: 0 },
  days: []
};

interface Fake {
  executions?: unknown[];
  summary?: unknown;
  details?: Record<string, unknown>;
  failOn?: string;
}

/** Um motor de mentira só no transporte: as respostas são os registros que o motor de verdade gravou nos testes de contrato. */
function clientFor({
  executions = listFixture.executions,
  summary = summaryFixture.summary,
  details,
  failOn
}: Fake = {}) {
  const calls: { method: string; params: Record<string, unknown> }[] = [];
  const state = { executions, summary, keepQueryText: true };
  const byId: Record<string, unknown> = details ?? {
    [DELIVERED]: executionFixture.execution,
    [WITHHELD]: withheldFixture.execution
  };
  const client: EngineClient = {
    async request(method, params, schema) {
      calls.push({ method, params });
      if (method === failOn) throw new Error('o motor recusou');
      switch (method) {
        case 'search.executions.summary':
          return schema.parse({ summary: state.summary });
        case 'search.executions.list':
          return schema.parse({ executions: state.executions });
        case 'search.executions.get':
          return schema.parse({ execution: byId[params.executionId as string] });
        case 'search.preferences.get':
          return schema.parse({ keepQueryText: state.keepQueryText });
        case 'search.preferences.set':
          state.keepQueryText = params.keepQueryText as boolean;
          return schema.parse({ keepQueryText: state.keepQueryText });
        case 'search.executions.clear': {
          const removed = state.executions.length;
          state.executions = [];
          state.summary = EMPTY_SUMMARY;
          return schema.parse({ removed });
        }
        // O bloco de qualidade tem os testes dele em search-evals.test.tsx: aqui o projeto não tem gabarito.
        case 'search.evals.dataset':
          return schema.parse(evalsMissingFixture);
        case 'search.evals.runs.list':
          return schema.parse({ runs: [], retention: 20 });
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
      <SearchIntelligenceSection client={client} projectId={PROJECT} />
    </AppProviders>
  );

const methods = (calls: { method: string }[]) => calls.map((call) => call.method);

describe('Conhecimento · Busca', () => {
  it('mostra os números com denominador, os desfechos e as buscas guardadas, e passa no axe', async () => {
    const { client, calls } = clientFor();
    const { container } = renderSection(client);

    const metrics = await screen.findByRole('list', { name: 'Resumo das buscas guardadas' });
    expect(within(metrics).getByText('Buscas guardadas').parentElement).toHaveTextContent('4');
    expect(within(metrics).getByText('Sem resultado').parentElement).toHaveTextContent('2 de 3 (67%)');
    expect(within(metrics).getByText('Sem resultado').parentElement).toHaveTextContent(
      '1 em que nada casou, 1 em que tudo foi retido'
    );
    expect(within(metrics).getByText('Tempo de execução (mediana)').parentElement).toHaveTextContent('3 ms');
    expect(within(metrics).getByText('Tempo de execução (mediana)').parentElement).toHaveTextContent(
      'Medido em 3 das buscas guardadas'
    );
    expect(within(metrics).getByText('Trechos entregues').parentElement).toHaveTextContent('1 de 2');

    const byDay = within(screen.getByRole('region', { name: 'Buscas por dia' })).getByRole('table');
    expect(within(byDay).getByRole('rowheader', { name: '07/12/2026' })).toBeInTheDocument();

    const stored = within(screen.getByRole('region', { name: 'Buscas guardadas' })).getByRole('table');
    const rows = within(stored).getAllByRole('row').slice(1);
    expect(rows).toHaveLength(4);
    expect(rows[0]).toHaveTextContent('Aplicativo · busca por conteúdo');
    expect(rows[0]).toHaveTextContent('romaneio de despacho');
    expect(rows[0]).toHaveTextContent('Tudo retido');
    expect(rows[0]).toHaveTextContent('0 de 1');
    expect(rows[1]).toHaveTextContent('Nada casou');
    expect(rows[3]).toHaveTextContent('Sem índice');

    expect(calls).toEqual(
      expect.arrayContaining([
        { method: 'search.executions.summary', params: { projectId: PROJECT, utcOffsetMinutes: expect.any(Number) } },
        { method: 'search.executions.list', params: { projectId: PROJECT, limit: 100 } },
        { method: 'search.preferences.get', params: { projectId: PROJECT } }
      ])
    );
    await expectNoA11yViolations(container);
  });

  it('a lista diz quando mostra só as mais recentes do que está guardado', async () => {
    const { client } = clientFor({ summary: { ...summaryFixture.summary, executions: 250 } });
    renderSection(client);

    const stored = await screen.findByRole('region', { name: 'Buscas guardadas' });
    expect(stored).toHaveTextContent('As 4 mais recentes das 250 guardadas');
  });

  it('inspecionar uma busca mostra o pedido, o caminho dos candidatos e a nota sem transformar nenhum valor', async () => {
    const user = userEvent.setup();
    const { client, calls } = clientFor();
    const { container } = renderSection(client);

    const stored = await screen.findByRole('region', { name: 'Buscas guardadas' });
    const inspect = within(stored).getAllByRole('button', { name: /^Inspecionar a busca de/ });
    await user.click(inspect[2]!);

    const detail = await screen.findByRole('region', { name: 'Inspeção da busca' });
    expect(await within(detail).findByText('O pedido')).toBeInTheDocument();
    expect(within(detail).getByRole('heading', { name: 'Inspeção da busca' })).toHaveFocus();
    expect(inspect[2]).toHaveAttribute('aria-pressed', 'true');
    expect(calls).toContainEqual({
      method: 'search.executions.get',
      params: { projectId: PROJECT, executionId: DELIVERED }
    });

    expect(detail).toHaveTextContent('20 caracteres, 2 termos depois de normalizar');
    expect(detail).toHaveTextContent('idx-000000000001');
    expect(detail).toHaveTextContent('0be68c4530ced38d');
    expect(detail).toHaveTextContent('Não há embeddings nem busca vetorial');
    for (const term of ['Busca lexical', 'BM25', 'RRF']) {
      expect(within(detail).getByRole('button', { name: term })).toBeInTheDocument();
    }
    expect(within(detail).getByText('Termos que foram ao canal lexical').nextElementSibling).toHaveTextContent(
      'romaneio, despacho'
    );

    const funnel = within(detail).getByRole('rowheader', { name: 'Canal lexical (BM25)' }).closest('table')!;
    expect(within(funnel).getByRole('row', { name: /^Canal lexical \(BM25\) 1 teto de 50 por canal$/ })).toBeVisible();
    expect(within(funnel).getByRole('row', { name: /^Devolvidos pela rodada 1/ })).toBeVisible();

    const results = within(within(detail).getByRole('region', { name: 'Resultados da busca' })).getByRole('table');
    const first = within(results).getAllByRole('row')[1]!;
    expect(first).toHaveTextContent('src/Loja/Pedidos/Fechamento.cs:5');
    expect(first).toHaveTextContent('Arquivo do projeto');
    expect(first).toHaveTextContent('Entregue');
    expect(first).toHaveTextContent('0,016593');
    expect(first).toHaveTextContent('Lexical');
    expect(first).not.toHaveTextContent('%');
    expect(detail).toHaveTextContent('Não é percentual, probabilidade nem similaridade');

    await user.click(within(detail).getByText('Composição da nota do 1º resultado'));
    expect(detail).toHaveTextContent('posição 1, BM25 bruto -14,4755, parcela de RRF 0,016393');
    // O mesmo nome está no caminho dos candidatos: aqui vale o da composição da nota.
    expect(within(detail).getByText('Canal de símbolos', { selector: 'dt' }).nextElementSibling).toHaveTextContent(
      'não achou este trecho'
    );
    expect(detail).toHaveTextContent('2 de 2 termos da consulta no trecho, soma 0,000200');
    expect(detail).toHaveTextContent('teste × 1, comentário × 1');

    await expectNoA11yViolations(container);

    await user.click(within(detail).getByRole('button', { name: 'Fechar inspeção' }));
    expect(screen.queryByRole('region', { name: 'Inspeção da busca' })).not.toBeInTheDocument();
  });

  it('no caminho dos candidatos, quem saiu aparece como contagem, sem sinal de menos', async () => {
    const user = userEvent.setup();
    // Contagens de uma busca feita pelo aplicativo com o motor real: 27 + 0 - 0 - 1 = 10 + 16.
    const round = {
      ...executionFixture.execution.trace.rounds[0]!,
      candidates: { lexical: 27, symbol: 0, fused: 27, injected: 0 },
      dropped: { technology: 0, perFile: 1, beyondLimit: 16 },
      returned: 10
    };
    const execution = {
      ...executionFixture.execution,
      trace: { ...executionFixture.execution.trace, rounds: [round] }
    };
    const { client } = clientFor({ details: { [DELIVERED]: execution } });
    renderSection(client);

    const stored = await screen.findByRole('region', { name: 'Buscas guardadas' });
    await user.click(within(stored).getAllByRole('button', { name: /^Inspecionar a busca de/ })[2]!);

    const detail = await screen.findByRole('region', { name: 'Inspeção da busca' });
    const funnel = (await within(detail).findByRole('rowheader', { name: 'Canal lexical (BM25)' })).closest('table')!;
    expect(
      within(funnel).getByRole('row', { name: /^Eliminados pelo teto por arquivo 1 no máximo 2 trechos/ })
    ).toBeVisible();
    expect(within(funnel).getByRole('row', { name: /^Fora do limite 16 candidatos válidos/ })).toBeVisible();
    expect(funnel).not.toHaveTextContent('-1');
  });

  it('a inspeção desenha o funil, os canais, a composição e a curva, cada um com os mesmos números em tabela', async () => {
    const user = userEvent.setup();
    const rrf = (rank: number) => 1 / (60 + rank);
    const six = (value: number) => Math.round(value * 1e6) / 1e6;
    const base = executionFixture.execution.trace.results[0]!;
    const basePass = base.passes[0]!;
    // Três resultados com as fórmulas do índice: os dois canais, só símbolos com peso de teste, e um puxado pelo mapa.
    const both = six(rrf(1) + rrf(2) + 0.0002);
    const symbolOnly = six((rrf(1) + 0.0001) * 0.5);
    const results = [
      {
        ...base,
        position: 1,
        score: both,
        passes: [
          {
            ...basePass,
            score: both,
            lexical: { rank: 1, bm25: -14.475468, rrf: rrf(1) },
            symbol: { rank: 2, tier: 'exact', rrf: rrf(2) }
          }
        ]
      },
      {
        ...base,
        position: 2,
        score: symbolOnly,
        passes: [
          {
            ...basePass,
            rank: 2,
            score: symbolOnly,
            lexical: null,
            symbol: { rank: 1, tier: 'exact', rrf: rrf(1) },
            coverage: { matched: 1, total: 2, bonus: 0.0001 },
            weights: { test: 0.5, comment: 1 }
          }
        ]
      },
      {
        ...base,
        position: 3,
        score: 0.008,
        passes: [
          {
            ...basePass,
            rank: 3,
            score: 0.008,
            lexical: null,
            symbol: null,
            coverage: null,
            weights: null,
            relation: { injectedBy: 'src/Loja/Pedidos/Fechamento.cs' }
          }
        ]
      }
    ];
    const round = {
      ...executionFixture.execution.trace.rounds[0]!,
      candidates: { lexical: 4, symbol: 2, fused: 5, injected: 1 },
      dropped: { technology: 0, perFile: 1, beyondLimit: 2 },
      returned: 3
    };
    const execution = {
      ...executionFixture.execution,
      limit: 3,
      trace: {
        ...executionFixture.execution.trace,
        rounds: [round],
        results,
        candidateScores: [both, symbolOnly, 0.0081, 0.008, 0.0075, 0.007]
      }
    };
    const { client } = clientFor({ details: { [DELIVERED]: execution } });
    const { container } = renderSection(client);

    const stored = await screen.findByRole('region', { name: 'Buscas guardadas' });
    await user.click(within(stored).getAllByRole('button', { name: /^Inspecionar a busca de/ })[2]!);
    const detail = await screen.findByRole('region', { name: 'Inspeção da busca' });

    // O funil é uma figura só para o leitor de tela: o resumo vai no rótulo e as contagens ficam na tabela logo abaixo.
    const funnel = await within(detail).findByRole('img', { name: /^Funil da recuperação nesta rodada/ });
    expect(funnel).toHaveAccessibleName(expect.stringContaining('com os incluídos pelo mapa: 6'));
    expect(funnel).toHaveAccessibleName(expect.stringContaining('depois do teto por arquivo: 5'));
    expect(funnel).toHaveAccessibleName(expect.stringContaining('devolvidos, dentro do limite: 3'));
    expect(funnel).toHaveAccessibleName(expect.stringContaining('tabela abaixo'));
    expect(funnel.nextElementSibling).toContainElement(
      within(detail).getByRole('rowheader', { name: 'Canal lexical (BM25)' })
    );

    const channels = within(detail).getByRole('rowheader', { name: 'Lexical e símbolos' }).closest('table')!;
    expect(within(channels).getByRole('row', { name: 'Lexical 0' })).toBeInTheDocument();
    expect(within(channels).getByRole('row', { name: 'Símbolos 1' })).toBeInTheDocument();
    expect(within(channels).getByRole('row', { name: 'Lexical e símbolos 1' })).toBeInTheDocument();
    expect(within(channels).getByRole('row', { name: 'Mapa estrutural 1' })).toBeInTheDocument();

    const composition = within(detail).getByRole('figure', { name: /^Composição da nota de 3 resultados/ });
    expect(composition).toHaveAccessibleName(expect.stringContaining('tabela abaixo'));
    const parts = within(within(detail).getByRole('region', { name: 'Parcelas da nota por resultado' })).getByRole(
      'table'
    );
    expect(
      within(parts)
        .getAllByRole('columnheader')
        .map((header) => header.textContent)
    ).toEqual([
      'Posição',
      'Canal lexical',
      'Canal de símbolos',
      'Desempate por cobertura',
      'Mapa estrutural',
      'Nota final'
    ]);
    // 1º: os dois canais e o desempate. 2º: o peso de teste já multiplicou cada parcela. 3º: a nota inteira é do mapa.
    expect(within(parts).getByRole('row', { name: '1 0,016393 0,016129 0,000200 0,000000 0,032722' })).toBeVisible();
    expect(within(parts).getByRole('row', { name: '2 0,000000 0,008197 0,000050 0,000000 0,008247' })).toBeVisible();
    expect(within(parts).getByRole('row', { name: '3 0,000000 0,000000 0,000000 0,008000 0,008000' })).toBeVisible();
    expect(parts).not.toHaveTextContent('%');

    const curve = within(detail).getByRole('figure', { name: /^Curva de notas de 6 candidatos/ });
    expect(curve).toHaveAccessibleName(
      expect.stringContaining('O limite fechou na 4ª posição: 3 devolvidos, 1 fora pelo teto por arquivo')
    );
    expect(detail).toHaveTextContent('Da 5ª em diante, ficaram fora do limite');
    await user.click(within(detail).getByText('Notas dos 6 candidatos em tabela'));
    const scores = within(within(detail).getByRole('region', { name: 'Notas dos candidatos' })).getByRole('table');
    expect(within(scores).getByRole('row', { name: '1 0,032722 Examinado' })).toBeInTheDocument();
    expect(within(scores).getByRole('row', { name: '4 0,008000 Examinado' })).toBeInTheDocument();
    expect(within(scores).getByRole('row', { name: '5 0,007500 Fora do limite' })).toBeInTheDocument();

    await expectNoA11yViolations(container);
  });

  it('com um candidato só, diz que não há curva, e a composição do registro do motor fecha com a nota', async () => {
    const user = userEvent.setup();
    const { client } = clientFor();
    renderSection(client);

    const stored = await screen.findByRole('region', { name: 'Buscas guardadas' });
    await user.click(within(stored).getAllByRole('button', { name: /^Inspecionar a busca de/ })[2]!);
    const detail = await screen.findByRole('region', { name: 'Inspeção da busca' });

    expect(await within(detail).findByText(/Um candidato só chegou à seleção, com nota 0,016593/)).toBeInTheDocument();
    expect(within(detail).queryByRole('figure', { name: /^Curva de notas/ })).not.toBeInTheDocument();
    const parts = within(within(detail).getByRole('region', { name: 'Parcelas da nota por resultado' })).getByRole(
      'table'
    );
    expect(within(parts).getByRole('row', { name: '1 0,016393 0,000200 0,016593' })).toBeVisible();
  });

  it('resultado cujas parcelas não somam a nota fica fora do desenho, e a tela diz qual', async () => {
    const user = userEvent.setup();
    const base = executionFixture.execution.trace.results[0]!;
    const execution = {
      ...executionFixture.execution,
      trace: { ...executionFixture.execution.trace, results: [{ ...base, score: 0.5 }] }
    };
    const { client } = clientFor({ details: { [DELIVERED]: execution } });
    renderSection(client);

    const stored = await screen.findByRole('region', { name: 'Buscas guardadas' });
    await user.click(within(stored).getAllByRole('button', { name: /^Inspecionar a busca de/ })[2]!);
    const detail = await screen.findByRole('region', { name: 'Inspeção da busca' });

    expect(await within(detail).findByText(/Fora do desenho: 1º\./)).toHaveTextContent('não somam a nota final');
    expect(within(detail).queryByRole('figure', { name: /^Composição da nota/ })).not.toBeInTheDocument();
  });

  it('o resumo desenha as buscas e o tempo por dia acima da tabela, e com um dia só diz por que não desenha', async () => {
    const days = [
      { day: '2026-12-05', executions: 3, noResult: 1, failed: 0, durationMs: { median: 4, p95: 9.5, samples: 3 } },
      { day: '2026-12-07', executions: 4, noResult: 2, failed: 0, durationMs: { median: 3, p95: 3, samples: 3 } }
    ];
    const { client } = clientFor({ summary: { ...summaryFixture.summary, days } });
    const { container, unmount } = renderSection(client);

    const volume = await screen.findByRole('figure', { name: /^Buscas por dia, de 05\/12\/2026 a 07\/12\/2026/ });
    expect(volume).toHaveAccessibleName(expect.stringContaining('7 buscas, 3 sem resultado'));
    expect(volume).toHaveAccessibleName(expect.stringContaining('tabela "Por dia", abaixo'));
    const duration = screen.getByRole('figure', { name: /^Tempo de execução por dia/ });
    expect(duration).toHaveAccessibleName(expect.stringContaining('a mediana do dia foi de 3 ms a 4 ms'));
    // A tabela continua na tela, depois dos gráficos, só com os dias que têm registro.
    const table = screen.getByRole('region', { name: 'Buscas por dia' });
    expect(volume.compareDocumentPosition(table) & Node.DOCUMENT_POSITION_FOLLOWING).toBeTruthy();
    expect(within(table).getAllByRole('row')).toHaveLength(3);
    await expectNoA11yViolations(container);
    unmount();

    renderSection(clientFor().client);
    expect(await screen.findByText(/As buscas guardadas são de um dia só/)).toBeInTheDocument();
    expect(screen.queryByRole('figure')).not.toBeInTheDocument();
  });

  it('trecho retido aparece como retido, sem caminho, no resultado e na composição da nota', async () => {
    const user = userEvent.setup();
    const { client } = clientFor();
    renderSection(client);

    const stored = await screen.findByRole('region', { name: 'Buscas guardadas' });
    await user.click(within(stored).getAllByRole('button', { name: /^Inspecionar a busca de/ })[0]!);

    const detail = await screen.findByRole('region', { name: 'Inspeção da busca' });
    const results = within(await within(detail).findByRole('region', { name: 'Resultados da busca' })).getByRole(
      'table'
    );
    const first = within(results).getAllByRole('row')[1]!;
    expect(first).toHaveTextContent('Caminho não guardado');
    expect(first).toHaveTextContent('Retido');
    expect(first).not.toHaveTextContent('Fechamento.cs');
    expect(detail).toHaveTextContent('Retidos na conferência1');

    await user.click(within(detail).getByText('Composição da nota do 1º resultado'));
    expect(detail).toHaveTextContent('Retido: caminho não guardado');
  });

  it('busca gravada sem o texto e sem rastro diz o que falta, em vez de mostrar campo vazio', async () => {
    const user = userEvent.setup();
    const id = 'srch-20261207T120000000Z-00000009';
    // A linha da lista é a busca sem índice que o motor gravou; só o texto sai, como sairia com a guarda desligada.
    const row = { ...listFixture.executions[3]!, id, query: null };
    const bare = { ...row, results: [], trace: null };
    const { client } = clientFor({ executions: [row], details: { [id]: bare } });
    renderSection(client);

    const stored = await screen.findByRole('region', { name: 'Buscas guardadas' });
    expect(stored).toHaveTextContent('Texto não guardado (20 caracteres)');
    await user.click(within(stored).getByRole('button', { name: /Texto não guardado \(20 caracteres\)$/ }));

    const detail = await screen.findByRole('region', { name: 'Inspeção da busca' });
    expect(await within(detail).findByText(/a guarda estava desligada neste projeto/)).toBeInTheDocument();
    expect(detail).toHaveTextContent('Sem rastro');
    expect(detail).toHaveTextContent('O projeto não tinha índice, então nenhuma busca rodou.');
    expect(detail).toHaveTextContent('O índice não devolveu nenhum trecho para esta busca.');
    expect(within(detail).queryByText('Nota final')).not.toBeInTheDocument();
  });

  it('desligar a guarda do texto grava a preferência do projeto e diz o que muda', async () => {
    const user = userEvent.setup();
    const { client, calls } = clientFor();
    renderSection(client);

    const keep = await screen.findByRole('checkbox', { name: /Guardar o texto das consultas/ });
    expect(keep).toBeChecked();
    await user.click(keep);

    expect(await screen.findByText('As próximas buscas não guardam o texto da consulta.')).toBeInTheDocument();
    expect(calls).toContainEqual({
      method: 'search.preferences.set',
      params: { projectId: PROJECT, keepQueryText: false }
    });
    expect(await screen.findByRole('checkbox', { name: /Guardar o texto das consultas/ })).not.toBeChecked();
  });

  it('apagar o histórico pede confirmação, e só depois dela chama o motor', async () => {
    const user = userEvent.setup();
    const { client, calls } = clientFor();
    renderSection(client);

    await user.click(await screen.findByRole('button', { name: 'Apagar histórico de buscas' }));
    expect(screen.getByText(/4 buscas guardadas saem deste computador e não há como desfazer/)).toBeInTheDocument();
    expect(methods(calls)).not.toContain('search.executions.clear');

    await user.click(screen.getByRole('button', { name: 'Apagar histórico' }));

    expect(await screen.findByText('4 buscas apagadas.')).toBeInTheDocument();
    expect(calls).toContainEqual({ method: 'search.executions.clear', params: { projectId: PROJECT } });
    expect(await screen.findByText('Nenhuma busca guardada')).toBeInTheDocument();
    expect(screen.queryByRole('region', { name: 'Buscas guardadas' })).not.toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Apagar histórico de buscas' })).toBeDisabled();
    // O botão desligado não segura o foco: ele fica no título do bloco, e não no início da página.
    expect(screen.getByRole('heading', { level: 3, name: 'O que fica guardado' })).toHaveFocus();
  });

  it('sem buscas guardadas, diz que não há nenhuma e ainda deixa escolher o que guardar', async () => {
    const { client } = clientFor({ executions: [], summary: EMPTY_SUMMARY });
    const { container } = renderSection(client);

    expect(await screen.findByText('Nenhuma busca guardada')).toBeInTheDocument();
    expect(screen.queryByRole('list', { name: 'Resumo das buscas guardadas' })).not.toBeInTheDocument();
    expect(screen.getByRole('checkbox', { name: /Guardar o texto das consultas/ })).toBeChecked();
    expect(screen.getByText('Não há buscas guardadas para apagar.')).toBeInTheDocument();
    // Sem nenhuma busca, a explicação dos conceitos continua na tela.
    expect(screen.getByRole('heading', { level: 3, name: 'Entenda as métricas' })).toBeInTheDocument();
    await expectNoA11yViolations(container);
  });

  it('sem amostra de tempo, o cartão diz que não há amostra em vez de mostrar zero', async () => {
    const summary = {
      ...summaryFixture.summary,
      durationMs: null,
      noResult: { executions: 0, searched: 0 },
      days: [{ day: '2026-12-07', executions: 4, noResult: 0, failed: 0, durationMs: null }]
    };
    const { client } = clientFor({ summary });
    renderSection(client);

    const metrics = await screen.findByRole('list', { name: 'Resumo das buscas guardadas' });
    const time = within(metrics).getByText('Tempo de execução (mediana)').parentElement!;
    expect(time).toHaveTextContent('Sem amostra');
    expect(time).not.toHaveTextContent('0 ms');
    expect(within(metrics).getByText('Sem resultado').parentElement).toHaveTextContent('0 de 0');
    expect(within(metrics).getByText('Sem resultado').parentElement).not.toHaveTextContent('%');
    const byDay = screen.getByRole('region', { name: 'Buscas por dia' });
    expect(within(byDay).getAllByText('Sem amostra')).toHaveLength(2);
  });

  it('quando a leitura falha, diz o erro e oferece tentar de novo', async () => {
    const { client } = clientFor({ failOn: 'search.executions.summary' });
    renderSection(client);

    expect(await screen.findByText(/o motor recusou|Não foi possível ler as buscas guardadas/)).toBeInTheDocument();
    expect(screen.getByRole('button', { name: /Tentar de novo/ })).toBeInTheDocument();
  });

  it('a tabela e a inspeção se alcançam pelo teclado', async () => {
    const user = userEvent.setup();
    const { client } = clientFor();
    renderSection(client);

    const stored = await screen.findByRole('region', { name: 'Buscas guardadas' });
    const first = within(stored).getAllByRole('button', { name: /^Inspecionar a busca de/ })[0]!;
    stored.focus();
    await user.tab();
    expect(first).toHaveFocus();
    await user.keyboard('{Enter}');

    const detail = await screen.findByRole('region', { name: 'Inspeção da busca' });
    expect(within(detail).getByRole('heading', { name: 'Inspeção da busca' })).toHaveFocus();
    await user.tab();
    expect(within(detail).getByRole('button', { name: 'Fechar inspeção' })).toHaveFocus();
  });
});
