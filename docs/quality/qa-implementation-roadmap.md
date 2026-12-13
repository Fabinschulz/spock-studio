# QA Intelligence: roadmap de implementação

> Parte 5 de 5. Ordem pensada para cada fase entregar valor sozinha e não deixar contrato quebrado. O estado de cada fase é
> dito com a mesma régua da [auditoria](qa-intelligence-audit.md): **feita**, **parcial** ou **não iniciada**. O roadmap geral
> do produto é [../ROADMAP.md](../ROADMAP.md); esta lista deve virar linhas dele quando o dono aprovar.

| Fase | Entrega | Estado | Critério de aceite |
| --- | --- | --- | --- |
| 1. Auditoria | Mapa do que existe × pedido | **Feita** (2026-12-12) | [qa-intelligence-audit.md](qa-intelligence-audit.md) |
| 2. Experiência | Indicador de etapa, faixa de aprovação, aba Evidências vazia com estado explicado | **Parcial:** indicador de etapa e próximo passo feitos (§8.13) e vistos no app real (§8.14). A faixa de aprovação foi movida para a fase 4 e feita lá (§8.16) e a aba Evidências para a fase 5 | Navegação por teclado completa; estados vazios; sem regressão nas 6 abas |
| 3. Navegador ao vivo | Palco, histórico, endereço, pausa, tamanho da janela | **Feita e vista no app real em 2026-12-12** (Windows, Edge, aplicação local; AVALIACAO_DO_SISTEMA §8.14). A rodada achou a tela cheia morta no WebView2, corrigida | Falta repetir em Linux/macOS e com uma aplicação de projeto autorizado (QD-11) |
| 4. Impacto e plano | Tela de impacto (fato/inferência/confiança), campos de risco e critério, versões do plano, ações de ajuste | **Feita no motor e na tela (2026-12-12), ainda não vista no app real:** versões do plano e faixa de aprovação (§8.16); impacto em tela com natureza, confiança e fonte, campos do cenário e criar cenário a partir de uma lacuna (§8.17). Falta o "pedir ajuste" que volta à sessão da IDE pelo MCP | Plano antigo continua lendo; versão imutável com hash; sem execução sem aprovação |
| 5. Evidências | Central na tela (snapshots, logs), screenshot (decidido: sim, sem vídeo, sem borrão; QD-14), card de logs à direita, pacote exportável | **Primeira fatia feita (2026-12-12), não vista no app real:** screenshot PNG por passo (sem borrão, máscara só na credencial, recusa se o segredo está no texto), central na tela com card de logs ([seção 8.18](AVALIACAO_DO_SISTEMA.md)). Retenção de 20 por projeto já valia e foi confirmada. Pacote exportável (zip em Downloads) e comentário em evidência **feitos em 2026-12-13, não vistos no app real** ([seção 8.21](AVALIACAO_DO_SISTEMA.md)) | Varredura da pasta de dados sem segredo; retenção e descarte testados |
| 6. Falha e linha do tempo | Classificação por regra, eventos reais, evento de pausa | **Feita no motor e na tela (2026-12-12); ainda não vista no app real** (AVALIACAO_DO_SISTEMA §8.15) | Cada classe com teste (feito); tempo de pausa fora do timeout (já era da fase 3). Falta: 401/403 como autenticação, evento de limpeza de dados |
| 7. Relatório e painel | 15 seções, veredito por regra, fórmula impressa, gráfico só com 10 ou mais execuções (QD-16) | **Feita no motor e na tela em 2026-12-12, não vista no app real e não rodada contra projeto real** (relatório de 15 seções, veredito por regra com a criticidade, taxa e cobertura com fórmula impressa, três sinais de risco lado a lado, gráfico só com 10 ou mais execuções; ver §8.19, que diz o que não foi feito) | Nunca "aprovado" com crítico bloqueado (teste) |
| 8. Publicação | Caminho de escrita na integração do Jira (primeiro destino, QD-15), prévia, confirmação, histórico | **Feita no motor, no protocolo e na tela (2026-12-12); não vista no app real e nunca exercida contra um Jira de verdade** ([seção 8.20](AVALIACAO_DO_SISTEMA.md)): escrita no conector do Jira (comentário, item novo, imagem), prévia gravada, confirmação por publicação, histórico e auditoria. **Faltam** uma rodada com Jira real e token com `write:jira-work`, campos obrigatórios do projeto, escolha do tipo de item por lista, OAuth escrevendo, destino GitHub e pacote exportável | Nenhum envio sem confirmação; credencial e segredos fora do envio |
| 9. Aceite real | Rodada num projeto autorizado (QD-11), sem etapa simulada | **Não iniciada, depende do dono** | Critérios 1 a 22 do pedido |
| Extra. Handoff da tarefa (EP-9) | A implementação de uma tarefa abre o QA já preenchido: telas afetadas pela worktree, cenários com a origem, ambiente e variáveis (só nomes), rascunho de plano; relatório ligado à tarefa | **Feita no motor e na tela** (2026-12-12), rascunho executado no Edge de verdade na aplicação de exemplo; **não vista no app real**. Não sobe a aplicação nem coleta valores de variáveis | [qa-handoff-architecture.md](../engineering-pipeline/qa-handoff-architecture.md) |

## Decisões do dono que destravam

**Decididas em 2026-12-12** (AVALIACAO_DO_SISTEMA §9, QD-13 a QD-16):

- Imagem: **screenshot sim; vídeo e trace não**. Prova da implementação (campo novo no layout; fluxo do bug funcionando), sem borrão, só máscara pontual sobre a credencial; card de logs à direita. Retenção: a da QD-12 (20 avaliações por projeto), confirmada em 2026-12-12.
- QD-13: cobertura do mapa, risco em três sinais. Gráfico só com 10 ou mais execuções (QD-16).
- Publicação: Jira primeiro (QD-15), com prévia e confirmação.

**Ainda abertas:** QD-11, qual projeto autorizado para a rodada real; quem aprova o texto publicado (a prévia sempre pede a confirmação da pessoa).

## As 22 situações de teste do pedido

Cobertas hoje por testes automatizados, parcialmente: execução fechada, juiz, aprovação por hash, rede, credencial na memória,
quadros fora do disco, pausa/retomada, janela, dados (SQLite), relatório básico. **Sem teste** porque a função não existe:
impacto em tela, versões do plano, evidência persistida de imagem, publicação, relatório de 15 seções,
fórmula do painel. O mapeamento linha a linha deve ser feito na fase 9, contra o app real, não contra dublês.

## Princípios que não mudam

Segredo nunca em evidência; nada executa sem plano aprovado; inferência nunca com cara de fato; mock não vale como prova de
execução real; sem biblioteca de gráfico ou automação nova sem justificativa técnica.
