import { paths } from '@/shared/routing';
import { BookOpenIcon, ListViewRectangleIcon, PlugIcon, PulseIcon } from '@mariliz/ui-kit';
import type { ReactNode } from 'react';
import { Link } from 'react-router';

import styles from './project-resources.module.scss';

interface ProjectResourcesProps {
  /** Mostra as tarefas do projeto na própria conversa. */
  onTasks: () => void;
  /** Abre o histórico e as atividades ao lado. */
  onActivity: () => void;
  busy?: boolean;
}

interface TileProps {
  icon: ReactNode;
  title: string;
  description: string;
}

function TileBody({ icon, title, description }: TileProps) {
  return (
    <>
      <span className={styles.icon} aria-hidden="true">
        {icon}
      </span>
      <span className={styles.text}>
        <span className={styles.title}>{title}</span>
        <span className={styles.description}>{description}</span>
      </span>
    </>
  );
}

/** Os quatro lugares do projeto a que a pessoa volta com frequência, a um clique e fora do caminho do pedido. */
export function ProjectResources({ onTasks, onActivity, busy = false }: ProjectResourcesProps) {
  return (
    <section className={styles.section} aria-labelledby="project-resources-title">
      <div className={styles.header}>
        <h2 id="project-resources-title" className={styles.heading}>
          Recursos do projeto
        </h2>
        <p className={styles.note}>Acessar quando necessário</p>
      </div>
      <ul className={styles.grid}>
        <li>
          <button type="button" className={styles.tile} disabled={busy} onClick={onTasks}>
            <TileBody
              icon={<ListViewRectangleIcon fontSize="small" />}
              title="Tarefas"
              description="Consultar atividades"
            />
          </button>
        </li>
        <li>
          <Link className={styles.tile} to={paths.integrations}>
            <TileBody icon={<PlugIcon fontSize="small" />} title="Conexões" description="Configurar integrações" />
          </Link>
        </li>
        <li>
          <button type="button" className={styles.tile} onClick={onActivity}>
            <TileBody icon={<PulseIcon fontSize="small" />} title="Atividades" description="Acompanhar histórico" />
          </button>
        </li>
        <li>
          <Link className={styles.tile} to={paths.projectKnowledge}>
            <TileBody icon={<BookOpenIcon fontSize="small" />} title="Conhecimento" description="Contexto do projeto" />
          </Link>
        </li>
      </ul>
    </section>
  );
}
