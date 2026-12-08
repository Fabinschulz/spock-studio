import { CollapsibleSection, Tooltip } from '@/shared/components';
import { Link } from 'react-router';

import { visibleScreens, type HomeArea } from './home-areas';
import styles from './home-explore.module.scss';

interface HomeExploreProps {
  areas: readonly HomeArea[];
  hasProject: boolean;
}

export function HomeExplore({ areas, hasProject }: HomeExploreProps) {
  if (areas.length === 0) return null;

  return (
    <section className={styles.section} aria-label="Explorar o Spock">
      {/* O mesmo mapa do menu lateral: fica recolhido para a Home não virar um índice. */}
      <CollapsibleSection title="Explorar todas as áreas">
        <div className={styles.grid}>
          {areas.map((area) => {
            const { available, hidden } = visibleScreens(area, hasProject);
            return (
              <nav key={area.id} className={styles.area} aria-label={area.label}>
                <Link to={area.to} className={styles.header}>
                  <span className={styles.areaIcon} aria-hidden="true">
                    {area.icon}
                  </span>
                  <span className={styles.areaTitle}>{area.label}</span>
                </Link>
                <p className={styles.description}>{area.description}</p>
                <ul className={styles.list} role="list">
                  {available.map((screen) => (
                    <li key={screen.id}>
                      <Tooltip title={screen.summary ?? ''}>
                        <Link to={screen.to} className={styles.link}>
                          <span className={styles.linkIcon} aria-hidden="true">
                            {screen.icon}
                          </span>
                          {screen.label}
                        </Link>
                      </Tooltip>
                    </li>
                  ))}
                </ul>
                {hidden > 0 ? (
                  <p className={styles.locked}>
                    {hidden === 1 ? 'Mais 1 tela depois' : `Mais ${hidden} telas depois`} de abrir um projeto.
                  </p>
                ) : null}
              </nav>
            );
          })}
        </div>
      </CollapsibleSection>
    </section>
  );
}
