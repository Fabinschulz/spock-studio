# Proposta: como o Spock passa a observar a execução dos testes da tarefa

> **Estado: decisões DD-TO-1 a DD-TO-6 tomadas pelo dono em 2026-12-17 (seção abaixo). Nada disto está implementado.** O que já foi entregue na mesma rodada é só o ponto dos critérios
> (história do backlog → juiz de cobertura), descrito em [engineering-quality-gates.md](engineering-quality-gates.md).

## O problema, numa rodada real

Numa tarefa de um projeto novo, o agente rodou `npm test`, `npm run lint` e `npm run build` na pasta isolada da tarefa e todos passaram. Mesmo assim o gate
`DG-004` ("testes observados e passando") ficou `needs_input` com `tests_not_observed`, e o PR saiu com "rodei à mão". Está certo que ficou: o Spock não viu
nenhuma execução. O que falta não é aceitar a palavra do agente, é um caminho em que o Spock **veja** a execução.

## Por que não basta o agente registrar o resultado

A primeira ideia é uma ferramenta MCP em que o agente informa comando, código de saída, resumo e hash do commit. O Spock conferiria o formato e gravaria como
evidência. **Isso não observa nada**: é o agente dizendo que passou, só que em campos. O código de saída, o resumo e até o hash são texto que o próprio agente
escreve, e o `DG-004` existe justamente para não depender disso (o piso do gate não cede, e o texto de entrega do agente já manda "nunca simule uma aprovação").

Se o dono quiser mesmo ter esse registro, ele só pode valer como **relato do agente**: aparece no relatório, nunca fecha `DG-004` e nunca vira `passed`. Não vale
o trabalho de contrato e de tela para isso; fica como alternativa C abaixo.

## Alternativas

| | O que é | Observa de verdade? | Custo |
| --- | --- | --- | --- |
| **A. O Spock roda o script detectado na pasta da tarefa, com autorização permanente da pessoa** | A pessoa autoriza, por projeto e por verificação (ex.: `test:.:npm`), que o agente peça ao Spock para rodá-la. O Spock executa na worktree da tarefa, grava a evidência e o `DG-004` a lê | **Sim**: quem executa é o Spock, e a evidência traz o `treeId` do que foi rodado | Médio: autorização persistente, ferramenta nova, evidência gravada |
| B. A pessoa roda a revisão da branch da tarefa na tela Qualidade, marcando a verificação de testes | Já existe hoje (`ReviewOptions.GateIds` + `GatesApproved`, com a worktree como `gatesRoot`) | Sim | Nenhum, mas depende de a pessoa lembrar e de a revisão ser a mais recente |
| C. O agente registra o resultado por ferramenta | Relato do agente, sem execução do Spock | **Não** | Baixo, e não resolve o gate |

**Recomendação: A**, com B continuando como o caminho manual e C descartada como evidência.

## Desenho da alternativa A

1. **Autorização permanente (a decisão central).** Guardada na pasta de dados do Spock, nunca no projeto (o agente edita o projeto). Tem projeto, id da
   verificação do catálogo de gates (`QualityGateCatalog`, o mesmo de hoje), a impressão do comando (`dotnet test X`, `npm run test`) e quem autorizou e quando.
   Mudou o script no `package.json`, a impressão muda e a autorização deixa de valer até a pessoa confirmar de novo. A pessoa revoga quando quiser.
2. **Ferramenta `spock_run_checks`** (nova, não é `readOnly`, auditada). Recebe só o `kind` (`test`, `lint`, `build`, `typecheck`) e o projeto. Não recebe
   comando, código de saída nem resumo: não há campo para o agente afirmar nada. Roda só o que está detectado **e** autorizado, na worktree que o
   `WorkingCopyResolver` prova ser do projeto, usando o `GateRunner` de hoje (tempo limite, ambiente sem as variáveis com cara de segredo).
