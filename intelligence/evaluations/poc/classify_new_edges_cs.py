"""Por que cada aresta que o extrator passou a achar existe: quanto veio de cada regra, e quanto delas o Roslyn confirma.

Uso: ``python classify_new_edges_cs.py <raiz do repositório> <antes.json> <depois.json> [--prefix=runtime]``. Os dois JSON são a saída de
``compare_with_oracle.py`` (``missed`` e ``extra``) para o mesmo oráculo, antes e depois da mudança do extrator; o oráculo diz o que é certo.
"""

import json
import sys
from collections import Counter
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parents[2]))

from knowledge import structure  # noqa: E402

prefix = next((arg.split("=", 1)[1].strip("/") + "/" for arg in sys.argv[1:] if arg.startswith("--prefix=")), "")
args = [arg for arg in sys.argv[1:] if not arg.startswith("--prefix=")]
root, before, after = Path(args[0]), json.loads(Path(args[1]).read_text(encoding="utf-8")), json.loads(Path(args[2]).read_text(encoding="utf-8"))

missed_before = {tuple(pair) for pair in before["missed"]}
missed_after = {tuple(pair) for pair in after["missed"]}
extra_before = {tuple(pair) for pair in before["extra"]}
extra_after = {tuple(pair) for pair in after["extra"]}
gained = missed_before - missed_after  # estava no oráculo e não era achado; agora é
wrong_new = extra_after - extra_before  # não está no oráculo e passou a ser achado

paths = {pair[0] for pair in gained | wrong_new} | {pair[1] for pair in gained | wrong_new}
relations = {}
for path in paths:
    text = (root / prefix / path).read_text(encoding="utf-8-sig", errors="ignore")
    relations[path] = structure.extract(path, text)


def kind_of(source: str, target: str) -> str:
    offered = {key for key, _ in relations[target].provides}
    edges = {edge for _, edge in relations[source].edges}
    kinds = []
    for prefix_name, label in ((structure.QUALIFIED_PREFIX, "nome qualificado"), (structure.EXTENSION_PREFIX, "extensão")):
        if any(edge.startswith(prefix_name) and edge in offered for edge in edges):
            kinds.append(label)
    return kinds[0] if kinds else "outra (global using, alias ou nome)"


print(f"arestas que passaram a ser achadas e o Roslyn confirma: {len(gained)}")
for label, count in Counter(kind_of(*pair) for pair in sorted(gained)).most_common():
    print(f"  {label}: {count}")
print(f"arestas que passaram a ser achadas e o Roslyn não confirma: {len(wrong_new)}")
for label, count in Counter(kind_of(*pair) for pair in sorted(wrong_new)).most_common():
    print(f"  {label}: {count}")
