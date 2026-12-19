import { Disclosure } from '@/shared/components';
import type { ReactNode } from 'react';

import styles from './detail-section.module.scss';

/** O que a pessoa consulta quando quer: recolhido, com o número no título, e aberto só onde há o que decidir ou o que está acontecendo. */
export function DetailSection({
  title,
  defaultOpen = false,
  children
}: {
  title: string;
  defaultOpen?: boolean;
  children: ReactNode;
}) {
  return (
    <Disclosure summary={title} defaultOpen={defaultOpen} className={styles.section}>
      {children}
    </Disclosure>
  );
}
