# QA Intelligence: análise de impacto, plano e aprovação

> Parte 3 de 5. O que existe está em [AVALIACAO_DO_SISTEMA.md](AVALIACAO_DO_SISTEMA.md) (§4.3 a §4.6, §8.4 a §8.7); aqui está o
> que falta para o pedido e **como** encaixar sem duplicar. Tudo na seção 2 em diante é **proposta**.

## 1. O que já está de pé

- **Mapa do sistema** (T3): superfície do código (rotas, componentes, serviços) lida do repositório.
- **`RegressionSelector`**: diff × mapa → cenários a rodar de novo. Motivos **diretos** (declaração alterada, componente
  alterado, removido) e **relacionados** (arquivo, layout); superfícies sem cenário listadas à parte. Determinístico, sem modelo.
- **Plano pela sessão**: o agente da IDE escreve o plano (`spock_assessment_plan_prepare`), o motor confere com o mesmo validador
  (`spock_assessment_plan_check`); a pessoa revisa na aba Plano.
- **Aprovação presa ao hash** do plano; qualquer alteração invalida; escrita em dados pede confirmação por cenário.

## 2. Análise de impacto como etapa visível (feita na fase 4, AVALIACAO_DO_SISTEMA §8.17)

Em 2026-12-12 a tabela abaixo existe na tela, com estas diferenças: a confiança "baixa" não é produzida (não há dedução por dependência), as fontes são só o diff do git e o mapa de rotas (Brain e busca não entram), e o item sem caminho literal aparece como pergunta em aberto.

Entrada: diff (branch ou alterações locais), mapa do sistema, cenários existentes. Saída, por item afetado:

| Campo | Conteúdo |
| --- | --- |
| Item | Rota, componente, serviço, endpoint ou tabela |
| Motivo | Código do `RegressionSelector` (declaração, componente, removido, arquivo, layout) |
| **Natureza** | `fato` (leu-se do diff/mapa) · `inferência` (derivado por relação) · `desconhecido` |
| Confiança | Alta (direto), média (relacionado), baixa (inferido por dependência) |
| Fonte | git diff, símbolos, dependências, Project Brain, busca (RAG), conhecimento do projeto |
| Cenários ligados | Os que cobrem o item; vazio = **lacuna de cobertura** |

Regra: inferência **nunca** aparece com a linguagem de certeza. Item sem fonte aparece como "desconhecido" e vira pergunta, não
cenário. As fontes Brain/RAG já existem no Spock; o trabalho é nomear a fonte de cada item e mostrar na tela, não criar outro
índice.

## 3. Cenário completo (campos feitos na fase 4, §8.17)

Feitos: `objective`, `criticality`, `risk`, `acceptance` e `origin`, opcionais e fora do hash quando vazios. `precondições`, `dados` e `evidência prevista` seguem não feitos: os dados têm plano próprio (§8.9) e a evidência depende da fase 5.

O schema atual de cenário (passos fechados + esperado) ganha, **sem quebrar o plano existente** (campos opcionais, com leitura
de planos antigos):

`nome`, `objetivo`, `precondições`, `dados`, `passos`, `esperado`, `critérios de aceite`, `criticidade`
(crítico/alto/médio/baixo), `risco`, `evidência prevista`, `origem` (item de impacto que gerou).

Cenário **crítico** não executado ou bloqueado impede o relatório de dizer "aprovado" (regra do relatório, seção 5 do
documento de execução).

## 4. Aprovação e versões (versões feitas na fase 4; ações de ajuste e comentário à IDE não)

O que existe em 2026-12-12 (AVALIACAO_DO_SISTEMA §8.16): a versão nasce quando a pessoa aprova e **manda executar** um plano diferente do da última versão; ela guarda número, impressão, momento, cenários (id, título, impressão curta) e o que mudou por id de cenário. Não guarda "quem": o Spock é local e de uma pessoa só, e o motor não tem identidade. "Pedir ajuste", "rascunho" separado e "refazer análise" continuam propostas.

- Aprovação continua presa ao hash. Nova: cada aprovação grava uma **versão imutável** (`planVersion`, hash, data, pessoa,
  resumo do que mudou em relação à anterior, lista de cenários).
- Execução referencia a versão aprovada que rodou; o relatório cita o número e o hash.
- Ações: aprovar, pedir ajuste (comentário volta à sessão da IDE pelo MCP), remover, adicionar, mudar prioridade, refazer
  análise. Qualquer uma delas, depois de aprovado, cria **rascunho**; a versão aprovada segue intacta até nova aprovação.
- Nada executa sem aprovação explícita; não existe "aprovar automaticamente".

## 5. Ambiente e dados

Reutiliza a conexão de banco já cadastrada. Níveis: somente leitura (padrão) e leitura e escrita (conexão marcada como de
teste, com credencial de escrita separada só na memória). Antes de escrever: checagem de isolamento declarado, inventário
gravado e confirmação por cenário. Nenhuma alteração destrutiva em registro que já existia: a limpeza só toca o que o inventário
da execução criou.

## 6. Camadas (Clean Architecture)

Domínio e aplicação no motor (`Mariliz.Application/Quality/Assessment`), sem dependência de infraestrutura; versões de plano
entram como entidade e porta de armazenamento ao lado do plano atual. Protocolo `quality.assessment.*` ganha
`plan.versions` e `impact` (somente leitura). A tela só consome o protocolo; schemas zod e fixtures `golden` fecham o contrato
nas três pontas (motor, host Rust, UI).

## 7. Riscos

Superestimar impacto por relação fraca (mitigação: confiança e natureza visíveis); plano antigo sem campos novos (leitura
tolerante); crescimento do histórico de versões (retenção igual à das avaliações).
