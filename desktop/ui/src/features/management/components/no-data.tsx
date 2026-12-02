import { Disclosure, EmptyState } from '@/shared/components';
import { pathTo } from '@/shared/routing';
import { Button } from '@mariliz/ui-kit';
import { useNavigate } from 'react-router';

/** Sem dado, a seção fica recolhida: o título diz o que falta, e o CTA leva a sincronizar. */
export function NoData({ title, children }: { title: string; children: string }) {
  const navigate = useNavigate();

  return (
    <Disclosure summary={`${title} — ainda sem dados`}>
      <EmptyState
        action={
          <Button type="button" variant="contained" onClick={() => navigate(pathTo('integrations'))}>
            Sincronizar em Conexões
          </Button>
        }
      >
        {children}
      </EmptyState>
    </Disclosure>
  );
}
