# Prova de conceito da fase 2 do Project Brain

Scripts de **medição**, fora do pacote e do instalador. Resultado e leitura em
[`docs/project-brain/intelligence-2/11_PHASE2_POC_RESULT.md`](../../../docs/project-brain/intelligence-2/11_PHASE2_POC_RESULT.md).

Todos esperam um repositório local lido em modo somente leitura (use `git archive` ou um clone temporário; não rode dentro da
árvore de trabalho de ninguém) e o JSON de um oráculo no formato `{"files": [...], "edges": {"origem": ["destino"]}}`.

| Script | Para que serve |
| --- | --- |
| `oracles/roslyn/` | oráculo C#: análise semântica por `MSBuildWorkspace`, `dotnet run -- <projeto.csproj> <saida.json>` (exige SDK e restore) |
| `oracles/typescript/oracle-ts.cjs` | oráculo TypeScript: `resolveModuleName` do compilador do próprio projeto |
| `oracles/dart/` | oráculo Dart: diretivas pelo analisador, `dart run bin/oracle.dart <raiz> <pacote> <saida.json>` |
| `compare_with_oracle.py`, `classify_misses_cs.py` | extrator atual contra o oráculo (recall, precisão, classificação do que falta) |
| `treesitter_cs.py` | protótipo de extrator C# com tree-sitter (`pip install tree-sitter tree-sitter-c-sharp`) |
| `dart_directives.py` | extrator mínimo de diretivas Dart |
| `graphify_compare.py` | compara o `graph.json` do Graphify (rodado em pasta temporária) com o oráculo |
| `impact_cochange.py` | recall do impacto de 1 a 3 saltos contra commits (proxy de PR) |
| `scale_impact.py`, `scale_algorithms.py` | CTE recursiva, BFS e algoritmos de análise em grafos sintéticos densos |

Os caminhos de entrada vêm por argumento. O oráculo C# ignora símbolos de namespace (sem isso cada arquivo "depende" de todos os outros).
