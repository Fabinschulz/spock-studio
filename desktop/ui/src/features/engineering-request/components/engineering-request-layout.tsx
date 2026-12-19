import { Page } from '@/shared/components/ui';
import type { ReactNode } from 'react';

interface EngineeringRequestLayoutProps {
  description: string;
  /** Prefixo de domínio; com projeto aberto inclui o nome. */
  meta?: string;
  children: ReactNode;
}

/** Larga de propósito: o pedido tem duas colunas e só cabe em coluna de leitura na janela estreita. */
export function EngineeringRequestLayout({
  description,
  meta = 'Engenharia',
  children
}: EngineeringRequestLayoutProps) {
  return (
    <Page title="Pedido de engenharia" meta={meta} description={description} width="wide">
      {children}
    </Page>
  );
}
