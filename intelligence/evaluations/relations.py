"""O mapa estrutural medido contra um gabarito escrito à mão sobre o próprio repositório do Spock.

Cada caso do gabarito (``datasets/spock-relations.json``) diz, para um arquivo, de quem ele depende (``uses``), quem depende
dele (``usedBy``) ou quais testes o testam (``tests``): o que tem de aparecer (``expect``) e o que não pode (``reject``,
as armadilhas: homônimo em outra pasta, nome citado só em comentário ou documentação). Nos casos ``complete`` a lista
esperada é a lista inteira, então dá para medir precisão. Os casos ``knownGap`` são relações reais que as regras de hoje
não provam; saem à parte e não entram nos totais.

Uso: ``python intelligence/evaluations/relations.py [raiz do repositório]``. Não é teste de CI porque o repositório muda a
cada commit; as regras em si têm gate em ``tests/test_structure.py``.
"""

from __future__ import annotations

import json
import sys
import tempfile
from pathlib import Path
from typing import Any

if __package__ in (None, ""):
    sys.path.insert(0, str(Path(__file__).resolve().parents[1]))

from evaluations.project_recall import project_sources  # noqa: E402
from knowledge import graph  # noqa: E402
from knowledge import index as rag  # noqa: E402

_DATASET = Path(__file__).resolve().parent / "datasets" / "spock-relations.json"
_PROJECT = "p-5b0c4a7e1d2f"


def run(root: Path, dataset: Path = _DATASET) -> dict[str, Any]:
    document = json.loads(dataset.read_text(encoding="utf-8"))
    with tempfile.TemporaryDirectory() as index_root:
        rag.sync(index_root, _PROJECT, project_sources(root))
        mapped = graph.stats(index_root, _PROJECT)
        cases = [_measure(index_root, case) for case in document["cases"]]
    scored = [case for case in cases if not case["knownGap"]]
    expected = sum(case["expected"] for case in scored)
    complete = [case for case in scored if case["complete"]]
    found = sum(case["found"] for case in complete)
    return {
        "edges": mapped["edges"],
        "cases": cases,
        "recall": round(sum(case["hit"] for case in scored) / max(expected, 1), 4),
        "precision": round(sum(case["found"] - case["extra"] for case in complete) / max(found, 1), 4),
        "rejected": sum(case["trapped"] for case in scored),
        "knownGaps": sum(1 for case in cases if case["knownGap"]),
        "knownGapsFound": sum(1 for case in cases if case["knownGap"] and case["hit"] == case["expected"]),
    }


def _measure(index_root: str, case: dict) -> dict:
    direction = case["direction"]
    if direction == "uses":
        found = set(graph.related(index_root, _PROJECT, [case["file"]]).get(case["file"], {}))
    else:
        found = set(graph.dependents(index_root, _PROJECT, case["file"], graph.TESTS if direction == "tests" else None))
    expect = set(case.get("expect", []))
    missing = sorted(expect - found)
    extra = sorted(found - expect) if case.get("complete") else []
    trapped = sorted(found & set(case.get("reject", [])))
    return {
        "id": case["id"], "direction": direction, "knownGap": bool(case.get("knownGap")), "complete": bool(case.get("complete")),
        "expected": len(expect), "hit": len(expect & found), "found": len(found), "extra": len(extra), "trapped": len(trapped),
        "missing": missing, "unexpected": extra, "rejectedFound": trapped,
    }


def _print_report(report: dict[str, Any]) -> None:
    for case in report["cases"]:
        clean = not case["missing"] and not case["unexpected"] and not case["rejectedFound"]
        mark = "lacuna" if case["knownGap"] else "ok" if clean else "falha"
        print(f"{mark:>6}  {case['direction']:<6}  {case['hit']}/{case['expected']}  {case['id']}")
        for label, paths in (("faltou", case["missing"]), ("a mais", case["unexpected"]), ("armadilha", case["rejectedFound"])):
            for path in paths:
                print(f"            {label}: {path}")
    print(json.dumps({key: report[key] for key in ("edges", "recall", "precision", "rejected", "knownGaps", "knownGapsFound")}, ensure_ascii=False))


if __name__ == "__main__":
    args = [arg for arg in sys.argv[1:] if not arg.startswith("-")]
    _print_report(run(Path(args[0]) if args else Path(__file__).resolve().parents[2]))
