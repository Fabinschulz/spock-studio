# Qualidade, Judges e governança de evidências

> Nenhuma implementação relevante é confiável só porque o modelo disse que terminou.
> Bases: Quality Review, juízes Python, evals Harness, docs `engineering-pipeline/`, `quality/`.

## 1. Avaliação independente

| Avaliador | Papel | Relação com executor |
| --- | --- | --- |
| Detectores determinísticos | Diff/segredos/padrões | Independente |
| Juiz de planejamento / arquitetura / implementação | Critérios escritos | Não é o mesmo agente que implementou |
| Code / Diff / Security Review | Relatórios com evidência | Motor .NET + opcional modelo |
| Evals Harness | Componentes aplicados | Pós-apply |
| Answer / retrieval quality | Search Intelligence | Separado da nota de entrega |

O agente executor **não** é o único avaliador quando a criticidade exige independência.

## 2. Métricas (sem nota mágica)

Cada indicador precisa de **método, fonte e limitações**. Exemplos:

| Indicador | Método (exemplos) | Limitação |
| --- | --- | --- |
| Cobertura de requisitos | Checklist de critérios do item × evidências | Critérios ausentes → N/A |
| Aderência arquitetural | Análise determinística de camadas | Só stacks suportadas |
| Aderência ao Harness | Evals + lock hash | Não mede qualidade do código gerado |
| Precisão do contexto | Recall@K / MRR em datasets | Lab ≠ produção |
| Testes executados | Quality gates autorizados | Só o que a pessoa liberou |
| Defeitos / segurança | Achados com evidência | `notVerifiable` explícito |
| Riscos residuais | Lista aberta pós-review | Não é probabilidade |

**Proibido:** percentual único de "confiança da IA" sem fórmula.

## 3. Pipeline na execução

```text
… Execution → EvaluationPipeline → Evidence → User-visible summary
```

Resultados persistidos e apresentados (Workspace e, quando possível, via MCP/hook Stop).

## 4. Aprendizado controlado

Lições de execuções bem-sucedidas ou rejeitadas: registradas, versionadas, avaliadas,
comparadas à baseline, aprovadas, promovidas. Agentes **não** alteram regras globais sozinhos
(EP-11 / controlled-agent-learning).
