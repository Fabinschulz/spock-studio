import type { ReactNode } from 'react';

/** O caminho da tela Avaliações, em linguagem de quem ainda não conhece o painel. */
export function assessmentDetails(): ReactNode {
  return (
    <>
      <p>
        Na lista ao lado: Nova avaliação (ambiente e plano), Painel e histórico (números do projeto) e cada avaliação já
        criada. Dentro de uma avaliação, a aba Relatório traz o Markdown da última execução.
      </p>
      <p>
        O fluxo típico é conhecer o mapa, montar o plano, executar e voltar ao Painel para ver taxa de aprovação,
        cobertura e tendência. Nada neste painel executa o sistema de novo: só lê o que o motor gravou.
      </p>
    </>
  );
}
