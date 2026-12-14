import { EmptyPanel, OptionCard, OptionCardGroup, ProviderLogo, StatusChip } from '@/shared/components';
import { pathTo } from '@/shared/routing';
import type { AiTool } from '@/shared/schema';
import { Button, CursorIcon, TerminalIcon } from '@mariliz/ui-kit';

import { describeToolAvailability, toolBlurb, toolLogoProvider } from '../domain/tool-view';
import styles from './tool-picker.module.scss';

interface ToolPickerProps {
  tools: readonly AiTool[];
  chosen: string | null;
  disabled: boolean;
  onChoose: (id: string) => void;
  /** Lê a lista de novo: quem acabou de instalar uma ferramenta não precisa sair da tela. */
  onRescan: () => void;
}

/** As ferramentas de IA do computador em cartões. Sem nenhuma instalada, o vazio explica o que fazer. */
export function ToolPicker({ tools, chosen, disabled, onChoose, onRescan }: ToolPickerProps) {
  if (!tools.some((tool) => tool.installed)) return <NoToolsState tools={tools} onRescan={onRescan} />;

  return (
    <div className={styles.picker}>
      <OptionCardGroup
        legend="Ferramenta"
        hideLegend
        hint="Só as ferramentas encontradas neste computador podem ser escolhidas."
        disabled={disabled}
      >
        {tools.map((tool) => {
          const availability = describeToolAvailability(tool);
          return (
            <OptionCard
              key={tool.id}
              name="agente"
              value={tool.id}
              checked={chosen === tool.id}
              disabled={!tool.installed}
              onSelect={onChoose}
              icon={<ProviderLogo provider={toolLogoProvider(tool)} fallback={<CursorIcon sx={{ fontSize: 18 }} />} />}
              title={tool.name}
              description={toolBlurb(tool)}
              status={
                <>
                  <StatusChip tone={availability.tone}>{availability.label}</StatusChip>
                  <span className={styles.detail}>{availability.detail}</span>
                </>
              }
            />
          );
        })}
      </OptionCardGroup>
      <div className={styles.rescan}>
        <Button type="button" variant="text" color="inherit" size="small" disabled={disabled} onClick={onRescan}>
          Procurar de novo
        </Button>
      </div>
    </div>
  );
}

function NoToolsState({ tools, onRescan }: Pick<ToolPickerProps, 'tools' | 'onRescan'>) {
  return (
    <EmptyPanel
      icon={<TerminalIcon sx={{ fontSize: 28 }} />}
      title="Nenhuma ferramenta de IA foi encontrada"
      steps={[
        'Instale uma das ferramentas acima (por exemplo, Claude Code ou Codex).',
        'Faça o login nela, no terminal.',
        'Volte a esta tela e procure de novo.'
      ]}
      actions={
        <>
          <Button type="button" variant="contained" onClick={onRescan}>
            Procurar de novo
          </Button>
          <span className={styles.alternative}>
            Prefere usar o Spock dentro da IDE?{' '}
            <Button type="button" variant="text" size="small" href={pathTo('agentsIde')}>
              Usar na IDE
            </Button>
          </span>
        </>
      }
    >
      <p>
        O Spock procurou o comando de cada ferramenta nas pastas de programas do sistema e não achou nenhum. Ele usa a
        ferramenta já instalada, com o login dela, para ler o projeto e responder.
      </p>
      <ul className={styles.supported} aria-label="Ferramentas compatíveis">
        {tools.map((tool) => (
          <li key={tool.id}>
            {tool.name} <code>{tool.binary}</code>
          </li>
        ))}
      </ul>
    </EmptyPanel>
  );
}
