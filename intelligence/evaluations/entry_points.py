"""Os pontos de entrada medidos contra um gabarito escrito à mão (``datasets/entry-points-corpus/``).

O corpus é um projeto pequeno com React Router (rotas em objeto e em ``<Route>``) e ASP.NET (Minimal API e controllers), escrito para exercitar
uma construção de cada vez: grupo, constante em outro arquivo, rota de índice, redirecionamento, tela sob demanda, caminho montado em execução,
token ``[controller]``, e as armadilhas (rota em comentário, em texto, em arquivo de teste, chave ``path`` fora do roteador).

A medição percorre o caminho de verdade: indexa o corpus (``knowledge.index.sync``) e pergunta ao índice pela operação ``entryPoints``. Por família
de framework saem três números, e nenhum deles é nota:

- ``recall``: das declarações do gabarito, quantas o índice lista (com o caminho inteiro, ou do jeito que o gabarito diz que o leitor de hoje mostra);
- ``precision``: do que o índice lista, quanto está no gabarito;
- ``pathRecall``: das declarações cujo caminho o código permite saber, quantas saem com o caminho inteiro e certo.

Ponto de entrada real que o leitor de hoje não lista fica em ``gap`` (com o motivo) e entra só no ``recallWithGaps``. O teste
``tests/test_entry_points_gate.py`` trava os números e falha quando um ``gap`` passa a ser achado, para o gabarito acompanhar a melhora.

A resposta da operação para o corpus é também a fixture válida do contrato (``ai.knowledge.entrypoints.v1--react-e-aspnet.json``): o que o motor
lê no teste dele é o que o Python escreve. ``--fixture`` a imprime, para regravar quando o leitor mudar.

Uso: ``python intelligence/evaluations/entry_points.py [--json | --fixture]``.
"""

from __future__ import annotations

import json
import sys
import tempfile
from collections import Counter
from pathlib import Path
from typing import Any

if __package__ in (None, ""):
    sys.path.insert(0, str(Path(__file__).resolve().parents[1]))

from evaluations.relations import corpus_sources  # noqa: E402
from knowledge import index as rag  # noqa: E402
from knowledge import surface  # noqa: E402
from knowledge.analysis import entry_points  # noqa: E402

_CORPUS = Path(__file__).resolve().parent / "datasets" / "entry-points-corpus"
_PROJECT = "p-7c1d9e2a4b6f"
UNRESOLVED = "unresolved"
PARTIAL = "partial"


def answer_for(sources: list[dict]) -> dict[str, Any]:
    """A resposta da operação ``entryPoints`` para estas fontes, pelo caminho de verdade: indexa numa pasta temporária e pergunta ao índice."""
    with tempfile.TemporaryDirectory(ignore_cleanup_errors=True) as tmp:
        rag.sync(tmp, _PROJECT, sources)
        return entry_points.entry_points(tmp, _PROJECT)


def run_corpus(corpus: Path = _CORPUS) -> dict[str, Any]:
    manifest = json.loads((corpus / "manifest.json").read_text(encoding="utf-8"))
    sources = corpus_sources(corpus)
    answer = answer_for(sources)
    report = measure(answer["entryPoints"], manifest)
    # A mesma leitura pelos dois caminhos: o índice (um arquivo por vez, resolvido na consulta) e os arquivos lidos juntos (a avaliação do sistema).
    report["sameAsJointReading"] = _comparable(answer["entryPoints"]) == _comparable([_plain(item) for item in surface.extract(sources).items])
    return report


def measure(found: list[dict], manifest: dict) -> dict[str, Any]:
    """Compara o que o índice listou com o gabarito, por família de framework. Função pura: é o que o teste da própria régua exercita."""
    family_of = {framework: family for family, frameworks in manifest["families"].items() for framework in frameworks}
    families: dict[str, dict] = {}
    for family in manifest["families"]:
        expected = [entry for entry in manifest["expected"] if family_of[entry["framework"]] == family]
        listed = [item for item in found if family_of.get(item["framework"]) == family]
        families[family] = _family(expected, listed, [gap for gap in manifest.get("gap", []) if gap["family"] == family])
    unknown = sorted({item["framework"] for item in found if item["framework"] not in family_of})
    return {"families": families, "frameworksOutsideTheManifest": unknown}


