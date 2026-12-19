import getFixture from '@contracts/fixtures/golden/integration-attachment-get.json';
import failedFixture from '@contracts/fixtures/golden/integration-attachment-interpret-failed.json';
import textFixture from '@contracts/fixtures/golden/integration-attachment-interpret-text.json';
import visionFixture from '@contracts/fixtures/golden/integration-attachment-interpret-vision.json';
import listFixture from '@contracts/fixtures/golden/integration-attachment-list.json';
import { cleanup, render, screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { afterEach, describe, expect, it } from 'vitest';

import type { EngineClient } from '@/shared/api';
import { AppProviders } from '@/shared/components';
import { expectNoA11yViolations } from '@/test/a11y';

import { AttachmentInsightsPanel } from '../../components/attachment-insights-panel';

// As fixtures são o que o motor respondeu de verdade (modelo de visão falso), então a tela lê o formato real, não um inventado.
type Respond = (method: string, params: Record<string, unknown>) => unknown;

function fakeEngine(respond: Respond) {
  const calls: { method: string; params: Record<string, unknown> }[] = [];
  const client = {
    async request(method: string, params: Record<string, unknown>, schema: { parse: (value: unknown) => unknown }) {
      calls.push({ method, params });
      return schema.parse(respond(method, params));
    },
    async onEvent() {
      return () => undefined;
    }
  } as unknown as EngineClient;
  return { client, calls };
}

// A lista da fixture, com a leitura da imagem ainda por fazer (como antes de a pessoa pedir).
function listWithoutVisionReading() {
  return {
    ...listFixture,
    attachments: listFixture.attachments.map((row) => (row.reader === 'vision' ? { ...row, insight: null } : row))
  };
}

function setup(respond: Respond) {
  const engine = fakeEngine(respond);
  const view = render(
    <AppProviders>
      <AttachmentInsightsPanel client={engine.client} projectId="p-000000000000" taskKey="APP-7" />
    </AppProviders>
  );
  return { ...engine, view, user: userEvent.setup() };
}

afterEach(cleanup);

async function panel() {
  await screen.findByRole('list', { name: 'Anexos do ticket' });
  return screen.getByRole('region', { name: 'Anexos do ticket' });
}

describe('AttachmentInsightsPanel', () => {
  it('lista o ticket pela chave e mostra o estado de cada anexo, com o motivo de não ter leitura', async () => {
    const { calls } = setup(() => listFixture);
    const region = await panel();

    expect(calls[0]).toEqual({
      method: 'integration.attachment.list',
      params: { projectId: 'p-000000000000', key: 'APP-7' }
    });
    expect(within(region).getByText('erro.txt')).toBeInTheDocument();
    expect(within(region).getByText('Texto extraído')).toBeInTheDocument();
    expect(within(region).getAllByText('Texto extraído do arquivo, sem modelo').length).toBeGreaterThan(0);
    // O PDF digitalizado diz que não há texto e que o Spock não faz OCR, em vez de inventar conteúdo.
    expect(within(region).getByText('Sem texto para ler')).toBeInTheDocument();
    expect(within(region).getByText(/não faz OCR/)).toBeInTheDocument();
    expect(within(region).getByText('Interpretado por modelo')).toBeInTheDocument();
    expect(within(region).getByText('Interpretação por modelo, não é fato verificado')).toBeInTheDocument();
    expect(within(region).getByText('video.mp4')).toBeInTheDocument();
    expect(within(region).getAllByText('Não baixado').length).toBeGreaterThan(0);
  });

  it('não tem acessibilidade quebrada', async () => {
    const { view } = setup(() => listFixture);
    await panel();
    await expectNoA11yViolations(view.container);
  });

  it('diz que não há anexos e mostra erro com nova tentativa', async () => {
    let fail = true;
    const { user } = setup(() => {
      if (fail) throw new Error('motor ocupado');
      return { ...listFixture, attachments: [] };
    });
    expect(await screen.findByRole('alert')).toBeInTheDocument();

    fail = false;
    await user.click(screen.getByRole('button', { name: 'Tentar de novo' }));

    expect(await screen.findByText('Este ticket não tem anexos sincronizados.')).toBeInTheDocument();
  });

  it('sem modelo com visão, diz o motivo e não oferece interpretar a imagem', async () => {
    setup(() => ({
      ...listWithoutVisionReading(),
      vision: {
        available: false,
        provider: null,
        providerName: null,
        model: null,
        code: 'vision_unavailable',
        reason: 'Nenhum modelo configurado lê imagens.'
      }
    }));
    const region = await panel();

    expect(within(region).queryByRole('button', { name: /Interpretar/ })).not.toBeInTheDocument();
    expect(within(region).getByText(/Nenhum modelo configurado lê imagens/)).toBeInTheDocument();
  });

  it('só envia a imagem depois da confirmação, que diz o provedor, o modelo e o tamanho', async () => {
    const { calls, user } = setup((method) => {
      if (method === 'integration.attachment.interpret') return visionFixture;
      return listWithoutVisionReading();
    });
    const region = await panel();

    await user.click(within(region).getByRole('button', { name: 'Interpretar tela.png com o modelo' }));

    const confirm = await screen.findByRole('group', { name: 'Confirmar o envio da imagem ao modelo' });
    expect(within(confirm).getByText(/sai deste computador/)).toBeInTheDocument();
    expect(within(confirm).getByText('OpenAI')).toBeInTheDocument();
    expect(within(confirm).getByText(/gpt-4o-mini/)).toBeInTheDocument();
    expect(within(confirm).getByText(/12 B/)).toBeInTheDocument();
    expect(calls.some((call) => call.method === 'integration.attachment.interpret')).toBe(false);
    // A opção segura recebe o foco.
    expect(within(confirm).getByRole('button', { name: 'Cancelar' })).toHaveFocus();

    await user.click(within(confirm).getByRole('button', { name: 'Enviar a imagem ao OpenAI' }));

    const interpret = calls.find((call) => call.method === 'integration.attachment.interpret');
    expect(interpret?.params).toEqual({
      projectId: 'p-000000000000',
      key: 'APP-7',
      attachmentId: 'a2',
      confirmImageUpload: true,
      provider: 'openai'
    });
    expect(screen.queryByRole('group', { name: 'Confirmar o envio da imagem ao modelo' })).not.toBeInTheDocument();
  });

  it('cancelar a confirmação não chama o motor', async () => {
    const { calls, user } = setup(() => listWithoutVisionReading());
    const region = await panel();

    await user.click(within(region).getByRole('button', { name: 'Interpretar tela.png com o modelo' }));
    await user.click(await screen.findByRole('button', { name: 'Cancelar' }));

    expect(screen.queryByRole('group', { name: 'Confirmar o envio da imagem ao modelo' })).not.toBeInTheDocument();
    expect(calls.map((call) => call.method)).toEqual(['integration.attachment.list']);
  });

  it('o Esc também desiste da confirmação', async () => {
    const { calls, user } = setup(() => listWithoutVisionReading());
    const region = await panel();

    await user.click(within(region).getByRole('button', { name: 'Interpretar tela.png com o modelo' }));
    await screen.findByRole('group', { name: 'Confirmar o envio da imagem ao modelo' });
    await user.keyboard('{Escape}');

    expect(screen.queryByRole('group', { name: 'Confirmar o envio da imagem ao modelo' })).not.toBeInTheDocument();
    expect(calls.some((call) => call.method === 'integration.attachment.interpret')).toBe(false);
  });

  it('a falha do provedor aparece como motivo, sem leitura, e a tela segue usável', async () => {
    const { user } = setup((method) => {
      if (method === 'integration.attachment.interpret') return failedFixture;
      return listWithoutVisionReading();
    });
    const region = await panel();

    await user.click(within(region).getByRole('button', { name: 'Interpretar tela.png com o modelo' }));
    await user.click(await screen.findByRole('button', { name: 'Enviar a imagem ao OpenAI' }));

    expect(await screen.findByRole('alert')).toHaveTextContent('O provedor limitou o uso agora');
    expect(within(region).getByRole('button', { name: 'Interpretar tela.png com o modelo' })).toBeEnabled();
  });

  it('o texto é lido sem confirmação e sem modelo', async () => {
    const { calls, user } = setup((method) => {
      if (method === 'integration.attachment.interpret') return textFixture;
      return {
        ...listFixture,
        attachments: listFixture.attachments.map((row) =>
          row.reader === 'text' && row.id === 'a1' ? { ...row, insight: null } : row
        )
      };
    });
    const region = await panel();

    await user.click(within(region).getByRole('button', { name: 'Ler o texto de erro.txt' }));

    const interpret = calls.find((call) => call.method === 'integration.attachment.interpret');
    expect(interpret?.params).toEqual({ projectId: 'p-000000000000', key: 'APP-7', attachmentId: 'a1' });
  });

  it('abre a leitura completa da imagem com o rótulo, o modelo e as incertezas', async () => {
    const { calls, user } = setup((method) => (method === 'integration.attachment.get' ? getFixture : listFixture));
    const region = await panel();

    await user.click(within(region).getByRole('button', { name: 'Ver a leitura completa de tela.png' }));

    expect(await within(region).findByText(/modelo gpt-4o-mini/)).toBeInTheDocument();
    expect(within(region).getByText('Incertezas do modelo')).toBeInTheDocument();
    expect(within(region).getByText('rodapé ilegível')).toBeInTheDocument();
    expect(calls.find((call) => call.method === 'integration.attachment.get')?.params).toEqual({
      projectId: 'p-000000000000',
      key: 'APP-7',
      attachmentId: 'a2'
    });
  });

  it('uma leitura de arquivo que mudou aparece como desatualizada, sem o resumo antigo', async () => {
    setup(() => ({
      ...listFixture,
      attachments: listFixture.attachments.map((row) => (row.id === 'a2' ? { ...row, stale: true } : row))
    }));
    const region = await panel();

    expect(within(region).getByText('Leitura desatualizada')).toBeInTheDocument();
    expect(within(region).queryByText(/incertezas: rodapé ilegível/)).not.toBeInTheDocument();
  });

  describe('baixar os anexos do ticket', () => {
    const integration = {
      id: 'pint-1',
      projectId: 'p-000000000000',
      connectionId: 'conn-1',
      provider: 'jira',
      scope: { resource: 'APP', resourceName: 'App', dataKinds: ['issues'] },
      policy: { feedsKnowledge: false, ide: 'full' },
      linkedAt: '2026-12-15T10:00:00Z',
      connectionName: 'Jira',
      connectionStatus: 'connected',
      checkpoint: null,
      syncing: false,
      lastSync: null,
      items: { total: 1, byKind: {}, byStatusCategory: {}, lastSyncedAt: null }
    };
    const notDownloaded = {
      ...listFixture,
      attachments: [
        {
          ...listFixture.attachments[0]!,
          id: 'n1',
          name: 'tela.png',
          state: 'not_downloaded',
          reader: null,
          insight: null
        }
      ]
    };

    function render2(respond: Respond, options: { source?: string } = { source: 'jira' }) {
      const { source } = options;
      const engine = fakeEngine(respond);
      const view = render(
        <AppProviders>
          <AttachmentInsightsPanel client={engine.client} projectId="p-000000000000" taskKey="APP-7" source={source} />
        </AppProviders>
      );
      return { ...engine, view, user: userEvent.setup() };
    }

    it('oferece baixar o anexo que falta e o pede à integração do provedor do ticket', async () => {
      let downloaded = false;
      const { calls, user } = render2((method) => {
        if (method === 'integration.list') return { integrations: [integration] };
        if (method === 'integration.workitem.prepare') {
          downloaded = true;
          return { ticket: { key: 'APP-7' } };
        }
        return downloaded
          ? { ...notDownloaded, attachments: [{ ...notDownloaded.attachments[0]!, state: 'downloaded' }] }
          : notDownloaded;
      });
      const region = await panel();

      await user.click(within(region).getByRole('button', { name: 'Baixar o anexo' }));

      await within(region).findByText('Baixado');
      expect(calls.find((call) => call.method === 'integration.workitem.prepare')?.params).toEqual({
        projectId: 'p-000000000000',
        integrationId: 'pint-1',
        key: 'APP-7',
        downloadAttachments: true
      });
      expect(within(region).queryByRole('button', { name: /Baixar/ })).not.toBeInTheDocument();
    });

    it('sem integração do provedor, diz que não há de onde baixar', async () => {
      const { user } = render2((method) => (method === 'integration.list' ? { integrations: [] } : notDownloaded));
      const region = await panel();

      await user.click(within(region).getByRole('button', { name: 'Baixar o anexo' }));

      expect(await within(region).findByText(/não tem uma integração com jira/)).toBeInTheDocument();
    });

    it('não oferece baixar quando o painel não sabe o provedor ou o anexo já foi recusado', async () => {
      render2(() => notDownloaded, {});
      const region = await panel();
      expect(within(region).queryByRole('button', { name: /Baixar/ })).not.toBeInTheDocument();

      cleanup();
      render2(() => ({ ...notDownloaded, attachments: [{ ...notDownloaded.attachments[0]!, state: 'refused' }] }));
      const refused = await panel();
      expect(within(refused).queryByRole('button', { name: /Baixar/ })).not.toBeInTheDocument();
    });
  });
});
