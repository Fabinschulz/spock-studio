import type { McpStatus } from '@/features/agents';
import { AppIcon } from '@/shared/components';

import { AiConnections } from './ai-connections';
import { ModelControl } from './model-control';
import { RequestSection } from '../request-section';

interface AiPlanningSectionProps {
  /** Há modelo configurado? `null` até o motor responder. */
  modelConfigured: boolean | null;
  /** A ferramenta de IA da pessoa está ligada ao Spock neste projeto? É outra conexão que o modelo do motor. */
  mcp: McpStatus;
}

/** As duas conexões de IA que um pedido pode usar. Nenhuma é obrigatória, e uma não configura a outra. */
export function AiPlanningSection({ modelConfigured, mcp }: AiPlanningSectionProps) {
  return (
    <RequestSection icon={<AppIcon name="intelligence" size="inherit" />} title="IA no planejamento" tag="optional">
      <AiConnections
        mcp={mcp}
        modelConfigured={modelConfigured}
        modelControl={<ModelControl configured={modelConfigured} />}
      />
    </RequestSection>
  );
}
