# ADR-0011 — Engineering Quality Intelligence: revisão nativa, com o motor decidindo e o modelo, quando vier, só propondo

**Status:** implementada em 2026-11-27 na primeira entrega (revisão das alterações locais e de uma branch); as demais ondas
(Q0 a Q7) estão no [ROADMAP](../../ROADMAP.md), seção 8. Aguarda o dono nas decisões QD-1 a QD-3 abaixo.

## Contexto

O Spock configura o Harness e orquestra agentes, mas não tinha como verificar o trabalho que eles deixam: o juiz com modelo
só avalia planos e impacto de uma execução de engenharia, os juízes de gestão conferem respostas, e os agentes
`code-reviewer` e `verifier` são texto para a IDE. O motor não lia diff nem tinha um relatório de revisão.

## Decisão

1. **Um módulo, `Mariliz.Application/Quality`, e não um serviço por responsabilidade.** Leitor de alterações, regras,
   detectores, juízes e serviço moram juntos porque mudam juntos; o que já existe (Context Engine, Harness, análise de
   arquitetura, detector de segredos, auditoria, trilha de execução de processos) é chamado, não copiado.
2. **O leitor de alterações é só leitura e mora na aplicação**, sobre o `IProcessRunner` que já existe: sem shell, sem
   comando que escreva, sem driver externo do repositório, sem travar o índice. A base de uma comparação é sempre explícita.
3. **O motor decide; o modelo propõe.** A regra de decisão do veredito é código, conferida por teste, e um achado confirmado e
   grave nunca é desfeito por um juiz. Quando a revisão por modelo existir (Q2), o que ela escrever entra como hipótese
   verificável (arquivo, linha e trecho que existem no diff) e nunca altera política, permissão nem critério.
4. **Confiança por critério, não por porcentagem** (`confirmed`, `heuristic`, `hypothesis`), e só o confirmado e grave
   bloqueia. A confiança de um achado é a da regra que o produziu, escrita por quem mantém o motor.
5. **Juízes determinísticos agora, e honestos sobre o que faltou.** Os juízes que dependem de requisitos, do mapa de
   dependências ou de um modelo aparecem como `not_run` com o motivo. "Independência" aqui é por construção: nenhum modelo
   nem o agente que fez a alteração participa; o relatório diz isso, e não chama de independente o que for o mesmo modelo.
6. **O Boot ganha duas capacidades**, no domínio de engenharia: `quality.review_changes` (direta, só leitura, classe
   `Analysis`) e `quality.review_branch` (abre a tela, porque pede a base). A revisão grava o relatório só na pasta de dados
   do Spock, como o Boot grava os registros dele. Não há "corrigir" no Boot nesta entrega.
7. **O histórico é um arquivo por revisão** (`projects/<id>/reviews/`), com id estável por achado, para comparar uma revisão
   com a anterior sem copiar dados.

Atualização de 2026-11-28: o Boot ganhou `quality.review_commit` (abre a tela, porque pede o hash; mesma regra de segurança do
leitor). A revisão de commit compara com o primeiro pai, não roda as verificações do projeto nem a análise de arquitetura (as
duas leem a pasta de trabalho de hoje, não o commit) e recusa o commit raiz.

Atualização de 2026-11-29 (Q3, primeira fatia): a consulta de vulnerabilidades das dependências alteradas ao OSV é a **única**
revisão que envia algo para fora, e só com o pedido da pessoa em cada revisão (`scanDependencies`), nunca por Boot, MCP nem
modelo. Sai só ecossistema, nome e versão de cada pacote; o texto livre da base não é usado. O achado é `confirmado` (e bloqueia)
só para versão exata classificada como alta ou crítica; com piso (`^`, `~`) é heurística. Falha de rede é "não rodou", nunca
aprovação. SAST fica só avaliado, sem instalar nem empacotar. Detalhes e licenças em [avaliacao-sca-sast.md](../../quality/avaliacao-sca-sast.md).

Atualização de 2026-11-30 (QD-1 resolvida): o dono aprovou a **opção B**, o contrato de regras como campo estruturado nos
arquivos que o Harness já projeta, com a seção `rules:` no `spock.yaml`. Não nasce uma camada nova nem um segundo sistema de
configuração. Ao aprovar, o dono não alterou as três respostas que o comparativo recomendava, e as **confirmou** depois, na mesma
data, quando elas foram apresentadas como o que se havia assumido ao implementar:

- **Camada de organização e portfólio:** espera a DD-2. Entra depois como fonte externa só de leitura, mesclada com precedência.
- **Exceção:** só vale com responsável, prazo e plano aprovado por uma pessoa, e sempre aparece no relatório. Nada que um agente
  escreva sozinho num arquivo vira exceção.
