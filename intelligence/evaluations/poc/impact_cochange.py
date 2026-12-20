import json
import random
import subprocess
import sys
import tempfile
from collections import defaultdict
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parents[2]))
from evaluations.project_recall import project_sources  # noqa: E402
from knowledge import graph as kg  # noqa: E402
from knowledge import index as rag  # noqa: E402

root = Path(sys.argv[1])
oracle = json.loads(Path(sys.argv[2]).read_text(encoding="utf-8"))
ext = sys.argv[3]
files = set(oracle["files"])

# commits como proxy de PR (o repositorio nao tem PRs)
log = subprocess.run(["git", "-C", str(root), "log", "--no-merges", "--name-only", "--pretty=format:@@%H"], capture_output=True, text=True, encoding="utf-8").stdout
commits = []
for block in log.split("@@")[1:]:
    lines = block.strip().split("\n")
    changed = [p for p in lines[1:] if p.endswith(ext) and p in files]
    if 2 <= len(changed) <= 30:
        commits.append(changed)

oracle_graph = defaultdict(set)
for a, targets in oracle["edges"].items():
    for b in targets:
        if a in files and b in files:
            oracle_graph[a].add(b)
            oracle_graph[b].add(a)

sources = project_sources(root, rev="HEAD", max_files=100000)
for s in sources:
    s["text"] = s["text"].lstrip("\ufeff")
ext_graph = defaultdict(set)
with tempfile.TemporaryDirectory() as index_root:
    rag.sync(index_root, "p-0123456789ab", sources)
    paths = sorted(files)
    for start in range(0, len(paths), 200):
        for a, targets in kg.related(index_root, "p-0123456789ab", paths[start:start + 200]).items():
            for b in targets:
                if b in files:
                    ext_graph[a].add(b)
                    ext_graph[b].add(a)


def reach(graph, seed, hops):
    seen, frontier = {seed}, {seed}
    for _ in range(hops):
        frontier = {n for f in frontier for n in graph[f]} - seen
        seen |= frontier
    return seen - {seed}


def evaluate(graph, hops):
    recalls, sizes, hits_total, size_total, pairs = [], [], 0, 0, 0
    for changed in commits:
        for seed in changed:
            others = set(changed) - {seed}
            found = reach(graph, seed, hops)
            hit = len(others & found)
            recalls.append(hit / len(others))
            sizes.append(len(found))
            hits_total += hit
            size_total += len(found)
            pairs += 1
    return {"pairs": pairs, "recallMedio": round(sum(recalls) / len(recalls), 3), "tamanhoMedio": round(sum(sizes) / len(sizes), 1),
            "acertoPorItem": round(hits_total / max(size_total, 1), 4)}


random.seed(7)
print("commits usados:", len(commits))
for name, graph in (("roslyn(oraculo)", oracle_graph), ("extrator atual", ext_graph)):
    for hops in (1, 2, 3):
        print(name, f"{hops} salto(s)", evaluate(graph, hops))
