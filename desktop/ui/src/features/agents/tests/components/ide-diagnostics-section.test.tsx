import { render, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, expect, it } from 'vitest';

import type { EngineClient } from '@/shared/api';
import { AppProviders } from '@/shared/components';
import { diagnosticsFixture } from '@/test/ide-diagnostics-fixture';
import { expectNoA11yViolations } from '@/test/a11y';

import { createAgentApi } from '../../service/agent-api';
import { IdeDiagnosticsSection } from '../../components/ide-diagnostics-section';

const loja = { projectId: 'p-1', displayName: 'Loja', displayPath: '~\\Loja' };

/** Cada leitura devolve a próxima resposta da fila (a última se repete); uma `Error` na fila vira falha do motor. */
function fakeEngine(...responses: unknown[]) {
  const calls: { method: string; params: unknown }[] = [];
  const client: EngineClient = {
    async request(method, params, schema) {
      calls.push({ method, params });
      const next = responses.length > 1 ? responses.shift() : responses[0];
      if (next instanceof Error) throw next;
      return schema.parse({ diagnostics: next });
    },
    async onEvent() {
      return () => undefined;
    }
  };
  return { client, calls };
}

function renderSection(client: EngineClient, project: typeof loja | null = loja) {
  return render(
    <AppProviders>
      <IdeDiagnosticsSection api={createAgentApi(client)} project={project} />
    </AppProviders>
  );
}

async function card(name: string) {
  const list = await screen.findByRole('list', { name: 'Diagnóstico por ferramenta' });
  const item = within(list)
    .getAllByRole('listitem')
    .find((li) => within(li).queryByRole('heading', { name })) as HTMLElement | undefined;
  if (!item) throw new Error(`Sem cartão para ${name}`);
  return within(item);
}

