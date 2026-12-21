import json
import sys
import tempfile
from collections import Counter
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parents[2]))

from evaluations.project_recall import project_sources  # noqa: E402
from knowledge import graph  # noqa: E402
from knowledge import index as rag  # noqa: E402

# ``--prefix=runtime`` mede só a pasta ``runtime/`` do repositório, com os caminhos relativos a ela (como o oráculo os escreve quando roda
# sobre a solução que mora lá).
prefix = next((arg.split("=", 1)[1].strip("/") + "/" for arg in sys.argv[1:] if arg.startswith("--prefix=")), "")
sys.argv = [arg for arg in sys.argv if not arg.startswith("--prefix=")]
root = Path(sys.argv[1])
oracle = json.loads(Path(sys.argv[2]).read_text(encoding="utf-8"))
files = set(oracle["files"])
truth = {(a, b) for a, targets in oracle["edges"].items() for b in targets if a in files and b in files}

sources = project_sources(root, rev="HEAD", max_files=100000)
if prefix:
    sources = [{**item, "path": item["path"][len(prefix):]} for item in sources if item["path"].startswith(prefix)]
if len(sys.argv) > 4 and sys.argv[4] == "nobom":
    for s in sources:
        s["text"] = s["text"].lstrip("\ufeff")
print("com BOM:", sum(1 for s in sources if s["text"].startswith("\ufeff")), "de", len(sources))
with tempfile.TemporaryDirectory() as index_root:
    rag.sync(index_root, "p-0123456789ab", sources)
    found = set()
    paths = sorted(files)
    for start in range(0, len(paths), 200):
        for path, targets in graph.related(index_root, "p-0123456789ab", paths[start:start + 200]).items():
            for target in targets:
                if target in files:
                    found.add((path, target))

hit = truth & found
print(json.dumps({
    "oracleEdges": len(truth), "extractorEdges": len(found), "both": len(hit),
    "recall": round(len(hit) / len(truth), 4), "precision": round(len(hit) / len(found), 4),
    "onlyOracle": len(truth - found), "onlyExtractor": len(found - truth),
}, indent=1))

# amostra do que o oraculo ve e o extrator nao, por tipo do alvo
missed = sorted(truth - found)
by_target = Counter(b for _, b in missed)
print("alvos mais perdidos:", by_target.most_common(8))
Path(sys.argv[3]).write_text(json.dumps({"missed": missed, "extra": sorted(found - truth)}, indent=0), encoding="utf-8")

