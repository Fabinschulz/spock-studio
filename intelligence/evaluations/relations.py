"""O mapa estrutural medido contra gabaritos escritos à mão, em duas frentes.

**Repositório do Spock numa revisão fixa** (``datasets/spock-relations.json``): cada caso diz, para um arquivo, de quem ele
depende (``uses``), quem depende dele (``usedBy``) ou quais testes o testam (``tests``): o que tem de aparecer (``expect``) e o
que não pode (``reject``, as armadilhas: homônimo em outra pasta, nome citado só em comentário ou documentação). Nos casos
``complete`` a lista esperada é a lista inteira, então dá para medir precisão. A medição lê os objetos do git na revisão do
gabarito (``revision``), não a árvore de trabalho: o repositório muda a cada commit e um gabarito medido no "agora" envelhece
(foi o que aconteceu com o primeiro, escrito em 2026-12-04).

**Corpus de fixtures** (``datasets/relations-corpus/``): um projeto pequeno por linguagem, escrito para exercitar uma
construção de cada vez (``using`` global, alias, ``partial``, barrel, ``tsconfig.paths``, import dinâmico, mesmo pacote sem
import). A verdade é a que a linguagem define para a construção, não a que o extrator enxerga. Cada relação real que o
extrator de hoje não prova fica em ``gap`` (com o motivo) e sai à parte dos totais; o que nenhuma análise estática prova
(reflexão, nome montado em texto) fica em ``blind``. O teste ``tests/test_relations_gate.py`` trava o recall e a precisão por
linguagem e falha quando um ``gap`` passa a ser achado, para o gabarito acompanhar a melhora.

Uso: ``python intelligence/evaluations/relations.py [--corpus | --live] [--rev=SHA] [--json] [raiz do repositório]``.
"""

from __future__ import annotations

import hashlib
import json
import sys
import tempfile
from pathlib import Path, PurePosixPath
from typing import Any

if __package__ in (None, ""):
    sys.path.insert(0, str(Path(__file__).resolve().parents[1]))

from evaluations.project_recall import project_sources, revision_exists  # noqa: E402
from knowledge import graph  # noqa: E402
from knowledge import index as rag  # noqa: E402

_DATASETS = Path(__file__).resolve().parent / "datasets"
_DATASET = _DATASETS / "spock-relations.json"
_CORPUS = _DATASETS / "relations-corpus"
_PROJECT = "p-5b0c4a7e1d2f"
_FIXTURE_SUFFIX = ".fixture"
_LANGUAGES = {
    ".cs": "csharp", ".ts": "typescript", ".tsx": "typescript", ".js": "javascript", ".jsx": "javascript", ".py": "python",
    ".java": "java", ".kt": "kotlin", ".dart": "dart",
}


def language_of(path: str) -> str:
    return _LANGUAGES.get(PurePosixPath(path).suffix.lower(), "other")


def run(root: Path, dataset: Path = _DATASET, *, rev: str | None = None, live: bool = False) -> dict[str, Any]:
    """Mede o gabarito do repositório. Sem ``live``, usa a revisão do próprio gabarito (ou ``rev``)."""
    document = json.loads(dataset.read_text(encoding="utf-8"))
    revision = None if live else rev or document.get("revision")
    if revision and not revision_exists(root, revision):
        raise LookupError(f"A revisão {revision} do gabarito não existe neste repositório (clone raso?)")
    sources = project_sources(root, rev=revision)
    report = _measure_all(sources, [_normalize(case) for case in document["cases"]])
    report["revision"] = revision
    return report


def run_corpus(corpus: Path = _CORPUS) -> dict[str, Any]:
    manifest = json.loads((corpus / "manifest.json").read_text(encoding="utf-8"))
    report = _measure_all(corpus_sources(corpus), [_normalize(case) for case in corpus_cases(manifest)])
    report["revision"] = None
    return report


