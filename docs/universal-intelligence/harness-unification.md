# Harness universal e inteligência determinística

> O Harness continua a governança do ambiente de engenharia. Workspace e Gateway
> **consomem** o mesmo núcleo; adaptadores só projetam.

## 1. Estado

| Aspecto | Situação |
| --- | --- |
| Ciclo discover→plan→apply→validate→revert | Implementado |
| Lock / revisões / escopo gerenciado | Implementado |
| Claude / Cursor / Codex | Projeções no código; homologação IDE incompleta |
| Fluxo único de configuração | Tela Configurar + capacidade `engineering.configure` |
| Awareness na Home | Fatos no Boot; UX conversacional a completar |

## 2. Awareness obrigatório

Antes de operações de engenharia, verificar:

arquivos gerenciados, regras, skills, agentes, hooks, config IDE, declaração, lock,
evals, compatibilidade de stack, atualizações pendentes.

| Estado | Comportamento |
| --- | --- |
| Ausente | Explicar importância; oferecer Configurar (auto/manual/ver plano) |
| Desatualizado | Informar o que mudou; propor atualização pelo mesmo fluxo |
| Inválido | Bloquear capacidades dependentes ou listar limitações explícitas |

**Proibido:** segundo caminho de apply paralelo ao Configurar / `HarnessComposition`.

## 3. Independência de IDE

Conteúdo canônico + projeções (ADR-0004). Não presumir que o mesmo hook/agente/regra
funcione igual em todas as IDEs — a matriz de adaptadores declara limitações.

## 4. Workspace × Gateway

| Superfície | Como usa o Harness |
| --- | --- |
| Workspace | Boot facts + painel; apply só via fluxo aprovado |
| Gateway | Arquivos projetados + MCP de status/evals; Stop hook pode lembrar validação |

## 5. Relação com Universal Boot

`engineering.configure` permanece handoff (InternalChange). O Boot prepara e explica;
a tela (ou futuro Workspace step) executa o plano com aprovação humana.
