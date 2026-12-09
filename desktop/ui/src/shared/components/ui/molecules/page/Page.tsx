import { cn } from '@/shared/utils';
import type { ReactNode } from 'react';
import { PageHeader, usePageTrail, type Crumb } from '../page-header';
import { PageTabs, usePageTabs } from '../page-tabs';
import styles from './Page.module.scss';

interface PageProps {
  title: ReactNode;
  /** Contagem ou estado curto ao lado do título (ex.: "63 disponíveis"). */
  meta?: ReactNode;
  /** Uma frase de contexto sob o título. A explicação longa vai para uma seção, não para aqui. */
  description?: ReactNode;
  /** O que a tela faz por dentro e o que ela garante: fica recolhido, para a frase de contexto continuar curta. */
  details?: ReactNode;
  /** Sem ela, vale a trilha do shell: só uma tela que foge do menu precisa da sua. */
  breadcrumb?: readonly Crumb[];
  actions?: ReactNode;
  /**
   * `text` (padrão) limita a largura a uma coluna de leitura centralizada. `wide` amplia o teto para listas e tabelas;
   * a coluna continua centralizada na área útil. Telas que ocupam a área inteira usam Workspace, não Page.
   */
  width?: 'text' | 'wide';
  children?: ReactNode;
}

export function Page({ title, meta, description, details, breadcrumb, actions, width = 'text', children }: PageProps) {
  const trail = usePageTrail();
  const tabs = usePageTabs();

  return (
    <div className={cn(styles.page, width === 'wide' && styles.wide)}>
      <PageHeader
        title={title}
        meta={meta}
        description={description}
        details={details}
        breadcrumb={breadcrumb ?? trail}
        actions={actions}
      />
      <PageTabs set={tabs} />
      {children}
    </div>
  );
}
