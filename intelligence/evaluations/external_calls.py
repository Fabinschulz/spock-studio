"""As bordas (chamadas HTTP externas) medidas contra um gabarito escrito à mão (``datasets/external-calls-corpus/``).

O corpus são três projetos pequenos (um frontend em TypeScript, um aplicativo em Dart e um serviço em C#), escritos para exercitar uma forma de cada
vez: literal, parâmetro dentro do caminho, constante do arquivo e de outro arquivo, query, URL absoluta, prefixo de execução, ternário, verbo dito
nas opções, e as armadilhas (chamada em comentário e em texto, ``get`` de mapa, URL de terceiro fora de chamada, registro de rota e de mock, arquivo
de teste e gerado, constante com o mesmo nome em dois arquivos).

A medição percorre o caminho de verdade: indexa o corpus (``knowledge.index.sync``) e lê as bordas do índice (``knowledge.analysis.external_calls``).
Por família de linguagem saem três números, e nenhum deles é nota:

- ``recall``: das chamadas do gabarito, quantas o índice lista (com o caminho inteiro, ou do jeito que o gabarito diz que o leitor de hoje mostra);
- ``precision``: do que o índice lista, quanto está no gabarito;
- ``pathRecall``: das chamadas cujo caminho o código permite saber, quantas saem com o caminho certo.

Chamada real que o leitor de hoje não lista fica em ``gap`` (com o motivo) e entra só no ``recallWithGaps``. O teste
``tests/test_external_calls_gate.py`` trava os números e falha quando um ``gap`` passa a ser achado, para o gabarito acompanhar a melhora.

Uso: ``python intelligence/evaluations/external_calls.py [--json]`` para o gabarito e ``--repo <pasta> [--list]`` para medir um projeto de verdade
(o que o leitor lista, as contagens e o peso das linhas no índice; ``--list`` imprime cada chamada, para a conferência à mão).
"""

from __future__ import annotations

import json
import posixpath
import sqlite3
import sys
import tempfile
from collections import Counter
from pathlib import Path
from typing import Any

if __package__ in (None, ""):
    sys.path.insert(0, str(Path(__file__).resolve().parents[1]))

from evaluations.closures import git_sources  # noqa: E402
from evaluations.relations import corpus_sources  # noqa: E402
from knowledge import external, external_rows, store  # noqa: E402
from knowledge import index as rag  # noqa: E402
from knowledge.analysis import external_calls  # noqa: E402

_CORPUS = Path(__file__).resolve().parent / "datasets" / "external-calls-corpus"
_PROJECT = "p-7c1d9e2a4b6f"
_EVERYTHING = 100_000
UNRESOLVED = "unresolved"
_LANGUAGES = {
    ".ts": "typescript", ".tsx": "typescript", ".mts": "typescript", ".cts": "typescript",
    ".js": "javascript", ".jsx": "javascript", ".mjs": "javascript", ".cjs": "javascript",
    ".dart": "dart", ".cs": "csharp",
}


def answer_for(sources: list[dict]) -> dict[str, Any]:
    """As bordas destas fontes pelo caminho de verdade: indexa numa pasta temporária e lê do índice, sem teto."""
    with tempfile.TemporaryDirectory(ignore_cleanup_errors=True) as tmp:
        rag.sync(tmp, _PROJECT, sources)
        return external_calls.external_calls(tmp, _PROJECT, (), _EVERYTHING)


def run_corpus(corpus: Path = _CORPUS) -> dict[str, Any]:
    manifest = json.loads((corpus / "manifest.json").read_text(encoding="utf-8"))
    sources = corpus_sources(corpus)
    answer = answer_for(sources)
    report = measure(answer["externalCalls"], manifest)
    # A mesma leitura pelos dois caminhos: o índice (um arquivo por vez, resolvido na consulta) e os arquivos lidos juntos.
    report["sameAsJointReading"] = _comparable(answer["externalCalls"]) == _comparable([_plain(item) for item in external.extract(sources)])
    return report


def run_repo(repo: Path) -> dict[str, Any]:
    """Indexa ``repo`` numa pasta temporária e devolve o que o leitor lista, as contagens e o peso das linhas ``external:`` no índice."""
    sources = git_sources(repo)
    with tempfile.TemporaryDirectory(ignore_cleanup_errors=True) as tmp:
        rag.sync(tmp, _PROJECT, sources)
        answer = external_calls.external_calls(tmp, _PROJECT, (), _EVERYTHING)
        conn = sqlite3.connect(store.index_file(tmp, _PROJECT))
        try:
            rows, weight = conn.execute(
                "SELECT COUNT(*), COALESCE(SUM(LENGTH(CAST(value AS BLOB))), 0) FROM index_meta WHERE key LIKE ?", (external_rows.PREFIX + "%",)
            ).fetchone()
        finally:
            conn.close()
    return {
        "sources": len(sources),
        "counts": answer["counts"],
        "rows": {"files": rows, "bytes": weight},
        "blindSpots": [spot["kind"] for spot in answer["blindSpots"]],
        "externalCalls": answer["externalCalls"],
    }