def _family(expected: list[dict], listed: list[dict], gaps: list[dict]) -> dict:
    wanted = Counter(_expected_identity(entry) for entry in expected)
    got = Counter(_found_identity(item) for item in listed)
    matched = sum((wanted & got).values())
    with_path = [entry for entry in expected if entry["path"] is not None]
    resolved = Counter(_resolved_identity(item) for item in listed if item["resolved"] and not item["partial"])
    paths_right = sum((Counter(_true_identity(entry) for entry in with_path) & resolved).values())
    gaps_found = [gap for gap in gaps if any(item["file"] == gap["file"] and (item["path"] or "").lower() == gap["path"].lower() for item in listed)]
    return {
        "expected": len(expected),
        "found": len(listed),
        "matched": matched,
        "missing": sorted(_label(identity) for identity in (wanted - got).elements()),
        "unexpected": sorted(_label(identity) for identity in (got - wanted).elements()),
        "gaps": len(gaps),
        "gapsFound": sorted(f"{gap['file']} {gap['path']}" for gap in gaps_found),
        "recall": _ratio(matched, len(expected)),
        "recallWithGaps": _ratio(matched, len(expected) + len(gaps)),
        "precision": _ratio(matched, len(listed)),
        "pathRecall": _ratio(paths_right, len(with_path)),
        "pathsKnowable": len(with_path),
        "pathsRight": paths_right,
    }


def _expected_identity(entry: dict) -> tuple:
    reads = entry.get("reads")
    if reads is None:
        shown = entry["path"].lower()
    elif reads["state"] == UNRESOLVED:
        shown = "?" + reads["expression"]
    else:
        shown = "~" + reads["path"].lower()
    return (entry["framework"], entry["kind"], entry.get("method") or "", entry["file"], shown)


def _found_identity(item: dict) -> tuple:
    if not item["resolved"]:
        shown = "?" + (item["expression"] or "")
    elif item["partial"]:
        shown = "~" + item["path"].lower()
    else:
        shown = item["path"].lower()
    return (item["framework"], item["kind"], item["method"] or "", item["file"], shown)


def _true_identity(entry: dict) -> tuple:
    return (entry["framework"], entry["kind"], entry.get("method") or "", entry["file"], entry["path"].lower())


def _resolved_identity(item: dict) -> tuple:
    return (item["framework"], item["kind"], item["method"] or "", item["file"], item["path"].lower())


def _label(identity: tuple) -> str:
    framework, kind, method, file, shown = identity
    return f"{framework} {method or kind} {shown} ({file})"


def _ratio(part: int, whole: int) -> float | None:
    return round(part / whole, 4) if whole else None


def _plain(item: surface.SurfaceItem) -> dict:
    return {
        "kind": item.kind, "framework": item.framework, "method": item.method, "path": item.path, "resolved": item.resolved,
        "expression": item.expression, "file": item.file, "line": item.line, "component": item.component, "module": item.module,
        "target": item.target, "partial": item.partial,
    }


def _comparable(items: list[dict]) -> list[tuple]:
    fields = ("file", "line", "kind", "framework", "method", "path", "resolved", "expression", "component", "module", "target", "partial")
    return sorted(tuple(str(item[name]) for name in fields) for item in items)


def _print(report: dict) -> None:
    for family, numbers in report["families"].items():
        print(
            f"{family}: esperados {numbers['expected']}, listados {numbers['found']}, recall {numbers['recall']}, precisão {numbers['precision']}, "
            f"recall com lacunas {numbers['recallWithGaps']}, caminho inteiro {numbers['pathsRight']}/{numbers['pathsKnowable']} ({numbers['pathRecall']})"
        )
        for name, title in (("missing", "faltou"), ("unexpected", "fora do gabarito"), ("gapsFound", "lacuna que passou a ser achada")):
            for line in numbers[name]:
                print(f"  {title}: {line}")
    print(f"mesma leitura pelos dois caminhos (índice e arquivos juntos): {report['sameAsJointReading']}")


if __name__ == "__main__":
    if "--fixture" in sys.argv[1:]:
        sys.stdout.buffer.write((json.dumps(answer_for(corpus_sources(_CORPUS)), ensure_ascii=False, indent=2) + "\n").encode("utf-8"))
        raise SystemExit(0)
    result = run_corpus()
    if "--json" in sys.argv[1:]:
        print(json.dumps(result, ensure_ascii=False, indent=2))
    else:
        _print(result)