def corpus_sources(corpus: Path = _CORPUS) -> list[dict]:
    sources = []
    for fixture in sorted((corpus / "files").rglob(f"*{_FIXTURE_SUFFIX}")):
        path = fixture.relative_to(corpus / "files").as_posix().removesuffix(_FIXTURE_SUFFIX)
        text = fixture.read_text(encoding="utf-8")
        sources.append({"path": path, "hash": hashlib.sha256(text.encode("utf-8")).hexdigest(), "text": text})
    return sources


def corpus_cases(manifest: dict) -> list[dict]:
    """Os casos do corpus: um ``uses`` por arquivo, um ``usedBy`` por alvo e um ``tests`` por sujeito, todos derivados do
    grafo de verdade que o manifesto declara, mais os casos escritos à mão (armadilhas) em ``cases``."""
    files: dict[str, dict] = manifest["files"]
    cases: list[dict] = []
    for path, entry in files.items():
        cases.append({
            "id": f"uses:{path}", "file": path, "direction": "uses", "complete": True, "expect": entry.get("uses", []),
            "gap": entry.get("gap", {}), "blind": entry.get("blind", {}), "reject": entry.get("reject", []),
            "optional": entry.get("optional", []), "wrong": entry.get("wrong", {}),
        })
    kinds = ("uses", "gap", "blind", "wrong")
    targets = sorted({target for entry in files.values() for key in kinds for target in entry.get(key, [])})
    for target in targets:
        cases.append({
            "id": f"usedBy:{target}", "file": target, "direction": "usedBy", "complete": True,
            "expect": sorted(path for path, entry in files.items() if target in entry.get("uses", [])),
            "gap": {path: entry["gap"][target] for path, entry in sorted(files.items()) if target in entry.get("gap", {})},
            "blind": {path: entry["blind"][target] for path, entry in sorted(files.items()) if target in entry.get("blind", {})},
            "wrong": {path: entry["wrong"][target] for path, entry in sorted(files.items()) if target in entry.get("wrong", {})},
            "optional": sorted(path for path, entry in files.items() if target in entry.get("optional", [])),
            "reject": [path for path, entry in sorted(files.items()) if target in entry.get("reject", [])],
        })
    subjects = sorted({subject for entry in files.values() for subject in entry.get("tests", [])})
    for subject in subjects:
        cases.append({
            "id": f"tests:{subject}", "file": subject, "direction": "tests", "complete": True,
            "expect": sorted(path for path, entry in files.items() if subject in entry.get("tests", [])),
            "wrong": manifest.get("wrongTests", {}).get(subject, {}),
        })
    cases.extend(manifest.get("cases", []))
    return cases


def _normalize(case: dict) -> dict:
    """Aceita o formato do primeiro gabarito (``knownGap`` no caso inteiro) e o novo (``gap`` por caminho)."""
    gap = dict(case.get("gap", {}))
    expect = list(case.get("expect", []))
    if case.get("knownGap"):
        gap.update({path: str(case["knownGap"]) for path in expect})
        expect = []
    return {
        "id": case["id"], "file": case["file"], "direction": case["direction"], "complete": bool(case.get("complete")),
        "expect": expect, "gap": gap, "blind": dict(case.get("blind", {})), "reject": list(case.get("reject", [])),
        "optional": list(case.get("optional", [])), "wrong": dict(case.get("wrong", {})), "language": language_of(case["file"]),
    }


def _measure_all(sources: list[dict], cases: list[dict]) -> dict[str, Any]:
    with tempfile.TemporaryDirectory() as index_root:
        rag.sync(index_root, _PROJECT, sources)
        mapped = graph.stats(index_root, _PROJECT)
        measured = [_measure(index_root, case) for case in cases]
    languages = sorted({case["language"] for case in measured})
    return {
        "edges": mapped["edges"], "files": len(sources), "cases": measured, **_totals(measured),
        "byLanguage": {language: _totals([case for case in measured if case["language"] == language]) for language in languages},
    }


