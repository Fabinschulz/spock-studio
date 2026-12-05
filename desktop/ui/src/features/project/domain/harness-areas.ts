import type { WorkspaceListGroup } from '@/shared/components';
import type { HarnessStatus } from '@/shared/schema';

/** As áreas da tela Regras e assistentes: cada uma é um painel na área central. */
export type HarnessAreaId = 'components' | 'revisions' | 'library' | 'mcp' | 'policy';

export const DEFAULT_HARNESS_AREA: HarnessAreaId = 'components';

const count = (items: number, one: string, many: string) => `${items} ${items === 1 ? one : many}`;

/** O que a lista lateral diz do Harness lido: só o que a leitura trouxe, nunca um número que ela não confirmou. */
export function describeHarnessSummary(harness: HarnessStatus | null): string | undefined {
  if (!harness) return undefined;
  if (!harness.applied) return 'Ainda não aplicado';
  if (!harness.lockReadable) return 'Lock ilegível';
  const attention = harness.modified + harness.missing;
  const total = count(harness.components.length, 'componente', 'componentes');
  return attention > 0 ? `${total} · ${count(attention, 'pede atenção', 'pedem atenção')}` : `${total} íntegros`;
}

/** A lista lateral de um projeto aberto. */
export function harnessAreaGroups(harness: HarnessStatus | null): WorkspaceListGroup[] {
  return [
    {
      id: 'applied',
      label: 'Neste projeto',
      items: [
        { id: 'components', label: 'Componentes aplicados', detail: describeHarnessSummary(harness) },
        { id: 'revisions', label: 'Revisões' }
      ]
    },
    {
      id: 'capabilities',
      label: 'Capacidades',
      items: [
        { id: 'library', label: 'Biblioteca de capacidades' },
        { id: 'mcp', label: 'Servidores MCP' },
        { id: 'policy', label: 'Política do hook' }
      ]
    }
  ];
}

/** Sem projeto aberto só há o que não depende dele: o catálogo geral e a política do hook. */
export function generalAreaGroups(): WorkspaceListGroup[] {
  return [
    {
      id: 'capabilities',
      label: 'Capacidades',
      items: [
        { id: 'library', label: 'Biblioteca de capacidades' },
        { id: 'policy', label: 'Política do hook' }
      ]
    }
  ];
}