3. **Evidência gravada** (na pasta de dados do Spock): comando, código de saída, duração, cauda do log (e o hash dela), `treeId` e commit da pasta no momento
   da execução. A cauda do log passa pelo mesmo corte de segredos que o relatório já usa.
4. **`spock_delivery_check` e o ciclo leem a evidência.** `DeliveryInputs.ExtraGates` já existe para "resultados de build e teste que não estão na revisão":
   a execução gravada entra por ali e `TestQuality` a conta como observada. Só conta se o `treeId` da execução é o da pasta de agora; se o código mudou depois,
   continua `tests_not_observed`, com a frase "a execução é de outra versão do código".
5. **Sem autorização ou com a verificação não detectada**, o resultado é `needs_input` com o passo exato para a pessoa (autorizar em Qualidade ou rodar a
   revisão da branch). Nunca "passou".

## Decisões do dono (2026-12-17)

- **DD-TO-1: autorização por projeto e verificação.** Uma vez, por exemplo `test` no npm. Mudou o script no manifesto, a impressão do comando muda e a autorização cai até a pessoa confirmar de novo.
- **DD-TO-2: o agente pode disparar** `spock_run_checks`, só do que a pessoa autorizou. É a primeira ferramenta do MCP que roda código do projeto: os textos e testes que dizem "o MCP só lê" precisam ser revistos junto.
- **DD-TO-3: sem sandbox, como hoje** (processo filho, com a pessoa autorizando, como o `GateRunner` já faz). Sem exigência extra sobre manifestos.
- **DD-TO-4: limites**: 5 minutos por verificação e 3 execuções por tarefa.
- **DD-TO-5: só `test` fecha o `DG-004`.** `lint`, `build` e `typecheck` entram como evidência informativa, sem gate novo.
- **DD-TO-6: cartão "Verificações" no ciclo**, com o que foi autorizado e a última execução.
## O que não muda

- `DG-004` continua obrigatório e sem afrouxar. Ausência de execução continua pedindo entrada.
- Nenhum caminho aceita código de saída, resumo ou aprovação vindos do agente.
- Quem decide ainda é a pessoa; o Spock só passa a poder provar um teste que ela autorizou.

## O que o agente precisa saber hoje (2026-12-18)

O pedido ao agente (passo 7 de "COMO TRABALHAR"), o brief do `spock_boot` e o texto de `spock_delivery_check` dizem, gate por gate, o que o agente chama ou informa e o que
ele **não** consegue fechar sozinho:

- `DG-002` (frescor): commitar, chamar `spock_review_changes` e depois `spock_delivery_check`. A revisão feita antes do commit continua valendo depois dele se o conteúdo
  não mudou; com a pasta limpa, a revisão lê os commits da branch contra a base. Mudou algo depois, revisar de novo.
- `DG-001` e `DG-005` (critérios e cobertura): informar `story` (a história do backlog que o pedido cita) em `spock_delivery_check`.
- `DG-004` (testes observados): **o agente não tem como fechá-lo hoje.** Nenhuma ferramenta recebe resultado de teste do agente (pelo motivo acima) e `spock_run_checks` ainda não existe.
  O que ele rodou à mão é relato no PR; o gate fecha quando a pessoa roda, na tela Qualidade, a revisão da branch da tarefa com a verificação de testes. O pedido manda dizer isso
  no PR, em vez de insistir ou contornar.

## Enquanto isso (hoje, sem código novo)

Se o `DG-004` voltar `tests_not_observed` e a pessoa quiser fechá-lo: rodar, na tela Qualidade, a revisão da **branch da tarefa** marcando a verificação de
testes (alternativa B). Essa revisão passa a ser a mais recente, `spock_delivery_check` a lê com `freshness` e o `DG-004` fecha com uma execução do Spock.
O agente deve relatar no PR o que rodou à mão como **relato**, e a pessoa não deve lê-lo como o gate fechado.
