import { render, screen, waitFor } from '@testing-library/react';
import { beforeEach, describe, expect, it, vi } from 'vitest';

import { BrainCanvas } from '../../../components/brain/brain-canvas';
import { indexGraph } from '../../../domain/brain/brain-graph';
import { nodeIds } from '../../../domain/brain/brain-model';
import { brain } from '../../support/brain-test-data';
import type { BrainRendererOptions, BrainSceneModel } from '../../../components/brain/render/brain-renderer';

const fake = vi.hoisted(() => ({
  setScene: vi.fn<(model: BrainSceneModel) => void>(),
  resetCamera: vi.fn(),
  zoom: vi.fn<(factor: number) => void>(),
  rotate: vi.fn<(on: boolean) => void>(),
  labels: vi.fn<(on: boolean) => void>(),
  focus: vi.fn<(id: string) => void>(),
  dispose: vi.fn(),
  create: vi.fn<(options: BrainRendererOptions) => unknown>(),
  fail: false
}));

vi.mock('../../../components/brain/render/canvas-renderer', () => ({
  createCanvasRenderer: (options: BrainRendererOptions) => {
    if (fake.fail) throw new Error('canvas indisponível');
    fake.create(options);
    return {
      setScene: fake.setScene,
      resetCamera: fake.resetCamera,
      zoom: fake.zoom,
      setAutoRotate: fake.rotate,
      setLabels: fake.labels,
      focus: fake.focus,
      dispose: fake.dispose
    };
  }
}));

const graph = brain();
const index = indexGraph(graph);
const everything = new Set(graph.nodes.map((node) => node.id));

const view = (overrides: Partial<React.ComponentProps<typeof BrainCanvas>> = {}) => (
  <BrainCanvas
    index={index}
    visible={everything}
    selectedId={null}
    onSelect={vi.fn()}
    reducedMotion={false}
    onFailure={vi.fn()}
    summary="Mapa do projeto: 4 módulos, 6 arquivos"
    {...overrides}
  />
);

beforeEach(() => {
  vi.clearAllMocks();
  fake.fail = false;
});

