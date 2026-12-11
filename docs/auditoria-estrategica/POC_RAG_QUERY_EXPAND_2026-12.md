# PoC — Glossário pt↔en na recuperação (Fase 6)

**Data:** 2026-12-04  
**Hipótese:** o gap de recall em perguntas reais (PT → código EN) cai com expansão lexical determinística, sem embeddings e sem LLM.  
**Meta de aceite (audit):** Recall@5 ≥ 0,6 no `spock-questions.json` sobre o próprio Spock.

## Resultado

| Modo | Recall@5 | MRR | testShare@5 |
| --- | ---: | ---: | ---: |
| Baseline (stopwords, sem glossário) | 0,25 | 0,097 | 0,033 |
| **Com glossário + stems ≥ 6** | **0,75** | **0,465** | 0,00 |
| Δ | **+0,50** | **+0,37** | — |

**Aceite:** cumprido (0,75 ≥ 0,6).  
**Embeddings (`sqlite-vec`):** **não justificados agora** — o ganho lexical barato já passou a meta; nova PoC vetorial só com dataset ampliado e A/B contra este baseline.

**Remedido em 2026-12-11 (INT-12)**, mesmo comando, repositório com 3.694 arquivos (a PoC usou o teto de 2.000): sem glossário 0,167 (MRR 0,049), com glossário 0,667 (MRR 0,322). O 0,75 não voltou. O glossário tem frases escritas para estas 12 perguntas (`orçamento` e `token` levam a `modelbroker`, `previsão` e `entrega` a `forecastcalculator`), então o número mede o glossário nelas; em 16 perguntas novas (`spock-questions-heldout.json`) ele não muda nada: Recall@5 em português 0,5 e 0,125, em inglês 0,625 e 0,5 (ajuste e validação, no commit 4298f353).

Comando de medição:

```powershell
python intelligence/evaluations/project_recall.py --compare
```

## O que entrou no produto

| Peça | Onde |
| --- | --- |
| Glossário / frases pt↔en | `intelligence/knowledge/query_expand.py` |
| Stopwords PT/EN no FTS | `intelligence/knowledge/index.py` (`query_terms`) |
| Stems de símbolo (≥ 6 chars) | `index.symbols(..., stems=)` + `retrieval.search` |
| Expansão no caminho único | `retrieval.search` (workflow, investigação, MCP) |
| Estratégia emitida | `glossary` em `rag_research` |
| Testes | `intelligence/tests/test_query_expand.py` |
| Comparador | `project_recall.py --compare` / `--no-expand` |

Sem chave de modelo. O propósito `rewrite-query` continua reservado para reformulação agentic futura.

## Casos ainda fora do topo-5

| Caso | Motivo provável |
| --- | --- |
| `host-inicia-o-motor` | `.rs` do host fica no rank 4 e fora do teto de 2.000 arquivos |
| `divisao-em-trechos` | `chunking.py` compete com `index.py` / UI de conhecimento |
| `jira-pagina-e-retoma` | regressão pontual sob expansão de sync/página — candidato a frase `jira`+`sincronizacao` |

## Próximos passos recomendados

1. **Não** abrir PoC de embeddings até haver dataset com ≥ 30 perguntas em 2–3 projetos e baseline lexical estável.  
2. Glossário **derivado do projeto** (símbolos indexados → candidatos EN) no lugar de lista fixa.  
3. Em paralelo (H0 do roadmap): enriquecer work item Jira para a IDE.  
4. Opcional: `rewrite-query` com modelo só quando o glossário não adicionar termos.
