"""O fecho lido ao contrário, medido: quantos pontos de entrada alcançam um arquivo, quanto pesa a resposta e quanto ela demora.

A medição percorre o caminho de verdade: pergunta ao índice pela operação ``entryReach``. Dois usos:

- ``--fixture`` (e ``--fixture-core``): a resposta da operação para o corpus das capacidades (``datasets/capabilities-corpus/``), que é a fixture válida
  do contrato. O primeiro pede com teto 2, para a lista do núcleo comum sair resumida e a de um arquivo partilhado sair cortada; o segundo pede o arquivo
  do núcleo com o teto padrão, em que a lista cabe e vem inteira;
- ``--repo PASTA ARQUIVO...``: indexa os arquivos de texto do git daquela pasta numa pasta temporária e mede, para os arquivos dados, a contagem, a faixa,
  o que foi resumido ou cortado, o tempo frio (sem o levantamento guardado) e repetido e os bytes da resposta. É como a medida do próprio Spock foi feita.

Uso: ``python intelligence/evaluations/entry_reach.py [--fixture | --fixture-core | --repo PASTA ARQUIVO... [--json]]``.
"""

from __future__ import annotations

import json
import statistics
import sys
import tempfile
from pathlib import Path
from typing import Any

if __package__ in (None, ""):
    sys.path.insert(0, str(Path(__file__).resolve().parents[1]))

from contracts.messages import ENTRY_REACH_DEFAULT_LIMIT  # noqa: E402
from evaluations import closures  # noqa: E402
from evaluations.relations import corpus_sources  # noqa: E402
from knowledge import index as rag  # noqa: E402
from knowledge.analysis import entry_reach  # noqa: E402

CORE_FILE = "web/src/shared/ui/Button.tsx"
# Um arquivo de cada situação do corpus: núcleo comum, exclusivo de uma tela, partilhado, o que declara as rotas, um teste e um que o índice não tem.
FIXTURE_FILES = (
    CORE_FILE,
    "web/src/pages/ReportsPage.tsx",
    "web/src/features/orders/index.ts",
    "web/src/app/routes.tsx",
    "web/src/shared/ui/Button.test.tsx",
    "web/src/nao-existe.ts",
)
FIXTURE_LIMIT = 2


def answer_for(sources: list[dict], files: tuple[str, ...], limit: int = ENTRY_REACH_DEFAULT_LIMIT) -> dict[str, Any]:
    """A resposta da operação ``entryReach`` para estas fontes, pelo caminho de verdade: indexa numa pasta temporária e pergunta ao índice."""
    with tempfile.TemporaryDirectory(ignore_cleanup_errors=True) as tmp:
        rag.sync(tmp, closures._PROJECT, sources)
        return entry_reach.entry_reach(tmp, closures._PROJECT, files, limit)


def run_repo(repo: Path, files: tuple[str, ...], limit: int = ENTRY_REACH_DEFAULT_LIMIT, repeats: int = 7) -> dict[str, Any]:
    """Indexa ``repo`` numa pasta temporária e mede a operação para ``files``: fria (o levantamento é refeito) e repetida (ele já está guardado)."""
    sources = closures.git_sources(repo)
    with tempfile.TemporaryDirectory(ignore_cleanup_errors=True) as tmp:
        rag.sync(tmp, closures._PROJECT, sources)
        cold: list[float] = []
        for _ in range(3):
            closures._forget(tmp)
            cold.append(closures._timed(lambda: entry_reach.entry_reach(tmp, closures._PROJECT, files, limit))[0])
        warm = [closures._timed(lambda: entry_reach.entry_reach(tmp, closures._PROJECT, files, limit)) for _ in range(repeats)]
        answer = warm[-1][1]
    return {
        "sources": len(sources),
        "population": answer["population"],
        "coreAt": answer["coreAt"],
        "files": [{name: found[name] for name in ("file", "state", "declares", "reachedBy", "band", "summarized")} | {"listed": len(found["entryPoints"]), "omitted": found["cut"]["omitted"]} for found in answer["files"]],
        "counts": answer["counts"],
        "capabilities": len(answer["capabilities"]),
        "seconds": {"cold": round(statistics.median(cold), 3), "repeated": round(statistics.median(seconds for seconds, _ in warm), 4)},
        "bytes": len(json.dumps(answer, ensure_ascii=False).encode()),
    }


def _print(report: dict) -> None:
    print(f"fontes: {report['sources']}; pontos de entrada com fecho: {report['population']} (núcleo comum a partir de {report['coreAt']})")
    for found in report["files"]:
        how = "resumido" if found["summarized"] else f"{found['listed']} listados, {found['omitted']} fora"
        print(f"  {found['file']}: {found['reachedBy']} de {report['population']}, faixa {found['band'] or 'Sem dado'}, declara {found['declares']} ({how})")
    print(f"contagens: {report['counts']}; capacidades citadas: {report['capabilities']}; tempo: {report['seconds']}; bytes: {report['bytes']}")


if __name__ == "__main__":
    arguments = sys.argv[1:]
    if "--fixture" in arguments or "--fixture-core" in arguments:
        sources = corpus_sources(closures._CORPUS)
        found = answer_for(sources, (CORE_FILE,)) if "--fixture-core" in arguments else answer_for(sources, FIXTURE_FILES, FIXTURE_LIMIT)
        sys.stdout.buffer.write((json.dumps(found, ensure_ascii=False, indent=2) + "\n").encode("utf-8"))
        raise SystemExit(0)
    if "--repo" not in arguments:
        raise SystemExit(__doc__)
    at = arguments.index("--repo")
    wanted = tuple(name for name in arguments[at + 2 :] if not name.startswith("--"))
    result = run_repo(Path(arguments[at + 1]).resolve(), wanted)
    if "--json" in arguments:
        print(json.dumps(result, ensure_ascii=False, indent=2))
    else:
        _print(result)