def _measure(index_root: str, case: dict) -> dict:
    direction = case["direction"]
    if direction == "uses":
        found = set(graph.related(index_root, _PROJECT, [case["file"]]).get(case["file"], {}))
    else:
        found = set(graph.dependents(index_root, _PROJECT, case["file"], graph.TESTS if direction == "tests" else None))
    expect, gap, blind, optional = set(case["expect"]), set(case["gap"]), set(case["blind"]), set(case["optional"])
    wrong = set(case["wrong"])
    extra = sorted(found - (expect | gap | blind | optional)) if case["complete"] else []
    trapped = sorted(found & set(case["reject"]))
    return {
        "id": case["id"], "direction": direction, "language": case["language"], "complete": case["complete"],
        "expected": len(expect), "hit": len(expect & found), "found": len(found - optional), "extra": len(extra),
        "trapped": len(trapped), "gaps": len(gap), "gapsFound": len(gap & found), "blind": len(blind), "blindFound": len(blind & found),
        "wrong": len(wrong), "wrongFound": len(wrong & found),
        "missing": sorted(expect - found), "unexpected": sorted(set(extra) - wrong), "rejectedFound": trapped,
        "gapsFoundPaths": sorted(gap & found), "blindFoundPaths": sorted(blind & found), "wrongGonePaths": sorted(wrong - found),
    }


def _totals(cases: list[dict]) -> dict[str, Any]:
    expected = sum(case["expected"] for case in cases)
    complete = [case for case in cases if case["complete"]]
    found = sum(case["found"] for case in complete)
    return {
        "caseCount": len(cases),
        "expected": expected,
        "recall": round(sum(case["hit"] for case in cases) / max(expected, 1), 4),
        "precision": round(sum(case["found"] - case["extra"] for case in complete) / max(found, 1), 4),
        "recallWithGaps": round(
            sum(case["hit"] + case["gapsFound"] for case in cases) / max(expected + sum(case["gaps"] for case in cases), 1), 4
        ),
        "rejected": sum(case["trapped"] for case in cases),
        "knownGaps": sum(case["gaps"] for case in cases),
        "knownGapsFound": sum(case["gapsFound"] for case in cases),
        "blind": sum(case["blind"] for case in cases),
        "blindFound": sum(case["blindFound"] for case in cases),
        "knownWrong": sum(case["wrong"] for case in cases),
        "knownWrongFound": sum(case["wrongFound"] for case in cases),
    }


def _print_report(report: dict[str, Any]) -> None:
    for case in report["cases"]:
        clean = not case["missing"] and not case["unexpected"] and not case["rejectedFound"]
        mark = "ok" if clean else "falha"
        if clean and case["wrongFound"]:
            mark = "erro"
        print(f"{mark:>6}  {case['direction']:<6}  {case['hit']}/{case['expected']}  {case['id']}")
        for label, paths in (("faltou", case["missing"]), ("a mais", case["unexpected"]), ("armadilha", case["rejectedFound"]),
                             ("lacuna agora achada", case["gapsFoundPaths"]), ("invisivel agora achado", case["blindFoundPaths"]),
                             ("erro conhecido sumiu", case["wrongGonePaths"])):
            for path in paths:
                print(f"            {label}: {path}")
    keys = ("caseCount", "expected", "recall", "recallWithGaps", "precision", "rejected", "knownGaps", "knownGapsFound", "blind",
            "blindFound", "knownWrong", "knownWrongFound")
    print(json.dumps({"revision": report["revision"], "files": report["files"], "edges": report["edges"],
                      **{key: report[key] for key in keys}}, ensure_ascii=False))
    for language, totals in report["byLanguage"].items():
        print(f"  {language:<11}", json.dumps({key: totals[key] for key in keys}, ensure_ascii=False))


if __name__ == "__main__":
    flags = [arg for arg in sys.argv[1:] if arg.startswith("-")]
    args = [arg for arg in sys.argv[1:] if not arg.startswith("-")]
    chosen = next((flag.split("=", 1)[1] for flag in flags if flag.startswith("--rev=")), None)
    if "--corpus" in flags:
        result = run_corpus()
    else:
        result = run(Path(args[0]) if args else Path(__file__).resolve().parents[2], rev=chosen, live="--live" in flags)
    if "--json" in flags:
        print(json.dumps(result, ensure_ascii=False, indent=2))
    else:
        _print_report(result)
