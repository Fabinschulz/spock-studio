import json
import sys
from collections import Counter
from pathlib import Path

graph_path, oracle_path, root = Path(sys.argv[1]), Path(sys.argv[2]), Path(sys.argv[3]).resolve()
graph = json.loads(graph_path.read_text(encoding="utf-8"))
oracle = json.loads(oracle_path.read_text(encoding="utf-8"))
files = set(oracle["files"])
truth = {(a, b) for a, t in oracle["edges"].items() for b in t if a in files and b in files}

nodes = {n["id"]: n for n in graph["nodes"]}
links = graph.get("links") or graph.get("edges")


def rel(path):
    path = (path or "").replace("\\", "/")
    try:
        return Path(path).resolve().relative_to(root).as_posix() if Path(path).is_absolute() else path
    except ValueError:
        return path


only = set(sys.argv[4].split(",")) if len(sys.argv) > 4 else None
relations = Counter()
confidence = Counter()
found = {}
for link in links:
    relations[link.get("relation")] += 1
    confidence[link.get("confidence")] += 1
    a, b = nodes.get(link["source"]), nodes.get(link["target"])
    if not a or not b:
        continue
    fa, fb = rel(a.get("source_file")), rel(b.get("source_file"))
    if only and link.get("relation") not in only:
        continue
    if fa and fb and fa != fb and fa in files and fb in files:
        found.setdefault((fa, fb), set()).add(link.get("relation"))
hit = truth & set(found)
print(json.dumps({
    "nodes": len(nodes), "links": len(links), "relations": dict(relations.most_common(8)), "confidence": dict(confidence),
    "fileEdges": len(found), "oracle": len(truth), "both": len(hit),
    "recall": round(len(hit) / max(len(truth), 1), 4), "precision": round(len(hit) / max(len(found), 1), 4),
}, indent=1, ensure_ascii=False))

