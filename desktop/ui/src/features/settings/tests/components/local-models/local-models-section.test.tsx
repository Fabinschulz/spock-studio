import { render, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { beforeEach, describe, expect, it, vi } from 'vitest';

import { EngineError, type EngineClient } from '@/shared/api';
import { AppProviders } from '@/shared/components';
import type { LocalModel, LocalModelsStatus } from '@/shared/schema';
import { expectNoA11yViolations } from '@/test/a11y';

import { LocalModelsSection } from '../../../components/local-models/local-models-section';

const { openExternalLink } = vi.hoisted(() => ({ openExternalLink: vi.fn() }));
vi.mock('@/shared/api/external-link', () => ({ openExternalLink }));

function model(ref: string, changes: Partial<LocalModel> = {}): LocalModel {
  return {
    ref,
    name: `Modelo ${ref}`,
    category: 'coding',
    description: 'Descrição do modelo.',
    sizeBytes: 4_700_000_000,
    ramGb: 8,
    fit: 'fits',
    recommended: false,
    state: 'available',
    pull: null,
    error: null,
    ...changes
  };
}

function status(models: LocalModel[], changes: Partial<LocalModelsStatus> = {}): LocalModelsStatus {
  return {
    totalMemoryBytes: 16_000_000_000,
    freeDiskBytes: 200_000_000_000,
    engine: { id: 'ollama', name: 'Ollama', available: true, downloadUrl: 'https://ollama.com/download' },
    models,
    active: null,
    ...changes
  };
}

type Fake = EngineClient & { requests: { method: string; params: Record<string, unknown> }[] };

/** Cada leitura devolve o próximo estado da fila; as ações devolvem o seu, e a última leitura se repete. */
function client(script: Record<string, LocalModelsStatus | Error | (LocalModelsStatus | Error)[]>): Fake {
  const requests: Fake['requests'] = [];
  const queues = new Map(
    Object.entries(script).map(([method, entry]) => [method, Array.isArray(entry) ? [...entry] : [entry]])
  );
  return {
    requests,
    async request(method, params, schema) {
      requests.push({ method, params });
      const queue = queues.get(method);
      if (!queue) throw new Error(`${method} sem roteiro`);
      const next = queue.length > 1 ? queue.shift()! : queue[0]!;
      if (next instanceof Error) throw next;
      return schema.parse(next);
    },
    async onEvent() {
      return () => undefined;
    }
  };
}

function show(fake: Fake) {
  return render(
    <AppProviders>
      <LocalModelsSection client={fake} />
    </AppProviders>
  );
}

beforeEach(() => openExternalLink.mockClear());

describe('LocalModelsSection', () => {
  it('lista os modelos da aba, com o recomendado e o quanto cabe, e troca de aba', async () => {
    const user = userEvent.setup();
    const general = model('llama3.2:3b', { category: 'general', name: 'Llama 3.2 3B' });
    show(
      client({
        'localmodel.status': status([
          model('qwen2.5-coder:7b', { name: 'Qwen Coder 7B', recommended: true }),
          model('qwen2.5-coder:14b', { name: 'Qwen Coder 14B', fit: 'too-large' }),
          general
        ])
      })
    );

    expect(await screen.findByRole('heading', { name: 'Qwen Coder 7B' })).toBeInTheDocument();
    expect(screen.getByText('Recomendado')).toBeInTheDocument();
    expect(screen.getByText('Pesado para esta máquina')).toBeInTheDocument();
    expect(screen.getByText(/16 GB de memória e 200 GB livres em disco/)).toBeInTheDocument();
    expect(screen.queryByRole('heading', { name: 'Llama 3.2 3B' })).not.toBeInTheDocument();

    await user.click(screen.getByRole('button', { name: 'Uso geral' }));
    expect(screen.getByRole('heading', { name: 'Llama 3.2 3B' })).toBeInTheDocument();
    expect(screen.queryByRole('heading', { name: 'Qwen Coder 7B' })).not.toBeInTheDocument();
  });

  it('sem o motor, avisa, impede instalar e abre a página de download', async () => {
    const user = userEvent.setup();
    show(
      client({
        'localmodel.status': status([model('qwen2.5-coder:7b', { name: 'Qwen Coder 7B' })], {
          engine: { id: 'ollama', name: 'Ollama', available: false, downloadUrl: 'https://ollama.com/download' }
        })
      })
    );

    expect(await screen.findByText('Motor local indisponível')).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Instalar Qwen Coder 7B' })).toBeDisabled();

    await user.click(screen.getByRole('button', { name: 'Instalar o Ollama' }));
    expect(openExternalLink).toHaveBeenCalledWith('https://ollama.com/download');
  });

  it('"Verificar de novo" troca o aviso pela lista pronta para instalar quando o motor volta', async () => {
    const user = userEvent.setup();
    const down = status([model('qwen2.5-coder:7b', { name: 'Qwen Coder 7B' })], {
      engine: { id: 'ollama', name: 'Ollama', available: false, downloadUrl: 'https://ollama.com/download' }
    });
    show(client({ 'localmodel.status': [down, status(down.models)] }));

    await user.click(await screen.findByRole('button', { name: 'Verificar de novo' }));

    await waitFor(() => expect(screen.queryByText('Motor local indisponível')).not.toBeInTheDocument());
    expect(screen.getByRole('button', { name: 'Instalar Qwen Coder 7B' })).toBeEnabled();
  });

  it('instalar começa o download e a tela acompanha o andamento até ficar instalado', async () => {
    const user = userEvent.setup();
    const available = model('qwen2.5-coder:7b', { name: 'Qwen Coder 7B' });
    const downloading = model('qwen2.5-coder:7b', {
      name: 'Qwen Coder 7B',
      state: 'downloading',
      pull: { completed: 2_350_000_000, total: 4_700_000_000, status: 'pulling' }
    });
    const installed = model('qwen2.5-coder:7b', { name: 'Qwen Coder 7B', state: 'installed' });
    const fake = client({
      // A primeira leitura é a da abertura; a seguinte é a primeira leitura periódica, já com o download pronto.
      'localmodel.status': [status([available]), status([installed])],
      'localmodel.pull': status([downloading])
    });
    show(fake);

    await user.click(await screen.findByRole('button', { name: 'Instalar Qwen Coder 7B' }));

    expect(fake.requests).toContainEqual({ method: 'localmodel.pull', params: { model: 'qwen2.5-coder:7b' } });
    expect(await screen.findByRole('progressbar', { name: 'Download de Qwen Coder 7B' })).toHaveAttribute(
      'aria-valuenow',
      '50'
    );
    expect(screen.getByText('2,4 GB de 4,7 GB · 50%')).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Cancelar o download de Qwen Coder 7B' })).toBeEnabled();

    expect(await screen.findByRole('button', { name: 'Usar Qwen Coder 7B' }, { timeout: 4000 })).toBeInTheDocument();
    expect(screen.queryByRole('progressbar')).not.toBeInTheDocument();
  });

  it('usar o modelo instalado o marca em uso, e parar de usar o devolve a instalado', async () => {
    const user = userEvent.setup();
    const installed = model('qwen2.5-coder:7b', { name: 'Qwen Coder 7B', state: 'installed' });
    const active = model('qwen2.5-coder:7b', { name: 'Qwen Coder 7B', state: 'active' });
    const fake = client({
      'localmodel.status': status([installed]),
      'localmodel.activate': [status([active], { active: 'qwen2.5-coder:7b' }), status([installed])]
    });
    show(fake);

    await user.click(await screen.findByRole('button', { name: 'Usar Qwen Coder 7B' }));
    expect(await screen.findByText('Em uso')).toBeInTheDocument();
    expect(screen.getByText('Qwen Coder 7B é o modelo local em uso.')).toBeInTheDocument();

    await user.click(screen.getByRole('button', { name: 'Parar de usar Qwen Coder 7B' }));
    expect(await screen.findByRole('button', { name: 'Usar Qwen Coder 7B' })).toBeInTheDocument();
    expect(fake.requests.filter((request) => request.method === 'localmodel.activate')).toEqual([
      { method: 'localmodel.activate', params: { model: 'qwen2.5-coder:7b' } },
      { method: 'localmodel.activate', params: {} }
    ]);
  });

  it('remover pede confirmação e só então tira o modelo', async () => {
    const user = userEvent.setup();
    const installed = model('qwen2.5-coder:7b', { name: 'Qwen Coder 7B', state: 'installed' });
    const fake = client({
      'localmodel.status': status([installed]),
      'localmodel.remove': status([model('qwen2.5-coder:7b', { name: 'Qwen Coder 7B' })])
    });
    show(fake);

    await user.click(await screen.findByRole('button', { name: 'Remover Qwen Coder 7B' }));
    expect(fake.requests.some((request) => request.method === 'localmodel.remove')).toBe(false);

    await user.click(screen.getByRole('button', { name: 'Remover modelo' }));
    expect(await screen.findByText('Qwen Coder 7B removido deste computador.')).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Instalar Qwen Coder 7B' })).toBeInTheDocument();
  });

  it('um download que o motor recusou mostra o motivo no cartão', async () => {
    const user = userEvent.setup();
    show(
      client({
        'localmodel.status': status([model('qwen2.5-coder:7b', { name: 'Qwen Coder 7B' })]),
        'localmodel.pull': new EngineError('LOCAL_MODEL_NO_DISK', 'Falta espaço em disco para este modelo.')
      })
    );

    await user.click(await screen.findByRole('button', { name: 'Instalar Qwen Coder 7B' }));

    expect(await screen.findByText('Falta espaço em disco para este modelo.')).toBeInTheDocument();
  });

  it('mostra o motivo da última falha de download guardado pelo motor', async () => {
    show(
      client({
        'localmodel.status': status([
          model('qwen2.5-coder:7b', { name: 'Qwen Coder 7B', error: 'A conexão caiu no meio do download.' })
        ])
      })
    );

    expect(await screen.findByText('A conexão caiu no meio do download.')).toBeInTheDocument();
  });

  it('se o motor não responde, diz e deixa tentar de novo', async () => {
    const user = userEvent.setup();
    show(
      client({
        'localmodel.status': [new EngineError('ENGINE_TIMEOUT', 'O motor demorou a responder.'), status([])]
      })
    );

    expect(await screen.findByText(/O motor demorou a responder/)).toBeInTheDocument();
    await user.click(screen.getByRole('button', { name: /tentar de novo/i }));
    expect(await screen.findByRole('list')).toBeInTheDocument();
  });

  it('não tem violações de acessibilidade', async () => {
    const view = show(
      client({
        'localmodel.status': status([
          model('qwen2.5-coder:7b', { name: 'Qwen Coder 7B', recommended: true }),
          model('qwen2.5-coder:1.5b', { name: 'Qwen Coder 1.5B', state: 'installed' })
        ])
      })
    );
    await screen.findByRole('heading', { name: 'Qwen Coder 7B' });
    await expectNoA11yViolations(view.container);
  });
});
