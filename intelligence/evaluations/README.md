# Evals

Medições que viram gate nos testes e, quando alguém as grava, entram no histórico (`history.jsonl`, uma linha por
medição, com a data). O histórico mostra a tendência; o teste só diz se a meta do dia foi atingida.

| Eval | O que mede | Dataset | Gate | Gravar no histórico |
| --- | --- | --- | --- | --- |
| Recuperação sintética | Recall@k e MRR num corpus pequeno | `datasets/recall.json` | `tests/test_recall_eval.py` | não grava |
| Recuperação no próprio Spock | Recall@5, MRR e trechos de teste no topo; com `--compare-relations`, sem o mapa, com o par teste e arquivo testado e com o reforço de vizinhos | `datasets/spock-questions.json` | manual | não grava |
| Mapa estrutural no próprio Spock | Recall e precisão das relações (usa, é usado por, testes) e armadilhas (homônimo, nome só em comentário), contra um gabarito escrito à mão; lacunas conhecidas à parte | `datasets/spock-relations.json` | manual (as regras têm gate em `tests/test_structure.py`) | não grava |
| Referências da Organização | Recall@3, MRR e contaminação (trecho de outra stack), com e sem o filtro de stack | `datasets/references.json` sobre `datasets/reference-corpus.json` | `tests/test_reference_eval.py` (recall@3 ≥ 0,8 e contaminação 0) | `python intelligence/evaluations/references.py --record` |
| Análise de arquitetura | Violações esperadas encontradas e falsos positivos, contra um gabarito | `datasets/architecture.json` | `ArchitectureEvaluationTests` (recall 1 e nenhum falso positivo) | `MARILIZ_RECORD_EVALS=1 dotnet test runtime/tests/Mariliz.Application.Tests --filter ArchitectureEvaluationTests` |
| Revisão de código | Defeitos esperados encontrados e falsos positivos, pelo caminho inteiro (git, leitor, detectores, juízes), contra um gabarito escrito à mão; só impede regressão | `datasets/code-review.json` | `CodeReviewEvaluationTests` (recall 1 e nenhum falso positivo) | `MARILIZ_RECORD_EVALS=1 dotnet test runtime/tests/Mariliz.Application.Tests --filter CodeReviewEvaluationTests` |
| Gestão | Fatos e agrupamentos dos relatórios gerenciais | `datasets/management.json` | `tests/test_management_eval.py` | não grava |
| Perguntas da IDE | Recall@k, MRR, tokens e recall por mil tokens da busca (Python) e do pacote do `ContextEngine` (motor), com a ordem por pergunta ligada e desligada, os tetos por canal e orçamentos apertados; conhecimento superado nunca entra | `datasets/ide-questions.json` (42 perguntas) sobre `datasets/ide-project/` (projeto sintético) e o próprio Spock; `datasets/ide-replay.json` é a busca que o motor repete | `tests/test_ide_questions.py` (mínimo de 30, respostas existentes, sem id repetido, piso da busca, replay em dia) e `ContextIntentsTests.Questions.cs` (nada aposentado no pacote, teto, piso do pacote) | não grava (`python intelligence/evaluations/ide_questions.py`; `MARILIZ_EVAL_REPORT=<arquivo>` no teste do motor) |

O corpus de referências é gerado pelo motor a partir dos documentos `@reference/` que ele indexa. Mudou a pasta
`docs/organizacao`? Regenere com `MARILIZ_UPDATE_GOLDEN=1 dotnet test runtime/tests/Mariliz.Application.Tests --filter
ReferenceCorpusTests` e rode o eval de referências; o teste `ReferenceCorpusTests` falha enquanto o corpus estiver velho.

Os casos de arquitetura reproduzem a forma dos repositórios de referência do catálogo (ids como `NET-DOC`, `EMP-BE`), sem o
código deles e sem nome de organização.

Os datasets foram escritos por quem conhece o catálogo: as perguntas tendem a usar as palavras dele. Uma pergunta real que
fale de outro jeito e não ache o padrão vira caso novo.
