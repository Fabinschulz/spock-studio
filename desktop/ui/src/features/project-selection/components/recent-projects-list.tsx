import { RecentListItem, RemoveFromListAction, StatusChip } from '@/shared/components';
import type { UndoNotice } from '@/shared/hooks';
import { formatRecentDateTime } from '@/shared/utils';
import { FolderIcon } from '@mariliz/ui-kit';
import { useId } from 'react';

import { useProjectSelectionContext } from '../context/project-selection-context';
import type { RecentProject } from '../domain/types';
import styles from './recent-projects-list.module.scss';

const UNAVAILABLE = 'Indisponível: a pasta não existe mais ou não está acessível';

interface RecentProjectsListProps {
  /** Avisa de que um projeto saiu da lista, com o caminho de volta; quem mostra o aviso é a tela. */
  onRemoved: (notice: UndoNotice) => void;
}

/**
 * Os projetos abertos por último, para retomar o trabalho. A lixeira tira o projeto só desta lista: a pasta e o que o
 * Spock guarda dele não são tocados, e o aviso oferece "Desfazer".
 */
export function RecentProjectsList({ onRemoved }: RecentProjectsListProps) {
  const id = useId();
  const { recents, selected, busy, openRecent, forgetRecent, restoreRecent } = useProjectSelectionContext();
  if (recents.length === 0) return null;

  const remove = async (project: RecentProject) => {
    const result = await forgetRecent(project.id);
    if (!result.ok) {
      onRemoved({ message: `${result.message} O projeto continua na lista.` });
      return;
    }
    onRemoved({
      message: `“${project.displayName}” saiu dos recentes. O projeto não foi excluído.`,
      undo: async () => {
        const undone = await restoreRecent(project.id);
        if (!undone.ok) onRemoved({ message: undone.message });
      }
    });
  };

  return (
    <section className={styles.section} aria-labelledby={`${id}-titulo`}>
      <h2 id={`${id}-titulo`} className={styles.title}>
        Projetos recentes
      </h2>
      <ul className={styles.list} role="list">
        {recents.map((project) => {
          const current = project.id === selected?.recentId;
          return (
            <RecentListItem
              key={project.id}
              icon={<FolderIcon />}
              title={project.displayName}
              meta={
                <>
                  <span title={project.displayPath}>{project.displayPath}</span>
                  {' · '}
                  {project.available ? formatRecentDateTime(project.lastOpenedMs) : UNAVAILABLE}
                </>
              }
              status={current ? <StatusChip tone="info">Aberto</StatusChip> : null}
              current={current}
              disabled={busy || !project.available}
              onOpen={() => void openRecent(project.id)}
              actions={<RemoveFromListAction itemLabel={project.displayName} onRemove={() => void remove(project)} />}
            />
          );
        })}
      </ul>
    </section>
  );
}
