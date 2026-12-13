# QA Intelligence: execução, evidências, relatório e publicação

> Parte 4 de 5. Seções 1 e 2 descrevem o que **existe** (com a mudança desta sessão); da seção 3 em diante é **proposta**, não
> implementada.

## 1. Execução hoje

- O motor executa um plano **fechado** (vocabulário de passos); não há modelo no laço. Navegador por Playwright em processo
  separado (`ProcessBrowserDriver` → `PlaywrightAdapter`), Edge no Windows.
- Juiz determinístico por cenário: `passed`, `failed`, `blocked`, `inconclusive`, `not_run`.
- Guarda de rede: sem produção, checagem de SSRF/IP. Credencial só na memória (4 h) e redator por valor.
- **Novo (2026-12-12):**
  - **Pausa entre passos** (`quality.assessment.pause`): o passo corrente termina; o próximo espera. Prazos do cenário e da
    execução suspensos durante a pausa e rearmados com o tempo restante; só cancelar interrompe a espera. Estado
    `ExecutionPauseStore` em memória, limpo ao fim da execução e não herdado pela próxima.
  - **Tamanho da janela** por execução (desktop 1440×900, notebook 1280×720 padrão, tablet 768×1024, celular 390×844); fora do
    padrão, vira limite no relatório.
  - **Quadros**: anel de 12 por avaliação no motor, JPEG qualidade 82, URL só origem+caminho passando pelo redator.

## 2. Evidência hoje

Snapshot de acessibilidade por passo, gravado por hash, sem valor de credencial, e (desde 2026-12-12, QD-14) **imagem PNG da tela
por passo**, também por hash, sem vídeo nem trace (ver [seção 8.18](AVALIACAO_DO_SISTEMA.md)). **Os quadros da visualização ao vivo
continuam fora do disco** (teste varre a pasta de dados atrás dos bytes); a imagem de evidência é outro caminho, com a máscara só sobre a
senha e o campo da credencial de teste, e recusada quando o valor da credencial aparece no texto da página.

## 3. Central de evidências (proposta)

| Tipo | Estado | Condição para existir |
| --- | --- | --- |
| Snapshot de acessibilidade | existe | já gravado |
| Screenshot por passo | **existe (2026-12-12)** | decisão do dono tomada (QD-14: sim, sem borrão). Máscara só na credencial e recusa se o segredo está no texto da página; apagável com a avaliação; retenção de 20 avaliações por projeto (a mais antiga sai inteira) |
| Vídeo / trace | não existe | mesma decisão, mais forte: trace do Playwright contém corpo de requisição e cabeçalhos; só com redação própria ou desligado em ambiente não local |
| Log do passo | **existe (2026-12-12)** | card "Registro do passo a passo" na tela, ao lado da imagem |
| Comentário | **existe (2026-12-13)** | texto livre local por passo, passa pelo redator, vale só para a execução que o gerou |
| Pacote exportável | **existe (2026-12-13)** | zip na pasta Downloads com relatório, evidências que conferem com o hash, comentários e manifesto de hashes; ambiente não local exige o aviso confirmado |

Regras fixas: nada com segredo em captura, vídeo, trace, relatório ou log; descarte pela retenção ou fim da sessão; credencial
de teste nunca confundida com a de produção. Cada evidência liga a **cenário → passo → hash**.

## 4. Falha classificada e linha do tempo (feitas na fase 6; o que falta está no fim da seção)

Causa da falha por regra determinística a partir do código fechado do cenário (`FailureClassifier`), sem modelo e sem ler texto da página. A tabela abaixo era a proposta; o que ficou no código, com os códigos de cada tipo, está em AVALIACAO_DO_SISTEMA §8.15:

| Classe | Sinal |
| --- | --- |
| Funcional | esperado ≠ observado com a aplicação respondendo |
| Infraestrutura | aplicação não abriu, erro de rede, página de erro do navegador |
| Timeout | passo ou cenário estourou prazo (tempo parado por pausa **não** conta) |
| Autenticação | falha no passo de login ou 401/403 no fluxo |
| Bloqueado por dados | precondição de dados não satisfeita (cenário `blocked`) |

Linha do tempo: eventos reais com hora (início, passo, cenário, pausa, retomada, fim da execução, que cobre a parada), gravados no
resultado da execução. A pausa tem evento próprio na linha do tempo e na auditoria. **Falta:** o evento de limpeza de dados de teste
na linha do tempo (hoje só no inventário de dados) e tratar 401/403 como autenticação (hoje um 401 num passo de API que esperava 200
é "funcional"; só a credencial ausente é "autenticação").

## 5. Relatório (proposta; hoje: Resultado, Cenários, Limites)

15 seções: 1 resumo executivo · 2 contexto e versão do plano · 3 escopo e o que ficou de fora · 4 ambiente · 5 análise de
impacto · 6 cenários e resultado · 7 esperado × observado · 8 falhas classificadas · 9 evidências · 10 dados de teste e limpeza ·
11 métricas (com fórmula) · 12 riscos e lacunas de cobertura · 13 limites da execução · 14 recomendações · 15 histórico e
próximos passos. Cada afirmação marcada **fato**, **inferência** ou **recomendação**.

Veredito: nunca "aprovado" com cenário **crítico** `blocked`/`not_run`/`inconclusive`; o texto fica "aprovado com ressalvas" ou
"não conclusivo", dito por regra, não por modelo. PDF só se a infraestrutura de impressão do desktop servir; Markdown é a
fonte.

## 6. Painel e fórmulas (proposta)

`taxa de aprovação = passed / (passed + failed + inconclusive)` por execução; `blocked` e `not_run` entram numa coluna própria e
**nunca** no numerador. Cobertura = cenários que cobrem itens do impacto ÷ itens do impacto (do **plano**, jamais "do sistema").
Sem gráfico abaixo de amostra mínima (a definir na QD-13). Hoje o painel só mostra contagens, de propósito.

## 7. Publicação (Jira ou outro) (proposta)

Fluxo: escolher destino → **prévia** do que irá (texto e anexos, já redigidos) → confirmação explícita → envio → registro no
histórico (destino, hora, itens). Nunca automático, nunca com credencial, nunca com evidência que não passou pela redação.
Pré-requisito: caminho de escrita nas integrações, que **não existe hoje** (ver auditoria §2).
