# SPOCK como Engineering Intelligence Hub

**Estudo de arquitetura e estratégia de produto.** Escrito em 2026-11-16 sobre `master` `bea3302`; **reavaliado em
2026-11-30 sobre `master` `dfc70de2`**, quando o mesmo pedido foi reapresentado. A reavaliação não refez o estudo:
conferiu cada achado no código de hoje, refez a consulta à documentação oficial das IDEs e atualizou a conclusão, a
matriz, o catálogo MCP e o roadmap. Base original: a auditoria estratégica de 15/11 (removida do repositório em
2026-11-24; está no histórico do git).

## Navegação

| Documento | Conteúdo | Equivale no pedido a |
| --- | --- | --- |
| [PRODUCT_VISION.md](PRODUCT_VISION.md) | Tese, duas experiências, públicos, posicionamento contra as IDEs, invariantes e tensões | SPOCK_PRODUCT_VISION, ENGINEERING_INTELLIGENCE_HUB |
| [CURRENT_STATE_REASSESSMENT.md](CURRENT_STATE_REASSESSMENT.md) | Achados da auditoria hoje; inventário reutilizar, ampliar, corrigir | §18 |
| [ARCHITECTURE.md](ARCHITECTURE.md) | Diagrama atual e proposto; fluxos de dados, autenticação, autorização, contexto, gestão | §21.1 |
| [IDE_COMPATIBILITY_MATRIX.md](IDE_COMPATIBILITY_MATRIX.md) | Claude Code, Cursor, Codex, Gemini CLI, Copilot: versões, mecanismos, fontes e datas | IDE_COMPATIBILITY_MATRIX |
| [ide-adapter-compatibility.md](ide-adapter-compatibility.md) | Reconsulta 2026-12-12 + sync Stop/honesty (#690/#693; #694/#697): janela×terminal, o que o Spock grava (sem RealSession) | — |
| [microsoft-agent-framework-assessment.md](microsoft-agent-framework-assessment.md) | MAF 1.29.0: estável vs preview, capacidades, sobreposição com Spock | — |
| [CONTEXT_ENGINE.md](CONTEXT_ENGINE.md) | Modelo canônico, classificação da origem, composição por intenção, frescor, RAG | Partes I e VI, CONTEXT_RETRIEVAL_STRATEGY |
| [CONTEXT_PERSISTENCE_AND_ADAPTERS.md](CONTEXT_PERSISTENCE_AND_ADAPTERS.md) | Bloco de bootstrap, vínculo do projeto, adaptadores, blocos gerenciados, sincronização, ciclo de vida | Partes II e VIII, CONTEXT_CONFIGURATION_STRATEGY |
| [MCP_CAPABILITY_CATALOG.md](MCP_CAPABILITY_CATALOG.md) | Ferramentas existentes e problemas; catálogo recomendado; resources e prompts; contrato | Parte VII, MCP_CAPABILITY_CATALOG |
| [CONNECTOR_HUB.md](CONNECTOR_HUB.md) | Inventário de conectores, catálogo central, gateway, Jira e Azure DevOps, bancos, cliente MCP | Parte III, CONNECTOR_HUB_ARCHITECTURE |
| [ENTERPRISE_INTELLIGENCE.md](ENTERPRISE_INTELLIGENCE.md) | Modelo de gestão, catálogo de métricas, assistente na tela e na IDE, permissões | Partes IV e IX, MANAGEMENT_* |
| [CANONICAL_HARNESS_MODEL.md](CANONICAL_HARNESS_MODEL.md) | Harness independente de IDE, projeções, agentes e orquestração | Parte V |
| [DELIVERY_VERIFICATION.md](DELIVERY_VERIFICATION.md) | Pacote de tarefa, verificador, pendências, estado para a Gestão | DELIVERY_VERIFICATION |
| [ACCESS_POLICIES_AND_SECURITY.md](ACCESS_POLICIES_AND_SECURITY.md) | Camadas de controle, política por destino, segredos, conteúdo não confiável | Parte X |
| [DEPLOYMENT_MODELS.md](DEPLOYMENT_MODELS.md) | Modelos A, B e C comparados; recomendação | Parte XI |
| [QUALITY_AND_OBSERVABILITY.md](QUALITY_AND_OBSERVABILITY.md) | Diagnóstico da integração, avaliação, testes negativos | Parte XII |
| [ROADMAP.md](ROADMAP.md) | Iniciativas P0 a P3, reconciliação com a auditoria, 12 cenários de aceite | Partes XV e XVI |

ADRs propostas (status "proposta", aguardam o dono): [0002 Context Engine](../architecture/adr/0002-context-engine.md),
[0003 Persistência de contexto](../architecture/adr/0003-persistencia-de-contexto.md),
[0004 Adaptadores multi-IDE](../architecture/adr/0004-adaptadores-multi-ide.md),
[0005 MCP e Connector Hub](../architecture/adr/0005-mcp-connector-hub.md),
[0006 Contexto de gestão](../architecture/adr/0006-contexto-de-gestao.md),
[0007 Políticas de acesso](../architecture/adr/0007-politicas-de-acesso.md),
[0008 Modelo de distribuição](../architecture/adr/0008-modelo-de-distribuicao.md).

A estrutura sugerida no pedido (`docs/product`, `docs/integrations`, `docs/management`…) foi condensada numa pasta de
estudo, como as auditorias anteriores, para não criar documentos repetidos; as ADRs ficam em `docs/architecture/adr/`,
onde já está a 0001.

## Método e limites

- **Sem implementação.** Em 16/11 e em 30/11 só documentos desta pasta foram escritos. Nenhum código, dependência,
  configuração de IDE, recurso remoto, Jira, GitHub ou nuvem foi alterado. As mudanças de 30/11 estão sem commit.
- **Código (30/11):** três inventários de leitura (MCP e contexto; gestão, conectores, RAG e entrega; achados da
  auditoria e segurança). Conferidos diretamente: intenções do Context Engine (`Context/ContextPackage.cs`), política de
  contextualização (`Integrations/ContextualizationPolicy.cs`), data das fontes de gestão
  (`Management/ManagementService.cs:48`), campos do Jira (`JiraConnector.cs:16`), edição no build (`ci.yml`,
  `scripts/build-runtime.ps1`), capacidades do servidor MCP (`Mcp/McpServer.cs`) e contratos em `contracts/schemas/mcp/`.
- **IDEs (30/11):** documentação oficial, com versões e fontes na matriz. O redirecionamento da documentação do Cursor
  foi conferido abrindo a página.
- **Não executado:** testes, lint, build, qualquer IDE, qualquer modelo. Telas não abertas.
- **Não verificado:** tratamento de `structuredContent` em qualquer cliente; a revisão do protocolo que cada IDE negocia
  com o servidor; o conteúdo das leituras de gestão do `spock_boot` contra o contrato proposto; a arte do ícone.

## Conclusão executiva (2026-11-30)

### As 14 perguntas

**1. O SPOCK já tem os elementos fundamentais para ser um Engineering Intelligence Hub?**
Sim para a engenharia: identidade estável do projeto, contexto composto com orçamento e proveniência, servidor MCP com
vínculo obrigatório, três adaptadores de IDE sobre o mesmo plano com diff, hooks de sessão e de prompt. Ainda não para a
metade de gestão e de entrega na IDE: sem catálogo de métricas, sem critérios de aceite do Jira, política de contexto
ainda booleana, verificação de entrega sem ligação com o item de trabalho.

**2. O que está implementado e pode ser reaproveitado?**
Tudo o que o estudo de 16/11 listava, mais o que foi construído desde então: `ContextEngine`, o MCP sobre o SDK oficial,
`ManagedRegion` (trechos gerenciados em Markdown, JSON e TOML), os adaptadores de Claude Code, Codex e Cursor, o lançador
`spock`, o Universal Boot (`spock_boot`), a Qualidade (revisão, gates, decisão de entrega) e a análise de arquitetura.
Detalhe em [CURRENT_STATE_REASSESSMENT.md](CURRENT_STATE_REASSESSMENT.md).

**3. O que precisa ser corrigido antes da expansão?**
Os cinco bloqueios de 16/11 fecharam (vínculo do MCP, composição, teto de tokens, ambiente dos filhos, AssumeRole).
Restam: a edição no build (nenhum build falha sem ela; decisão do dono), a data das fontes de gestão (é a do item mais
novo, não a da sincronização; achado novo), erros sem código e nove ferramentas sem auditoria no MCP, e a política por
destino, que precisa existir antes de a IDE receber texto de issue.

**4. Como garantir que cada IDE reconheça o projeto e use informação atual?**
Como proposto, e já implementado para três IDEs: bloco gerenciado no arquivo de instrução, MCP do SPOCK no projeto com
vínculo pelo id estável, hook de sessão que pede o resumo ao motor. O dado atual vem da ferramenta MCP, nunca do arquivo.
Falta ver isso funcionando numa IDE instalada, com uma pessoa logada.

**5. Como fazer o contexto persistir entre sessões e prompts?**
Entre sessões: arquivo de instrução e hook de sessão. Entre prompts: hook leve no Claude Code e no Codex (feito, cerca de
310 ms medidos); no Cursor só a instrução, com a limitação dita no plano. Nenhuma IDE garante chamada MCP em todo
prompt, e a consulta de 30/11 confirmou isso.

**6. Como integrar MCPs e conectores sem duplicar cadastros?**
O catálogo central (conexão, vínculo, recorte, política) continua a única fonte, e a IDE se liga só ao SPOCK. O cliente
MCP para servidores de terceiros não existe: hoje o Spock só inventaria o `.mcp.json` do projeto. Continua em P2, depois
da política por destino.

**7. Como fornecer dados de gestão diretamente nas IDEs?**
Mudou em relação a 16/11: o `spock_boot` já roteia as leituras de gestão com saída estruturada. A recomendação passa a
ser completar essas leituras (catálogo de métricas, fórmula, fonte, data da sincronização, limitações) em vez de criar
seis ferramentas ao lado. Só `work_item_context` é nova.

**8. Como compartilhar o conhecimento entre Gestão e Engenharia?**
Um só registro, duas projeções. A ponte continua sendo a entrega verificada, e a peça que faltava já existe pela metade:
a Qualidade lê o diff e registra a decisão. Falta ligá-la ao item sincronizado e deixar a Gestão ler o resultado.

**9. Como evitar contexto desatualizado?**
O Context Engine já marca frescor por item (integração velha depois de 24 h, perfil depois de 7 dias) e versiona o
contexto. A gestão não: corrigir a data das fontes é a primeira entrega recomendada.

**10. Como garantir isolamento entre projetos e organizações?**
Entre projetos está feito: o servidor não sobe sem vínculo e responde igual para "fora do escopo" e "inexistente". Entre
organizações, o Modelo A isola por máquina. Não há identidade de pessoa, papel nem organização no código, de propósito.

**11. Como evoluir sem depender de uma IDE específica?**
Já é assim na prática: três IDEs recebem peças diferentes a partir da mesma declaração (`aiEnvironments`). O que falta é
tratar a matriz como dado versionado com teste de conformidade; em duas semanas ela mudou em oito pontos.

**12. Qual é a arquitetura mínima e robusta?**
A que está no `master`, mais quatro peças: frescor correto, política por destino, catálogo de métricas e a ligação entre
item de trabalho e revisão de entrega. Sem servidor, sem login, sem runtime novo.

**13. Qual sequência entrega mais valor?**
E0 (frescor), fechamento do F3 (erros e auditoria), E1 pelo `spock_boot`, F4, E2 (Jira), entrega sobre a Qualidade, C4,
C5. As quatro primeiras não dependem de ninguém de fora. [ROADMAP.md](ROADMAP.md) §10.

**14. Quais decisões ainda dependem do dono?** Tabela abaixo.

### Decisões recomendadas

1. O SPOCK é a fonte de contexto e governança; a IDE é interface e executora (mantida).
2. Contexto persistente por arquivo e hook; contexto vivo só por MCP (ADR-0003, já implementada).
3. Harness canônico com adaptadores (ADR-0004, já implementada para três IDEs).
4. MCP como gateway de capacidades, nunca proxy; vínculo obrigatório (ADR-0005, ADR-0007; vínculo implementado).
5. Gestão na IDE pelas leituras do `spock_boot`, com catálogo único de métricas (revisa a ADR-0006).
6. Verificação de entrega sobre a Qualidade existente (revisa [DELIVERY_VERIFICATION.md](DELIVERY_VERIFICATION.md)).
7. Política por destino antes de qualquer texto de issue chegar à IDE.
8. Manter FTS5; medir o recall em projeto real antes de qualquer outra mudança no índice.
9. Modelo A como base; Modelo C desenhado depois; B fora sem decisão explícita (ADR-0008).

### Decisões pendentes do dono

| Id | Decisão | Recomendação |
| --- | --- | --- |
| DD-1 | Modelo de distribuição alvo | A agora, C depois |
| DD-2 | Identidade de pessoa | Nenhuma no P1; decidir com DD-1 |
| DD-3 | Portfólio entre pessoas | Cada um com o seu até o Modelo C |
| DD-4 | Comercialização (individual ou organização) | Junto com a EULA |
| DD-5 | Servidor MCP próprio ou SDK oficial | **Decidida em 2026-11-17:** SDK oficial (ADR-0009) |
| DD-6 | Lançador `spock` no PATH e arquivos de IDE versionados | **Decidida em 2026-11-17:** sim para os dois |
| DD-7 | A IDE pode disparar sincronização incremental com teto | Sim, com teto e auditoria; só depois do E0 |
| DD-8 | Nível padrão do destino `ide` | `summary` |
| DD-9 | Ler comentários do Jira | Opcional, sob política, como dado não confiável |
| DD-10 | Escopo de banco | Níveis 1 e 2; 3 só com decisão; 4 fora |
| DD-11 (nova) | Gestão na IDE pelo `spock_boot` ou por ferramentas dedicadas | Pelo `spock_boot`; dedicada só `work_item_context` |
| DD-12 (nova) | Entrega verificada sobre a Qualidade ou verificador separado | Sobre a Qualidade |
| DD-13 (nova) | Status das ADRs 0002 a 0008 | Aceitar 0002, 0003 e 0004, que já estão no código; 0005 a 0008 esperam DD-1, DD-8 e DD-11 |
| DD-14 (nova) | Como a tela nomeia o Cursor, agora que a documentação dele usa outro nome | Manter "Cursor" até haver comunicado oficial |
| — | H0-6: build de release exige a edição | Depende das decisões de licença em aberto |
| — | Chave oficial de modelo e as três IDEs instaladas para a homologação | Sem isso os cenários 1 a 6 ficam parciais |

### Alternativas rejeitadas

As dez de 16/11 continuam rejeitadas (`CLAUDE.md` como fonte da verdade; hook por prompt com busca ou modelo; proxy de
MCPs externos; reserva "todos os projetos"; roots; backend hospedado agora; banco vetorial antes de medir; agente próprio
de implementação; todos os formatos para todas as IDEs; marketplace). A reavaliação acrescenta três:

| Alternativa | Por quê |
| --- | --- |
| Seis ferramentas de gestão ao lado do `spock_boot` | Duas portas para o mesmo dado |
| Verificador de entrega separado da Qualidade | Dois juízos sobre o mesmo diff |
| Adaptador Copilot agora | O harness que ele substituiria sai em fevereiro de 2027, e o Copilot não lê a pasta comum de skills |

### Riscos

| Id | Risco | Situação em 30/11 |
| --- | --- | --- |
| HR-1 | Formatos das IDEs mudam a cada poucas semanas | **Confirmado**: oito mudanças em duas semanas, uma delas corrigindo a matriz |
| HR-2 | Expectativa de "contexto em todo prompt" | Mantido; o plano já diz a limitação do Cursor |
| HR-3 | Injeção de prompt via issue | Mantido; cresce com o E2 se o F4 não vier antes |
| HR-4 | Hook lento | Mitigado: cerca de 310 ms medidos, sem modelo e sem busca |
| HR-5 | Aprovação de servidor e projeto confiável | Mantido; visto na homologação ("Pending approval") |
| HR-6 | Ampliar conectores antes de validar os atuais | Mantido: GitHub e Jira nunca rodaram de ponta a ponta com credencial real |
| HR-7 | Spec MCP stateless | Mitigado pelo SDK oficial; falta ver a negociação com cada IDE |
| HR-8 (novo) | Tudo o que é do hub foi homologado pelo protocolo, nunca numa IDE com pessoa logada | Só o dono fecha (C5) |
| HR-9 (novo) | Data de fonte de gestão que parece atual com a fonte fora do ar | E0 |
| HR-10 (novo) | Filtro de ambiente dos filhos por lista de bloqueio | Aceitável hoje; rever antes do cliente MCP |

### Benefícios

Os mesmos de 16/11, com uma diferença: a metade de engenharia deixou de ser promessa. O que a sequência revista compra é a
outra metade: o gestor e o desenvolvedor lendo os mesmos números com fonte e data, e a entrega voltando como evidência.

### Dependências externas

Chave oficial de modelo; credencial e projeto de teste do Jira e do GitHub; Claude Code logado, Codex e Cursor
instalados; parecer jurídico para licença e marca.

### Próximas entregas recomendadas

1. Responder DD-11, DD-12 e DD-13.
2. E0: frescor correto das fontes de gestão.
3. Fechamento do F3: erros tipados, auditoria em todas as ferramentas, `iac_validate`, tela de Agentes.
4. E1 pelo `spock_boot`, com o catálogo de métricas.
5. F4, e só então E2.