- **Piso (regras obrigatórias):** as regras que o motor prova sozinho e que bloqueiam por padrão (`QR-SEC-001`, `QR-SEC-003`,
  `QR-BUG-001` e `QR-GIT-001`, que acusa arquivo gerado ou dependência instalada versionada na alteração). O projeto pode endurecê-las, nunca afrouxá-las. A verificação do projeto também bloqueia, mas depende do comando
  da pessoa e não é piso.

A primeira entrega da Q4 foi só o alicerce (modelo canônico em `Quality/Rules`, as `QR-*` mapeadas, o leitor e o resolvedor da seção `rules:`). A segunda, ainda em 2026-11-30, aplica os ajustes aceitos ao veredito: o achado ganha `mode` (informativo, aviso ou bloqueante), o veredito e os juízes passam a decidir pelo modo, e o projeto pode pedir que uma regra heurística bloqueie. O dono aprovou isso com uma condição de produto: o Spock deve ser um code review inteligente, equivalente ou melhor que as ferramentas comerciais da categoria. Essa meta não é um critério desta entrega e não está atendida; as lacunas estão numa nota fora do repositório. O achado que bloqueia sem ser confirmado e grave é identificado como tal no relatório e na tela. Exceção com responsável e prazo, tela das regras e as camadas de cima vêm em entregas seguintes.

## Decisões abertas

- **QD-1** (resolvida em 2026-11-30, ver a atualização abaixo): o contrato de regras da Q4 (organização, projeto, diretório,
  exceção) é uma nova camada sobre o Harness ou um campo estruturado nos arquivos que ele já projeta? O comparativo das duas
  opções está em [qd-1-comparativo.md](../../quality/qd-1-comparativo.md).
- **QD-2**: a revisão por modelo (Q2) roda sempre num provedor diferente do que implementou, quando houver mais de um, ou
  registra apenas a limitação? Hoje há um provedor por vez.
- **QD-3**: executar build e testes do projeto (Q2) só com o comando descoberto, e com aprovação por execução ou por
  projeto? É a decisão 3 do ciclo 2, ainda aberta.

## Atualização de 2026-11-28: a jornada de decisão

O pedido de implementar a jornada inteira deixou QD-2 e QD-3 resolvidas como abaixo (decisão tomada ao implementar, a rever se o
dono discordar). A QD-1 ficou aberta nessa data e foi resolvida em 2026-11-30 (abaixo).

- **QD-2 (modelo na revisão):** o revisor é o provedor configurado no Spock, pela finalidade `judge`, sem escolher outro modelo.
  O Spock não sabe qual modelo escreveu a alteração, então a independência não é verificada, e isso fica dito em cada relatório que
  usou o modelo. O que o modelo devolve é hipótese com linha do diff, nunca bloqueia, e um critério só é "atendido" com evidência.
  O uso é opt-in (o diff vai ao provedor) e nunca por Boot nem MCP.
- **QD-3 (executar comandos do projeto):** só os que o catálogo descobre lendo arquivos (scripts `build`, `test`, `lint` e
  `typecheck` do package.json; build e testes de uma solução .NET; pytest, ruff e mypy quando o pyproject os declara; `go build` e
  `go test`; `cargo build`, `test` e `clippy` quando o projeto o configura; Maven e Gradle, pelo wrapper do projeto quando existe),
  só nas alterações locais, só marcados e autorizados pela pessoa
  a cada revisão, nunca pelo Boot, pelo MCP ou por texto de modelo. Rodam como processo filho, sem sandbox (o relatório diz), sem as
  variáveis de ambiente com cara de segredo, com prazo de 5 min cada. Verificação que não rodou nunca é aprovação. Isso **não**
  resolve a decisão 3 do ciclo 2 em geral (o verificador rodar comandos por conta própria): aqui a pessoa dispara cada execução.
- **Decisões humanas:** decidir por achado (confirmar, descartar, aceitar o risco; crítico não se aceita) e assinar a entrega. O
  veredito do motor não muda; a assinatura é a autorização humana que um juiz não substitui. Pedido de correção com as regras que o
  agente não pode quebrar e limite de três tentativas por achado.
- **Alternativa descartada:** deixar o modelo recomendar a decisão final. A recomendação de um modelo seria a autoridade sobre o
  motor; o contrato é o contrário.

## Alternativas descartadas

- **Adotar uma ferramenta externa de revisão como núcleo.** Cria dependência de produto, de licença e de envio de código para
  fora; o isolamento por projeto e a redação de segredos deixariam de ser do motor. Um adaptador opcional, isolado, continua
  possível na Q6, depois de avaliar licença, manutenção e segurança.
- **Um agente de revisão em Markdown.** Já existe para a IDE; não produz registro, não tem veredito conferível e entrega a
  decisão ao mesmo modelo que escreveu o código.
- **Revisar só quando um Pull Request abre.** A qualidade fica para o fim; ler o diff local pega o defeito antes do commit.
- **Uma nota de qualidade de 0 a 100.** Média esconde o achado grave; o veredito é regra, não soma.