def measure(found: list[dict], manifest: dict) -> dict[str, Any]:
    """Compara o que o índice listou com o gabarito, por família de linguagem. Função pura: é o que o teste da própria régua exercita."""
    family_of = {language: family for family, languages in manifest["families"].items() for language in languages}
    families: dict[str, dict] = {}
    for family in manifest["families"]:
        expected = [entry for entry in manifest["expected"] if family_of[entry["language"]] == family]
        listed = [item for item in found if family_of.get(language_of(item["file"])) == family]
        families[family] = _family(expected, listed, [gap for gap in manifest.get("gap", []) if gap["family"] == family])
    unknown = sorted({language_of(item["file"]) or item["file"] for item in found if language_of(item["file"]) not in family_of})
    return {"families": families, "languagesOutsideTheManifest": unknown}


def language_of(file: str) -> str | None:
    return _LANGUAGES.get(posixpath.splitext(file)[1].lower())


def _family(expected: list[dict], listed: list[dict], gaps: list[dict]) -> dict:
    wanted = Counter(_expected_identity(entry) for entry in expected)
    got = Counter(_found_identity(item) for item in listed)
    matched = sum((wanted & got).values())
    with_path = [entry for entry in expected if entry["path"] is not None]
    resolved = Counter(_resolved_identity(item) for item in listed if item["resolved"])
    paths_right = sum((Counter(_true_identity(entry) for entry in with_path) & resolved).values())
    gaps_found = [gap for gap in gaps if any(item["file"] == gap["file"] and (item["path"] or "") == gap["path"] for item in listed)]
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
    if reads is not None and reads["state"] == UNRESOLVED:
        shown = "?" + reads["expression"]
    else:
        shown = _shown(entry.get("host"), entry["path"], bool(entry.get("partial")))
    return (entry["file"], _verb(entry.get("method"), entry.get("called")), shown)


def _found_identity(item: dict) -> tuple:
    shown = _shown(item["host"], item["path"], item["partial"]) if item["resolved"] else "?" + (item["expression"] or "")
    return (item["file"], _verb(item["method"], item["called"]), shown)


def _true_identity(entry: dict) -> tuple:
    return (entry["file"], _verb(entry.get("method"), entry.get("called")), _shown(entry.get("host"), entry["path"], bool(entry.get("partial"))))


def _resolved_identity(item: dict) -> tuple:
    return (item["file"], _verb(item["method"], item["called"]), _shown(item["host"], item["path"], item["partial"]))


def _verb(method: str | None, called: str | None) -> str:
    """O verbo, ou o nome escrito quando o lugar não diz o verbo: ``remove`` não vira DELETE no gabarito nem no leitor."""
    return method or "(" + (called or "") + ")"


def _shown(host: str | None, path: str, partial: bool) -> str:
    return ("~" if partial else "") + (host or "") + path


def _label(identity: tuple) -> str:
    file, verb, shown = identity
    return f"{verb} {shown} ({file})"


def _ratio(part: int, whole: int) -> float | None:
    return round(part / whole, 4) if whole else None


def _plain(item: external.ExternalCall) -> dict:
    return {
        "file": item.file, "line": item.line, "method": item.method, "called": item.called, "host": item.host, "path": item.path,
        "resolved": item.resolved, "partial": item.partial, "base": item.base, "parameters": item.parameters, "expression": item.expression,
        "sites": item.sites,
    }


def _comparable(items: list[dict]) -> list[tuple]:
    fields = ("file", "line", "method", "called", "host", "path", "resolved", "partial", "base", "parameters", "expression", "sites")
    return sorted(tuple(str(item[name]) for name in fields) for item in items)


def _print(report: dict) -> None:
    for family, numbers in report["families"].items():
        print(
            f"{family}: esperadas {numbers['expected']}, listadas {numbers['found']}, recall {numbers['recall']}, precisão {numbers['precision']}, "
            f"recall com lacunas {numbers['recallWithGaps']}, caminho certo {numbers['pathsRight']}/{numbers['pathsKnowable']} ({numbers['pathRecall']})"
        )
        for name, title in (("missing", "faltou"), ("unexpected", "fora do gabarito"), ("gapsFound", "lacuna que passou a ser achada")):
            for line in numbers[name]:
                print(f"  {title}: {line}")
    print(f"mesma leitura pelos dois caminhos (índice e arquivos juntos): {report['sameAsJointReading']}")


def _print_repo(result: dict, listing: bool) -> None:
    counts = result["counts"]
    print(f"fontes {result['sources']}, bordas {counts['total']} em {counts['files']} arquivo(s), sem caminho {counts['unresolved']}, parciais {counts['partial']}, "
          f"sem verbo {counts['withoutVerb']}, com servidor {counts['absolute']}")
    print(f"por verbo: {counts['byMethod']}")
    print(f"linhas no índice: {result['rows']['files']} arquivo(s), {result['rows']['bytes']} bytes")
    if listing:
        for item in result["externalCalls"]:
            shown = _shown(item["host"], item["path"], item["partial"]) if item["resolved"] else "?" + (item["expression"] or "")
            print("\t".join((item["file"], str(item["line"]), _verb(item["method"], item["called"]), shown, str(item["sites"]))))


if __name__ == "__main__":
    arguments = sys.argv[1:]
    if "--repo" in arguments:
        found = run_repo(Path(arguments[arguments.index("--repo") + 1]).resolve())
        if "--json" in arguments:
            sys.stdout.buffer.write((json.dumps(found, ensure_ascii=False, indent=2) + "\n").encode("utf-8"))
        else:
            _print_repo(found, "--list" in arguments)
        raise SystemExit(0)
    result = run_corpus()
    if "--json" in arguments:
        print(json.dumps(result, ensure_ascii=False, indent=2))
    else:
        _print(result)
