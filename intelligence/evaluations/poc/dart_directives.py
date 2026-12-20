import json
import posixpath
import re
import sys
from pathlib import Path

root = Path(sys.argv[1])
package = sys.argv[2]
oracle = json.loads(Path(sys.argv[3]).read_text(encoding="utf-8"))
files = set(oracle["files"])
truth = {(a, b) for a, t in oracle["edges"].items() for b in t if a in files and b in files}

# comentarios e strings multi-linha nao importam para diretivas, que ficam no topo; mesmo assim mascara comentarios
directive = re.compile(r"""^\s*(?:import|export|part)\s+(['"])(?P<uri>[^'"]+)\1""", re.M)
block = re.compile(r"/\*.*?\*/", re.S)
found = set()
for rel in files:
    text = (root / rel).read_text(encoding="utf-8", errors="ignore").lstrip("\ufeff")
    text = block.sub("", text)
    for match in directive.finditer(text):
        uri = match.group("uri")
        if uri.startswith("dart:"):
            continue
        if uri.startswith(f"package:{package}/"):
            target = "lib/" + uri[len(f"package:{package}/"):]
        elif ":" not in uri:
            target = posixpath.normpath(posixpath.join(posixpath.dirname(rel), uri))
        else:
            continue
        if target in files and target != rel:
            found.add((rel, target))
hit = truth & found
print(json.dumps({"oracle": len(truth), "regex": len(found), "recall": round(len(hit) / len(truth), 4), "precision": round(len(hit) / len(found), 4)}))
