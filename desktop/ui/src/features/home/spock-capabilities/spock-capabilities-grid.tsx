import {
  ArrowRightIcon,
  BoardIcon,
  BriefcaseIcon,
  ChartBarIcon,
  ChatIcon,
  CloudIcon,
  FolderIcon,
  GridIcon,
  ListViewRectangleIcon,
  PlugIcon,
  ReloadIcon
} from '@mariliz/ui-kit';
import { cn } from '@/shared/utils';
import { type ReactNode } from 'react';

import styles from './spock-capabilities-grid.module.scss';
import type { SpockCapability } from './capabilities';

const ICONS: Record<SpockCapability['id'], ReactNode> = {
  'open-project': <FolderIcon />,
  database: <GridIcon />,
  integrations: <PlugIcon />,
  routines: <ReloadIcon />,
  analyze: <BriefcaseIcon />,
  request: <ListViewRectangleIcon />,
  code: <ChatIcon />,
  portfolio: <ChartBarIcon />,
  models: <CloudIcon />,
  runs: <BoardIcon />
};

interface SpockCapabilitiesGridProps {
  capabilities: readonly SpockCapability[];
  onActivate: (capability: SpockCapability) => void;
}

export function SpockCapabilitiesGrid({ capabilities, onActivate }: SpockCapabilitiesGridProps) {
  return (
    <section className={styles.section} aria-label="O que o Spock faz por você">
      <h2 className={styles.eyebrow}>O que o Spock faz por você</h2>
      <ul className={styles.grid} role="list">
        {capabilities.map((capability) => (
          <li key={capability.id} className={styles.cell}>
            <button
              type="button"
              className={cn(styles.card, capability.primary && styles.primary)}
              onClick={() => onActivate(capability)}
            >
              <span className={styles.icon} aria-hidden="true">
                {ICONS[capability.id] ?? <BoardIcon />}
              </span>
              <span className={styles.body}>
                <span className={styles.title}>{capability.title}</span>
                <span className={styles.description}>{capability.description}</span>
              </span>
              <span className={styles.arrow} aria-hidden="true">
                <ArrowRightIcon fontSize="small" />
              </span>
            </button>
          </li>
        ))}
      </ul>
    </section>
  );
}