describe('BrainCanvas', () => {
  it('carrega o desenho sob demanda, espera o layout e só então entrega a cena com todas as posições', async () => {
    render(view());

    await waitFor(() => expect(fake.setScene).toHaveBeenCalled());
    const model = fake.setScene.mock.calls.at(-1)![0];
    expect(model.positions.size).toBe(graph.nodes.length);
    expect(model.depths).toBeNull();
    expect(fake.create).toHaveBeenCalledTimes(1);
  });

  it('o canvas leva o resumo em texto para quem não vê o desenho', () => {
    render(view());

    expect(screen.getByRole('img', { name: 'Mapa do projeto: 4 módulos, 6 arquivos' })).toBeVisible();
  });

  it('a seleção vira profundidade, em saltos de relação, e não refaz o renderizador', async () => {
    const { rerender } = render(view());
    await waitFor(() => expect(fake.setScene).toHaveBeenCalled());

    rerender(view({ selectedId: nodeIds.file('src/Loja/Pedidos/Fechamento.cs') }));

    await waitFor(() => expect(fake.setScene.mock.calls.at(-1)![0].selectedId).not.toBeNull());
    const { depths } = fake.setScene.mock.calls.at(-1)![0];
    expect(depths?.get(nodeIds.file('src/Loja/Pedidos/Fechamento.cs'))).toBe(0);
    expect(depths?.get(nodeIds.file('src/Loja/Frete/Tabela.cs'))).toBe(1);
    expect(fake.create).toHaveBeenCalledTimes(1);
  });

  it('o duplo clique no desenho chega a quem usa a cena, com o id do item', async () => {
    const onActivate = vi.fn();
    render(view({ onActivate }));
    await waitFor(() => expect(fake.create).toHaveBeenCalled());
    const options = fake.create.mock.calls[0]![0];

    options.onActivate?.(nodeIds.module('src/Loja'));

    expect(onActivate).toHaveBeenCalledWith(nodeIds.module('src/Loja'));
  });

  it('devolve tudo ao sair: o renderizador é descartado uma vez', async () => {
    const { unmount } = render(view());
    await waitFor(() => expect(fake.setScene).toHaveBeenCalled());

    unmount();

    expect(fake.dispose).toHaveBeenCalledTimes(1);
  });

  it('se o desenho não sobe, avisa para a tela voltar à lista', async () => {
    fake.fail = true;
    const onFailure = vi.fn();
    render(view({ onFailure }));

    await waitFor(() => expect(onFailure).toHaveBeenCalledWith('Não foi possível iniciar o desenho do mapa.'));
    expect(fake.setScene).not.toHaveBeenCalled();
  });

  it('"Restaurar a visão" volta a câmera ao começo', async () => {
    render(view());
    await waitFor(() => expect(fake.setScene).toHaveBeenCalled());

    screen.getByRole('button', { name: 'Restaurar a visão' }).click();

    expect(fake.resetCamera).toHaveBeenCalledTimes(1);
  });

  it('aproximar e afastar andam em passos, em torno do centro', async () => {
    render(view());
    await waitFor(() => expect(fake.setScene).toHaveBeenCalled());

    screen.getByRole('button', { name: 'Aproximar' }).click();
    screen.getByRole('button', { name: 'Afastar' }).click();

    expect(fake.zoom.mock.calls.map(([factor]) => factor > 1)).toEqual([false, true]);
  });

  it('a legenda conta o que o desenho mostra: itens, ligações, estados e traços', async () => {
    render(view());
    await waitFor(() => expect(fake.setScene).toHaveBeenCalled());

    const legend = screen.getByRole('complementary', { name: 'Legenda do mapa' });

    expect(legend).toHaveTextContent(`${graph.nodes.length} itens · ${graph.edges.length} ligações`);
    expect(legend).toHaveTextContent('Desatualizado');
    expect(legend).toHaveTextContent('Declarada por uma pessoa');
  });

  it('o mapa gira sozinho desde o começo, e a pessoa pausa e retoma', async () => {
    render(view());
    await waitFor(() => expect(fake.rotate).toHaveBeenLastCalledWith(true));

    const pause = screen.getByRole('button', { name: 'Pausar rotação' });
    expect(pause).toHaveAttribute('aria-pressed', 'true');
    pause.click();
    await waitFor(() => expect(fake.rotate).toHaveBeenLastCalledWith(false));

    const resume = screen.getByRole('button', { name: 'Retomar rotação' });
    expect(resume).toHaveAttribute('aria-pressed', 'false');
    resume.click();
    await waitFor(() => expect(fake.rotate).toHaveBeenLastCalledWith(true));
  });

  it('quem pede menos movimento começa com o giro parado, e pode ligar se quiser', async () => {
    render(view({ reducedMotion: true }));
    await waitFor(() => expect(fake.rotate).toHaveBeenLastCalledWith(false));

    screen.getByRole('button', { name: 'Retomar rotação' }).click();

    await waitFor(() => expect(fake.rotate).toHaveBeenLastCalledWith(true));
  });

  const openLegend = () => screen.getByRole('button', { name: /itens · \d+ ligações/ }).click();

  it('a legenda começa fechada, só com a contagem, e abre e fecha', async () => {
    render(view());
    await waitFor(() => expect(fake.setScene).toHaveBeenCalled());
    const toggle = screen.getByRole('button', { name: /itens · \d+ ligações/ });
    expect(toggle).toHaveAttribute('aria-expanded', 'false');
    expect(screen.queryByRole('button', { name: /Módulos/ })).toBeNull();

    toggle.click();
    await waitFor(() => expect(toggle).toHaveAttribute('aria-expanded', 'true'));
    expect(screen.getByText('Declarada por uma pessoa')).toBeVisible();

    toggle.click();
    await waitFor(() => expect(toggle).toHaveAttribute('aria-expanded', 'false'));
    expect(screen.getByText('Declarada por uma pessoa')).not.toBeVisible();
  });

  it('as categorias da legenda mostram e escondem, e dizem quantos nós há de cada uma', async () => {
    const onToggleCategory = vi.fn();
    render(view({ onToggleCategory }));
    await waitFor(() => expect(fake.setScene).toHaveBeenCalled());
    openLegend();

    const modules = await screen.findByRole('button', { name: /Módulos/ });
    expect(modules).toHaveAttribute('aria-pressed', 'true');
    expect(modules).toHaveTextContent(String(graph.nodes.filter((node) => node.category === 'module').length));
    modules.click();

    expect(onToggleCategory).toHaveBeenCalledWith('module');
  });

  it('uma categoria fora do filtro aparece apagada na legenda', async () => {
    render(view({ categories: new Set(['file']), onToggleCategory: vi.fn() }));
    await waitFor(() => expect(fake.setScene).toHaveBeenCalled());
    openLegend();

    expect(await screen.findByRole('button', { name: /Módulos/ })).toHaveAttribute('aria-pressed', 'false');
    expect(screen.getByRole('button', { name: /Arquivos/ })).toHaveAttribute('aria-pressed', 'true');
  });

  it('os rótulos ligam e desligam no desenho', async () => {
    render(view());
    await waitFor(() => expect(fake.labels).toHaveBeenLastCalledWith(true));

    screen.getByRole('button', { name: 'Esconder rótulos' }).click();

    await waitFor(() => expect(fake.labels).toHaveBeenLastCalledWith(false));
    expect(screen.getByRole('button', { name: 'Mostrar rótulos' })).toHaveAttribute('aria-pressed', 'false');
  });

  it('cada pedido de "ver no mapa" leva a câmera ao nó, até o mesmo de antes; refazer a cena não leva', async () => {
    const id = nodeIds.file('src/Loja/Pedidos/Fechamento.cs');
    const { rerender } = render(view({ focusTarget: { id, seq: 1 } }));
    await waitFor(() => expect(fake.focus).toHaveBeenCalledTimes(1));
    expect(fake.focus).toHaveBeenCalledWith(id);

    rerender(view({ focusTarget: { id, seq: 1 }, selectedId: id }));
    await waitFor(() => expect(fake.setScene.mock.calls.at(-1)![0].selectedId).toBe(id));
    expect(fake.focus).toHaveBeenCalledTimes(1);

    rerender(view({ focusTarget: { id, seq: 2 }, selectedId: id }));
    await waitFor(() => expect(fake.focus).toHaveBeenCalledTimes(2));
  });

  it('os nós sem commit no período vão à cena como esmaecidos, sem sair de `visible`', async () => {
    const faded = new Set([nodeIds.module('legado')]);
    render(view({ faded }));

    await waitFor(() => expect(fake.setScene).toHaveBeenCalled());
    const model = fake.setScene.mock.calls.at(-1)![0];
    expect(model.faded).toBe(faded);
    expect(model.visible.has(nodeIds.module('legado'))).toBe(true);
  });

  it('passa a preferência de movimento ao renderizador', async () => {
    render(view({ reducedMotion: true }));

    await waitFor(() => expect(fake.create).toHaveBeenCalled());
    expect((fake.create.mock.calls[0]![0] as BrainRendererOptions).reducedMotion).toBe(true);
  });
});
