import { render, screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { MemoryRouter } from 'react-router';
import { describe, expect, it, vi } from 'vitest';

import { EngineError } from '@/shared/api';
import type { Resource } from '@/shared/hooks';
import { expectNoA11yViolations } from '@/test/a11y';

import { AppProviders } from '../../../providers';
import { PageTrailProvider } from '../page-header';
import { Disclosure, EmptyState, ErrorState, LoadingState, SuccessState } from '@mariliz/ui-kit';
import { PageSection } from '../page-section';
import { ResourceView } from '../resource-view';
import { Page } from './Page';

function renderInApp(ui: React.ReactNode) {
  return render(
    <AppProviders>
      <MemoryRouter>{ui}</MemoryRouter>
    </AppProviders>
  );
}

describe('Page', () => {
  it('tem um título de nível 1 e a frase de contexto logo abaixo', () => {
    renderInApp(
      <Page title="Portfólio" description="Os projetos abertos neste computador.">
        <p>conteúdo</p>
      </Page>
    );

    expect(screen.getByRole('heading', { level: 1, name: 'Portfólio' })).toBeInTheDocument();
    expect(screen.getByText('Os projetos abertos neste computador.')).toBeInTheDocument();
    expect(screen.getByText('conteúdo')).toBeInTheDocument();
  });

  it('aceita texto formatado na descrição, como um caminho em fonte monoespaçada', () => {
    renderInApp(<Page title="loja" description={<code>~\loja</code>} />);

    expect(screen.getByText('~\\loja').tagName).toBe('CODE');
  });

  it('guarda a explicação longa num "Como funciona" recolhido, que abre com o clique', async () => {
    renderInApp(<Page title="Nuvem" description="Conecte sua conta." details="A leitura é só de consulta." />);

    expect(screen.getByText('A leitura é só de consulta.')).not.toBeVisible();
    await userEvent.click(screen.getByText('Como funciona'));
    expect(screen.getByText('A leitura é só de consulta.')).toBeVisible();
  });

  it('sem detalhes, não desenha o "Como funciona"', () => {
    renderInApp(<Page title="Nuvem" description="Conecte sua conta." />);

    expect(screen.queryByText('Como funciona')).not.toBeInTheDocument();
  });

  it('mostra a trilha que o shell fornece', () => {
    renderInApp(
      <PageTrailProvider value={[{ label: 'Trabalho', to: '/projeto' }, { label: 'Harness' }]}>
        <Page title="Harness" />
      </PageTrailProvider>
    );

    const trail = screen.getByRole('navigation', { name: 'Trilha de navegação' });
    expect(within(trail).getByRole('link', { name: 'Trabalho' })).toHaveAttribute('href', '/projeto');
    expect(within(trail).getByText('Harness')).toBeInTheDocument();
  });

  it('a trilha própria da página vale mais que a do shell', () => {
    renderInApp(
      <PageTrailProvider value={[{ label: 'Do shell' }]}>
        <Page title="Tela" breadcrumb={[{ label: 'Própria' }]} />
      </PageTrailProvider>
    );

    expect(screen.getByText('Própria')).toBeInTheDocument();
    expect(screen.queryByText('Do shell')).not.toBeInTheDocument();
  });

  it('sem trilha não desenha a navegação', () => {
    renderInApp(<Page title="Início" />);

    expect(screen.queryByRole('navigation', { name: 'Trilha de navegação' })).not.toBeInTheDocument();
  });

  it('põe as ações ao lado do título', () => {
    renderInApp(<Page title="Execuções" actions={<button type="button">Atualizar</button>} />);

    expect(screen.getByRole('button', { name: 'Atualizar' })).toBeInTheDocument();
  });

  it('usa a coluna larga quando a tela pede width wide', () => {
    const { container } = renderInApp(
      <Page title="Execuções" width="wide">
        <p>lista</p>
      </Page>
    );

    expect(container.querySelector('[class*="wide"]')).not.toBeNull();
  });
});

describe('PageSection', () => {
  it('é uma região cujo nome é o título, sem id digitado à mão', () => {
    renderInApp(
      <>
        <PageSection title="Atividades">a</PageSection>
        <PageSection title="Riscos">b</PageSection>
      </>
    );

    const activities = screen.getByRole('region', { name: 'Atividades' });
    const risks = screen.getByRole('region', { name: 'Riscos' });
    expect(activities).not.toBe(risks);
    expect(within(activities).getByRole('heading', { level: 2, name: 'Atividades' })).toBeInTheDocument();
  });

  it('mostra a descrição e a ação ao lado do título', () => {
    renderInApp(
      <PageSection title="Perfil" description="O que o projeto usa." action={<button type="button">Atualizar</button>}>
        corpo
      </PageSection>
    );

    const section = screen.getByRole('region', { name: 'Perfil' });
    expect(within(section).getByText('O que o projeto usa.')).toBeInTheDocument();
    expect(within(section).getByRole('button', { name: 'Atualizar' })).toBeInTheDocument();
  });
});

describe('Estados de página', () => {
  it('carregando é uma região de estado', () => {
    renderInApp(<LoadingState>Lendo o portfólio…</LoadingState>);

    expect(screen.getByRole('status')).toHaveTextContent('Lendo o portfólio…');
    // A barra é só para quem vê: o leitor de tela fica com o texto.
    expect(within(screen.getByRole('status')).getByRole('progressbar', { hidden: true })).toHaveAttribute(
      'aria-hidden',
      'true'
    );
  });

  it('erro é um alerta e só oferece tentar de novo quando a leitura pode ser refeita', async () => {
    const retry = vi.fn();
    const { rerender } = renderInApp(<ErrorState>Não foi possível ler.</ErrorState>);
    expect(screen.getByRole('alert')).toHaveTextContent('Não foi possível ler.');
    expect(screen.queryByRole('button', { name: 'Tentar de novo' })).not.toBeInTheDocument();

    rerender(
      <AppProviders>
        <MemoryRouter>
          <ErrorState onRetry={retry}>Não foi possível ler.</ErrorState>
        </MemoryRouter>
      </AppProviders>
    );
    await userEvent.click(screen.getByRole('button', { name: 'Tentar de novo' }));

    expect(retry).toHaveBeenCalledTimes(1);
  });

  it('sucesso é uma região de estado, não um alerta', () => {
    renderInApp(<SuccessState>Conexão salva.</SuccessState>);

    expect(screen.getByRole('status')).toHaveTextContent('Conexão salva.');
    expect(screen.queryByRole('alert')).not.toBeInTheDocument();
  });

  it('vazio com ação mostra o próximo passo depois do texto', () => {
    renderInApp(<EmptyState action={<button type="button">Vincular</button>}>Nada vinculado.</EmptyState>);

    expect(screen.getByText('Nada vinculado.')).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Vincular' })).toBeInTheDocument();
  });

  it('vazio com título separa o que falta do detalhe', () => {
    renderInApp(
      <EmptyState title="Nenhuma execução ainda" action={<button type="button">Iniciar um pedido</button>}>
        Peça uma mudança para ver o acompanhamento aqui.
      </EmptyState>
    );

    expect(screen.getByText('Nenhuma execução ainda')).toBeInTheDocument();
    expect(screen.getByText(/Peça uma mudança/)).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Iniciar um pedido' })).toBeInTheDocument();
  });

  it('vazio não é alerta nem carregando', () => {
    renderInApp(<EmptyState>Nenhum item ainda.</EmptyState>);

    expect(screen.getByText('Nenhum item ainda.')).toBeInTheDocument();
    expect(screen.queryByRole('alert')).not.toBeInTheDocument();
    expect(screen.queryByRole('status')).not.toBeInTheDocument();
  });

  it('não tem violações estruturais de acessibilidade', async () => {
    const { container } = renderInApp(
      <Page title="Tela" description="Contexto.">
        <PageSection title="Seção">
          <LoadingState>Lendo…</LoadingState>
          <ErrorState onRetry={() => undefined}>Falhou.</ErrorState>
        </PageSection>
      </Page>
    );

    await expectNoA11yViolations(container);
  });
});

describe('Disclosure', () => {
  it('começa fechado, abre e fecha com o clique no título e é o <details> do navegador', async () => {
    renderInApp(
      <Disclosure summary="Como é calculado">
        <p>a conta</p>
      </Disclosure>
    );
    const summary = screen.getByText('Como é calculado');
    const details = summary.closest('details')!;

    expect(details).not.toHaveAttribute('open');
    await userEvent.click(summary);
    expect(details).toHaveAttribute('open');
    expect(within(details).getByText('a conta')).toBeInTheDocument();
    await userEvent.click(summary);
    expect(details).not.toHaveAttribute('open');
  });

  it('abre já quando pedido, e aceita texto formatado no título', () => {
    renderInApp(
      <Disclosure summary={<>Arquivos ({3})</>} defaultOpen>
        <p>lista</p>
      </Disclosure>
    );

    expect(screen.getByText('Arquivos (3)').closest('details')).toHaveAttribute('open');
  });

  it('o título recebe o foco do teclado; ativá-lo é do navegador, que abre o <details> com Enter e espaço', async () => {
    renderInApp(<Disclosure summary="Detalhes">conteúdo</Disclosure>);

    await userEvent.tab();

    expect(screen.getByText('Detalhes')).toHaveFocus();
  });

  it('não tem violações estruturais de acessibilidade', async () => {
    const { container } = renderInApp(
      <Disclosure summary="Detalhes técnicos" defaultOpen>
        <p>conteúdo</p>
      </Disclosure>
    );

    await expectNoA11yViolations(container);
  });
});

describe('ResourceView', () => {
  const view = (resource: Resource<string>) =>
    renderInApp(
      <ResourceView resource={resource} loading="Lendo…" fallbackError="Falhou." onRetry={() => undefined}>
        {(value) => <p>pronto: {value}</p>}
      </ResourceView>
    );

  it('lendo: mostra o esqueleto com o que está lendo e não chama o conteúdo', () => {
    view({ status: 'loading' });

    expect(screen.getByRole('status')).toHaveTextContent('Lendo…');
    expect(screen.getByRole('status').querySelectorAll('[aria-hidden="true"]').length).toBeGreaterThan(0);
    expect(screen.queryByText(/pronto/)).not.toBeInTheDocument();
  });

  it('lendo com skeleton customizado: usa o que a tela passou', () => {
    renderInApp(
      <ResourceView
        resource={{ status: 'loading' }}
        loading="Lendo…"
        fallbackError="Falhou."
        skeleton={<p role="status">Esqueleto da tela</p>}
      >
        {() => <p>pronto</p>}
      </ResourceView>
    );

    expect(screen.getByRole('status')).toHaveTextContent('Esqueleto da tela');
  });

  it('pronto: entrega o valor ao conteúdo', () => {
    view({ status: 'ready', value: 'dados' });

    expect(screen.getByText('pronto: dados')).toBeInTheDocument();
    expect(screen.queryByRole('status')).not.toBeInTheDocument();
  });

  it('falhou com explicação do motor: mostra a explicação do motor', () => {
    view({ status: 'error', error: new EngineError('INTEGRATION_AUTH_FAILED', 'O provedor recusou a credencial.') });

    expect(screen.getByRole('alert')).toHaveTextContent('O provedor recusou a credencial.');
  });

  it('falhou numa leitura que sabe se refazer: oferece "Tentar de novo" sem a tela passar onRetry', async () => {
    const reload = vi.fn();
    renderInApp(
      <ResourceView
        resource={{ status: 'error', error: new Error('x'), reload }}
        loading="Lendo…"
        fallbackError="Falhou."
      >
        {() => <p>pronto</p>}
      </ResourceView>
    );

    await userEvent.click(screen.getByRole('button', { name: /tentar de novo/i }));

    expect(reload).toHaveBeenCalledTimes(1);
  });

  it('falhou sem como refazer: não mostra botão', () => {
    renderInApp(
      <ResourceView resource={{ status: 'error', error: new Error('x') }} loading="Lendo…" fallbackError="Falhou.">
        {() => <p>pronto</p>}
      </ResourceView>
    );

    expect(screen.queryByRole('button', { name: /tentar de novo/i })).not.toBeInTheDocument();
  });

  it('falhou sem explicação: mostra o texto de quem chamou, nunca o erro cru', () => {
    view({ status: 'error', error: new Error('stack trace interno') });

    expect(screen.getByRole('alert')).toHaveTextContent('Falhou.');
    expect(screen.getByRole('alert')).not.toHaveTextContent('stack trace interno');
  });
});
