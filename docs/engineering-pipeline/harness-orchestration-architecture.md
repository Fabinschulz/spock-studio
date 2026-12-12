# Orquestração do ciclo com o Harness — arquitetura

> Este documento nasce com a seção **Contexto por papel** (EP-4). O EP-7 completa o resto (estado da tarefa, quem chama quem,
> o ciclo de ponta a ponta). Tudo aqui descreve o que o código faz hoje; o que só vale depois de provar com um agente de verdade
> está dito em [O que ainda depende de provar](#o-que-ainda-depende-de-provar-com-um-agente-de-verdade).

## Contexto por papel

### O problema

O pedido ao agente (a tela de Execução monta o texto que a pessoa cola na IDE) dizia ao agente para chamar `spock_context_bootstrap`,
mas não levava nada da tarefa: nem a chave do ticket como foco, nem o trecho do código que o índice acha, nem quem usa os arquivos. E o
registro do que foi entregue (`spock_context_deliveries`) só contava quantos itens ficaram de fora, sem dizer qual nem por quê.

### O que mudou

1. **Um recorte da tarefa dentro do pedido.** Um método novo do motor, `context.taskContext`, monta o recorte; a tela o embute em
   `buildAgentPrompt` ([agent-handoff.ts](../../desktop/ui/src/features/execution/domain/agent-handoff.ts)).
   - O foco é a **chave do ticket**: o pacote é o mesmo que a IDE recebe de `spock_context_bootstrap` (intenção `development`, política
     da IDE, orçamento de 3.000 tokens), só que registrado com a execução e a tarefa. Se o ticket não está sincronizado, o texto do
     pedido vira a consulta ao índice; a chave continua sendo o foco.
   - **Evidência:** até 5 trechos do índice, com `arquivo:linha`.
   - **Quem usa e testes:** para os 3 primeiros arquivos da evidência, o que `spock_impact` devolveria (até 8 dependentes e 5 testes,
     lidos do mapa estrutural do índice).
   - **Sem modelo:** o mesmo índice e o mesmo orçamento dão o mesmo recorte.
   - O pedido continua mandando chamar `spock_boot` com a tarefa e `spock_impact` por arquivo **antes de editar**. O brief do Boot
     **não** é embutido: ele muda com o estado do projeto e o agente o lê na hora. O recorte é ponto de partida, não substituto.
   - Tamanho: o bloco tem teto próprio (`MAX_SLICE_CHARS`) e, se passar, o corte é dito no texto. Todas as regras que já existiam
     (não fazer merge, política de autoria, etc.) ficam como estavam.
2. **O registro diz o motivo de cada item que ficou de fora.** `ContextDeliveryRecord` ganhou, sem tirar nada, `runId`, `taskKey`,
   `role` e `omittedItems` (seção, referência, código e motivo). `omitted` continua sendo só a contagem do orçamento. Um registro
   antigo (sem esses campos) continua legível: `role` vale `implementer` e `omittedItems` vem vazio. Está exposto em
   `spock_context_deliveries` (schema e fixtures regenerados; a mudança é só de campos novos).
3. **Papéis.** Um enum novo, `ContextRole`, em [ContextRole.cs](../../runtime/Mariliz.Application/Context/ContextRole.cs).

### Códigos de omissão

| Código | Quando |
| --- | --- |
| `budget` | não coube no orçamento de tokens (a contagem antiga) |
| `limit` | passou do teto de trechos de evidência do foco |
| `duplicate` | o mesmo trecho já estava no pacote |
| `ide_closed` | a integração não está liberada à IDE (só o vínculo aparece, nunca o conteúdo) |
| `outside_role` | a seção não vai ao papel |
| `withheld` | trechos que a busca achou, mas o arquivo saiu das regras de conhecimento, não existe mais ou vem de fonte externa (um item só, com a contagem no motivo) |

Só `budget` entra em "N itens ficaram de fora pelo orçamento" no texto do pacote; os outros ficam no registro (`omittedItems`) e
em `ContextPackage.Skipped`.

### O que cada papel recebe

`ContextRole` **não é permissão**: quem decide o que pode sair é o `ContextConsumer` (IDE ou app) e isso não mudou. O papel só decide
quais seções fazem sentido para o trabalho. Cada papel lista o que **não** recebe; uma seção nova de uma intenção chega a todos até
alguém decidir o contrário.

| Papel | Não recebe | Por quê |
| --- | --- | --- |
| `implementer` (padrão) | nada | edita o código: o pacote inteiro de sempre |
| `planner` | `history`, `releases`, `commands`, `harness` | planeja com ticket, evidência, mapa e decisões; commits, comandos e estado do harness são ruído |
| `reviewer` | `evidence`, `history`, `shared` | a evidência por busca é o ponto de partida do implementador e enviesaria a leitura do diff; o conhecimento de outros projetos não ajuda a conferir esta mudança |

O papel entra na versão do contexto e na chave do cache: um papel nunca é servido com o pacote do outro. O pacote do `implementer`
não muda por causa do papel.

### Onde cada papel é usado hoje

- `implementer`: o pedido ao agente (a tela de Execução).
- `planner`: o fluxo de planejamento (`ContextPackageFacts`, que alimenta o `workflow.start`).
- `reviewer`: **só o motor sabe montá-lo**; nenhum chamador o usa ainda. A revisão de código (`CodeReviewService`) lê apenas a
  versão do contexto, e `spock_context_bootstrap` não tem parâmetro `role`. Faltou um ponto natural para ligar sem criar camada.

### Provas

- Motor com índice e git de verdade ([TaskContextEndToEndTests](../../runtime/tests/Mariliz.Application.Tests/TaskContextEndToEndTests.cs)):
  evidência do índice, dependentes e testes do mapa, registro com execução e tarefa, revisor sem evidência.
- Motor com índice simulado ([ContextIntentsTests.TaskContext.cs](../../runtime/tests/Mariliz.Application.Tests/ContextIntentsTests.TaskContext.cs)):
  motivo por item (`limit`, `duplicate`, `ide_closed`, `budget`, `outside_role`), papel na versão e no cache, registro antigo legível.
- Texto do pedido ([agent-handoff.test.ts](../../desktop/ui/src/features/execution/domain/agent-handoff.test.ts)): foco, evidência,
  dependentes, testes, instrução de `spock_boot`/`spock_impact`, orçamento, corte dito, regras preservadas.

### O que ainda depende de provar com um agente de verdade

Nada disto foi visto com uma IDE ou um agente reais (INT-00):

- Se o recorte no pedido **melhora o trabalho do agente** (menos arquivos errados, menos idas e vindas) ou só aumenta o texto. A
  medida é comparar tarefas com e sem o recorte; não existe ainda.
- Se o agente **chama `spock_boot` e `spock_impact`** quando o pedido manda, e se o resultado dele bate com o recorte embutido.
- Se o teto de tamanho do bloco serve para tickets e projetos reais (os testes usam índices pequenos).
- Se a lista do que o planejador e o revisor **não** recebem é a certa: foi decidida por raciocínio, não medida.
- A tela de Execução com o recorte não foi vista no aplicativo; o teste usa cliente simulado.

### Limites conhecidos

- A descrição e os anexos do ticket não entram no recorte (só o que o `ContextEngine` já entrega do item; leitura de anexos e
  comentários é do EP-1).
- O juiz de qualidade, em Python, ainda recebe o recorte do planejador, sem papel próprio.
- Uma tarefa nova no mesmo projeto reaproveita o pacote em cache se nada mudou; o registro marca `reused`.
