import { describe, expect, it } from 'vitest';

import { branchFor, branchTypeOf, buildAgentPrompt, taskOf } from './agent-handoff';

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
