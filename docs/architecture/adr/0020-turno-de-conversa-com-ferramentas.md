# ADR-0020 — Turno de conversa com ferramentas do catálogo

**Status:** aceita em 2026-12-15. Estende a [ADR-0010](0010-universal-boot.md) sem revogá-la.
**Contexto:** [../../universal-intelligence/auditoria-2026-12-15-lacunas.md](../../universal-intelligence/auditoria-2026-12-15-lacunas.md) (L3, L4, L6).

## Contexto

A ADR-0010 recusou "um agente universal" e disse que o modelo não escolhe ferramenta livremente: o Boot reconhece a intenção
pelo léxico, o modelo só desempata, e a resposta é um modelo fixo de texto. A auditoria de 2026-12-15 mostrou o custo disso
na Home: nenhuma resposta é escrita por modelo (L3), não existe chamada de ferramenta em lugar nenhum (L4) e o histórico da
sessão não volta para o modelo (L6). "Liste minhas tarefas abertas no Jira" chega a um cartão com contagem, e uma pergunta de
seguimento ("e quais estão atrasadas?") recomeça do zero.

A fatia 2 deu ao gateway de modelo o transporte de ferramentas nos três formatos (OpenAI, Anthropic, Gemini), sem executar nada.

## Decisão

1. **Um turno de conversa** (`conversation.turn`) responde a uma mensagem da pessoa num projeto autorizado com texto escrito
   pelo modelo, a partir do histórico da sessão do Workspace (ADR-0019) e do resultado de ferramentas.
2. **As ferramentas são as capacidades do catálogo**, e só as que:
   - executam direto (`ExecutionMode.Direct`) por um método do motor que existe nesta sessão;
   - leem, consultam ou calculam sobre o que já existe (`Read`, `Query`, `Analysis`): nada de preparação, configuração ou escrita;
   - cabem no prazo comum de um pedido: o que tem prazo próprio no protocolo (a revisão de código, o índice) fica na tela;
   - o `PermissionEvaluator` libera agora, com os fatos do projeto (sem integração vinculada, a ferramenta nem é oferecida).
3. **O modelo propõe; o motor autoriza a cada chamada.** Antes de executar, o turno confere de novo a capacidade, os fatos e a
   permissão. Os argumentos passam pela mesma ficha do Boot (`CapabilityParameters`): número fora da faixa é ajustado, valor
   fora da lista fechada some, e o `projectId` é sempre o do turno, nunca do modelo.
4. **O despacho é o mesmo do Boot** (`DispatchInternalAsync` com a identidade do Boot): um método que pertence à pessoa é
   recusado ali mesmo que um catálogo errado o oferecesse.
5. **O que volta das ferramentas é dado, não instrução.** O resultado vai ao modelo sem segredo, cortado e dentro de um
   delimitador, e as instruções do sistema dizem que nada dentro dele manda no modelo. Isso reduz, não elimina, o risco de
   injeção por conteúdo recuperado (título de tarefa, descrição): por isso as ferramentas só leem.
6. **Limites por turno:** no máximo 4 chamadas ao modelo, 8 execuções de ferramenta, prazo por chamada, histórico das últimas
   mensagens com tamanho limitado. Passou do limite, o turno responde com o que já leu e diz que parou.
7. **Sem modelo configurado, o turno não finge.** Ele devolve `model_unavailable` e a tela continua com o Boot de sempre.
8. **Registro:** a pergunta e a resposta ficam na sessão do Workspace (que já guarda a conversa); a auditoria guarda só
   contagens, ids de capacidade, tokens, modelo e hash do pedido, nunca o texto.
9. **Trabalho do Boot sai da conversa (emenda de 2026-12-17).** Se o pedido é um comando (sem "?") que o léxico do Boot reconhece com
   peso alto (`BootRouteMinScore`, 8) e a ficha não é uma leitura que a conversa executa (revisão de minutos, handoff para uma tela,
   o que grava), o turno devolve `boot_work` antes de chamar o modelo e a tela segue com o Boot, que tem progresso, parada e permissão.
   Antes, o modelo gastava uma chamada para dizer "isso se faz na tela". Pergunta sobre o assunto ("o que a revisão faz?") continua
   com o modelo. Nada é gravado na sessão pelo turno: quem grava é o Boot, quando termina.

## O que continua da ADR-0010

- O Boot segue sendo o caminho de pedido com plano, passos, retomada e encaminhamento para telas.
- Nada que altera o projeto, a nuvem ou um provedor externo roda pela conversa: isso continua sendo passo da pessoa.
- O nível de autonomia continua com teto 1 (leitura e preparação), e a conversa usa menos que isso (só leitura).

## Consequências

- A Home passa a ter respostas de modelo quando há modelo configurado, com o mesmo controle de permissão do Boot. Texto
  livre com projeto aberto vai ao turno; o tipo de atividade marcado, os anexos, os atalhos e as retomadas continuam pelo
  Boot, que sabe abrir a tela certa. Se o modelo falhar, o Boot responde e a tela diz em uma linha que foi sem o modelo.
- Cada turno gasta tokens: o custo aparece na auditoria e na finalidade própria do modelo (`conversation`), que a pessoa pode
  apontar para um modelo mais barato.
- O turno publica o andamento por etapa (pensando, ferramenta, resposta) no canal de eventos que a Home já ouve e, desde a
  fatia 3b, o texto parcial do modelo (`conversation.text`). O transporte lê a resposta em SSE de OpenAI, Anthropic e Gemini e
  remonta a resposta inteira, lida pelo mesmo `Read` de cada formato; compatíveis e motor local seguem de uma vez. O gateway
  só solta o texto até o último espaço e passa o trecho inteiro pela redação a cada vez, para um segredo nunca sair pela
  metade; o turno manda no máximo um evento a cada 100 ms. O texto parcial não vai para a sessão nem para a auditoria: o que
  fica é a resposta final, igual à da chamada de uma vez.
- A pessoa pode parar o turno (fatia 4): `progress.cancel` com o `progressId` do turno, aceito só do canal que o pediu.
  O turno parado devolve `cancelled`, não grava pergunta nem resposta na sessão e fica na auditoria como parado. Para isso
  `conversation.turn` roda fora do laço do motor, como o Boot: no laço, a espera pelo modelo prenderia o próprio pedido de
  parar.
