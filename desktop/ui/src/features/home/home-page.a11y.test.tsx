import bootHandoff from '@contracts/fixtures/boot/start-handoff.json';
import bootProject from '@contracts/fixtures/boot/project.json';
import { screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';

import { createConversationStore } from '@/features/conversation-state';
import type { EngineClient } from '@/shared/api';
import { expectNoA11yViolations } from '@/test/a11y';
import { baseTask, fakeCycleEngine } from '@/test/cycle-engine';

import { engine, hosted, invoke, project, recent, renderHome } from './test-support/home-harness';

vi.mock('@tauri-apps/api/core', () => ({ invoke: (...args: unknown[]) => invoke(...args) }));
vi.mock('@tauri-apps/api/event', () => ({ listen: vi.fn().mockResolvedValue(() => undefined) }));

beforeEach(() => {
  window.localStorage.clear();
  invoke.mockReset();
});

afterEach(() => {
  delete (window as unknown as Record<string, unknown>).__TAURI_INTERNALS__;
});

const restorable = {
  pick: vi.fn().mockResolvedValue(project),
  recents: vi.fn().mockResolvedValue([recent]),
  openRecent: vi.fn().mockResolvedValue(project)
};

/** A Home de quem volta ao app com o projeto ainda aberto e o motor pronto. */
const openHome = (client = engine({ model: true })) => {
  hosted();
  return renderHome({ picker: restorable, client, restoreLast: true, conversations: createConversationStore() });
};

const projectButton = () => screen.findByRole('button', { name: /Projeto aberto:\s*loja-api/ });

/** O nome que o leitor de tela diz para o elemento em foco. */
const spoken = (element: Element | null) =>
  element?.getAttribute('aria-label') ?? element?.textContent?.replace(/\s+/g, ' ').trim() ?? '';

/** Tab a tab, o que recebe o foco, na ordem em que o teclado os alcança. */
async function tabOrder(steps: number) {
  const order: string[] = [];
  for (let step = 0; step < steps; step += 1) {
    await userEvent.tab();
    order.push(spoken(document.activeElement));
  }
  return order;
}

const LIVE = '[aria-live]:not([aria-live="off"]), [role="status"], [role="alert"], [role="log"]';

/** As regiões vivas com texto: uma mesma fala em duas delas, ou uma dentro da outra, é o leitor de tela dizendo duas vezes. */
function liveRegions() {
  return Array.from(document.querySelectorAll(LIVE)).filter((region) => (region.textContent ?? '').trim() !== '');
}

function expectEachAnnouncedOnce() {
  const regions = liveRegions();
  const texts = regions.map((region) => (region.textContent ?? '').replace(/\s+/g, ' ').trim());
  expect(new Set(texts).size, `regiões vivas repetidas: ${texts.join(' | ')}`).toBe(texts.length);
  const nested = regions.filter((region) => regions.some((other) => other !== region && other.contains(region)));
  expect(nested.map(spoken), 'região viva dentro de outra').toEqual([]);
}

/** Todo botão e link da tela tem nome: ícone sem nome é um controle mudo para o leitor de tela. */
function expectEveryControlNamed() {
  const unnamed = [...screen.getAllByRole('button'), ...screen.queryAllByRole('link')].filter(
    (control) => spoken(control) === '' && !control.getAttribute('aria-labelledby')
  );
  expect(unnamed.map((control) => control.outerHTML.slice(0, 120))).toEqual([]);
}

describe('Home · acessibilidade e teclado', () => {
  it('a Home vazia (o convite) não tem violações e o teclado entra pelo projeto, depois pelo campo', async () => {
    renderHome();

    expect(screen.getByRole('heading', { level: 1 })).toBeInTheDocument();
    await expectNoA11yViolations(document.body);
    const order = await tabOrder(3);
    expect(order.slice(0, 2)).toEqual(['Abrir projeto', 'O que você deseja fazer?']);
  });

  it('as ações só de ícone do compositor mostram a dica ao receber o foco pelo teclado, e Enviar tem nome e dica', async () => {
    openHome();
    await projectButton();
    await userEvent.type(screen.getByRole('textbox', { name: 'O que você deseja fazer?' }), 'analise o projeto');

    await userEvent.tab();
    expect(screen.getByRole('button', { name: 'Anexar arquivos' })).toHaveFocus();
    expect(await screen.findByRole('tooltip')).toHaveTextContent('Anexar arquivos');

    await userEvent.tab();
    await userEvent.tab();
    await userEvent.tab();
    const send = screen.getByRole('button', { name: 'Enviar' });
    expect(send).toHaveFocus();
    // A dica de Enviar não abre no jsdom (ele não calcula `:focus-visible`); o `title` é a marca de que a dica o envolve.
    expect(send).toHaveAttribute('title', 'Enviar');
  });

  it('o menu de tipo de atividade do compositor abre com foco dentro, anda por setas e devolve o foco ao fechar', async () => {
    openHome();
    await projectButton();
    const trigger = screen.getByRole('button', { name: 'Tipo de atividade' });

    await userEvent.click(trigger);
    const menu = await screen.findByRole('menu', { name: 'Tipo de atividade' });
    expect(menu).toContainElement(document.activeElement as HTMLElement);
    await expectNoA11yViolations(document.body);

    const first = document.activeElement;
    await userEvent.keyboard('{ArrowDown}');
    expect(document.activeElement).not.toBe(first);
    expect(menu).toContainElement(document.activeElement as HTMLElement);

    await userEvent.keyboard('{Escape}');
    await waitFor(() => expect(screen.queryByRole('menu')).not.toBeInTheDocument());
    expect(trigger).toHaveFocus();
    expect(trigger).toHaveAttribute('aria-haspopup', 'menu');
  });

  it('a gaveta de conversas recebe o foco, não tem violações, fecha com Esc e devolve o foco ao gatilho', async () => {
    openHome();
    await projectButton();
    const trigger = screen.getByRole('button', { name: 'Conversas' });

    await userEvent.click(trigger);
    const drawer = await screen.findByRole('dialog', { name: 'Conversas' });
    expect(drawer).toContainElement(document.activeElement as HTMLElement);
    await expectNoA11yViolations(document.body);

    await userEvent.keyboard('{Escape}');
    await waitFor(() => expect(screen.queryByRole('dialog', { name: 'Conversas' })).not.toBeInTheDocument());
    expect(trigger).toHaveFocus();
  });

  it('o estado do projeto abre como diálogo com foco dentro, sem violações, e o Esc devolve o foco ao botão', async () => {
    openHome();
    const trigger = await projectButton();
    expect(trigger).toHaveAttribute('aria-haspopup', 'dialog');

    await userEvent.click(trigger);
    const panel = await screen.findByRole('dialog', { name: 'Projeto loja-api' });
    expect(trigger).toHaveAttribute('aria-expanded', 'true');
    expect(panel).toContainElement(document.activeElement as HTMLElement);
    await expectNoA11yViolations(document.body);
    expect(within(panel).getByRole('button', { name: 'Trocar de projeto' })).toBeInTheDocument();

    await userEvent.keyboard('{Escape}');
    await waitFor(() => expect(screen.queryByRole('dialog', { name: 'Projeto loja-api' })).not.toBeInTheDocument());
    expect(trigger).toHaveFocus();
    expect(trigger).not.toHaveAttribute('aria-expanded');
  });

  it('com projeto, a ordem do Tab segue a da tela: projeto, conversas, sugestões, campo e ações do compositor', async () => {
    openHome();
    await projectButton();

    const order = await tabOrder(13);

    // Topo (projeto, conversas), depois o conteúdo (sugestões e o aviso do ambiente) e por fim o compositor, na ordem em que aparecem.
    expect(order[0]).toMatch(/^Projeto aberto:\s*loja-api/);
    expect(order.slice(1)).toEqual([
      'Nova conversa',
      'Conversas',
      'Investigar um bug',
      'Listar tarefas',
      'Preparar implementação',
      'Analisar projeto',
      'Preparar agora',
      'Escolher o que muda',
      'O que você deseja fazer?',
      'Anexar arquivos',
      'Tipo de atividade',
      'Modelo conectado'
    ]);
    expectEveryControlNamed();
  });

  it('o status do projeto e do modelo está escrito em texto, não só na cor do ponto e do chip', async () => {
    openHome();
    const trigger = await projectButton();

    expect(trigger).toHaveAccessibleName(/loja-api,\s*\S+/);
    await userEvent.click(trigger);
    const panel = await screen.findByRole('dialog', { name: 'Projeto loja-api' });
    const strip = within(panel).getByRole('list', { name: 'Situação do projeto' });
    for (const cell of within(strip).getAllByRole('link')) {
      expect(cell.getAttribute('aria-label'), 'indicador sem valor em texto').toMatch(/^[^:]+: .+/);
    }
  });

  it('o resultado do Boot é alcançável pelo teclado, nomeia seus controles e não é anunciado duas vezes', async () => {
    openHome(engine({ model: true, boot: () => bootProject }));
    await projectButton();
    await userEvent.type(
      screen.getByRole('textbox', { name: 'O que você deseja fazer?' }),
      'Quais tecnologias o projeto usa?{Enter}'
    );

    const result = await screen.findByRole('region', { name: 'Resultado do preparo do pedido' });
    await expectNoA11yViolations(document.body);
    expectEachAnnouncedOnce();
    expectEveryControlNamed();
    for (const control of within(result).getAllByRole('button')) {
      expect(control, spoken(control)).not.toHaveAttribute('tabindex', '-1');
    }
    // Só o desfecho do pedido e a dica do campo são regiões vivas, e a dica só fala quando muda.
    expect(liveRegions().map((region) => region.tagName)).toEqual(['HEADER']);
  });

  it('o resultado com a lista de tarefas marcadas anuncia cada contador uma vez, sem o cartão inteiro virar região viva', async () => {
    const taskBoot = {
      ...bootHandoff,
      boot: {
        ...bootHandoff.boot,
        intent: { ...bootHandoff.boot.intent, capabilityId: 'composite.task_to_development' },
        result: { ...bootHandoff.boot.result, route: null, routeLabel: null }
      }
    };
    const openItems = {
      projectId: 'p-1',
      generatedAt: '2026-12-09T12:00:00Z',
      complete: true,
      total: 1,
      limitations: [],
      items: [
        {
          source: 'jira',
          key: 'APP-2',
          title: 'Cobrar frete por região',
          type: 'Story',
          status: 'A fazer',
          statusCategory: 'todo',
          priority: null,
          url: 'https://example.test/APP-2',
          updatedAt: '2026-12-08T10:00:00Z',
          assignees: []
        }
      ]
    };
    openHome(engine({ model: true, boot: () => taskBoot, openItems }));
    await projectButton();
    await userEvent.type(
      screen.getByRole('textbox', { name: 'O que você deseja fazer?' }),
      'Quero que atue nas tarefas disponiveis no Jira{Enter}'
    );
    const card = await screen.findByRole('region', { name: 'Resultado do preparo do pedido' });
    await within(card).findByRole('button', { name: /Ver a tarefa APP-2/ });

    await userEvent.click(within(card).getByRole('checkbox', { name: /Marcar a tarefa APP-2/ }));

    await expectNoA11yViolations(document.body);
    expectEachAnnouncedOnce();
    expectEveryControlNamed();
    // O desfecho, a contagem da lista e a das marcadas: regiões irmãs, nenhuma contendo a outra nem o cartão inteiro.
    expect(
      liveRegions()
        .filter((region) => card.contains(region))
        .map((region) => `${region.tagName}:${spoken(region)}`)
    ).toEqual([expect.stringMatching(/^HEADER:/), 'P:1 tarefa', 'P:1 tarefa marcada']);
  });

  it('o ciclo acompanhado na Home não tem violações, diz o andamento em texto e se alcança pelo teclado', async () => {
    hosted();
    window.localStorage.setItem(
      'spock.home.cycle',
      JSON.stringify({
        'p-1': {
          savedAt: Date.now(),
          value: { targets: [{ key: baseTask.key, blockedBy: null }], active: baseTask.key }
        }
      })
    );
    const home = engine({ model: true });
    const cycleEngine = fakeCycleEngine().client;
    // O ciclo vem do motor do ciclo; todo o resto da Home, do motor de sempre.
    const client: EngineClient = {
      ...home,
      request: (method, params, schema) =>
        (method.startsWith('pipeline.') || method === 'timeline.traces' ? cycleEngine : home).request(
          method,
          params,
          schema
        )
    };
    renderHome({ picker: restorable, client, restoreLast: true, conversations: createConversationStore() });

    const cycle = await screen.findByRole('region', { name: `Ciclo de ${baseTask.key}` });
    await screen.findByRole('region', { name: 'Execução da tarefa' });
    await expectNoA11yViolations(document.body);
    expectEachAnnouncedOnce();
    expectEveryControlNamed();

    const controls = within(cycle)
      .getAllByRole('button')
      .concat(within(cycle).getAllByRole('link'))
      .map((control) => spoken(control));
    expect(controls).toEqual(
      expect.arrayContaining([
        'Atualizar',
        'Fechar',
        'Tela cheia',
        'Mostrar detalhes técnicos',
        'Ver detalhes de Demanda'
      ])
    );
    const close = within(cycle).getByRole('button', { name: 'Fechar' });
    close.focus();
    expect(close).toHaveFocus();
    await userEvent.click(close);
    expect(screen.queryByRole('region', { name: `Ciclo de ${baseTask.key}` })).not.toBeInTheDocument();
  });
});
