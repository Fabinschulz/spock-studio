import architectureFixture from '@contracts/fixtures/engineering/architecture.json';
import modernizationFixture from '@contracts/fixtures/engineering/modernization.json';
import completeFixture from '@contracts/fixtures/engineering/modernization-complete.json';
import destinationFixture from '@contracts/fixtures/engineering/modernization-destination.json';
import gatesFixture from '@contracts/fixtures/engineering/modernization-gates.json';
import pairsFixture from '@contracts/fixtures/engineering/modernization-pairs.json';
import parityFixture from '@contracts/fixtures/engineering/modernization-parity.json';
import upgradeFixture from '@contracts/fixtures/engineering/modernization-upgrade.json';
import { render, screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { MemoryRouter } from 'react-router';
import { describe, expect, it, vi } from 'vitest';

import type { EngineClient } from '@/shared/api';
import { AppProviders } from '@/shared/components';
import { expectNoA11yViolations } from '@/test/a11y';

import { ArchitecturePage } from '../architecture-page';
import { assessmentAgentPrompt } from '../components/architecture/architecture-assessment-section';

const project = { projectId: 'p-000000000001', displayName: 'Svc', displayPath: '~\\Svc' };

const withoutPlan = {
  modernization: { ...modernizationFixture.modernization, plan: null, steps: [] }
};

const noDestination = {
  destination: { ...destinationFixture.destination, current: null, previous: [], previousTotal: 0 }
};

/** Cada método tem a própria fila de respostas; a última se repete. */
function clientWith(
  architecture: unknown[],
  modernization: unknown[] = [withoutPlan],
  others: Record<string, unknown[]> = {}
) {
  const queues: Record<string, unknown[]> = {
    'project.architecture': [...architecture],
    'modernization.plan': [...modernization],
    'modernization.decide': [...modernization],
    'modernization.destination.get': [noDestination],
    'modernization.pair.list': [pairsFixture],
    'modernization.parity.get': [parityFixture],
    ...others
  };
  const request = vi.fn(async (method: string, _params: unknown, schema: { parse(value: unknown): unknown }) => {
    const queue = queues[method];
    if (!queue) throw new Error(`método inesperado: ${method}`);
    return schema.parse(queue.length > 1 ? queue.shift() : queue[0]);
  });
  return { client: { request, onEvent: vi.fn() } as unknown as EngineClient, request };
}

const renderPage = (client: EngineClient) =>
  render(
    <AppProviders>
      <MemoryRouter>
        <ArchitecturePage client={client} project={project} />
      </MemoryRouter>
    </AppProviders>
  );

/** As áreas são painéis da lista lateral: o item leva o nome e, quando lido, um resumo. */
const openArea = (name: string) => userEvent.click(screen.getByRole('button', { name: new RegExp(`^${name}`) }));

const withoutAssessment = {
  architecture: { ...architectureFixture.architecture, assessment: null }
};

describe('Arquitetura do projeto', () => {
  it('abre na avaliação do agente: sem avaliação gravada, mostra o pedido e onde ele grava', async () => {
    const { client, request } = clientWith([withoutAssessment]);
    const { container } = renderPage(client);

    expect(await screen.findByLabelText('Pedido para o agente')).toHaveTextContent(
      'spock_architecture_assessment_prepare'
    );
    expect(screen.getByText('Avaliação do agente · Svc')).toBeVisible();
    expect(screen.getByText('Sem avaliação ainda')).toBeVisible();
    expect(screen.getByText('.spock/architecture-assessment.json')).toBeInTheDocument();
    const steps = within(screen.getByRole('list', { name: 'Passos para pedir a avaliação' })).getAllByRole('listitem');
    expect(steps.map((step) => step.querySelector('p')?.textContent)).toEqual([
      'Abra o seu agente',
      'Cole este pedido',
      'O agente grava a avaliação',
      'Confira o resultado aqui'
    ]);
    expect(screen.queryByLabelText('Avaliação gravada')).not.toBeInTheDocument();
    expect(request).toHaveBeenCalledWith('project.architecture', { projectId: project.projectId }, expect.anything());
    await expectNoA11yViolations(container);
  });

  it('a análise do Spock é outra área: mostra a violação de direção com a evidência', async () => {
    const { client } = clientWith([withoutAssessment]);
    const { container } = renderPage(client);
    await screen.findByLabelText('Pedido para o agente');
    expect(screen.queryByLabelText('Violações de direção')).not.toBeInTheDocument();

    await openArea('Análise do Spock');

    const violations = await screen.findByLabelText('Violações de direção');
    expect(violations).toHaveTextContent('Svc.Application (aplicação) depende de Svc.Infrastructure (infraestrutura)');
    expect(violations).toHaveTextContent('Direção de dependência');
    expect(violations).not.toHaveTextContent('dependency-direction');
    expect(screen.queryByLabelText('Pedido para o agente')).not.toBeInTheDocument();
    await expectNoA11yViolations(container);
  });

  it('a análise abre com o resumo e cada violação mostra origem, destino e o arquivo com a referência', async () => {
    const { client } = clientWith([withoutAssessment]);
    renderPage(client);
    await openArea('Análise do Spock');

    const summary = await screen.findByRole('list', { name: 'Resumo da análise' });
    const [projects, violations, facts] = within(summary).getAllByRole('listitem');
    expect(projects).toHaveTextContent('Projetos analisados4');
    expect(projects).toHaveTextContent('4 .NET · 0 frontends');
    expect(violations).toHaveTextContent('Violações de direção1');
    expect(violations).toHaveTextContent('1 regra · 1 arquivo');
    expect(facts).toHaveTextContent('Tamanho e testes1');

    const card = within(screen.getByLabelText('Violações de direção')).getAllByRole('listitem')[0]!;
    expect(card).toHaveTextContent('OrigemSvc.Applicationaplicação');
    expect(card).toHaveTextContent('DestinoSvc.Infrastructureinfraestrutura');
    const files = within(card).getByRole('list', { name: /^Arquivos envolvidos/ });
    expect(files).toHaveTextContent('Svc.Application/Svc.Application.csproj');
    expect(files).toHaveTextContent('ProjectReference=Svc.Infrastructure/Svc.Infrastructure.csproj');

    expect(screen.getByLabelText('Tamanho e testes')).toHaveTextContent('Nenhum projeto de teste .NET');
    expect(screen.getByLabelText('Projetos .NET')).toHaveTextContent('Svc.Apihost');
  });

  it('a busca e o filtro por regra recortam os achados, e limpar devolve tudo', async () => {
    const { client } = clientWith([withoutAssessment]);
    renderPage(client);
    await openArea('Análise do Spock');
    await screen.findByLabelText('Violações de direção');

    await userEvent.click(screen.getByRole('button', { name: 'Projeto sem teste 1' }));
    expect(screen.queryByLabelText('Violações de direção')).not.toBeInTheDocument();
    expect(screen.getByLabelText('Tamanho e testes')).toBeInTheDocument();
    expect(screen.getByText('1 achado neste filtro')).toBeInTheDocument();

    await userEvent.click(screen.getByRole('button', { name: 'Todas 2' }));
    await userEvent.type(screen.getByRole('searchbox', { name: 'Buscar nos achados' }), 'ProjectReference');
    expect(screen.getByLabelText('Violações de direção')).toBeInTheDocument();
    expect(screen.queryByLabelText('Tamanho e testes')).not.toBeInTheDocument();

    await userEvent.type(screen.getByRole('searchbox', { name: 'Buscar nos achados' }), ' inexistente');
    expect(screen.getByText('Nenhum achado neste filtro')).toBeInTheDocument();
    await userEvent.click(screen.getByRole('button', { name: 'Limpar filtros' }));
    expect(screen.getByLabelText('Violações de direção')).toBeInTheDocument();
    expect(screen.getByLabelText('Tamanho e testes')).toBeInTheDocument();
  });

  it('copiar o pedido confirma na tela; se a área de transferência recusa, diz como copiar à mão', async () => {
    const writeText = vi.fn().mockResolvedValueOnce(undefined).mockRejectedValueOnce(new Error('negado'));
    Object.defineProperty(navigator, 'clipboard', { configurable: true, value: { writeText } });
    const { client } = clientWith([withoutAssessment]);
    renderPage(client);

    await userEvent.click(await screen.findByRole('button', { name: 'Copiar pedido' }));
    expect(writeText).toHaveBeenLastCalledWith(assessmentAgentPrompt);
    expect(await screen.findByRole('button', { name: 'Copiado' })).toBeInTheDocument();
    expect(screen.getByText('Pedido copiado. Cole no seu agente.')).toBeInTheDocument();

    await userEvent.click(screen.getByRole('button', { name: 'Copiado' }));
    expect(await screen.findByText(/Não foi possível copiar sozinho/)).toBeInTheDocument();
  });

  it('a lista lateral diz o que cada leitura trouxe, e só depois de lida', async () => {
    const { client } = clientWith([architectureFixture], [modernizationFixture]);
    renderPage(client);

    const nav = screen.getByRole('navigation', { name: 'Áreas de arquitetura' });
    expect(within(nav).getByRole('button', { name: 'Avaliação do agente' })).toBeInTheDocument();
    expect(
      await within(nav).findByRole('button', { name: /^Avaliação do agente.*Conferida · 1 divergência/ })
    ).toHaveAttribute('aria-current', 'true');
    expect(within(nav).getByRole('button', { name: /^Análise do Spock.*violação de direção/ })).toBeInTheDocument();
    expect(
      await within(nav).findByRole('button', { name: /^Plano de modernização.*passos? · 1 aguarda você/ })
    ).toBeInTheDocument();
  });

  it('ao abrir, a arquitetura e o plano são lidos uma vez cada; trocar de área não lê de novo', async () => {
    const { client, request } = clientWith([architectureFixture], [modernizationFixture]);
    renderPage(client);
    await screen.findByLabelText('Avaliação gravada');

    await openArea('Análise do Spock');
    await openArea('Plano de modernização');
    await screen.findByLabelText('Plano gravado');

    const calls = request.mock.calls.map(([method]) => method);
    expect(calls.filter((method) => method === 'project.architecture')).toHaveLength(1);
    expect(calls.filter((method) => method === 'modernization.plan')).toHaveLength(1);
  });

  it('a paridade é uma área ao lado do plano: só lê o par e os estados quando a pessoa abre', async () => {
    const { client, request } = clientWith([architectureFixture], [modernizationFixture]);
    const { container } = renderPage(client);
    await screen.findByLabelText('Avaliação gravada');

    const nav = screen.getByRole('navigation', { name: 'Áreas de arquitetura' });
    expect(
      within(nav)
        .getAllByRole('button')
        .map((button) => button.textContent)
    ).toEqual([
      expect.stringMatching(/^Avaliação do agente/),
      expect.stringMatching(/^Análise do Spock/),
      expect.stringMatching(/^Plano de modernização/),
      'Paridade'
    ]);
    const called = () => request.mock.calls.map(([method]) => method);
    expect(called()).not.toContain('modernization.pair.list');

    await userEvent.click(within(nav).getByRole('button', { name: 'Paridade' }));

    expect(await screen.findByRole('region', { name: 'Relatório da paridade' })).toBeVisible();
    expect(screen.getByRole('region', { name: 'Funcionalidades do legado' })).toBeVisible();
    expect(called()).toContain('modernization.parity.get');
    expect(screen.queryByLabelText('Avaliação gravada')).not.toBeInTheDocument();
    await expectNoA11yViolations(container);
  });

  it('a avaliação que o agente gravou aparece por classificação, com arquivos, referências e próximo passo', async () => {
    const { client } = clientWith([architectureFixture]);
    renderPage(client);

    const assessment = await screen.findByLabelText('Avaliação gravada');
    expect(assessment).toHaveTextContent('Conferida pelo Spock');
    const risks = within(assessment).getByLabelText('Divergências de risco');
    expect(within(risks).getByRole('heading', { name: 'Aplicação referencia a infraestrutura' })).toBeInTheDocument();
    expect(risks).toHaveTextContent('D1Aplicação referencia a infraestrutura');
    expect(risks).toHaveTextContent('Próximo passoCriar a interface do repositório');
    expect(within(risks).getByText('Svc.Application/Pedidos/CriarPedido.cs:2')).toBeInTheDocument();
    expect(within(risks).getByText('REF-N1')).toBeInTheDocument();
    expect(within(risks).getByText('Direção de dependência')).toBeInTheDocument();
    expect(within(risks).queryByText('dependency-direction')).not.toBeInTheDocument();
    expect(
      within(screen.getByRole('list', { name: 'Resumo da avaliação' })).getAllByRole('listitem')[0]
    ).toHaveTextContent('Risco11 divergência');
    expect(within(assessment).queryByLabelText('Divergências de custo')).not.toBeInTheDocument();
    expect(within(assessment).getByLabelText('Convenções do projeto')).toHaveTextContent('Um projeto por camada');
  });

  it('o que o Spock não conseguiu conferir aparece antes das divergências, e ler de novo pega a versão nova', async () => {
    const failing = structuredClone(architectureFixture);
    const failingChecks = failing.architecture.assessment.checks.map((check) =>
      check.id === 'references-exist' ? { ...check, passed: false, detail: 'REF-Z99' } : check
    );
    const broken = {
      architecture: {
        ...failing.architecture,
        assessment: { ...failing.architecture.assessment, checks: failingChecks, valid: false }
      }
    };
    const { client, request } = clientWith([broken, architectureFixture]);
    renderPage(client);

    const checks = await screen.findByLabelText('Verificações da avaliação');
    expect(checks).toHaveTextContent('Toda referência citada existe na pasta Organização (REF-Z99)');
    expect(screen.getByText('1 verificação(ões) falhando')).toBeInTheDocument();

    await userEvent.click(screen.getAllByRole('button', { name: 'Ler de novo' })[0]!);
    expect(await screen.findByText('Conferida pelo Spock')).toBeInTheDocument();
    expect(request.mock.calls.filter(([method]) => method === 'project.architecture')).toHaveLength(2);
  });
});

describe('Plano de modernização', () => {
  const approvedBoth = {
    modernization: {
      ...modernizationFixture.modernization,
      steps: modernizationFixture.modernization.steps.map((step) => ({
        ...step,
        status: 'approved',
        decisionId: 'dec-000000000002',
        recordedAt: step.recordedAt ?? '2026-11-24T12:05:00+00:00'
      }))
    }
  };

  it('sem plano, mostra o pedido para o agente e onde ele grava', async () => {
    const { client } = clientWith([architectureFixture]);
    renderPage(client);
    await screen.findByLabelText('Avaliação gravada');
    await openArea('Plano de modernização');

    expect(await screen.findByText('Não criado')).toBeInTheDocument();
    expect(screen.getAllByText('.spock/modernization-plan.json').length).toBeGreaterThan(0);
    expect(screen.getByLabelText('Pedido para o agente')).toHaveTextContent('spock_modernization_plan_prepare');
    expect(screen.getByLabelText('Como pedir o plano')).toBeInTheDocument();
    expect(screen.queryByLabelText('Plano gravado')).not.toBeInTheDocument();
  });

  it('mostra a caracterização e cada passo com a divergência que trata, como se desfaz e a decisão', async () => {
    const { client } = clientWith([architectureFixture], [modernizationFixture]);
    const { container } = renderPage(client);
    await openArea('Plano de modernização');

    expect(await screen.findByText('Aguardando aprovação')).toBeInTheDocument();
    const plan = await screen.findByLabelText('Plano gravado');
    expect(plan).toHaveTextContent('Conferido pelo Spock');
    expect(within(plan).getByLabelText('Caracterização')).toHaveTextContent('POST /pedidos cria o pedido');
    const first = within(plan).getByLabelText('Passo S1');
    expect(first).toHaveTextContent('Aprovado');
    await userEvent.click(within(first).getByText('Prender o comportamento de hoje'));
    expect(first).toHaveTextContent('D2 Sem testes');
    expect(first).toHaveTextContent('Apagar o projeto Svc.Tests.');
    const second = within(plan).getByLabelText('Passo S2');
    expect(second).toHaveTextContent('Aguardando você');
    expect(second).toHaveTextContent('depende de S1');
    await expectNoA11yViolations(container);
  });

  it('aprovar um passo manda a decisão com o motivo e mostra o novo estado', async () => {
    const { client, request } = clientWith([architectureFixture], [modernizationFixture, approvedBoth]);
    renderPage(client);
    await openArea('Plano de modernização');

    const second = await screen.findByLabelText('Passo S2');
    await userEvent.type(within(second).getByLabelText('Motivo da decisão de S2 (opcional)'), 'Teste de S1 já passa.');
    await userEvent.click(within(second).getByRole('button', { name: 'Aprovar S2' }));

    expect(request).toHaveBeenCalledWith(
      'modernization.decide',
      { projectId: project.projectId, stepId: 'S2', decision: 'approved', rationale: 'Teste de S1 já passa.' },
      expect.anything()
    );
    expect(await screen.findByText('S2 aprovado e registrado nas decisões do projeto.')).toBeInTheDocument();
  });

  // O plano da fixture de conclusão antes de a pessoa concluir: o segundo passo entrega uma funcionalidade do legado.
  const linkedPlan = {
    modernization: {
      ...completeFixture.modernization,
      steps: completeFixture.modernization.steps.map((step) => ({ ...step, completion: null }))
    }
  };

  it('plano sem vínculo com funcionalidade não lê portões e diz "Sem dado" na funcionalidade do passo', async () => {
    const { client, request } = clientWith([architectureFixture], [modernizationFixture]);
    renderPage(client);
    await openArea('Plano de modernização');

    const first = await screen.findByLabelText('Passo S1');
    await userEvent.click(within(first).getByText('Prender o comportamento de hoje'));

    expect(within(first).getByText('Funcionalidade').nextElementSibling).toHaveTextContent('Sem dado');
    expect(within(first).queryByLabelText('Portões de S1')).not.toBeInTheDocument();
    expect(request.mock.calls.map(([method]) => method)).not.toContain('modernization.gates');
  });

  it('passo que entrega uma funcionalidade mostra os quatro portões e a pessoa conclui com confirmação', async () => {
    const { client, request } = clientWith([architectureFixture], [linkedPlan, completeFixture], {
      'modernization.gates': [gatesFixture, { gates: completeFixture.gates }],
      'modernization.complete': [completeFixture]
    });
    const { container } = renderPage(client);
    await openArea('Plano de modernização');

    const second = await screen.findByLabelText('Passo S2');
    await userEvent.click(within(second).getByText('Interface do repositório'));
    const gates = await within(second).findByLabelText('Portões de S2');

    expect(within(second).getByText('Funcionalidade').nextElementSibling).toHaveTextContent(
      '/entrar · Implementado, validado'
    );
    expect(gates).toHaveTextContent('4 de 4 portões passam');
    expect(
      within(gates)
        .getAllByRole('listitem')
        .map((item) => item.querySelector('span span')?.textContent)
    ).toEqual(['Contrato compatível', 'Comportamento observado', 'Verificações do projeto', 'Revisão humana']);
    expect(gates).toHaveTextContent('2 cenário(s) verdes no legado e no moderno, nenhum divergente.');
    await expectNoA11yViolations(container);

    // Concluir pede confirmação: o primeiro clique não manda nada ao motor.
    await userEvent.click(within(gates).getByRole('button', { name: 'Concluir S2' }));
    expect(request.mock.calls.map(([method]) => method)).not.toContain('modernization.complete');
    await userEvent.click(await within(second).findByRole('button', { name: 'Concluir' }));

    expect(request).toHaveBeenCalledWith(
      'modernization.complete',
      { projectId: project.projectId, stepId: 'S2' },
      expect.anything()
    );
    expect(await screen.findByText('S2 concluído e registrado nas decisões do projeto.')).toBeInTheDocument();
    const done = await within(screen.getByLabelText('Passo S2')).findByLabelText('Portões de S2');
    expect(await within(done).findByText(/^Concluído em /)).toBeInTheDocument();
    expect(within(done).queryByRole('button', { name: 'Concluir S2' })).not.toBeInTheDocument();
    // Passo concluído não volta a ser decidido.
    expect(
      within(screen.getByLabelText('Passo S2')).queryByRole('button', { name: 'Aprovar S2' })
    ).not.toBeInTheDocument();
  });

  it('portão sem dado mostra o motivo, não vale como aprovação e não oferece concluir', async () => {
    const blocked = 'Nenhum cenário verde no legado e no moderno num correspondente que sustenta a funcionalidade.';
    const waiting = {
      gates: {
        ...gatesFixture.gates,
        steps: gatesFixture.gates.steps.map((step) =>
          step.stepId !== 'S2'
            ? step
            : {
                ...step,
                completable: false,
                blocked: `1 de 4 portões não passam: ${blocked}`,
                gates: step.gates.map((gate) =>
                  gate.id === 'behavior' ? { ...gate, status: 'no_data', reason: blocked } : gate
                )
              }
        )
      }
    };
    const { client } = clientWith([architectureFixture], [linkedPlan], { 'modernization.gates': [waiting] });
    renderPage(client);
    await openArea('Plano de modernização');

    const second = await screen.findByLabelText('Passo S2');
    await userEvent.click(within(second).getByText('Interface do repositório'));
    const gates = await within(second).findByLabelText('Portões de S2');

    expect(gates).toHaveTextContent('3 de 4 portões passam');
    const behavior = within(gates).getAllByRole('listitem')[1]!;
    expect(behavior).toHaveTextContent('Comportamento observado');
    expect(behavior).toHaveTextContent('Sem dado');
    expect(behavior).toHaveTextContent(blocked);
    expect(gates).toHaveTextContent('Ainda não dá para concluir');
    expect(within(gates).queryByRole('button', { name: 'Concluir S2' })).not.toBeInTheDocument();
  });

  it('sem a paridade do par, o motivo aparece uma vez e os portões ficam sem dado', async () => {
    const reason = 'A paridade deste par ainda não foi calculada. Calcule na área Paridade.';
    const unavailable = {
      gates: {
        ...gatesFixture.gates,
        limitations: [reason],
        steps: gatesFixture.gates.steps.map((step) =>
          step.stepId !== 'S2'
            ? step
            : {
                ...step,
                link: 'parity_unavailable',
                linkReason: reason,
                capability: null,
                completable: false,
                blocked: reason,
                gates: step.gates.map((gate) => (gate.id === 'checks' ? gate : { ...gate, status: 'no_data', reason }))
              }
        )
      }
    };
    const { client } = clientWith([architectureFixture], [linkedPlan], { 'modernization.gates': [unavailable] });
    renderPage(client);
    await openArea('Plano de modernização');

    const second = await screen.findByLabelText('Passo S2');
    await userEvent.click(within(second).getByText('Interface do repositório'));
    const gates = await within(second).findByLabelText('Portões de S2');

    expect(gates).toHaveTextContent('1 de 4 portões passam');
    expect(within(gates).getAllByText(reason)).toHaveLength(1);
    expect(within(gates).getAllByText('Sem dado')).toHaveLength(3);
    // Sem a leitura da paridade, a funcionalidade aparece pelo id que está no plano.
    expect(within(second).getByText('Funcionalidade').nextElementSibling).toHaveTextContent(
      'capability:entry_point:lib/app_router.dart#ep:page /entrar'
    );
    expect(screen.getByLabelText('Limites da leitura dos portões')).toHaveTextContent(reason);
  });

  it('plano que não passa nas verificações mostra o que falha e não deixa decidir', async () => {
    const failing = {
      modernization: {
        ...modernizationFixture.modernization,
        plan: {
          ...modernizationFixture.modernization.plan,
          valid: false,
          checks: modernizationFixture.modernization.plan.checks.map((check) =>
            check.id === 'rewrite-plan' ? { ...check, passed: false, detail: 'S2' } : check
          )
        }
      }
    };
    const { client } = clientWith([architectureFixture], [failing]);
    renderPage(client);
    await openArea('Plano de modernização');

    const checks = await screen.findByLabelText('Verificações do plano');
    expect(checks).toHaveTextContent('Toda reescrita traz custo, risco e plano de convivência (S2)');
    expect(screen.queryByRole('button', { name: 'Aprovar S2' })).not.toBeInTheDocument();
  });
});

describe('Saltos de versão no plano (MV-7)', () => {
  it('mostra as versões atrás da recomendada com o caminho e cada salto com a página oficial', async () => {
    const { client } = clientWith([architectureFixture], [upgradeFixture]);
    const { container } = renderPage(client);
    await openArea('Plano de modernização');

    const summary = await screen.findByLabelText('Resumo das versões');
    expect(summary).toHaveTextContent('Total');
    expect(summary).toHaveTextContent('Sem suporte');
    const versions = screen.getByRole('table', { name: 'Versões atrás da recomendada' });
    expect(versions).toHaveTextContent('api');
    expect(versions).toHaveTextContent('.NET');
    expect(versions).toHaveTextContent('net6.0');
    expect(versions).toHaveTextContent('Legado sem suporte');
    expect(versions).toHaveTextContent('10.0');
    await userEvent.click(within(versions).getByRole('button', { name: /V1/ }));
    expect(screen.getByLabelText('Guias de salto de V1')).toHaveTextContent(
      'https://learn.microsoft.com/dotnet/core/compatibility/8.0'
    );

    const second = screen.getByRole('listitem', { name: 'Passo U2' });
    expect(within(second).getByText('Salto de versão')).toBeInTheDocument();
    expect(second).toHaveTextContent('depende de U1');
    expect(second).toHaveTextContent('V1 8.0 → 10.0');
    expect(second).toHaveTextContent('https://learn.microsoft.com/dotnet/core/compatibility/10.0');
    expect(within(screen.getByRole('listitem', { name: 'Passo U1' })).getByText('Aprovado')).toBeInTheDocument();
    await expectNoA11yViolations(container);
  });
});
