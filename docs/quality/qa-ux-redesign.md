# QA Intelligence: redesenho de experiência

> Parte 2 de 5. Ver a auditoria em [qa-intelligence-audit.md](qa-intelligence-audit.md). Estado: o **navegador ao vivo** (seção 3)
> está feito; o resto é proposta e **não** foi implementado.

## 1. Princípio

Uma pessoa que abre a Avaliação do sistema precisa responder, em ordem: o que mudou, o que vamos testar, posso rodar, o que está
acontecendo, o que aconteceu e o que faço com isso. Cada etapa mostra o **objetivo**, o **estado**, as **ações** possíveis, o
**resultado esperado**, o **histórico** e a **próxima etapa**. Decisões visuais de baixo risco seguem o kit (`@mariliz/ui-kit`,
tokens, claro e escuro); a aprovação humana fica reservada ao plano e às operações sensíveis.

## 2. Navegação: sete etapas ou seis abas?

A hipótese do pedido é Análise de impacto → Plano → Aprovação → Dados → Execução → Evidências → Relatório. Recomendação:

| Etapa do pedido | Onde fica | Por quê |
| --- | --- | --- |
| Análise de impacto | Cabeçalho do **Plano** (painel "O que mudou"), com a aba "Mapa do sistema" mantida | A análise só serve para montar o plano; separar cria uma aba que a pessoa pula |
| Plano | Aba **Plano** | Já existe |
| Aprovação | Faixa fixa no topo do Plano e da Execução: estado, hash curto, versão, "Aprovar" | Aprovar não é lugar, é estado; precisa ficar visível enquanto se roda |
| Dados | Aba **Dados de teste** | Já existe; só aparece completa quando o plano tem operação de dados |
| Execução | Aba **Execução** (navegador no palco, cenários embaixo) | Já existe e foi redesenhada nesta sessão |
| Evidências | Aba nova **Evidências** | Hoje é só uma contagem; precisa de lugar próprio |
| Relatório | Aba **Relatório** | Já existe |

Resultado: **seis abas** (as atuais mais Evidências, com Resumo absorvendo o "Mapa" só como atalho), não sete. Cada aba mostra
no topo um **indicador de etapa** com o estado (não iniciada, pendente de aprovação, em execução, pausada, concluída). Estado
vazio explica o que falta e leva para a etapa anterior.

## 3. Navegador ao vivo (feito em 2026-12-12)

- Palco em largura total, imagem contida sem distorção, sem filtro nem máscara decorativa; máscara só de campo de texto.
- Barra: estado (Ao vivo / Pausada / Último quadro), endereço (origem+caminho), tamanho natural do quadro, Pausar/Retomar,
  Parar, Quadro anterior / "N de M" / Próximo / Voltar ao vivo, Expandir, Tela cheia.
- Teclado: setas, Home e End na barra; botões desabilitados usam `aria-disabled` para não perder o foco; região `aria-live`
  discreta anuncia mudança de estado; rótulo `aria-label="Navegador ao vivo"`.
- Tamanho da janela escolhido na aba Plano (desktop, notebook, tablet, celular).
- Cenários em cartões recolhíveis (`<details>`), abertos quando o estado não é "passou" nem "não rodou".

Limites: a tela cheia depende da API do navegador (fica desligada onde não existe); o tamanho não muda no meio da execução; não
visto no app real.

## 4. Proposta (não implementada)

**Plano.** Cartão por cenário com objetivo, pré-condições, dados, passos, esperado, critério, criticidade, risco e evidência
prevista. Barra de ações: aprovar, pedir ajuste (com comentário que volta à sessão da IDE), remover, adicionar, mudar
prioridade, refazer análise. Versões: cada aprovação cria uma versão imutável; a lista de versões mostra data, quem aprovou, hash
e o que mudou em relação à anterior.

**Evidências.** Grade de miniaturas por cenário/passo; painel de visualização; filtros por estado e tipo; ligação para o passo
que a gerou; exportar pacote; comentário local. Nunca mostrar valor de credencial nem de coluna de dados.

**Relatório.** Visão previsível em 15 seções (ver [qa-execution-evidence-architecture.md](qa-execution-evidence-architecture.md)),
com cada afirmação marcada como fato, inferência ou recomendação.

**Painel.** Só mostra gráfico quando há amostra mínima; taxa de aprovação com fórmula impressa no próprio cartão;
bloqueado/ignorado nunca contam como aprovado; cobertura é do **plano**, nunca "do sistema".

## 5. Acessibilidade (alvo WCAG 2.2 AA)

Meta: teclado completo em todas as etapas (verificado só na barra do navegador, por teste); foco visível; estado nunca só por
cor (chip com texto); `prefers-reduced-motion` respeitado; contraste pelos tokens do kit. **Não foi feita** auditoria com leitor
de tela, nem verificação automatizada de contraste, nem conferência de `prefers-reduced-motion`; isso está no roadmap.
