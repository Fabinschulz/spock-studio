import type { ReactNode } from 'react';

/** O caminho da tela Execucao, em linguagem de quem ainda nao conhece o miolo operacional. */
export function executionDetails(): ReactNode {
  return (
    <>
      <p>
        Esta tela acompanha um pedido ja em andamento: o guia no topo mostra a jornada (analise, aprovacao, resultado,
        implementacao e entrega). Abrir a tela nao dispara nem reverte nada.
      </p>
      <p>
        Aprovar acoes, desfazer e entregar o PR ficam nas acoes do corpo. O resumo numerico (etapas, linha do tempo,
        evidencias, modelo) so conta o que o motor registrou nesta execucao; ausencia aparece como &quot;Sem
        dados&quot;, nao como sucesso.
      </p>
    </>
  );
}
