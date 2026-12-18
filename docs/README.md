# Documentação do Spock Studio

O que cada pasta guarda. Documentos de planejamento, auditorias e relatórios de trabalho já encerrado não ficam aqui:
continuam no histórico do git.

| Pasta ou arquivo | Conteúdo | Quem depende |
| --- | --- | --- |
| [ROADMAP.md](ROADMAP.md) | O que ficou pendente em todas as áreas: em andamento, decisões do dono, entregas e validações | — |
| [architecture/](architecture/) | Arquitetura do motor e da interface, e as decisões registradas (ADRs) | — |
| [organizacao/](organizacao/README.md) | Catálogo de referências arquiteturais, anonimizado | O motor gera regras a partir dela |
| [analise-formato-interface/](analise-formato-interface/README.md) | Como o Spock decide sozinho o formato da interface (SPA ou site, menu lateral ou barra superior, janela, gaveta ou página) e quem segue a decisão | `Design/InterfaceLayoutAnalyzer`, Harness, esqueleto, briefing e revisão |
| [estrutura-de-pastas-do-codigo/](estrutura-de-pastas-do-codigo/README.md) | Como o Spock decide, grava e cobra a estrutura de pastas do código de interface (pasta por feature, service por domínio, shared por responsabilidade) | `Design/CodeStructureAnalyzer`, Harness, esqueleto, briefing e revisão |
| [compliance/](compliance/README.md) | Licenças, SBOM, avisos de terceiros e as ferramentas que os geram | CI, host e a tela Sobre |
| [compatibilidade-multiversao/](compatibilidade-multiversao/README.md) | Política, matriz e roadmap de versões | `VersionPolicy` no motor |
| [universal-boot/](universal-boot/README.md) | Camada de orquestração do pedido: catálogo de capacidades, intenção, permissão, Project Boot e recuperação | O Início e o protocolo `boot.*` |
| [universal-intelligence/](universal-intelligence/README.md) | Visão Workspace + Intelligence Gateway: auditoria de maturidade, arquitetura, intent, IDEs, MAF, roadmap e ADRs 0017–0019 (Fase 0) | Evolução do Início e do núcleo de inteligência |
| [modos-de-modelo/](modos-de-modelo/DESENHO.md) | Desenho dos modos Chave, CLI e Sessão | — |
| [ai-engineering-platform/](ai-engineering-platform/README.md) | Estudo e roadmap vigente da plataforma de engenharia com IA | — |
| [engineering-intelligence-hub/](engineering-intelligence-hub/README.md) | Estudo do hub de inteligência, com decisões em aberto | — |
| [auditoria-estrategica/](auditoria-estrategica/SPOCK_AI_ENGINEERING_STRATEGIC_AUDIT_2026-12.md) | Auditoria estratégica de dezembro de 2026 e o registro de cada entrega que saiu dela | — |
| [project-brain/](project-brain/README.md) | Proposta do cérebro por projeto e da inteligência compartilhada: diagnóstico, arquitetura, plano PB-0 a PB-8 e decisões em aberto | — |
| [integration-audit/](integration-audit/README.md) | Auditoria de integração e orquestração: o Spock amplifica de fato os agentes externos? Diagnóstico, fluxo real, arquitetura-alvo e roadmap INT-00 a INT-19 (proposta, nada implementado) | — |
| [repository-workspace/](repository-workspace/repository-discovery-audit.md) | Descoberta de repositório e ambiente isolado da tarefa: auditoria, arquitetura, fluxo `repo.prepare` e roadmap RW-8 a RW-15. Motor e contrato implementados na branch `feat/preparacao-de-repositorio` (sem tela, sem validação no GitHub real) | — |
| [search-intelligence/](search-intelligence/README.md) | Observabilidade da busca: auditoria do mecanismo (BM25, símbolos e RRF), definição das métricas, fases e decisões em aberto | — |
| [plataforma/](plataforma/) | Guias de nuvem e de infraestrutura como código; propostas e roadmap do ciclo em andamento | — |
| [redesign/](redesign/workspace-unificado.md) | Workspace unificado: navegação, Início, entrada de pedidos e atividade; e a [área de trabalho do módulo Banco de dados](redesign/banco-de-dados-workspace.md), primeiro módulo do padrão, o [módulo Conhecimento](redesign/conhecimento-workspace.md), o segundo, e o [módulo Regras e assistentes](redesign/regras-assistentes-workspace.md), o terceiro, o [módulo Arquitetura](redesign/arquitetura-workspace.md), o quarto, e o [Andamento da Gestão](redesign/gestao-andamento-workspace.md), o quinto | — |
| [distribuicao.md](distribuicao.md) | O que cada sistema exige para distribuir | — |
| [transparencia-de-dados.md](transparencia-de-dados.md) | O que o aplicativo envia ao fornecedor e o que nunca sai do computador, para quem contrata | A ADR-0012 e a tela de Diagnóstico |
| [validacao-real.md](validacao-real.md) | O que falta provar com dados reais e como provar | Testes ao vivo |
| [apresentacao/](apresentacao/README.md) | Deck de 15 slides para apresentar o Spock a quem decide, com roteiro e notas do apresentador | — |
| [acessibilidade/](acessibilidade/AUDITORIA.md) | Auditoria de acessibilidade do aplicativo, com os achados abertos, e o roteiro de conferência com leitor de tela | [scripts/a11y-cdp](../scripts/a11y-cdp/README.md) |
