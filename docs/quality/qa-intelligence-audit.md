# QA Intelligence: auditoria do que existe (2026-12-12)

> Parte 1 de 5 do redesign da área Qualidade › Avaliação do sistema. As outras: [qa-ux-redesign.md](qa-ux-redesign.md),
> [qa-test-planning-architecture.md](qa-test-planning-architecture.md),
> [qa-execution-evidence-architecture.md](qa-execution-evidence-architecture.md),
> [qa-implementation-roadmap.md](qa-implementation-roadmap.md). A fonte do que já está feito é
> [AVALIACAO_DO_SISTEMA.md](AVALIACAO_DO_SISTEMA.md); este documento não a repete, só a confronta com o pedido de redesign.

Método: li o código (motor, host, tela) e rodei os testes. Marco como **existe** só o que o código faz e um teste cobre; como
**parcial** o que existe com limite dito; como **não existe** o que não encontrei. Nada aqui foi visto no app real com o motor
real; o que foi visto foi um ambiente temporário com motor simulado (seção 5).

## 1. Fluxo pedido × o que existe

| Etapa do pedido | Estado | Onde / o que falta |
| --- | --- | --- |
| Análise de impacto | **Parcial** | `RegressionSelector` cruza o diff com o mapa de superfície do código e devolve cenários a rodar de novo (motivos diretos: declaração, componente, removido; relacionados: arquivo, layout) e superfícies sem cenário. Sem modelo. **Falta:** tela própria, nível de confiança por item, uso de símbolos/dependências/Brain como fontes nomeadas, separação visível entre fato e inferência |
| Plano de testes | **Existe** | Plano escrito pela sessão da IDE (`spock_assessment_plan_prepare/check`), conferido pelo mesmo validador do motor, editor na aba Plano. **Falta:** campos de risco, criticidade e critério de aceite por cenário no schema; ações "pedir ajuste", "mudar prioridade" e "refazer análise" |
| Aprovação | **Existe** | Aprovação presa ao hash SHA-256 do plano; mudou o plano, perde a aprovação. Confirmação de escrita por cenário. **Falta:** histórico de versões aprovadas (hoje só a vigente) |
| Preparação de dados | **Existe (SQLite real; PostgreSQL só com dublê)** | T6: operações `insert` tipadas, inventário gravado antes de escrever, limpeza só do inventário em ordem inversa, credencial de escrita separada só na memória. **Falta:** MySQL/SQL Server escrevendo, editor guiado, ficha do Boot |
| Execução | **Existe** | Vocabulário fechado de passos, executor no motor (sem modelo no laço), juiz determinístico (`passed/failed/blocked/inconclusive/not_run`), guarda de rede. Esta sessão: pausa entre passos, tamanho da janela |
| Evidências | **Parcial, e é o maior buraco** | Snapshots de acessibilidade `.txt` por hash e, desde a fase 5 (2026-12-12), **imagem PNG da tela por passo** com central na tela e card de logs. Vídeo e trace **não são gravados** (decisão QD-14). Retenção de 20 por projeto já valia, e o pacote exportável (zip em Downloads) e o comentário em evidência foram feitos em 2026-12-13 |
| Relatório | **Parcial** | Markdown com Resultado / Cenários / Limites. O pedido tem 15 seções |

## 2. Lacunas contra o pedido, por tema

**Navegador ao vivo (prioridade visual do pedido).** Antes desta sessão: sem pausa/retomada (só `run.cancel`), janela fixa em
1280×720, JPEG com qualidade 55, painel limitado a 64 rem, **um** quadro só (sem voltar), sem endereço no quadro. Tratado na
seção 3 e em AVALIACAO_DO_SISTEMA §8.12.

**Segredos.** Credencial só na memória (4 h), redator por valor, tarja lisa em campo de texto no quadro, quadro nunca vai para o
disco. Atende o pedido. Limite que continua: texto que a **página** imprime fora de um campo aparece no quadro (por isso o
padrão do "ao vivo" é ligado só no local).

**Evidências.** Não há central: nem tela para ver evidência, nem vídeo, nem trace, nem comentário, nem pacote exportável, nem
vínculo evidência → cenário → passo na tela. O motor guarda hashes; a tela não os abre.

