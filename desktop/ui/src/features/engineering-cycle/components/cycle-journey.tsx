import type { ReactNode } from 'react';

/** O caminho da lista do ciclo, em linguagem de quem ainda nao conhece a tela. */
export function cycleOverviewDetails(): ReactNode {
  return (
    <>
      <p>
        Cada linha e uma tarefa do projeto, da Demanda a Entrega. As colunas mostram o estado que o Spock leu em cada
        etapa; a coluna Plano e bloqueios junta o plano aprovado e o que trava o caminho.
      </p>
      <p>
        Aqui so se le: nada roda em paralelo. O resumo no topo conta tarefas, o que pede algo agora, bloqueios ou falhas
        e leituras que falharam. &quot;Sem dado&quot; numa etapa nao e sucesso.
      </p>
    </>
  );
}

/** O caminho do detalhe de uma tarefa no ciclo. */
export function cycleTaskDetails(): ReactNode {
  return (
    <>
      <p>
        Sete etapas na ordem do ciclo. Cada uma traz o estado em texto, o que falta, a evidencia e a proxima acao. O que
        nao tem dado aparece como &quot;sem dado&quot;.
      </p>
      <p>
        Esta tela so le, salvo as decisoes que o painel de Entrega ja oferecia. Abrir ou atualizar nao avanca etapas
        sozinho.
      </p>
    </>
  );
}