describe('Diagnóstico por IDE', () => {
  it('diz "imposta" para a ferramenta com o hook de fim de turno gravado e "apenas sugerida" onde não há hook', async () => {
    renderSection(fakeEngine(diagnosticsFixture()).client);

    const claude = await card('Claude Code');
    expect(claude.getByText('Revisão ao encerrar')).toBeInTheDocument();
    expect(claude.getByText(/^Imposta: o Spock reabre o agente uma vez/)).toBeInTheDocument();
    for (const name of ['Cursor', 'Codex CLI']) {
      const other = await card(name);
      expect(other.getByText(/^Apenas sugerida: só o texto de instruções pede a revisão/)).toBeInTheDocument();
      expect(other.queryByText(/^Imposta/)).not.toBeInTheDocument();
    }
  });

  it('não mostra a linha da revisão ao encerrar quando o motor é anterior a ela', async () => {
    const value = diagnosticsFixture() as { ides: Record<string, unknown>[] };
    renderSection(fakeEngine({ ...value, ides: value.ides.map(({ endOfTurn: _omitted, ...ide }) => ide) }).client);

    const claude = await card('Claude Code');
    expect(claude.queryByText('Revisão ao encerrar')).not.toBeInTheDocument();
  });

  it('mostra as três ferramentas, na ordem do motor, e pede o diagnóstico do projeto aberto', async () => {
    const engine = fakeEngine(diagnosticsFixture());
    renderSection(engine.client);

    const section = await screen.findByRole('region', { name: 'Diagnóstico por IDE' });
    const names = await within(section).findAllByRole('heading', { level: 3 });
    expect(names.map((heading) => heading.textContent)).toEqual(['Claude Code', 'Cursor', 'Codex CLI']);
    expect(engine.calls).toEqual([{ method: 'ide.diagnostics', params: { projectId: 'p-1' } }]);
    expect(within(section).getByText('ctx-9', { selector: 'strong' })).toBeInTheDocument();
    expect(within(section).getByText(/Lido 06\/10\/2026/)).toBeInTheDocument();
  });

  it('separa a ferramenta com o contexto atual da desatualizada, dizendo qual é a versão certa', async () => {
    renderSection(fakeEngine(diagnosticsFixture()).client);

    const claude = await card('Claude Code');
    expect(claude.getByText('Configurada')).toBeInTheDocument();
    expect(claude.getByText('Contexto atual')).toBeInTheDocument();
    expect(claude.getByText('ctx-9 (a versão atual)')).toBeInTheDocument();
    expect(claude.getByText(/05\/10\/2026 às .*: consultou a ferramenta spock_project_briefing/)).toBeInTheDocument();
    expect(claude.getByText('Nenhuma divergência.')).toBeInTheDocument();

    const cursor = await card('Cursor');
    // O rótulo aparece na etiqueta e de novo como divergência.
    expect(cursor.getAllByText('Contexto desatualizado')).toHaveLength(2);
    expect(cursor.getByText('ctx-7 (desatualizada; a atual é ctx-9)')).toBeInTheDocument();
    expect(cursor.getByText(/04\/10\/2026 às .*: enviou um pedido/)).toBeInTheDocument();
  });

  it('uma ferramenta nunca vista não inventa atividade nem versão', async () => {
    renderSection(fakeEngine(diagnosticsFixture()).client);

    const codex = await card('Codex CLI');
    expect(codex.getAllByText('Não configurada')).toHaveLength(2);
    expect(codex.getByText('Nunca vista')).toBeInTheDocument();
    expect(codex.getByText('Nunca consultou o Spock neste projeto')).toBeInTheDocument();
    expect(codex.getByText('Nenhuma recebida')).toBeInTheDocument();
    expect(codex.getByText('Nenhuma recusa')).toBeInTheDocument();
    expect(codex.queryByText(/Contexto/)).not.toBeInTheDocument();
  });

  it('conta as recusas, mostra a última e o motivo mais frequente em palavras de gente', async () => {
    renderSection(fakeEngine(diagnosticsFixture()).client);

    const cursor = await card('Cursor');
    expect(
      cursor.getByText(/3 recusas \(a última 04\/10\/2026 às .*, motivo: Bloqueado pela política do projeto\)/)
    ).toBeInTheDocument();
    expect(cursor.getByText(/mais frequente: Projeto não ligado a esta ferramenta/)).toBeInTheDocument();
    const byCode = cursor.getByRole('list', { name: 'Recusas por motivo' });
    expect(
      within(byCode)
        .getAllByRole('listitem')
        .map((item) => item.textContent)
    ).toEqual(['Projeto não ligado a esta ferramenta: 2', 'Bloqueado pela política do projeto: 1']);
    expect(cursor.queryByText(/PROJECT_NOT_BOUND|POLICY_DENIED/)).not.toBeInTheDocument();
  });

  it('mostra cada divergência com o rótulo e a mensagem do motor, e um código novo aparece como veio', async () => {
    const base = diagnosticsFixture();
    const ides = structuredClone(base.ides);
    ides[0]!.divergences = [{ code: 'novo-codigo', message: 'Algo que esta versão da tela não conhece.' }];
    ides[0]!.denials = {
      total: 1,
      lastAt: '2026-10-05T13:00:00Z',
      lastCode: 'CODIGO_NOVO',
      byCode: [{ code: 'CODIGO_NOVO', count: 1 }]
    };
    renderSection(fakeEngine({ ...base, ides }).client);

    const cursor = await card('Cursor');
    const list = cursor.getByRole('list', { name: 'Divergências de Cursor' });
    expect(
      within(list)
        .getAllByRole('listitem')
        .map((item) => item.textContent)
    ).toEqual([
      'Contexto desatualizado: Recebeu a versão ctx-7; a atual é ctx-9.',
      'Recusas recentes: 3 acessos foram recusados.'
    ]);

    const claude = await card('Claude Code');
    expect(claude.getByText('novo-codigo')).toBeInTheDocument();
    expect(claude.getByText(/Algo que esta versão da tela não conhece/)).toBeInTheDocument();
    expect(claude.getByText(/1 recusa \(.*motivo: CODIGO_NOVO\); mais frequente: CODIGO_NOVO/)).toBeInTheDocument();
  });

  it('mostra as limitações, avisa que o nome da ferramenta é declarado e conta o que não é nenhuma das três', async () => {
    renderSection(fakeEngine(diagnosticsFixture({ other: { activity: 1, denials: 2 } })).client);

    const limits = await screen.findByRole('list', { name: 'O que este diagnóstico não enxerga' });
    expect(within(limits).getAllByRole('listitem')).toHaveLength(2);
    expect(within(limits).getByText(/O registro guarda os últimos 30 dias/)).toBeInTheDocument();
    expect(screen.getByText(/O nome da ferramenta é o que ela mesma declara/)).toBeInTheDocument();
    expect(screen.getByText(/1 consulta e 2 recusas/)).toBeInTheDocument();
  });

  it('sem versão do contexto no projeto nem limitações, não inventa texto', async () => {
    renderSection(fakeEngine(diagnosticsFixture({ contextVersion: null, limitations: [] })).client);

    expect(await screen.findByText('ainda não calculada')).toBeInTheDocument();
    expect(screen.queryByRole('list', { name: 'O que este diagnóstico não enxerga' })).not.toBeInTheDocument();
    expect(screen.queryByText(/Outros nomes de ferramenta/)).not.toBeInTheDocument();
  });

  it('"Ler de novo" refaz a chamada e atualiza a tela', async () => {
    const changed = diagnosticsFixture({ contextVersion: 'ctx-10' });
    const engine = fakeEngine(diagnosticsFixture(), changed);
    renderSection(engine.client);

    expect(await screen.findByText('ctx-9', { selector: 'strong' })).toBeInTheDocument();
    await userEvent.click(screen.getByRole('button', { name: 'Ler de novo' }));

    expect(await screen.findByText('ctx-10', { selector: 'strong' })).toBeInTheDocument();
    expect(engine.calls.map((call) => call.method)).toEqual(['ide.diagnostics', 'ide.diagnostics']);
  });

  it('enquanto lê de novo, deixa a leitura anterior na tela', async () => {
    let release: () => void = () => undefined;
    let first = true;
    const client: EngineClient = {
      async request(_method, _params, schema) {
        if (!first) await new Promise<void>((resolve) => (release = resolve));
        first = false;
        return schema.parse({ diagnostics: diagnosticsFixture() });
      },
      async onEvent() {
        return () => undefined;
      }
    };
    renderSection(client);

    await screen.findByRole('heading', { name: 'Cursor' });
    await userEvent.click(screen.getByRole('button', { name: 'Ler de novo' }));
    expect(screen.getByRole('heading', { name: 'Cursor' })).toBeInTheDocument();
    expect(screen.queryByText('Lendo o diagnóstico…')).not.toBeInTheDocument();
    release();
    await waitFor(() => expect(screen.getByRole('heading', { name: 'Cursor' })).toBeInTheDocument());
  });

  it('quando o motor falha, diz que não leu e deixa tentar de novo', async () => {
    const engine = fakeEngine(new Error('falha'), diagnosticsFixture());
    renderSection(engine.client);

    expect(await screen.findByText('Não foi possível ler o diagnóstico das ferramentas.')).toBeInTheDocument();
    await userEvent.click(screen.getByRole('button', { name: 'Tentar de novo' }));

    expect(await screen.findByRole('heading', { name: 'Claude Code' })).toBeInTheDocument();
    expect(engine.calls).toHaveLength(2);
  });

  it('sem projeto aberto, pede para abrir um e não chama o motor', async () => {
    const engine = fakeEngine(diagnosticsFixture());
    renderSection(engine.client, null);

    const section = screen.getByRole('region', { name: 'Diagnóstico por IDE' });
    expect(within(section).getByText('Abra um projeto para ver o diagnóstico')).toBeInTheDocument();
    expect(within(section).queryByRole('button', { name: 'Ler de novo' })).not.toBeInTheDocument();
    expect(engine.calls).toEqual([]);
  });

  it('não tem violações de acessibilidade', async () => {
    const { container } = renderSection(fakeEngine(diagnosticsFixture({ other: { activity: 1, denials: 1 } })).client);

    await screen.findByRole('heading', { name: 'Cursor' });
    await expectNoA11yViolations(container);
  });
});
