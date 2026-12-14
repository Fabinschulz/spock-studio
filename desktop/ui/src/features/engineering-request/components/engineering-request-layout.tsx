import { Page } from '@/shared/components/ui';
import type { ReactNode } from 'react';

interface EngineeringRequestLayoutProps {
  description: string;
  /** Prefixo de domínio; com projeto aberto inclui o nome. */
  meta?: string;
  details?: ReactNode;
  children: ReactNode;
}

export function EngineeringRequestLayout({
  description,
  meta = 'Engenharia',
  details,
  children
}: EngineeringRequestLayoutProps) {
  return (
    <Page title="Pedido de engenharia" meta={meta} description={description} details={details}>
      {children}
    </Page>
  );
}
