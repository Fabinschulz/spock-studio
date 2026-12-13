import { render, screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';

import { expectNoA11yViolations } from '@/test/a11y';

import { ProviderLogo } from './atoms/provider-logo';
import { hasProviderLogo, PROVIDER_LOGOS } from './atoms/provider-logo/provider-logos';
import { RatioMeter } from './atoms/ratio-meter';
import { StatusLabel } from './atoms/status-label';
import { CatalogCard } from './molecules/catalog-card';
import { CollapsibleSection } from './molecules/collapsible-section';
import { MetricGrid, MetricItem } from './molecules/metric-grid';
import { MetricInsight } from './molecules/metric-insight';
import { PathList } from './molecules/path-list';
import { AgentPrompt } from './molecules/agent-prompt';
import { StageTimeline } from './molecules/stage-timeline';
import { StepList } from './molecules/step-list';

describe('ProviderLogo', () => {
  it('todo provedor com marca no conjunto tem um desenho e é decorativo: o nome vem escrito ao lado', () => {
    for (const id of Object.keys(PROVIDER_LOGOS)) {
      const { container, unmount } = render(<ProviderLogo provider={id} />);
      expect(container.querySelector('svg path')?.getAttribute('d')).toBeTruthy();
      expect(container.firstElementChild).toHaveAttribute('aria-hidden', 'true');
      unmount();
    }
  });

  it('as marcas pretas na origem herdam a cor do texto, e as coloridas mantêm a da marca', () => {
    const { container, rerender } = render(<ProviderLogo provider="github" />);
    expect(container.querySelector('path')).toHaveAttribute('fill', 'currentColor');

    rerender(<ProviderLogo provider="azure" />);
    expect(container.querySelector('path')).toHaveAttribute('fill', '#0078D4');
  });

  it('sem marca para o provedor, mostra o ícone de reserva e não um desenho inventado', () => {
    expect(hasProviderLogo('compatible')).toBe(false);
    const { container } = render(<ProviderLogo provider="compatible" fallback={<span data-testid="reserva" />} />);

    expect(screen.getByTestId('reserva')).toBeInTheDocument();
    expect(container.querySelector('svg path[fill]')).toBeNull();
  });

  it('um id herdado do protótipo do objeto (toString) não é tomado por marca', () => {
    expect(hasProviderLogo('toString')).toBe(false);
  });
});

describe('StatusLabel', () => {
  it('diz o estado em texto; o ponto de cor é só reforço e some para o leitor de tela', () => {
    const { container } = render(<StatusLabel tone="warning">Conferir de novo</StatusLabel>);

    expect(screen.getByText('Conferir de novo')).toBeInTheDocument();
    expect(container.querySelector('[aria-hidden="true"]')).not.toBeNull();
  });
});

describe('MetricGrid', () => {
  it('é uma lista nomeada de indicadores, com a dica só quando há', async () => {
    const { container } = render(
      <MetricGrid aria-label="Resumo">
        <MetricItem label="Arquivos" value={12} hint="de 20 permitidos" />
        <MetricItem label="Avisos" value={0} />
      </MetricGrid>
    );

    const items = within(screen.getByRole('list', { name: 'Resumo' })).getAllByRole('listitem');
    expect(items[0]).toHaveTextContent('Arquivos12de 20 permitidos');
    expect(items[1]).toHaveTextContent('Avisos0');
    await expectNoA11yViolations(container);
  });
});

describe('StageTimeline', () => {
  it('numera as etapas em ordem e mostra o estado de cada uma', () => {
    render(
      <StageTimeline
        aria-label="Ciclo"
        stages={[
          { id: 'a', label: 'Plano', status: <StatusLabel tone="info">Só analisa</StatusLabel>, tone: 'info' },
          { id: 'b', label: 'Aplicação', status: <StatusLabel tone="danger">Muda a nuvem</StatusLabel>, tone: 'danger' }
        ]}
      />
    );

    const [first, second] = within(screen.getByRole('list', { name: 'Ciclo' })).getAllByRole('listitem');
    expect(first).toHaveTextContent('1PlanoSó analisa');
    expect(second).toHaveTextContent('2AplicaçãoMuda a nuvem');
  });

  it('marca a etapa atual com aria-current=step', () => {
    render(
      <StageTimeline
        aria-label="Ciclo"
        currentId="b"
        stages={[
          { id: 'a', label: 'Plano', tone: 'success' },
          { id: 'b', label: 'Aplicação', tone: 'info' }
        ]}
      />
    );

    const items = within(screen.getByRole('list', { name: 'Ciclo' })).getAllByRole('listitem');
    expect(items[0]).not.toHaveAttribute('aria-current');
    expect(items[1]).toHaveAttribute('aria-current', 'step');
  });
});

describe('StepList', () => {
  it('numera as etapas em ordem, com o que fazer e a ação de cada uma', async () => {
    const { container } = render(
      <StepList
        aria-label="Roteiro"
        steps={[
          { id: 'a', title: 'Abra o agente', description: 'Com o MCP.' },
          { id: 'b', title: 'Cole o pedido', content: <button type="button">Copiar</button> }
        ]}
      />
    );

    const [first, second] = within(screen.getByRole('list', { name: 'Roteiro' })).getAllByRole('listitem');
    expect(first).toHaveTextContent('1Abra o agenteCom o MCP.');
    expect(within(second!).getByRole('button', { name: 'Copiar' })).toBeInTheDocument();
    await expectNoA11yViolations(container);
  });
});

describe('AgentPrompt', () => {
  it('é uma figura nomeada com o texto exato do pedido e as ferramentas do Spock em destaque', async () => {
    const prompt = 'Use spock_x_prepare.\nConfira com spock_x_check.';
    const { container } = render(<AgentPrompt prompt={prompt} />);

    const figure = screen.getByRole('figure', { name: 'Pedido para o agente' });
    expect(figure.querySelector('pre')?.textContent).toBe(prompt);
    expect([...figure.querySelectorAll('pre code')].map((code) => code.textContent)).toEqual([
      'spock_x_prepare',
      'spock_x_check'
    ]);
    await expectNoA11yViolations(container);
  });
});

describe('CollapsibleSection', () => {
  it('começa fechada, diz quanto há e abre ao ativar o resumo', async () => {
    render(
      <CollapsibleSection title="Arquivos ignorados" count={3} countLabel="3 arquivos ignorados">
        <p>conteúdo técnico</p>
      </CollapsibleSection>
    );

    const details = screen.getByText('conteúdo técnico').closest('details')!;
    expect(details).not.toHaveAttribute('open');
    expect(screen.getByText('Arquivos ignorados')).toBeInTheDocument();

    await userEvent.click(screen.getByText('Arquivos ignorados'));
    expect(details).toHaveAttribute('open');
  });
});

describe('PathList', () => {
  const items = Array.from({ length: 12 }, (_, index) => ({ path: `src/arquivo-${index + 1}.cs` }));

  beforeEach(() => {
    Object.defineProperty(navigator, 'clipboard', { configurable: true, value: { writeText: vi.fn() } });
  });
  afterEach(() => vi.restoreAllMocks());

  it('mostra só os primeiros caminhos e revela o resto a pedido', async () => {
    render(<PathList aria-label="Arquivos" items={items} initialCount={5} />);

    expect(within(screen.getByRole('list', { name: 'Arquivos' })).getAllByRole('listitem')).toHaveLength(5);

    await userEvent.click(screen.getByRole('button', { name: 'Mostrar todos (12)' }));
    expect(within(screen.getByRole('list', { name: 'Arquivos' })).getAllByRole('listitem')).toHaveLength(12);

    await userEvent.click(screen.getByRole('button', { name: 'Mostrar menos' }));
    expect(within(screen.getByRole('list', { name: 'Arquivos' })).getAllByRole('listitem')).toHaveLength(5);
  });

  it('copia o caminho da linha e, pelo botão da lista, todos os caminhos', async () => {
    render(<PathList aria-label="Arquivos" items={items.slice(0, 2)} />);

    await userEvent.click(screen.getByRole('button', { name: 'Copiar src/arquivo-2.cs' }));
    expect(navigator.clipboard.writeText).toHaveBeenLastCalledWith('src/arquivo-2.cs');
    expect(await screen.findByText('Copiado')).toBeInTheDocument();

    await userEvent.click(screen.getByRole('button', { name: 'Copiar lista' }));
    expect(navigator.clipboard.writeText).toHaveBeenLastCalledWith('src/arquivo-1.cs\nsrc/arquivo-2.cs');
  });

  it('o detalhe de cada caminho aparece embaixo dele, sem mudar o que se copia', async () => {
    render(<PathList aria-label="Arquivos" items={[{ path: 'src/a.ts', detail: 'import @/features/b/card' }]} />);

    expect(screen.getByRole('listitem')).toHaveTextContent('src/a.tsimport @/features/b/card');
    await userEvent.click(screen.getByRole('button', { name: 'Copiar src/a.ts' }));
    expect(navigator.clipboard.writeText).toHaveBeenLastCalledWith('src/a.ts');
  });

  it('quando a lista é um recorte, diz de quanto', () => {
    render(<PathList aria-label="Arquivos" items={items.slice(0, 3)} total={1200} />);

    expect(screen.getByText('3 de 1.200')).toBeInTheDocument();
  });
});

describe('CatalogCard', () => {
  it('a seleção e a ação são irmãs: o botão de selecionar não contém o botão da ação', async () => {
    const onSelect = vi.fn();
    render(
      <ul>
        <CatalogCard
          icon={<ProviderLogo provider="github" />}
          title="GitHub da equipe"
          description="Serviço · octo"
          badge={<StatusLabel tone="success">Conectada</StatusLabel>}
          onSelect={onSelect}
          action={<button type="button">Gerenciar</button>}
        />
      </ul>
    );

    const select = screen.getByRole('button', { name: /GitHub da equipe/ });
    expect(select).toHaveTextContent('Conectada');
    expect(select).not.toContainElement(screen.getByRole('button', { name: 'Gerenciar' }));

    await userEvent.click(select);
    expect(onSelect).toHaveBeenCalledOnce();
  });

  it('sem seleção, é um item estático com nome e ação', () => {
    render(
      <CatalogCard
        title="AWS"
        description="Consulta somente leitura"
        action={<button type="button">Adicionar</button>}
      />
    );

    expect(screen.getByRole('article', { name: 'AWS' })).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Adicionar' })).toBeInTheDocument();
  });
});

describe('RatioMeter', () => {
  it('é um medidor de 0 a 1 com nome e valor legíveis, e limita o que passa das pontas', () => {
    render(<RatioMeter value={1.4} label="Recall" valueText="1,400" />);

    const meter = screen.getByRole('meter', { name: 'Recall' });
    expect(meter).toHaveAttribute('aria-valuenow', '1');
    expect(meter).toHaveAttribute('aria-valuetext', '1,400');
  });
});

describe('MetricInsight', () => {
  const metric = (
    <ul>
      <MetricInsight
        label="Recall@5"
        value="0,585"
        ratio={0.585}
        reading="Em média, cada pergunta teve 0,585 dos arquivos esperados."
        meaning="A parte dos esperados que apareceu."
        references={[
          { at: '0,000', text: 'nenhum apareceu' },
          { at: '1,000', text: 'todos apareceram' }
        ]}
        limits="Vale só para estas perguntas."
        change={{ tone: 'success', text: 'Subiu 0,100 desde a medição anterior.' }}
      />
    </ul>
  );

  it('mostra o número, a leitura e a variação em texto; o que explica a métrica fica sob demanda', () => {
    render(metric);

    expect(screen.getByRole('heading', { name: 'Recall@5' })).toBeInTheDocument();
    expect(screen.getByText('0,585')).toBeInTheDocument();
    expect(screen.getByText(/Em média, cada pergunta/)).toBeInTheDocument();
    expect(screen.getByText('Subiu 0,100 desde a medição anterior.')).toBeInTheDocument();
    expect(screen.getByRole('meter', { name: 'Recall@5' })).toBeInTheDocument();
    expect(screen.getByText('Como ler').closest('details')).not.toHaveAttribute('open');
  });

  it('a escala traz âncoras com nome acessível', async () => {
    render(metric);
    await userEvent.click(screen.getByText('Como ler'));

    const scale = screen.getByLabelText('Escala de Recall@5');
    expect(within(scale).getByText('1,000')).toBeInTheDocument();
    expect(screen.getByText('Vale só para estas perguntas.')).toBeInTheDocument();
  });

  it('sem detalhes não desenha o "Como ler"', () => {
    render(
      <ul>
        <MetricInsight label="X" value="1" reading="Uma frase." />
      </ul>
    );
    expect(screen.queryByText('Como ler')).not.toBeInTheDocument();
  });

  it('não tem violações de acessibilidade', async () => {
    const { container } = render(metric);
    await expectNoA11yViolations(container);
  });
});
