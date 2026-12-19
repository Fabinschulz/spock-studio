import { pathTo } from '@/shared/routing';
import { Button } from '@mariliz/ui-kit';
import type { ReactNode } from 'react';

/** O caminho das áreas do Andamento, em linguagem de quem ainda não conhece a tela. */
export function andamentoDetails(): ReactNode {
  return (
    <>
      <p>
        Comece pela Visão geral (atenção e previsão). Entregas mostra fluxo e marcos. Riscos lista o que está ativo e o
        histórico. Decisões guarda o que o time registrou. Fontes diz de onde os números vieram.
      </p>
      <p>
        O período no topo só altera métricas de fluxo e previsão. Para um recorte fechado em texto, use o{' '}
        <Button type="button" variant="text" size="small" href={pathTo('report')}>
          Relatório
        </Button>
        .
      </p>
    </>
  );
}
