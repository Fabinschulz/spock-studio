import outcomeFixture from '@contracts/fixtures/golden/repo-cleanup-outcome.json';
import planFixture from '@contracts/fixtures/golden/repo-cleanup-plan.json';
import { describe, expect, it } from 'vitest';

import { repositoryCleanupOutcomeResultSchema, repositoryCleanupPlanResultSchema } from '@/shared/schema';

import {
  EMPTY_SELECTION,
  MAX_BATCH,
  allSelected,
  confirmationText,
  describeOutcome,
  emptyText,
  idleText,
  outcomeSummary,
  pruneSelection,
  selectAll,
  selectedCount,
  toggleItem,
  workspaceLabel
} from '../../domain/environment-cleanup';

const plan = repositoryCleanupPlanResultSchema.parse(planFixture).plan;
const outcome = repositoryCleanupOutcomeResultSchema.parse(outcomeFixture).outcome;

const manyPlan = (workspaces: number, clones: number) => ({
  ...plan,
  workspaces: Array.from({ length: workspaces }, (_, index) => ({
    ...plan.workspaces[0]!,
    workspaceId: `w-${index}`
  })),
  clones: Array.from({ length: clones }, (_, index) => ({
    cloneId: `c-${index}`,
    projectId: 'p-000000000000',
    repository: `acme/repo-${index}`,
    idleDays: 40
  }))
});

describe('seleção da limpeza', () => {
  it('começa sem nada marcado e marca e desmarca por tipo', () => {
    expect(selectedCount(EMPTY_SELECTION)).toBe(0);

    const marked = toggleItem(toggleItem(EMPTY_SELECTION, 'workspace', 'a'), 'clone', 'a');
    expect([...marked.workspaces]).toEqual(['a']);
    expect([...marked.clones]).toEqual(['a']);

    const unmarked = toggleItem(marked, 'workspace', 'a');
    expect(selectedCount(unmarked)).toBe(1);
    expect(EMPTY_SELECTION.workspaces.size).toBe(0);
  });

  it('não passa do limite do motor por pedido: o item a mais não é marcado', () => {
    const full = selectAll(manyPlan(MAX_BATCH + 5, 0));
    expect(selectedCount(full)).toBe(MAX_BATCH);

    expect(toggleItem(full, 'workspace', 'w-extra')).toBe(full);
    expect(selectedCount(toggleItem(full, 'workspace', 'w-0'))).toBe(MAX_BATCH - 1);
  });

  it('marcar todos põe os ambientes antes dos clones, dentro do limite', () => {
    const all = selectAll(manyPlan(MAX_BATCH - 1, 3));

    expect(all.workspaces.size).toBe(MAX_BATCH - 1);
    expect(all.clones.size).toBe(1);
    expect(allSelected(all, manyPlan(MAX_BATCH - 1, 3))).toBe(true);
    expect(allSelected(EMPTY_SELECTION, plan)).toBe(false);
  });

  it('um plano novo desmarca o que não é mais oferecido', () => {
    const marked = toggleItem(toggleItem(EMPTY_SELECTION, 'workspace', 'app-1-segura-55aabb'), 'clone', 'sumiu');

    const pruned = pruneSelection(marked, plan);

    expect([...pruned.workspaces]).toEqual(['app-1-segura-55aabb']);
    expect(pruned.clones.size).toBe(0);
  });
});

describe('textos da limpeza', () => {
  it('diz há quantos dias está parado, e nada quando o motor não sabe', () => {
    expect(idleText(20)).toBe('parado há 20 dias');
    expect(idleText(1)).toBe('parado há 1 dia');
    expect(idleText(0)).toBeNull();
  });

  it('a confirmação diz exatamente o que sai: pasta, branch local, trabalho no servidor e o registro', () => {
    const text = confirmationText(toggleItem(EMPTY_SELECTION, 'workspace', 'a'));

    expect(text).toContain('1 ambiente de tarefa');
    expect(text).toContain('a pasta de trabalho e a branch local');
    expect(text).toContain('O trabalho já está no servidor');
    expect(text).toContain('registro do descarte fica guardado como evidência');
    expect(text).toContain('A pasta original do seu projeto não é tocada');
    expect(text).not.toContain('clone');
  });

  it('a confirmação conta ambientes e clones separados quando há os dois', () => {
    const selection = toggleItem(
      toggleItem(toggleItem(EMPTY_SELECTION, 'workspace', 'a'), 'workspace', 'b'),
      'clone',
      'c'
    );

    const text = confirmationText(selection);

    expect(text).toContain('2 ambientes de tarefa');
    expect(text).toContain('1 clone');
    expect(text).toContain('cópia do repositório que o Spock baixou');
  });

  it('o resultado leva o nome que a pessoa viu na lista, não o identificador', () => {
    const view = describeOutcome(outcome, plan);

    expect(view.rows).toEqual([
      {
        id: 'app-1-segura-55aabb',
        kind: 'workspace',
        label: workspaceLabel(plan.workspaces[0]!),
        removed: true,
        reason: null
      }
    ]);
    expect(outcomeSummary(view)).toBe('1 item saiu.');
  });

  it('resume o resultado parcial e o que não saiu', () => {
    const partial = describeOutcome(
      {
        results: [
          { id: 'a', kind: 'workspace', removed: true, reason: null },
          { id: 'b', kind: 'workspace', removed: false, reason: 'mudou' }
        ]
      },
      plan
    );
    expect(partial).toMatchObject({ removed: 1, kept: 1 });
    expect(outcomeSummary(partial)).toBe('1 item saiu e 1 ficou. Veja o motivo abaixo.');

    const none = describeOutcome({ results: [{ id: 'b', kind: 'clone', removed: false, reason: 'x' }] }, plan);
    expect(outcomeSummary(none)).toBe('Nada foi apagado. Veja o motivo de cada item abaixo.');
  });

  it('o vazio diz quantos ainda não passaram da idade', () => {
    expect(emptyText({ ...plan, recent: 3 })).toBe('3 ambientes foram mexidos há menos de 14 dias e ficam como estão.');
    expect(emptyText({ ...plan, recent: 1 })).toBe('1 ambiente foi mexido há menos de 14 dias e fica como está.');
    expect(emptyText({ ...plan, recent: 0 })).toBe('Um ambiente aparece aqui quando passa de 14 dias sem mexida.');
  });
});
