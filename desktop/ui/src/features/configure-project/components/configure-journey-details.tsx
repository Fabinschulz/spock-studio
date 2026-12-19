import type { ReactNode } from 'react';

/** O caminho do Configurar, em linguagem de quem ainda nao conhece a jornada. */
export function configureJourneyDetails(): ReactNode {
  return (
    <>
      <p>
        Cinco etapas: Projeto (descoberta), Ambiente de IA, Revisao (plano e aprovacao), Aplicacao e Resultado. Nada
        grava no repositorio antes da sua aprovacao na Revisao.
      </p>
      <p>
        Na segunda visita, atalhos de validar ou reverter podem pular etapas do meio. O painel lateral repete o detalhe;
        o resumo numerico conta so o que o motor ja leu nesta etapa. &quot;Sem dado&quot; nao e sucesso.
      </p>
    </>
  );
}