**Falha classificada.** *(Resolvido na fase 6, 2026-12-12: §8.15 de AVALIACAO_DO_SISTEMA.)* Antes, o juiz separava `failed`,
`blocked` e `inconclusive`, mas não classificava a **causa**. Agora cada cenário que não passou tem um tipo, por tabela sobre o código.

**Linha do tempo.** *(Resolvido na fase 6.)* Antes só havia a lista de passos com tempo medido. Agora a execução guarda os eventos
reais (início, passo, pausa, retomada, cenário, fim), e a pausa tem evento próprio na linha do tempo e na auditoria.

**Publicação (Jira ou outro).** Procurei caminho de **escrita** (comentário, anexo, criação) no motor e não achei; o Jira do
Spock é lido pelas integrações. Isto vale como "não existe", mas a conferência foi por busca no código, não por teste.
Qualquer publicação exigirá prévia + confirmação + histórico, e **nunca** enviar sozinha.

**Painel.** Contagens e último resultado por avaliação. Sem fórmula de taxa de aprovação escrita, sem gráfico (de propósito: sem
amostra, gráfico engana). A QD-13 (cobertura e risco) segue aberta com o dono.

**Navegação.** Seis abas (Resumo, Mapa do sistema, Plano, Dados de teste, Execução, Relatório) mais "Painel e histórico". A
hipótese de sete etapas do pedido está discutida em [qa-ux-redesign.md](qa-ux-redesign.md).

## 3. O que esta sessão mudou (só o navegador)

Detalhe e números em AVALIACAO_DO_SISTEMA §8.12. Resumo: palco em largura total, histórico de até 40 quadros com navegação por
botão e teclado, endereço no quadro (sem consulta), pausa entre passos com prazos suspensos, quatro tamanhos de janela, JPEG 82,
cartões de cenário recolhíveis. Mascaramento por segurança **mantido** e pontual (campos de texto).

## 4. O que NÃO foi feito (honestidade)

Análise de impacto em tela, versões do plano, central de evidências, vídeo/trace,
publicação no Jira, relatório de 15 seções, fórmula de painel e a rodada real. Estão no
[roadmap](qa-implementation-roadmap.md), em fases, cada uma com o critério de aceite.

## 5. Como foi medido

- Motor: `dotnet build` sem erro; filtro Assessment/Protocol/Golden/Contract: 621 passaram; `AssessmentLiveViewTests`: 23
  passaram; `AssessmentRealBrowserTests` com Edge de verdade: 5 passaram. Suíte inteira de `Mariliz.Application.Tests`: 5.126
  testes, 5.073 passaram, 50 ignorados, 3 falharam. Uma falha era real (travessão num arquivo da tela que eu alterei, pego pelo
  `TypographyTests`; corrigida). As outras duas (`ActionGovernanceEndToEndTests` e `HarnessRevisionTests`, ambas lentas) caíram
  quando duas suítes rodavam juntas na mesma máquina e passaram isoladas, junto com a de travessão (8 de 8).
  `Mariliz.Runtime.IntegrationTests`: 38 de 38.
- Tela: `tsc`, ESLint e Prettier limpos; a suíte inteira do Vitest (283 arquivos, 2.913 testes) passou.
- Mutação: desligar a suspensão do prazo do cenário derrubou o teste de tempo parado; restaurado.
- Visual: ambiente temporário com o motor simulado (quadros SVG), em 1280×720 e 390×844; removido depois.
- **Rodada no app real (2026-12-12, Windows, Edge):** o navegador ao vivo, a pausa, o histórico, o tamanho da janela, a máscara
  e o andamento das etapas foram vistos funcionando com o motor real (detalhe em AVALIACAO_DO_SISTEMA §8.14). A rodada achou um
  defeito que os testes não pegavam: a tela cheia não fazia nada no WebView2 do app. Corrigido.
- **Não medido:** Linux e macOS; aplicação com login e credenciais; cenários que escrevem; dados de teste em banco; qualquer
  rodada contra uma aplicação de projeto autorizado (QD-11).
