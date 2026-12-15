import type { ReactNode } from 'react';

/** O caminho da tela Avaliações, em linguagem de quem ainda não conhece o painel. */
export function assessmentDetails(): ReactNode {
  return (
    <>
      <p>
        Na lista ao lado: Nova avaliação (ambiente e plano), Painel e histórico (números do projeto) e cada avaliação já
        criada. Dentro de uma avaliação: Plano, Execução (última corrida com totais e tempos do motor), Evidências e
        Relatório.
      </p>
      <p>
        O fluxo típico é conhecer o mapa, montar o plano, executar e voltar ao Painel para ver taxa de aprovação,
        cobertura e tendência. A aba Execução só lê a corrida gravada; o Painel agrega o projeto. Nada no Painel executa
        o sistema de novo.
      </p>
    </>
  );
}
