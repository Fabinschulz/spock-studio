import { CodeEditorIcon, RobotIcon, TerminalIcon } from '@mariliz/ui-kit';

import styles from './panels.module.scss';

const ICONS = {
  'claude-code': TerminalIcon,
  cursor: CodeEditorIcon
} as const;

/** Ícone genérico do tipo de ferramenta (terminal, editor, agente): o Spock não usa os logotipos oficiais. */
export function EnvironmentGlyph({ id }: { id: string }) {
  const Icon = id in ICONS ? ICONS[id as keyof typeof ICONS] : RobotIcon;

  return (
    <span className={styles.envGlyph} aria-hidden="true">
      <Icon sx={{ fontSize: 20 }} />
    </span>
  );
}
