import type { ReactNode } from 'react';

/** O caminho da tela Para revisar, em linguagem de quem ainda nao conhece o hub de decisoes. */
export function reviewDetails(): ReactNode {
  return (
    <>
      <p>
        Esta tela so reune o que espera uma decisao sua. Nada aqui aprova, recusa nem aplica: cada item abre a tela onde
        a decisao acontece.
      </p>
      <p>
        As execucoes valem para todos os projetos. Com um projeto aberto, entram tambem o plano de modernizacao e a
        aplicacao de infraestrutura desse projeto. O aviso da barra de status conta so as execucoes (barato de ler); o
        resumo desta tela pode ser maior.
      </p>
    </>
  );
}
