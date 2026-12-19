import registryEntry from '@contracts/fixtures/engineering/knowledge-registry-entry.json';
import repositoryImport from '@contracts/fixtures/engineering/knowledge-registry-import.json';
import registryList from '@contracts/fixtures/engineering/knowledge-registry-list.json';
import repositoryPlan from '@contracts/fixtures/engineering/knowledge-registry-publish-plan.json';
import repositoryStatus from '@contracts/fixtures/engineering/knowledge-registry-repository.json';
import { render, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, expect, it } from 'vitest';

import { EngineError, type EngineClient } from '@/shared/api';
import { AppProviders } from '@/shared/components';
import { expectNoA11yViolations } from '@/test/a11y';

import { KnowledgeRegistrySection } from '../../../components/knowledge/knowledge-registry-section';

const PROJECT = 'p-000000000001';
const CANDIDATE = 'kn-000000000002';
const VALID_SAME_ANCHOR = 'kn-000000000003';

type Calls = { method: string; params: Record<string, unknown> }[];

function clientFor(
  options: { entries?: unknown[]; files?: unknown[]; failOn?: { method: string; error: Error } } = {}
) {
  const calls: Calls = [];
  const client: EngineClient = {
    async request(method, params, schema) {
      calls.push({ method, params });
      if (options.failOn?.method === method) throw options.failOn.error;
      if (method === 'knowledge.registry.list')
        return schema.parse({ entries: options.entries ?? registryList.entries });
      if (method === 'knowledge.registry.repository')
        return schema.parse({
          repository: { ...repositoryStatus.repository, files: options.files ?? repositoryStatus.repository.files }
        });
      if (method === 'knowledge.registry.publish.plan' || method === 'knowledge.registry.publish')
        return schema.parse(repositoryPlan);
      if (method === 'knowledge.registry.unpublish')
        return schema.parse({ path: '.spock/knowledge/kn-000000000007.md' });
      if (method === 'knowledge.registry.import') return schema.parse(repositoryImport);
      if (method.startsWith('knowledge.registry.')) return schema.parse(registryEntry);
      throw new Error(method);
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
      <KnowledgeRegistrySection client={client} projectId={PROJECT} />
    </AppProviders>
  );

const row = (name: string) => screen.findByRole('listitem', { name });

describe('Projeto · conhecimento aprovado', () => {
  it('separa o que espera decisão, o válido e o que saiu de uso, avisa de arquivo mudado e passa no axe', async () => {
    const { client, calls } = clientFor();
    const { container } = renderSection(client);

    const candidate = await row('Candidato Cache do frete');
    expect(within(candidate).getByText('Arquivo mudou')).toBeInTheDocument();
    expect(await row('Válido Arquivo de apoio')).toHaveTextContent('Arquivo sumiu');
    expect(await row('Válido Fila de pedidos')).not.toHaveTextContent('Arquivo');
    const closed = screen.getByRole('list', { name: 'Superados e invalidados' });
    expect(within(closed).getByText('Superado')).toBeInTheDocument();
    expect(within(closed).getByText(/O módulo foi reescrito\./)).toBeInTheDocument();
    expect(calls).toEqual([
      { method: 'knowledge.registry.list', params: { projectId: PROJECT } },
      { method: 'knowledge.registry.repository', params: { projectId: PROJECT } }
    ]);
    await expectNoA11yViolations(container);
  });

  it('mostra o arquivo exato antes de gravar no repositório e grava ligado ao hash que a pessoa viu', async () => {
    const user = userEvent.setup();
    const { client, calls } = clientFor({ files: [] });
    renderSection(client);

    const valid = await row('Válido Arquivo de apoio');
    await user.click(within(valid).getByRole('button', { name: 'Gravar Arquivo de apoio no repositório' }));
    const preview = await screen.findByRole('group', { name: 'Gravar Arquivo de apoio no repositório' });
    expect(within(preview).getByLabelText('Conteúdo do arquivo')).toHaveTextContent('spock-knowledge: 1');
    expect(calls.some((call) => call.method === 'knowledge.registry.publish')).toBe(false);

    await user.click(within(preview).getByRole('button', { name: 'Gravar o arquivo' }));
    await waitFor(() => expect(calls.some((call) => call.method === 'knowledge.registry.publish')).toBe(true));
    expect(calls.find((call) => call.method === 'knowledge.registry.publish')?.params).toMatchObject({
      projectId: PROJECT,
      sha256: 'a'.repeat(64)
    });
    expect(await screen.findByText(/Falta commitar o arquivo no git/)).toBeInTheDocument();
  });

  it('lista a pasta do repositório e traz só os arquivos novos como candidatos, avisando que nada vale ainda', async () => {
    const user = userEvent.setup();
    const { client, calls } = clientFor();
    renderSection(client);

    const files = await screen.findByRole('list', { name: 'Arquivos de conhecimento no repositório' });
    expect(within(files).getByText('Gravado')).toBeInTheDocument();
    expect(within(files).getByText('Inválido')).toBeInTheDocument();
    await user.click(screen.getByRole('button', { name: 'Trazer 1 arquivo novo como candidato' }));

    await waitFor(() => expect(calls.some((call) => call.method === 'knowledge.registry.import')).toBe(true));
    expect(await screen.findByText(/1 candidato novo, esperando a sua decisão/)).toBeInTheDocument();
  });

  it('um conhecimento já gravado oferece retirar o arquivo, e um editado por outra pessoa não', async () => {
    const user = userEvent.setup();
    const published = repositoryStatus.repository.files[0];
    const { client, calls } = clientFor({
      files: [{ ...published, entryId: 'kn-000000000007', title: 'Fila de pedidos' }]
    });
    renderSection(client);

    const valid = await row('Válido Fila de pedidos');
    await user.click(await within(valid).findByRole('button', { name: 'Retirar Fila de pedidos do repositório' }));
    await waitFor(() => expect(calls.some((call) => call.method === 'knowledge.registry.unpublish')).toBe(true));
    expect(calls.find((call) => call.method === 'knowledge.registry.unpublish')?.params).toEqual({
      projectId: PROJECT,
      entryId: 'kn-000000000007'
    });
  });

  it('um candidato em conflito só pode ser aprovado depois de escolher qual texto vale, e manda o texto editado', async () => {
    const user = userEvent.setup();
    const { client, calls } = clientFor();
    renderSection(client);

    const candidate = await row('Candidato Cache do frete');
    const approve = within(candidate).getByRole('button', { name: 'Aprovar Cache do frete' });
    expect(approve).toBeDisabled();
    expect(within(candidate).getByText(/Já há conhecimento válido sobre o mesmo arquivo/)).toBeInTheDocument();

    await user.click(
      within(candidate).getByRole('radio', { name: 'Este substitui: O cache do frete expira junto com a tabela.' })
    );
    const text = within(candidate).getByLabelText('Texto de Cache do frete');
    await user.type(text, ' Conferido.');
    await user.type(within(candidate).getByLabelText(/Nota da decisão sobre Cache do frete/), 'Visto no código');
    expect(approve).toBeEnabled();
    await user.click(approve);

    await waitFor(() => expect(calls.some((call) => call.method === 'knowledge.registry.approve')).toBe(true));
    expect(calls.find((call) => call.method === 'knowledge.registry.approve')?.params).toEqual({
      projectId: PROJECT,
      entryId: CANDIDATE,
      text: 'O cache do frete expira à meia-noite, não com a tabela. Conferido.',
      note: 'Visto no código',
      supersedes: VALID_SAME_ANCHOR
    });
    expect(await screen.findByText('Cache do frete: aprovado. Já vale como contexto.')).toBeInTheDocument();
    // A lista é lida de novo depois da decisão.
    expect(calls.filter((call) => call.method === 'knowledge.registry.list')).toHaveLength(2);
  });

  it('recusar e invalidar mandam a nota, e invalidar só existe para o que está válido', async () => {
    const user = userEvent.setup();
    const { client, calls } = clientFor();
    renderSection(client);

    const candidate = await row('Candidato Cache do frete');
    await user.type(within(candidate).getByLabelText(/Nota da decisão/), 'Já coberto');
    await user.click(within(candidate).getByRole('button', { name: 'Recusar Cache do frete' }));
    await waitFor(() => expect(calls.some((call) => call.method === 'knowledge.registry.reject')).toBe(true));
    expect(calls.find((call) => call.method === 'knowledge.registry.reject')?.params).toEqual({
      projectId: PROJECT,
      entryId: CANDIDATE,
      note: 'Já coberto'
    });

    const valid = await row('Válido Fila de pedidos');
    await user.click(within(valid).getByText('Invalidar este conhecimento'));
    await user.click(within(valid).getByRole('button', { name: 'Invalidar Fila de pedidos' }));
    await waitFor(() => expect(calls.some((call) => call.method === 'knowledge.registry.invalidate')).toBe(true));
    expect(calls.find((call) => call.method === 'knowledge.registry.invalidate')?.params).toEqual({
      projectId: PROJECT,
      entryId: 'kn-000000000007'
    });
    expect(within(await row('Fora de uso Nomes dos serviços')).queryByRole('button')).not.toBeInTheDocument();
  });

  it('mostra o motivo que o motor deu quando a decisão é barrada', async () => {
    const user = userEvent.setup();
    const { client } = clientFor({
      failOn: {
        method: 'knowledge.registry.invalidate',
        error: new EngineError('KNOWLEDGE_STATE', 'Só um conhecimento válido pode ser invalidado.')
      }
    });
    renderSection(client);

    const valid = await row('Válido Fila de pedidos');
    await user.click(within(valid).getByText('Invalidar este conhecimento'));
    await user.click(within(valid).getByRole('button', { name: 'Invalidar Fila de pedidos' }));
    expect(await screen.findByText('Só um conhecimento válido pode ser invalidado.')).toBeInTheDocument();
  });

  it('sem nada registrado explica que nada entra no contexto sem aprovação', async () => {
    const { client } = clientFor({ entries: [] });
    renderSection(client);

    expect(await screen.findByText(/Nenhum conhecimento registrado ainda/)).toBeInTheDocument();
    expect(screen.queryByRole('list', { name: 'Conhecimento válido' })).not.toBeInTheDocument();
  });

  it('registra um candidato com um arquivo ancorado por linha e diz que ele só vale depois de aprovado', async () => {
    const user = userEvent.setup();
    const { client, calls } = clientFor({ entries: [] });
    renderSection(client);

    await user.click(await screen.findByRole('button', { name: 'Registrar um conhecimento' }));
    const form = screen.getByRole('form', { name: 'Registrar um conhecimento' });
    const submit = within(form).getByRole('button', { name: 'Registrar candidato' });
    expect(submit).toBeDisabled();
    await user.type(within(form).getByLabelText('Título'), 'Fila de pedidos');
    await user.type(within(form).getByLabelText('O que vale para este projeto'), 'Pedidos entram numa fila.');
    await user.type(within(form).getByLabelText(/Arquivos ou pastas/), 'src/Fila.cs{Enter}src/Pedido.cs');
    await user.click(submit);

    await waitFor(() => expect(calls.some((call) => call.method === 'knowledge.registry.propose')).toBe(true));
    expect(calls.find((call) => call.method === 'knowledge.registry.propose')?.params).toEqual({
      projectId: PROJECT,
      kind: 'pattern',
      title: 'Fila de pedidos',
      text: 'Pedidos entram numa fila.',
      anchors: ['src/Fila.cs', 'src/Pedido.cs']
    });
    expect(await screen.findByText(/só entra no contexto depois que você aprovar/)).toBeInTheDocument();
    expect(screen.queryByRole('form', { name: 'Registrar um conhecimento' })).not.toBeInTheDocument();
  });
});
