import { handoffDraftPlanSchema, type HandoffScenario, type QaHandoff } from '@/shared/schema';
import { readPreference, writePreference } from '@/shared/utils';
import { z } from 'zod';

/**
 * O que a tela de Execução leva para a de Avaliações quando a pessoa clica em "Abrir no QA": o ambiente recomendado e o rascunho do plano. Viaja
 * no estado da navegação (como o retorno e o pedido) e nunca leva valor de variável nem credencial: só o que o motor já devolveu em texto.
 */
const prefillSchema = z.object({
  projectId: z.string(),
  branch: z.string(),
  taskKey: z.string().nullable(),
  kind: z.enum(['local', 'development', 'staging']),
  baseUrl: z.string(),
  draftPlan: handoffDraftPlanSchema.nullable(),
  scenarios: z.array(z.object({ title: z.string(), executable: z.boolean() })),
  credentialNotes: z.array(z.string())
});
export type QaPrefill = z.infer<typeof prefillSchema>;

const STATE_KEY = 'qaHandoff';

export function prefillFrom(handoff: QaHandoff, branch: string): QaPrefill {
  return {
    projectId: handoff.projectId,
    branch,
    taskKey: handoff.key,
    kind: handoff.environment.recommended,
    baseUrl: handoff.environment.baseUrlHint ?? '',
    draftPlan: handoff.draftPlan,
    scenarios: handoff.scenarios.map((scenario: HandoffScenario) => ({
      title: scenario.title,
      executable: scenario.executable
    })),
    credentialNotes: handoff.credentials.map((need) => need.reason)
  };
}

export function qaPrefillState(prefill: QaPrefill): { [STATE_KEY]: QaPrefill } {
  return { [STATE_KEY]: prefill };
}

/** `null` sem um estado válido ou de outro projeto: a tela de Avaliações então abre como sempre abriu. */
export function readQaPrefill(state: unknown, projectId: string): QaPrefill | null {
  if (typeof state !== 'object' || state === null || !(STATE_KEY in state)) return null;
  const parsed = prefillSchema.safeParse((state as Record<string, unknown>)[STATE_KEY]);
  return parsed.success && parsed.data.projectId === projectId ? parsed.data : null;
}

// ---- A avaliação criada a partir do handoff, para ligar o relatório à tarefa depois de executar ----

const LINK_KEY = 'spock.qa-handoff-assessments.v1';
const KEEP = 30;

const linkStoreSchema = z.record(z.string(), z.string());

function loadLinks(): Record<string, string> {
  const raw = readPreference(LINK_KEY);
  if (!raw) return {};
  try {
    const parsed = linkStoreSchema.safeParse(JSON.parse(raw));
    return parsed.success ? parsed.data : {};
  } catch {
    return {};
  }
}

const linkKey = (projectId: string, branch: string) => `${projectId}|${branch}`;

/** Só neste computador: o motor não sabe qual avaliação nasceu de qual tarefa até o relatório ser ligado. */
export function rememberHandoffAssessment(projectId: string, branch: string, assessmentId: string): void {
  const entries = Object.entries(loadLinks()).filter(([key]) => key !== linkKey(projectId, branch));
  entries.push([linkKey(projectId, branch), assessmentId]);
  writePreference(LINK_KEY, JSON.stringify(Object.fromEntries(entries.slice(-KEEP))));
}

export function recallHandoffAssessment(projectId: string, branch: string): string | null {
  return loadLinks()[linkKey(projectId, branch)] ?? null;
}
