"""Recall do impacto contra commits (proxy de PR), no mesmo desenho de ``impact_cochange.py``, sem o gabarito do Roslyn: serve para qualquer repositório.

Uso: ``python reach_cochange.py <repositorio> <extensao> [<extensao>...] [--max-commits N] [--sample N]``

Mede, a 1, 2 e 3 saltos, para cada par (arquivo semente, outro arquivo do mesmo commit), que fração dos outros arquivos o grafo alcança, em três leituras:

* ``poc``: o fecho **não dirigido** do PoC (cada aresta vale nos dois sentidos), sobre ``graph.related``;
* ``reverso``: só quem depende da semente (a travessia reversa), por busca em largura sobre as mesmas relações: a referência do que ``reach`` deve devolver;
* ``reach``: ``knowledge.analysis.traversal`` sobre a fatia do índice, com os tetos abertos. ``iguais`` conta as sementes em que ``reach`` e ``reverso`` devolvem o
  mesmo conjunto (diferem onde ``reach`` não atravessa chave ambígua ou onde o índice corta os dependentes de um concentrador).

Medição, não gate: a régua formal é ``evaluations/impact.py`` (entrega 4.2).
"""

import argparse
import subprocess
import sys
import tempfile
from collections import defaultdict
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parents[2]))
from evaluations.project_recall import project_sources  # noqa: E402
from knowledge import graph as kg  # noqa: E402
from knowledge import index as rag  # noqa: E402
from knowledge.analysis import slice as graph_slice  # noqa: E402
from knowledge.analysis import traversal  # noqa: E402

PROJECT = "p-0123456789ab"
HOPS = (1, 2, 3)
UNBOUNDED = 10**6


def commits_of(root: Path, extensions: tuple[str, ...], indexed: set[str], limit: int) -> list[list[str]]:
    log = subprocess.run(["git", "-C", str(root), "log", "--no-merges", "--name-only", "--pretty=format:@@%H"], capture_output=True, text=True, encoding="utf-8").stdout
    found = []
    for block in log.split("@@")[1:]:
        changed = [path for path in block.strip().split("\n")[1:] if path.endswith(extensions) and path in indexed]
        if 2 <= len(changed) <= 30:
            found.append(changed)
        if len(found) >= limit:
            break
    return found


def forward_graph(index_root: str, paths: list[str]) -> dict[str, set[str]]:
    forward: dict[str, set[str]] = defaultdict(set)
    for start in range(0, len(paths), 200):
        for source, targets in kg.related(index_root, PROJECT, paths[start : start + 200]).items():
            forward[source].update(targets)
    return forward


def bfs(graph: dict[str, set[str]], seed: str, hops: int) -> set[str]:
    seen, frontier = {seed}, {seed}
    for _ in range(hops):
        frontier = {node for item in frontier for node in graph.get(item, ())} - seen
        seen |= frontier
    return seen - {seed}


def summarize(name: str, results: list[tuple[int, int, int]], equal: int | None = None) -> dict:
    """``results``: por par, (acertos, quantos os outros arquivos do commit, quantos o grafo alcançou)."""
    recalls = [hit / others for hit, others, _ in results]
    reached = sum(size for _, _, size in results)
    summary = {"leitura": name, "pares": len(results), "recallMedio": round(sum(recalls) / len(recalls), 3),
               "tamanhoMedio": round(reached / len(results), 1), "acertoPorItem": round(sum(hit for hit, _, _ in results) / max(reached, 1), 4)}
    if equal is not None:
        summary["sementesIguaisAoReverso"] = equal
    return summary


def main() -> None:
    parser = argparse.ArgumentParser()
    parser.add_argument("root")
    parser.add_argument("extensions", nargs="+")
    parser.add_argument("--max-commits", type=int, default=400)
    parser.add_argument("--sample", type=int, default=0, help="só cada N-ésimo par (0: todos)")
    args = parser.parse_args()
    root, extensions = Path(args.root), tuple(args.extensions)

    sources = project_sources(root, rev="HEAD", max_files=100000)
    for item in sources:
        item["text"] = item["text"].lstrip("\ufeff")
    with tempfile.TemporaryDirectory() as index_root:
        rag.sync(index_root, PROJECT, sources)
        paths = sorted(item["path"] for item in sources)
        commits = commits_of(root, extensions, set(paths), args.max_commits)
        forward = forward_graph(index_root, paths)
        undirected: dict[str, set[str]] = defaultdict(set)
        reverse: dict[str, set[str]] = defaultdict(set)
        for source, targets in forward.items():
            for target in targets:
                undirected[source].add(target)
                undirected[target].add(source)
                reverse[target].add(source)
        pairs = [(seed, set(changed) - {seed}) for changed in commits for seed in changed]
        if args.sample:
            pairs = pairs[:: args.sample]
        print("commits usados:", len(commits), "pares:", len(pairs), "arquivos indexados:", len(paths))
        with graph_slice.open_slice(index_root, PROJECT) as opened:
            for hops in HOPS:
                results: dict[str, list[tuple[int, int, int]]] = {"poc": [], "reverso": [], "reach": []}
                equal = 0
                for seed, others in pairs:
                    found = {
                        "poc": bfs(undirected, seed, hops),
                        "reverso": bfs(reverse, seed, hops),
                        "reach": {item.file for item in traversal.walk(
                            [seed], opened.incoming, depth=hops, max_per_depth=UNBOUNDED, max_total=UNBOUNDED).reached},
                    }
                    equal += found["reach"] == found["reverso"]
                    for name, reached in found.items():
                        results[name].append((len(others & reached), len(others), len(reached)))
                for name, values in results.items():
                    print(f"{hops} salto(s)", summarize(name, values, equal if name == "reach" else None))


if __name__ == "__main__":
    main()
