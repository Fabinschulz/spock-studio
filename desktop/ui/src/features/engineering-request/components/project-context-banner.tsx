import type { SelectedProject } from '@/features/project-selection';
import { pathTo } from '@/shared/routing';
import { Button, FolderIcon, SettingIcon } from '@mariliz/ui-kit';
import { useNavigate } from 'react-router';

import styles from '../engineering-request-page.module.scss';

/** Onde o impacto será analisado, à vista antes do formulário, com o atalho para ajustar o projeto. */
export function ProjectContextBanner({ project }: { project: SelectedProject }) {
  const navigate = useNavigate();
  return (
    <div className={styles.context} role="group" aria-label="Projeto do pedido">
      <span className={styles.contextIcon} aria-hidden="true">
        <FolderIcon />
      </span>
      <div className={styles.contextText}>
        <span className={styles.contextLabel}>Projeto</span>
        <span className={styles.contextName}>{project.displayName}</span>
        <code className={styles.contextPath}>{project.displayPath}</code>
      </div>
      <Button
        type="button"
        variant="text"
        color="inherit"
        size="small"
        startIcon={<SettingIcon aria-hidden="true" />}
        onClick={() => navigate(pathTo('configure'))}
      >
        Configurar projeto
      </Button>
    </div>
  );
}
