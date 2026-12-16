import { AppIcon, type AppIconName } from '@/shared/components';

import styles from './panels.module.scss';

const ICONS: Record<string, AppIconName> = {
  'claude-code': 'terminal',
  cursor: 'editor'
};

/** Ícone genérico do tipo de ferramenta (terminal, editor, agente): o Spock não usa os logotipos oficiais. */
export function EnvironmentGlyph({ id }: { id: string }) {
  const icon = ICONS[id] ?? 'agent';

  return (
    <span className={styles.envGlyph} aria-hidden="true">
      <AppIcon name={icon} size="lg" />
    </span>
  );
}
