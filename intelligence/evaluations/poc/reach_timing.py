"""Tempo e tamanho de ``reach`` num repositório: cinco sementes de graus diferentes (concentrador, um segundo concentrador de outra extensão,
arquivo comum, arquivo de poucos dependentes e folha), nas profundidades 1, 3 e 6.

Uso: ``python reach_timing.py <repositorio>``

Cada tempo é a mediana de três chamadas inteiras de ``reach.reach`` (abre a sessão, atravessa, monta pontos cegos e resposta), com os tetos padrão do contrato.
Também sai a travessia sem tetos (``tamanhoLivre``: quantos arquivos o alcance teria e quantos arquivos a fatia leu), que é o custo do pior caso.
Medição, não gate.
"""

import statistics
import sys
import tempfile
import time
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parents[2]))
from contracts.messages import ReachOptions  # noqa: E402
from evaluations.project_recall import project_sources  # noqa: E402
from knowledge import graph as kg  # noqa: E402
from knowledge import index as rag  # noqa: E402
from knowledge.analysis import reach, traversal  # noqa: E402
from knowledge.analysis import slice as graph_slice  # noqa: E402

PROJECT = "p-0123456789ab"
DEPTHS = (1, 3, 6)
RUNS = 3
UNBOUNDED = 10**6
CODE = (".cs", ".ts", ".tsx", ".py")


def degrees(index_root: str, paths: list[str]) -> dict[str, int]:
    found = {}
    for start in range(0, len(paths), 100):
        for path, entry in kg.users(index_root, PROJECT, paths[start : start + 100]).items():
            found[path] = len(entry["dependents"])
    return found


def pick(degree: dict[str, int]) -> list[tuple[str, str]]:
    ranked = sorted(degree, key=lambda path: (-degree[path], path))
    hub = ranked[0]
    other = next(path for path in ranked if Path(path).suffix != Path(hub).suffix)
    middle = [path for path in ranked if degree[path] >= 3]
    return [
        ("concentrador", hub), ("segundo concentrador", other), ("arquivo comum", middle[len(middle) // 2]),
        ("poucos dependentes", next(path for path in ranked if degree[path] == 1)), ("folha", next(path for path in reversed(ranked) if degree[path] == 0)),
    ]


def main() -> None:
    root = Path(sys.argv[1])
    sources = [item for item in project_sources(root, rev="HEAD", max_files=100000)]
    for item in sources:
        item["text"] = item["text"].lstrip("\ufeff")
    with tempfile.TemporaryDirectory() as index_root:
        rag.sync(index_root, PROJECT, sources)
        code = sorted(item["path"] for item in sources if item["path"].endswith(CODE))
        degree = degrees(index_root, code)
        print("arquivos de codigo:", len(code), "com dependentes:", sum(1 for value in degree.values() if value), "maior grau:", max(degree.values()))
        for label, seed in pick(degree):
            print(f"\n{label}: {seed} (dependentes diretos: {degree[seed]})")
            for depth in DEPTHS:
                options = ReachOptions(depth=depth)
                timings = []
                for _ in range(RUNS):
                    started = time.perf_counter()
                    answer = reach.reach(index_root, PROJECT, [seed], options)
                    timings.append(time.perf_counter() - started)
                with graph_slice.open_slice(index_root, PROJECT) as opened:
                    started = time.perf_counter()
                    free = traversal.walk([seed], opened.incoming, depth=depth, max_per_depth=UNBOUNDED, max_total=UNBOUNDED)
                    free_ms = 1000 * (time.perf_counter() - started)
                    files, edges = opened.size
                print(
                    f"  profundidade {depth}: {1000 * statistics.median(timings):7.1f} ms (min {1000 * min(timings):.1f}, max {1000 * max(timings):.1f}) | "
                    f"mostrados {len(answer['affected'])}, cortados {answer['cut']['omitted']}, pontos cegos {len(answer['blindSpots'])} | "
                    f"sem teto: {len(free.reached)} arquivos em {free_ms:.1f} ms, fatia {files} arquivos lidos e {edges} arestas"
                )


if __name__ == "__main__":
    main()
