import { describe, expect, it } from 'vitest';

import type { TaskContext } from '@/shared/schema';

import { branchFor, branchTypeOf, buildAgentPrompt, taskOf } from '../../domain/agent-handoff';

describe('tarefa do pedido', () => {
  it('lê a chave e o título do pedido aberto pela lista de tarefas', () => {
    expect(taskOf('Atuar na tarefa APP-123: Corrigir o timeout do cliente')).toEqual({
      key: 'APP-123',
      title: 'Corrigir o timeout do cliente'
    });
    expect(taskOf('Atuar na tarefa #45: Ajustar o login')).toEqual({ key: '45', title: 'Ajustar o login' });
  });

  it('pedido escrito à mão não tem chave', () => {
    expect(taskOf('  Adicionar timeout no cliente HTTP  ')).toEqual({
      key: null,
      title: 'Adicionar timeout no cliente HTTP'
    });
  });
});

describe('nome da branch', () => {
  it('segue o padrão do time (tipo, chave em maiúsculas, resumo) com spock/ na frente', () => {
    expect(branchFor({ key: 'APP-123', title: 'Corrigir o timeout da integração com o ERP' }, 'run-1')).toBe(
      'spock/fix/APP-123-corrigir-o-timeout-da-integracao-com'
    );
    expect(branchFor({ key: 'app-7', title: 'Adicionar filtro de data' }, 'run-1')).toBe(
      'spock/feat/APP-7-adicionar-filtro-de-data'
    );
  });

  it('chave só com número (issue do GitHub) fica como número', () => {
    expect(branchFor({ key: '42', title: 'Adicionar cache' }, 'run-1')).toBe('spock/feat/42-adicionar-cache');
  });

  it('sem chave usa só o título; sem título usa o fim do número da execução', () => {
    expect(branchFor({ key: null, title: 'Adicionar cache' }, 'run-1')).toBe('spock/feat/adicionar-cache');
    expect(branchFor({ key: null, title: '???' }, 'run-ab12cd34ef')).toBe('spock/feat/12cd34ef');
  });

  it('nunca passa de 60 caracteres nem termina em hífen', () => {
    const name = branchFor({ key: 'PROJETO-123456', title: 'a'.repeat(200) }, 'run-1');
    expect(name.length).toBeLessThanOrEqual(60);
    expect(name.endsWith('-')).toBe(false);
    expect(name).toMatch(/^spock\/feat\/PROJETO-123456-a+$/);
  });

  it('o tipo do item manda: defeito vira fix mesmo sem palavra de correção no título', () => {
    expect(branchFor({ key: 'APP-9', title: 'Cálculo de frete errado no checkout', type: 'Bug' }, 'run-1')).toBe(
      'spock/fix/APP-9-calculo-de-frete-errado-no-checkout'
    );
    expect(branchFor({ key: 'APP-9', title: 'Tela de pedidos lenta', type: 'Defeito' }, 'run-1')).toMatch(
      /^spock\/fix\//
    );
    expect(branchFor({ key: 'APP-9', title: 'Manual de integração', type: 'Documentation' }, 'run-1')).toMatch(
      /^spock\/docs\//
    );
  });

  it('tipo de item que não diz o que fazer (história, tarefa) segue o título', () => {
    expect(branchFor({ key: 'APP-9', title: 'Adicionar filtro', type: 'Story' }, 'run-1')).toMatch(/^spock\/feat\//);
    expect(branchFor({ key: 'APP-9', title: 'Corrigir filtro', type: 'Task' }, 'run-1')).toMatch(/^spock\/fix\//);
    expect(branchFor({ key: 'APP-9', title: 'Adicionar filtro', type: null }, 'run-1')).toMatch(/^spock\/feat\//);
  });

  it('taskOf leva o tipo só quando o pedido veio de uma tarefa', () => {
    expect(taskOf('Atuar na tarefa APP-9: Cobrar frete', 'Bug')).toEqual({
      key: 'APP-9',
      title: 'Cobrar frete',
      type: 'Bug'
    });
    expect(taskOf('Trocar a autenticação', 'Bug')).toEqual({ key: null, title: 'Trocar a autenticação' });
  });

  it('corta o resumo em palavra inteira, nunca no meio', () => {
    const name = branchFor(
      { key: 'PROJETO-123456', title: 'configurar sincronizacao incremental automatica diaria' },
      'run-1'
    );
    expect(name.length).toBeLessThanOrEqual(60);
    expect(name).toBe('spock/feat/PROJETO-123456-configurar-sincronizacao');
    for (const word of name.slice('spock/feat/'.length).split('-'))
      expect(word).toMatch(/^(PROJETO|123456|configurar|sincronizacao)$/);
  });

  it('o nome gerado é aceito pelo formato do motor', () => {
    const accepted =
      /^spock\/(?:(?:feat|fix|docs|refactor|chore|ci|test|perf|build|style)\/)?[A-Za-z0-9][A-Za-z0-9._-]{0,78}$/;
    for (const title of ['Corrigir o timeout', 'Documentar o contrato', '???', 'Ação com acento e ç', 'x'.repeat(300)])
      expect(branchFor({ key: 'APP-1', title }, 'run-1')).toMatch(accepted);
  });
});

describe('tipo da branch', () => {
  it.each([
    ['Corrigir o timeout da integração', 'fix'],
    ['Erro ao salvar o pedido', 'fix'],
    ['Documentar o contrato da API', 'docs'],
    ['Refatorar o serviço de pedidos', 'refactor'],
    ['Cobertura de testes do cálculo', 'test'],
    ['Ajustar o pipeline de deploy', 'ci'],
    ['Atualizar dependências do projeto', 'chore'],
    ['Adicionar filtro por data', 'feat'],
    ['Corrigir o teste do pipeline', 'fix']
  ])('%s é %s', (title, type) => {
    expect(branchTypeOf(title)).toBe(type);
  });
});

describe('pedido ao agente', () => {
  const impact = {
    schema: 'engineering.impact.v1' as const,
    areas: ['Serviço de pedidos', 'Cliente HTTP'],
    risks: ['Timeout muito curto derruba lotes grandes'],
    evidence: []
  };

  it('leva a tarefa, a análise, a branch e as regras de entrega', () => {
    const task = taskOf('Atuar na tarefa APP-123: Corrigir o timeout');
    const text = buildAgentPrompt({
      runId: 'run-9',
      goal: 'Atuar na tarefa APP-123: Corrigir o timeout',
      task,
      branch: 'spock/app-123-corrigir-o-timeout',
      summary: '4 etapa(s). Stacks detectadas: 1. Trechos: 5.',
      impact
    });
    expect(text).toContain('TAREFA: APP-123 - Corrigir o timeout');
    expect(text).toContain('spock_work_item_context (key: APP-123)');
    expect(text).toContain('execução run-9');
    expect(text).toContain('- Serviço de pedidos');
    expect(text).toContain('- Timeout muito curto derruba lotes grandes');
    expect(text).toContain('Crie a branch spock/app-123-corrigir-o-timeout');
    expect(text).toContain('spock_review_changes e depois spock_delivery_check');
    expect(text).toContain('Não faça merge');
  });

  it('manda o agente informar a história do backlog que o pedido cita ao chamar o juiz de entrega', () => {
    const goal = 'Implementar a US-016: filtro de pedidos por status';
    const text = buildAgentPrompt({
      runId: 'run-9',
      goal,
      task: taskOf(goal),
      branch: 'spock/us-16',
      summary: null,
      impact: null
    });
    expect(text).toContain('spock_review_changes e depois spock_delivery_check (informe story: "US-16"');
  });

  function promptFor(goal: string): string {
    return buildAgentPrompt({
      runId: 'run-9',
      goal,
      task: taskOf(goal),
      branch: 'spock/us',
      summary: null,
      impact: null
    });
  }

  it('leva todas as histórias citadas, até três, separadas por vírgula e sem repetir', () => {
    const text = promptFor('Implementar as histórias US-08, US-09 e US-10 (a US-8 primeiro)');

    expect(text).toContain('(informe story: "US-8, US-9, US-10", as histórias do backlog que o pedido cita');
    expect(text).not.toContain('PEDIDO GRANDE');
  });

  it('com mais de três histórias, manda entregar em partes e informar as de cada parte', () => {
    const text = promptFor('Implementar as histórias US-01 a US-10');

    expect(text).toContain('PEDIDO GRANDE:');
    expect(text).toContain('O pedido cita 10 histórias: entregue em partes de até 3');
    expect(text).toContain('na primeira parte, story: "US-1, US-2, US-3"');
  });

  it('manda o agente rodar a conferência das telas ele mesmo, como relato, antes do commit', () => {
    const text = promptFor('Atuar na tarefa APP-123: Corrigir o timeout');
    const body = text.split('\n');
    const step5 = body.findIndex((line) => line.startsWith('5. Valide'));
    const step6 = body.findIndex((line) => line.startsWith('6. Revise'));
    const validation = body.slice(step5, step6).join('\n');

    expect(validation).toContain('rode você mesmo npm run check:visual');
    expect(validation).toContain('antes do commit');
    expect(validation).toContain('não vale como o gate DG-007');
    expect(text).toContain('a recusa não dispensa a conferência que você roda');
  });

  it('diz ao agente como ligar um teste a um critério de história', () => {
    expect(promptFor('Implementar a US-16: filtro')).toContain("como em it('US-16 CA2: ...')");
    expect(promptFor('Atuar na tarefa APP-123: Corrigir o timeout')).not.toContain('CA2');
  });

  it('não inventa história quando o pedido não cita nenhuma', () => {
    const goal = 'Atuar na tarefa APP-123: Corrigir o timeout';
    const text = buildAgentPrompt({
      runId: 'run-9',
      goal,
      task: taskOf(goal),
      branch: 'spock/app-123',
      summary: null,
      impact: null
    });
    expect(text).not.toContain('informe story');
  });

  it('explica a ordem dos juízes e o que cada gate de entrega pede do agente, sem prometer o que ele não consegue', () => {
    const goal = 'Implementar a US-16: filtro de pedidos por status';
    const text = buildAgentPrompt({
      runId: 'run-9',
      goal,
      task: taskOf(goal),
      branch: 'spock/us-16',
      summary: null,
      impact: null,
      baseBranch: 'develop'
    });
    const body = text.split('\n');
    const step7 = body.findIndex((line) => line.startsWith('7. Juízes do Spock'));
    const step8 = body.findIndex((line) => line.startsWith('8. Abra o PR'));
    const guide = body.slice(step7 + 1, step8).join('\n');

    expect(body[step7]).toContain('antes de abrir o PR');
    // Revisar antes do commit vale depois dele se o conteúdo não mudou; com a pasta limpa a revisão lê os commits contra a base.
    expect(guide).toContain('A revisão feita antes do commit continua valendo depois dele se o conteúdo não mudou');
    expect(guide).toContain('com a pasta limpa, lê os commits da branch contra a base escolhida (develop)');
    expect(guide).toContain('DG-002');
    // O que o agente informa (story) e o que ele não consegue fechar sozinho (testes observados pelo Spock).
    expect(guide).toContain('DG-001 e DG-005');
    expect(guide).toContain('argumento story');
    expect(guide).toContain('DG-004');
    expect(guide).toContain('spock_run_checks com kind test');
    expect(guide).toContain('nenhuma ferramenta recebe comando nem resultado de teste do agente');
    expect(guide).toContain('autorize o teste em Qualidade');
    expect(guide).toContain('relato no PR');
  });

  it('o guia dos juízes não manda informar story quando o pedido não cita história', () => {
    const goal = 'Atuar na tarefa APP-123: Corrigir o timeout';
    const text = buildAgentPrompt({
      runId: 'run-9',
      goal,
      task: taskOf(goal),
      branch: 'spock/app-123',
      summary: null,
      impact: null
    });
    expect(text).not.toContain('informe story');
    expect(text).toContain('com a pasta limpa, lê os commits da branch contra a base da tarefa');
  });

  it('exige ler o ticket inteiro antes de editar e parar quando algo não puder ser lido', () => {
    const text = buildAgentPrompt({
      runId: 'run-9',
      goal: 'Atuar na tarefa APP-123: Corrigir o timeout',
      task: taskOf('Atuar na tarefa APP-123: Corrigir o timeout'),
      branch: 'spock/app-123-corrigir-o-timeout',
      summary: null,
      impact: null
    });
    const lines = text.split('\n');
    const mandatory = lines.findIndex((line) => line.startsWith('LEITURA OBRIGATÓRIA'));

    expect(mandatory).toBeGreaterThan(-1);
    // A leitura vem antes da autonomia e das etapas, que é onde o agente começa a editar.
    expect(mandatory).toBeLessThan(lines.findIndex((line) => line.startsWith('AUTONOMIA')));
    expect(mandatory).toBeLessThan(lines.findIndex((line) => line.startsWith('COMO TRABALHAR')));
    expect(text).toContain('descrição, solução definida, critérios de aceite, anexos e imagens');
    expect(text).toContain('não edite nada: diga exatamente o que faltou');
    expect(text).toContain('o servidor MCP é o errado');
    expect(text).toContain('o ticket que você não conseguiu ler por inteiro');
  });

  it('manda conduzir o ciclo inteiro sem pedir autorização e só concluir depois dos juízes', () => {
    const text = buildAgentPrompt({
      runId: 'run-9',
      goal: 'Corrigir o timeout',
      task: taskOf('Corrigir o timeout'),
      branch: 'spock/corrigir-o-timeout',
      summary: null,
      impact: null
    });
    const body = text.split('\n');

    expect(text).toContain('Não peça autorização para começar a implementar nem para passar de uma etapa à seguinte');
    expect(text).toContain('bloqueio real');
    expect(text).toContain('Código implementado não basta');
    // As etapas vêm na ordem do ciclo: planejar, implementar, validar, revisar, juízes, PR.
    const order = [
      '3. Analise e planeje',
      '4. Implemente',
      '5. Valide',
      '6. Revise',
      '7. Juízes do Spock',
      '8. Abra o PR'
    ].map((step) => body.findIndex((line) => line.startsWith(step)));
    expect(order.every((index) => index >= 0)).toBe(true);
    expect([...order].sort((a, b) => a - b)).toEqual(order);
    expect(text).toContain('até aprovar');
  });

  it('diz onde o teste fica e como se chama, dentro da etapa de implementar', () => {
    const text = buildAgentPrompt({
      runId: 'run-9',
      goal: 'x',
      task: taskOf('x'),
      branch: 'spock/x',
      summary: null,
      impact: null
    });

    expect(text).toContain('ao lado da unidade que testa e com o nome dela');
    expect(text).toContain('em src/test/');
    expect(text).toContain('Nenhum arquivo nomeado por rodada ou tarefa');
    expect(text.indexOf('Organização:')).toBeGreaterThan(text.indexOf('4. Implemente'));
    expect(text.indexOf('Organização:')).toBeLessThan(text.indexOf('5. Valide'));
    expect(text).toContain('React.lazy, fronteira de erro por rota');
    expect(text).toContain('Ícones do design system só onde ajudam a achar');
  });

  it('exige evidência real e manda registrar o que não pôde ser validado, sem simular aprovação', () => {
    const text = buildAgentPrompt({
      runId: 'run-9',
      goal: 'x',
      task: taskOf('x'),
      branch: 'spock/x',
      summary: null,
      impact: null
    });

    expect(text).toContain('cite o comando e o resultado real');
    expect(text).toContain('entra como limitação');
    expect(text).toContain('Nunca simule uma aprovação');
    expect(text).toContain('riscos que restam');
    expect(text).toContain('spock_knowledge_propose');
  });

  it('com uma base escolhida (tarefa empilhada), manda abrir o PR contra ela; sem base, contra a principal', () => {
    const task = taskOf('Atuar na tarefa APP-123: Corrigir o timeout');
    const input = {
      runId: 'run-9',
      goal: 'Atuar na tarefa APP-123: Corrigir o timeout',
      task,
      branch: 'spock/feat/APP-123-corrigir-o-timeout',
      summary: null,
      impact
    };

    const stacked = buildAgentPrompt({ ...input, baseBranch: 'spock/feat/APP-100-anterior' });
    const plain = buildAgentPrompt(input);

    expect(stacked).toContain(
      '8. Abra o PR contra a branch spock/feat/APP-100-anterior, a base escolhida para esta tarefa (não contra a branch principal), com APP-123 no título.'
    );
    expect(stacked).not.toContain('Abra o PR para a branch principal');
    expect(plain).toContain('8. Abra o PR para a branch principal, com APP-123 no título.');
  });

  it('com o ambiente preparado, manda trabalhar só na pasta dele e não pede para criar a branch', () => {
    const task = taskOf('Atuar na tarefa APP-123: Corrigir o timeout');
    const input = {
      runId: 'run-9',
      goal: 'Atuar na tarefa APP-123: Corrigir o timeout',
      task,
      branch: 'spock/app-123-corrigir-o-timeout',
      summary: null,
      impact
    };
    const text = buildAgentPrompt({ ...input, workspacePath: 'C:/dados/task-environments/p-1/app-123/worktree' });

    expect(text).toContain('C:/dados/task-environments/p-1/app-123/worktree');
    expect(text).toContain('Trabalhe só nela, sem criar outra branch');
    expect(text).not.toContain('Crie a branch');
    expect(text).toContain('não está versionado');
    // Sem a pasta, o pedido é o mesmo de antes.
    expect(buildAgentPrompt({ ...input, workspacePath: null })).toContain(
      'Crie a branch spock/app-123-corrigir-o-timeout'
    );
  });

  it('com a tarefa do ciclo aberta, leva o taskId e manda só consultar e registrar progresso; sem ela, nada disso entra', () => {
    const task = taskOf('Atuar na tarefa APP-123: Corrigir o timeout');
    const base = {
      runId: 'run-9',
      goal: 'Atuar na tarefa APP-123: Corrigir o timeout',
      task,
      branch: 'spock/app-123-corrigir-o-timeout',
      summary: null,
      impact: null
    };
    const withTask = buildAgentPrompt({ ...base, taskId: 'tsk-0123456789ab' });
    const withoutTask = buildAgentPrompt(base);

    expect(withTask).toContain('TAREFA DO CICLO: tsk-0123456789ab.');
    expect(withTask).toContain('spock_task_status (task: tsk-0123456789ab)');
    expect(withTask).toContain('spock_task_register');
    expect(withTask).toContain('aprovar, rejeitar ou pular passo é da pessoa');
    expect(withoutTask).not.toContain('spock_task_status');
    // O recorte não incha o pedido: o bloco novo é de poucas linhas.
    expect(withTask.split('\n').length - withoutTask.split('\n').length).toBeLessThanOrEqual(4);
  });

  it('pedido sem chave não cita a ferramenta de tarefa e repete o texto original só quando ele difere do título', () => {
    const task = taskOf('Adicionar timeout no cliente HTTP');
    const text = buildAgentPrompt({
      runId: 'run-1',
      goal: 'Adicionar timeout no cliente HTTP',
      task,
      branch: 'spock/adicionar-timeout',
      summary: null,
      impact: null
    });
    expect(text).not.toContain('spock_work_item_context');
    expect(text).not.toContain('PEDIDO ORIGINAL');
    expect(text).not.toContain('ANÁLISE DO SPOCK');
    expect(text).toContain('spock_context_bootstrap (intent: development)');
  });

  it('limita listas longas e frases longas', () => {
    const text = buildAgentPrompt({
      runId: 'run-1',
      goal: 'x',
      task: taskOf('x'),
      branch: 'spock/x',
      summary: null,
      impact: { ...impact, areas: Array.from({ length: 12 }, (_, i) => `Área ${i}${'z'.repeat(400)}`) }
    });
    expect(text).toContain('(mais 4)');
    expect(text).not.toContain('z'.repeat(300));
  });
});

describe('recorte da tarefa no pedido ao agente', () => {
  const sliceContext: TaskContext = {
    projectId: 'p-1',
    taskKey: 'APP-123',
    runId: 'run-9',
    role: 'implementer',
    contextVersion: 'ctx-abc123',
    budgetTokens: 3000,
    usedTokens: 900,
    ticketFound: true,
    evidence: [
      {
        path: 'src/Pedidos/Fechamento.cs',
        line: 42,
        heading: 'Fechamento',
        excerpt: 'public Romaneio Consolida()',
        stale: false
      },
      { path: 'src/Http/Cliente.cs', line: 7, heading: null, excerpt: 'Timeout = 5s', stale: true }
    ],
    dependents: [
      { path: 'src/Pedidos/Lote.cs', kind: 'uses', line: 18, of: 'src/Pedidos/Fechamento.cs' },
      { path: 'src/Api/Controller.cs', kind: 'imports', line: null, of: 'src/Pedidos/Fechamento.cs' }
    ],
    tests: [{ path: 'tests/FechamentoTests.cs', kind: 'tests', line: null, of: 'src/Pedidos/Fechamento.cs' }],
    impactChecked: true,
    omittedCount: 3,
    omitted: [
      { section: 'evidence', ref: 'src/A.cs#L1', code: 'limit', reason: 'x' },
      { section: 'policies', ref: 'il-1', code: 'ide_closed', reason: 'y' },
      { section: 'evidence', ref: 'src/B.cs#L9', code: 'duplicate', reason: 'z' }
    ],
    limitations: ['O índice está defasado.']
  };
  const base = {
    runId: 'run-9',
    goal: 'Atuar na tarefa APP-123: Corrigir o timeout',
    task: taskOf('Atuar na tarefa APP-123: Corrigir o timeout'),
    branch: 'spock/fix/APP-123-corrigir-o-timeout',
    summary: null,
    impact: null
  };

  it('leva as evidências com caminho e linha, quem usa, os testes e o que ficou de fora com o motivo', () => {
    const text = buildAgentPrompt({ ...base, taskContext: sliceContext });

    expect(text).toContain('RECORTE DO SPOCK PARA A TAREFA (versão do contexto ctx-abc123');
    expect(text).toContain('- src/Pedidos/Fechamento.cs:42 (Fechamento): public Romaneio Consolida()');
    expect(text).toContain('src/Http/Cliente.cs:7: Timeout = 5s [mudou depois da indexação');
    expect(text).toContain('- src/Pedidos/Lote.cs:18 [usa] src/Pedidos/Fechamento.cs');
    expect(text).toContain('- src/Api/Controller.cs [importa]');
    expect(text).toContain('Testes a rodar:');
    expect(text).toContain('- tests/FechamentoTests.cs (de src/Pedidos/Fechamento.cs)');
    expect(text).toContain('evidence/src/A.cs#L1 (acima do limite do foco)');
    expect(text).toContain('policies/il-1 (fonte fechada à IDE)');
    expect(text).toContain('Aviso: O índice está defasado.');
  });

  it('chama o contexto da tarefa com o foco na chave do ticket e manda usar o Boot e o impacto antes de editar', () => {
    const text = buildAgentPrompt({ ...base, taskContext: sliceContext });

    expect(text).toContain('spock_context_bootstrap (intent: development, focus: APP-123)');
    expect(text).toContain('spock_boot com o pedido da tarefa (tipo, risco e plano mínimo)');
    expect(text).toContain(
      'spock_impact em cada arquivo que pretende mudar, com depth (2 ou mais, até 6) e include: ["tests"]'
    );
  });

  it('sem chave de ticket não põe foco na chamada do contexto', () => {
    const text = buildAgentPrompt({ ...base, goal: 'Corrigir o timeout', task: taskOf('Corrigir o timeout') });
    expect(text).toContain('spock_context_bootstrap (intent: development)');
    expect(text).not.toContain('focus:');
  });

  it('respeita o orçamento: poucas evidências e dependentes, e o corte é dito', () => {
    const many: TaskContext = {
      ...sliceContext,
      evidence: Array.from({ length: 12 }, (_, i) => ({
        path: `src/Arquivo${i}.cs`,
        line: i + 1,
        heading: null,
        excerpt: 'x'.repeat(400),
        stale: false
      })),
      dependents: Array.from({ length: 30 }, (_, i) => ({
        path: `src/Dep${i}.cs`,
        kind: 'uses',
        line: i + 1,
        of: 'src/Arquivo0.cs'
      })),
      tests: Array.from({ length: 12 }, (_, i) => ({
        path: `tests/T${i}.cs`,
        kind: 'tests',
        line: null,
        of: 'src/Arquivo0.cs'
      }))
    };
    const text = buildAgentPrompt({ ...base, taskContext: many });
    const slice = text.slice(text.indexOf('RECORTE DO SPOCK'), text.indexOf('LEITURA OBRIGATÓRIA'));

    expect(slice.match(/^- src\/Arquivo\d+\.cs:/gm)).toHaveLength(5);
    expect(slice.match(/^- src\/Dep\d+\.cs/gm)?.length ?? 0).toBeLessThanOrEqual(8);
    expect(slice.match(/^- tests\/T\d+\.cs/gm)?.length ?? 0).toBeLessThanOrEqual(5);
    expect(slice).not.toContain('x'.repeat(200));
    expect(slice.length).toBeLessThan(3200);
  });

  it('corta pelo tamanho total e avisa quando o recorte não cabe', () => {
    const wide: TaskContext = {
      ...sliceContext,
      evidence: Array.from({ length: 5 }, (_, i) => ({
        path: `src/${'d'.repeat(200)}/Arquivo${i}.cs`,
        line: i + 1,
        heading: 'h'.repeat(300),
        excerpt: 'y'.repeat(200),
        stale: false
      })),
      limitations: ['l'.repeat(400), 'm'.repeat(400)]
    };
    const text = buildAgentPrompt({ ...base, taskContext: wide });
    expect(text).toContain('recorte cortado pelo limite de tamanho');
    const slice = text.slice(text.indexOf('RECORTE DO SPOCK'), text.indexOf('LEITURA OBRIGATÓRIA'));
    expect(slice.length).toBeLessThan(3000);
  });

  it('sem recorte, diz que não veio e manda o agente buscar pelas ferramentas', () => {
    const text = buildAgentPrompt({ ...base, taskContext: null });
    expect(text).toContain('não conseguiu montar o recorte');
    expect(text).toContain('spock_context_bootstrap e spock_impact');
  });

  it('sem evidência manda procurar, e sem mapa manda chamar o impacto', () => {
    const empty = buildAgentPrompt({
      ...base,
      taskContext: { ...sliceContext, evidence: [], impactChecked: false, omittedCount: 0, omitted: [] }
    });
    expect(empty).toContain('o índice não trouxe trechos');
    const noMap = buildAgentPrompt({ ...base, taskContext: { ...sliceContext, impactChecked: false } });
    expect(noMap).toContain('o mapa não respondeu');
  });

  it('mantém as regras de entrega do pedido: sem merge, juízes e leitura obrigatória do ticket', () => {
    const text = buildAgentPrompt({ ...base, taskContext: sliceContext });
    expect(text).toContain('Não faça merge');
    expect(text).toContain('spock_review_changes e depois spock_delivery_check');
    expect(text).toContain('LEITURA OBRIGATÓRIA, ANTES DE QUALQUER EDIÇÃO');
  });

  describe('com o impacto de dois saltos', () => {
    const mapped: TaskContext = {
      ...sliceContext,
      dependents: [
        {
          path: 'src/Pedidos/Lote.cs',
          kind: 'uses',
          line: 18,
          of: 'src/Pedidos/Fechamento.cs',
          distance: 1,
          strength: 'strong'
        },
        {
          path: 'src/Api/Controller.cs',
          kind: 'imports',
          line: null,
          of: 'src/Pedidos/Fechamento.cs',
          distance: 2,
          strength: 'probable'
        },
        {
          path: 'src/Web/Tela.cs',
          kind: 'mention',
          line: 3,
          of: 'src/Pedidos/Fechamento.cs',
          distance: null,
          strength: 'possible'
        }
      ],
      tests: [
        {
          path: 'tests/FechamentoTests.cs',
          kind: 'tests',
          line: 9,
          of: 'src/Pedidos/Fechamento.cs',
          distance: 1,
          strength: 'strong'
        },
        {
          path: 'tests/ControllerTests.cs',
          kind: 'tests',
          line: null,
          of: 'src/Pedidos/Fechamento.cs',
          distance: 2,
          strength: 'possible'
        }
      ],
      impactDepth: 2,
      cut: { omitted: 0, dependents: 0, tests: 0 },
      stale: { checked: true, files: [] },
      blindSpots: [
        { kind: 'approximation', detail: 'O mapa liga arquivos por importação.', where: null },
        { kind: 'reflection', detail: 'Reflexão não liga o tipo.', where: 'csharp' },
        { kind: 'reflection', detail: 'Outra frase da mesma família.', where: 'csharp' },
        { kind: 'tipo_novo', detail: 'Algo que esta versão não conhece.', where: null }
      ]
    };
    const sliceOf = (context: TaskContext): string => {
      const text = buildAgentPrompt({ ...base, taskContext: context });
      return text.slice(text.indexOf('RECORTE DO SPOCK'), text.indexOf('LEITURA OBRIGATÓRIA'));
    };

    it('diz a distância e a força em palavras, não só em cor, e não inventa distância para uma menção', () => {
      const slice = sliceOf(mapped);

      expect(slice).toContain('- src/Pedidos/Lote.cs:18 [usa, 1 salto, forte] src/Pedidos/Fechamento.cs');
      expect(slice).toContain('- src/Api/Controller.cs [importa, 2 saltos, provável] src/Pedidos/Fechamento.cs');
      expect(slice).toContain('- src/Web/Tela.cs:3 [cita o nome] src/Pedidos/Fechamento.cs');
      expect(slice).toContain('uma faixa, não uma probabilidade');
    });

    it('lista os testes a rodar à parte, com a distância e a força, sem misturar com quem usa', () => {
      const slice = sliceOf(mapped);

      expect(slice).toContain('Testes a rodar:');
      expect(slice).toContain('- tests/FechamentoTests.cs:9 (de src/Pedidos/Fechamento.cs, 1 salto, forte)');
      expect(slice).toContain('- tests/ControllerTests.cs (de src/Pedidos/Fechamento.cs, 2 saltos, possível)');
      expect(slice.indexOf('Testes a rodar:')).toBeGreaterThan(slice.indexOf('src/Web/Tela.cs'));
    });

    it('leva os pontos cegos em palavras, uma vez cada tipo, e o tipo novo do motor pelo próprio nome', () => {
      const slice = sliceOf(mapped);

      expect(slice).toContain('Pontos cegos do mapa (o que ele não vê também pode mudar): ');
      expect(slice).toContain('o mapa é aproximação, não análise de chamadas; reflexão; tipo_novo.');
      expect(slice.match(/reflexão/g)).toHaveLength(1);
    });

    it('manda ir além com depth e testes, e diz o que ficou fora das listas', () => {
      const cut = sliceOf({ ...mapped, cut: { omitted: 4, dependents: 3, tests: 2 } });
      expect(cut).toContain('Ficaram fora desta lista: 3 dependente(s) e 2 teste(s).');
      expect(cut).toContain('chame spock_impact com depth (até 6) e include: ["tests"]');

      const whole = sliceOf(mapped);
      expect(whole).not.toContain('Ficaram fora desta lista');
      expect(whole).toContain('Para ir além, chame spock_impact com depth (até 6) e include: ["tests"]');
    });

    it('diz o que mudou depois da indexação e quando o disco não foi conferido', () => {
      expect(sliceOf({ ...mapped, stale: { checked: true, files: ['src/Api/Controller.cs'] } })).toContain(
        'Mudaram depois da indexação (o mapa pode estar velho para eles): src/Api/Controller.cs.'
      );
      expect(sliceOf({ ...mapped, stale: { checked: false, files: [] } })).toContain('O disco não foi conferido');
    });

    it('os pontos cegos e o caminho para ir além sobrevivem ao corte de tamanho, que tira o resto do fim', () => {
      const wide: TaskContext = {
        ...mapped,
        evidence: Array.from({ length: 5 }, (_, i) => ({
          path: `src/${'d'.repeat(200)}/Arquivo${i}.cs`,
          line: i + 1,
          heading: 'h'.repeat(300),
          excerpt: 'y'.repeat(200),
          stale: false
        })),
        dependents: Array.from({ length: 30 }, (_, i) => ({
          path: `src/Dep${i}.cs`,
          kind: 'uses',
          line: i + 1,
          of: 'src/Arquivo0.cs',
          distance: 2,
          strength: 'possible' as const
        })),
        limitations: ['l'.repeat(400), 'm'.repeat(400)]
      };
      const slice = sliceOf(wide);

      expect(slice).toContain('recorte cortado pelo limite de tamanho');
      expect(slice).toContain('Pontos cegos do mapa');
      expect(slice).toContain('Ficaram fora desta lista: 22 dependente(s)');
      expect(slice).toContain('include: ["tests"]');
      expect(slice.length).toBeLessThan(3000);
    });

    it('sem o mapa não há ponto cego para listar e a linha de chamar o impacto continua sendo a de antes', () => {
      const slice = sliceOf({ ...mapped, impactChecked: false });

      expect(slice).toContain('o mapa não respondeu');
      expect(slice).not.toContain('Pontos cegos do mapa');
    });

    it('um recorte de antes dos campos novos continua legível, sem distância nem pontos cegos', () => {
      const slice = sliceOf(sliceContext);

      expect(slice).toContain('- src/Pedidos/Lote.cs:18 [usa] src/Pedidos/Fechamento.cs');
      expect(slice).toContain('- tests/FechamentoTests.cs (de src/Pedidos/Fechamento.cs)');
      expect(slice).not.toContain('Pontos cegos do mapa');
      expect(slice).toContain('Para ir além, chame spock_impact');
    });
  });
});
