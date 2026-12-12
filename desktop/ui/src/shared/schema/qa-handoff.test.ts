import environmentFixture from '@contracts/fixtures/golden/quality-handoff-environment.json';
import fixture from '@contracts/fixtures/golden/quality-handoff.json';
import { describe, expect, it } from 'vitest';

import { handoffEnvironmentResultSchema, handoffPrepareResultSchema } from './qa-handoff';

// As fixtures são o que o motor respondeu de verdade (git, worktree e leitor de rotas reais), geradas por QaHandoffTests.
describe('contrato do handoff para o QA (fixtures do motor)', () => {
  const { handoff, registered } = handoffPrepareResultSchema.parse(fixture);

  it('aponta a tela tocada e liga o handoff à tarefa', () => {
    expect(handoff.involvesFrontend).toBe(true);
    expect(handoff.screens.map((screen) => screen.path)).toEqual(['/pedidos']);
    expect(registered?.taskId).toBe(handoff.taskId);
  });

  it('diz de onde vem cada cenário e só o de rota é executável', () => {
    const origins = new Set(handoff.scenarios.map((scenario) => scenario.origin));
    expect(origins).toEqual(new Set(['ticket_criterion', 'route_smoke']));
    for (const scenario of handoff.scenarios) {
      expect(scenario.executable).toBe(scenario.origin === 'route_smoke');
    }
    const draftIds = handoff.draftPlan?.scenarios.map((scenario) => scenario.id) ?? [];
    const executable = handoff.scenarios.filter((scenario) => scenario.executable).map((scenario) => scenario.id);
    expect(draftIds).toEqual(executable);
  });

  it('lista variáveis só pelo nome, marca as de segredo e não carrega valor', () => {
    const names = handoff.variables.map((variable) => variable.name);
    expect(names).toContain('API_TOKEN');
    expect(handoff.variables.find((variable) => variable.name === 'API_TOKEN')?.secret).toBe(true);
    expect(handoff.variables.find((variable) => variable.name === 'VITE_API_URL')?.secret).toBe(false);
    const text = JSON.stringify(fixture) + JSON.stringify(environmentFixture);
    expect(text).not.toMatch(/S3gredo|valor-comum-do-modelo|so-no-env-real/);
  });

  it('o checklist usa os quatro estados da pré-checagem e o que não foi provado fica como não verificado', () => {
    const statuses = new Set(handoff.readiness.checklist.map((item) => item.status));
    expect(statuses).toEqual(new Set(['ok', 'missing', 'not_verified']));
    expect(handoff.readiness.canStart).toBe(false);
    for (const item of handoff.readiness.checklist) {
      if (item.status === 'missing') expect(item.fix?.length).toBeGreaterThan(0);
    }
  });

  it('o ambiente remoto passou pela política e traz a resposta da conferência', () => {
    const { environment } = handoffEnvironmentResultSchema.parse(environmentFixture);
    expect(environment.remote?.allowed).toBe(true);
    expect(environment.remote?.check?.reachable).toBe(true);
    expect(environment.local.worktreeExists).toBe(true);
  });
});
