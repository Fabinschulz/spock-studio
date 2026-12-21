"""O orçamento de tempo de ``reach``: p95 por profundidade num projeto sintético denso de 10.000 arquivos e no próprio Spock.

O projeto sintético passa pelo esquema real: cada arquivo é texto de C# ou TypeScript com as importações e os usos que o extrator lê, e o índice sai
de ``knowledge.index.sync``, o mesmo caminho do produto (nada de SQL solto: ``reach`` liga o alvo na consulta, e é essa ligação que custa).
As dependências seguem uma distribuição de cauda longa (a ideia de ``poc/scale_impact.py``): poucos arquivos recebem centenas de dependentes, como num
tipo de domínio usado pelo projeto todo, que é o pior caso do impacto.

**O que o p95 mede.** Cada semente leva a mediana de ``RUNS`` chamadas inteiras de ``reach.reach`` (abre a sessão, atravessa, monta os pontos cegos
e a resposta, com os tetos padrão), e o p95 é tirado entre as sementes: os ``HUBS_PER_LANGUAGE`` maiores concentradores de cada linguagem mais um sorteio de
``ORDINARY_PER_LANGUAGE`` arquivos comuns. Os concentradores pesam mais do que pesariam numa pergunta real, o que deixa o número conservador. Tempo de máquina: o orçamento carrega
a folga declarada em ``MARGIN`` sobre o que a máquina de referência mediu, e o teste que o aplica é opt-in (``SPOCK_IMPACT_BUDGET=1``).
"""

from __future__ import annotations

import hashlib
import random
import statistics
import sys
import tempfile
import time
from pathlib import Path
from typing import Any

if __package__ in (None, ""):
    sys.path.insert(0, str(Path(__file__).resolve().parents[1]))

from contracts.messages import ReachOptions  # noqa: E402
from evaluations.project_recall import project_sources  # noqa: E402
from evaluations.relations import language_of  # noqa: E402
from knowledge import graph  # noqa: E402
from knowledge import index as rag  # noqa: E402
from knowledge.analysis import reach  # noqa: E402

PROJECT = "p-0123456789ab"
DEPTHS = (1, 2, 3)
FILES = 10_000
AREAS = 50
DEPENDENCIES = 14
PREFERENTIAL = 0.7
SEED = 11
CSHARP_SHARE = 0.5
RUNS = 3
HUBS_PER_LANGUAGE = 5
ORDINARY_PER_LANGUAGE = 15
# Quanto o orçamento fica acima do p95 medido na máquina de referência: o mesmo código numa máquina mais lenta ou ocupada não pode reprovar à toa.
MARGIN = 1.5
# O orçamento (p95, em ms) por profundidade num projeto de 10.000 arquivos: o maior p95 medido (sintético e Spock) vezes ``MARGIN``, arredondado para cima.
# A medição está no documento 6, seção 7; o de profundidade 3 coincide com a meta de 1 s do documento 8.
BUDGET_MS: dict[int, int] = {1: 70, 2: 650, 3: 1000}


def synthetic_sources(files: int = FILES, *, seed: int = SEED, csharp_share: float = CSHARP_SHARE) -> list[dict]:
    """Um projeto de ``files`` arquivos em ``AREAS`` pastas, ``csharp_share`` deles C# e o resto TypeScript, com dependências de cauda longa."""
    rng = random.Random(seed)
    typescript = files - round(files * csharp_share)
    sources = [_typescript(index, _dependencies(rng, index, 0, typescript)) for index in range(typescript)]
    sources += [_csharp(index, _dependencies(rng, index, typescript, files)) for index in range(typescript, files)]
    return sources


def pick_seeds(index_root: str, paths: list[str], *, seed: int = SEED) -> list[str]:
    """Os concentradores de cada linguagem e um sorteio de arquivos comuns que têm ao menos um dependente."""
    degree: dict[str, int] = {}
    for start in range(0, len(paths), 100):
        for path, entry in graph.users(index_root, PROJECT, paths[start : start + 100]).items():
            degree[path] = len(entry["dependents"])
    rng = random.Random(seed)
    picked: list[str] = []
    for language in sorted({language_of(path) for path in degree}):
        ranked = sorted((path for path in degree if language_of(path) == language), key=lambda path: (-degree[path], path))
        if not ranked or degree[ranked[0]] == 0:
            continue
        hubs = ranked[:HUBS_PER_LANGUAGE]
        rest = [path for path in ranked[HUBS_PER_LANGUAGE:] if degree[path] > 0]
        picked += hubs + rng.sample(rest, min(ORDINARY_PER_LANGUAGE, len(rest)))
    return picked


