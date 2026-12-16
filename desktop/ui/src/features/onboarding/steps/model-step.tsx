import { AiWaysCard } from '@/features/agents';
import type { AiTool } from '@/shared/schema';
import { InlineNotice } from '@/shared/components';
import { paths } from '@/shared/routing';

interface ModelStepProps {
  modelConfigured: boolean | null;
  tools: readonly AiTool[] | null;
}

/**
 * Os dois caminhos que o Spock já tem: a chave de um provedor (o motor chama o modelo) ou um agente instalado (Claude Code,
 * Codex, Cursor), que roda com a conta da própria ferramenta. O Spock não usa a assinatura da IDE como se fosse uma chave.
 */
export function ModelStep({ modelConfigured, tools }: ModelStepProps) {
  return (
    <>
      <AiWaysCard
        modelConfigured={modelConfigured}
        tools={tools}
        keyTo={paths.connectionsModels}
        agentTo={paths.agentsIde}
      />
      <InlineNotice tone="info">
        Um agente instalado usa a conta dele, pela CLI oficial: o Spock não lê nem reaproveita a assinatura da IDE.
      </InlineNotice>
    </>
  );
}
