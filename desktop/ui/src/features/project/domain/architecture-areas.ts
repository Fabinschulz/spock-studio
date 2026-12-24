import type { WorkspaceListGroup } from '@/shared/components';
import type { ProjectArchitecture, ProjectModernization } from '@/shared/schema';

/** As áreas da tela Arquitetura: cada uma é um painel na área central. */
export type ArchitectureAreaId = 'assessment' | 'analysis' | 'modernization' | 'parity';

export const DEFAULT_ARCHITECTURE_AREA: ArchitectureAreaId = 'assessment';

const count = (items: number, one: string, many: string) => `${items} ${items === 1 ? one : many}`;

/** Uma violação de direção é um achado de gravidade `warning`; o resto é tamanho e testes. */
export const violationsOf = (report: ProjectArchitecture['report']) =>
  report.findings.filter((finding) => finding.severity === 'warning');

export function describeAssessment(architecture: ProjectArchitecture | null): string | undefined {
  if (!architecture) return undefined;
  const { assessment } = architecture;
  if (!assessment) return 'Ainda não gravada';
  if (!assessment.valid) {
    const failing = assessment.checks.filter((check) => !check.passed).length;
    return count(failing, 'verificação falhando', 'verificações falhando');
  }
  return `Conferida · ${count(assessment.divergences.length, 'divergência', 'divergências')}`;
}

export function describeAnalysis(architecture: ProjectArchitecture | null): string | undefined {
  if (!architecture) return undefined;
  const violations = violationsOf(architecture.report).length;
  return violations === 0
    ? 'Sem violações de direção'
    : count(violations, 'violação de direção', 'violações de direção');
}

export function describePlan(modernization: ProjectModernization | null): string | undefined {
  if (!modernization) return undefined;
  if (!modernization.plan) return 'Ainda não gravado';
  if (!modernization.plan.valid) return 'Não passou nas verificações';
  // Aguarda a pessoa o que ainda não foi decidido e o que mudou depois da decisão.
  const waiting = modernization.plan.steps.filter((step) => {
    const status = modernization.steps.find((state) => state.stepId === step.id)?.status ?? 'pending';
    return status === 'pending' || status === 'changed';
  }).length;
  const steps = count(modernization.plan.steps.length, 'passo', 'passos');
  return waiting > 0 ? `${steps} · ${count(waiting, 'aguarda você', 'aguardam você')}` : steps;
}

/**
 * A lista lateral. Cada detalhe só aparece quando a leitura dele chegou: sem leitura, o item fica só com o nome, nunca com um
 * número inventado.
 */
export function architectureAreaGroups(
  architecture: ProjectArchitecture | null,
  modernization: ProjectModernization | null
): WorkspaceListGroup[] {
  return [
    {
      id: 'diagnosis',
      label: 'Diagnóstico',
      items: [
        { id: 'assessment', label: 'Avaliação do agente', detail: describeAssessment(architecture) },
        { id: 'analysis', label: 'Análise do Spock', detail: describeAnalysis(architecture) }
      ]
    },
    {
      id: 'evolution',
      label: 'Evolução',
      items: [
        { id: 'modernization', label: 'Plano de modernização', detail: describePlan(modernization) },
        // Sem resumo na lista: o par e a paridade só são lidos quando a pessoa abre a área.
        { id: 'parity', label: 'Paridade' }
      ]
    }
  ];
}