def measure(index_root: str, seeds: list[str], depths: tuple[int, ...] = DEPTHS, runs: int = RUNS) -> dict[str, dict[str, float]]:
    """Para cada profundidade, p50, p95 e máximo (ms) entre as sementes, cada uma pela mediana de ``runs`` chamadas inteiras."""
    found: dict[str, dict[str, float]] = {}
    for depth in depths:
        per_seed = []
        for seed in seeds:
            times = []
            for _ in range(runs):
                started = time.perf_counter()
                reach.reach(index_root, PROJECT, [seed], ReachOptions(depth=depth))
                times.append(time.perf_counter() - started)
            per_seed.append(1000 * statistics.median(times))
        found[str(depth)] = {"p50": round(percentile(per_seed, 0.5), 1), "p95": round(percentile(per_seed, 0.95), 1), "max": round(max(per_seed), 1)}
    return found


def percentile(values: list[float], fraction: float) -> float:
    """O valor na posição ``fraction`` da lista ordenada (sem interpolar: o p95 de 40 sementes é a segunda maior)."""
    ordered = sorted(values)
    return ordered[min(len(ordered) - 1, int(fraction * len(ordered)))]


def budget_exceeded(measured: dict[str, dict[str, float]], budget: dict[int, int] = BUDGET_MS) -> list[str]:
    """As profundidades cujo p95 passou do orçamento, em texto; vazio quando todas cabem."""
    return [f"profundidade {depth}: p95 {measured[str(depth)]['p95']} ms acima do orçamento de {limit} ms"
            for depth, limit in budget.items() if str(depth) in measured and measured[str(depth)]["p95"] > limit]


def run(files: int = FILES, spock_root: Path | None = None, spock_rev: str | None = None) -> dict[str, Any]:
    """Mede o projeto sintético e, com ``spock_root``, a árvore do Spock em ``spock_rev``."""
    report: dict[str, Any] = {"synthetic": _measure_sources(synthetic_sources(files)), "budgetMs": BUDGET_MS}
    if spock_root is not None:
        report["spock"] = _measure_sources(project_sources(spock_root, rev=spock_rev, max_files=100_000))
    return report


def _measure_sources(sources: list[dict]) -> dict[str, Any]:
    with tempfile.TemporaryDirectory() as index_root:
        started = time.perf_counter()
        rag.sync(index_root, PROJECT, sources)
        indexing = time.perf_counter() - started
        code = sorted(item["path"] for item in sources if language_of(item["path"]) != "other")
        seeds = pick_seeds(index_root, code)
        return {"files": len(sources), "edges": graph.stats(index_root, PROJECT)["edges"], "seeds": len(seeds), "indexSeconds": round(indexing, 1),
                "timingMs": measure(index_root, seeds)}


def _dependencies(rng: random.Random, index: int, start: int, end: int) -> list[int]:
    """Até ``DEPENDENCIES`` arquivos anteriores do mesmo grupo (``start`` a ``end``); ``PREFERENTIAL`` deles sorteados com viés para os primeiros, que viram os concentradores."""
    chosen: set[int] = set()
    for _ in range(DEPENDENCIES if index > start else 0):
        if rng.random() < PREFERENTIAL:
            # O cubo de um sorteio uniforme concentra o resultado perto de zero: poucos arquivos recebem a maior parte dos dependentes.
            chosen.add(start + int((index - start) * rng.random() ** 3))
        else:
            chosen.add(rng.randrange(start, index))
    return sorted(chosen)


def _typescript(index: int, dependencies: list[int]) -> dict:
    imports = "".join(f'import {{ T{target} }} from "../a{target % AREAS}/t{target}";\n' for target in dependencies)
    uses = "".join(f"  use{target}: T{target};\n" for target in dependencies)
    text = f"{imports}\nexport class T{index} {{\n{uses}  run(): number {{ return {index}; }}\n}}\n"
    return {"path": f"src/a{index % AREAS}/t{index}.ts", "hash": hashlib.sha256(text.encode()).hexdigest(), "text": text}


def _csharp(index: int, dependencies: list[int]) -> dict:
    usings = "".join(f"using Shop.A{namespace};\n" for namespace in sorted({target % AREAS for target in dependencies}))
    fields = "".join(f"    private C{target} _f{target};\n" for target in dependencies)
    text = f"{usings}namespace Shop.A{index % AREAS};\n\npublic class C{index}\n{{\n{fields}    public int Run() => {index};\n}}\n"
    return {"path": f"src/A{index % AREAS}/C{index}.cs", "hash": hashlib.sha256(text.encode()).hexdigest(), "text": text}


def print_report(report: dict[str, Any]) -> None:
    for name in ("synthetic", "spock"):
        if name not in report:
            continue
        found = report[name]
        print(f"{name}: {found['files']} arquivos, {found['edges']} arestas, índice em {found['indexSeconds']} s, {found['seeds']} sementes")
        for depth, values in found["timingMs"].items():
            print(f"  profundidade {depth}: p50 {values['p50']} ms, p95 {values['p95']} ms, máximo {values['max']} ms")
    print("orçamento (p95, ms):", report["budgetMs"])


if __name__ == "__main__":
    print_report(run())
