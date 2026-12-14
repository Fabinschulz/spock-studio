import { Page } from '@/shared/components/ui';
import type { ReactNode } from 'react';

interface EngineeringRequestLayoutProps {
  description: string;
  /** Prefixo de domínio; com projeto aberto inclui o nome. */
  meta?: string;
  children: ReactNode;
}

export function EngineeringRequestLayout({
  description,
  meta = 'Engenharia',
  children
}: EngineeringRequestLayoutProps) {
  return (
    <Page title="Pedido de engenharia" meta={meta} description={description}>
      {children}
    </Page>
  );
}
