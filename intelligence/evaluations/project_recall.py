"""Recuperação medida num projeto de verdade: o próprio repositório do Spock, com perguntas que alguém faria sobre ele.

O conjunto sintético (``recall.py``) prova que a busca acha o que deve num corpus pequeno; este mede o que a validação real
mostrou que falta: num projeto grande, nomes de testes em português casam com as palavras da pergunta e empurram o
arquivo de produção para fora do topo. As fontes seguem as regras do motor (``KnowledgeSources``): arquivos do git,
mesmas extensões e pastas bloqueadas, o arquivo inteiro até 400.000 caracteres e no máximo 10.000 arquivos, os ``.md`` antes.

Uso: ``python intelligence/evaluations/project_recall.py [raiz do repositório]``. Com ``--compare``, mede com e sem o glossário;
com ``--compare-relations``, sem o mapa, com o par teste e arquivo testado (o padrão) e com o reforço de vizinhos em dois pesos
(``--max-files=N`` repete um teto antigo). Com ``--heldout``, mede as perguntas de ``spock-questions-heldout.json`` (cada uma em português e em
inglês, separadas em ajuste e validação) e o quanto a mesma pergunta nos dois idiomas dá a mesma evidência no topo.
"""

from __future__ import annotations

import hashlib
import json
import subprocess
import sys
import tempfile
from pathlib import Path, PurePosixPath
from typing import Any

if __package__ in (None, ""):
    sys.path.insert(0, str(Path(__file__).resolve().parents[1]))

from knowledge import graph, retrieval  # noqa: E402
from knowledge import index as rag  # noqa: E402
from knowledge.chunking import is_test_path  # noqa: E402

_DATASET = Path(__file__).resolve().parent / "datasets" / "spock-questions.json"
_HELDOUT = Path(__file__).resolve().parent / "datasets" / "spock-questions-heldout.json"
_DATASETS_DIR = "intelligence/evaluations/datasets/"
_PROJECT = "p-5b0c4a7e1d2f"
_LIMIT = 5
_MAX_FILES = 10_000
_MAX_CHARS = rag.MAX_TEXT_CHARS
_BLOCKED_EXTENSIONS = {
    ".png", ".jpg", ".jpeg", ".gif", ".webp", ".ico", ".svg", ".exe", ".dll", ".pdb", ".so", ".dylib", ".zip", ".gz", ".tar",
    ".woff", ".woff2", ".ttf", ".pdf", ".bin", ".pem", ".key", ".p12", ".pfx", ".jks", ".keystore", ".map", ".lock", ".sqlite",
    ".db", ".icns",
}
_BLOCKED_NAMES = {".gitignore", "package-lock.json", "pnpm-lock.yaml", "yarn.lock", "packages.lock.json", "poetry.lock",
                  "Cargo.lock", "composer.lock"}
_BLOCKED_DIRS = {"node_modules", "bin", "obj", "dist", "build", "target", ".git", ".venv", "venv", "__pycache__", ".next"}


def revision_exists(root: Path, rev: str) -> bool:
    found = subprocess.run(["git", "-C", str(root), "cat-file", "-e", f"{rev}^{{commit}}"], capture_output=True, check=False)
    return found.returncode == 0


def project_sources(root: Path, max_files: int = _MAX_FILES, leave_out: tuple[str, ...] = (), rev: str | None = None) -> list[dict]:
    """As fontes do projeto. Com ``rev``, lê os objetos do git nessa revisão, sem mexer na árvore de trabalho:
    é o que torna uma medição repetível, porque o repositório muda a cada commit."""
    listed = _list_files(root, rev)
    paths = [path for path in listed if path and _allowed(path) and not path.startswith(leave_out)]
    paths.sort(key=lambda path: (_rank(path), path))
    blobs = _blobs_at(root, rev, paths) if rev else {}
    sources = []
    for path in paths:
        try:
            # utf-8-sig tira a marca de ordem de bytes, como o motor faz (LocalProjectFiles.ReadText): com ela, o primeiro ``using``
            # do arquivo deixava de ser lido e a medição subestimava o mapa em projetos .NET com arquivos do Visual Studio.
            text = blobs[path].decode("utf-8-sig") if rev else (root / path).read_text(encoding="utf-8-sig")
        except (UnicodeDecodeError, OSError, KeyError):
            continue
        if not text.strip():
            continue
        text = text[:_MAX_CHARS]
        sources.append({"path": path, "hash": hashlib.sha256(text.encode("utf-8")).hexdigest(), "text": text})
        if len(sources) == max_files:
            break
    return sources


def run(
    root: Path, dataset: Path = _DATASET, *, expand_query: bool = True, relations: bool = True,
    neighbor_boost: float | None = None, max_files: int = _MAX_FILES,
) -> dict[str, Any]:
    document = json.loads(dataset.read_text(encoding="utf-8"))
    sources = project_sources(root, max_files)
    with tempfile.TemporaryDirectory() as index_root:
        stats = rag.sync(index_root, _PROJECT, sources)
        mapped = graph.stats(index_root, _PROJECT)
        cases = []
        for case in document["cases"]:
            hits = retrieval.search(
                index_root, _PROJECT, case["query"], _LIMIT, expand_query=expand_query, relations=relations, neighbor_boost=neighbor_boost
            )
            paths = [hit["filePath"] for hit in hits]
            rank = next((position for position, path in enumerate(paths, start=1) if path in case["expect"]), 0)
            cases.append({
                "id": case["id"],
                "rank": rank,
                "tests": sum(1 for path in paths if is_test_path(path)),
                "related": sum(1 for hit in hits if hit["retriever"] == "relation"),
                "top": paths,
            })
    count = max(len(cases), 1)
    return {
        "files": len(sources),
        "chunks": stats["chunks"],
        "valid": stats["valid"],
        "expandQuery": expand_query,
        "relations": relations,
        "neighborBoost": retrieval.NEIGHBOR_BOOST if neighbor_boost is None else neighbor_boost,
        "edges": mapped["edges"],
        "recallAt5": round(sum(1 for case in cases if case["rank"]) / count, 4),
        "mrr": round(sum(1 / case["rank"] for case in cases if case["rank"]) / count, 4),
        "testShareAt5": round(sum(case["tests"] for case in cases) / (count * _LIMIT), 4),
        "cases": cases,
    }


def run_heldout(root: Path, dataset: Path = _HELDOUT, *, expand_query: bool = True) -> dict[str, Any]:
    """Cada pergunta em português e em inglês contra o mesmo índice, por conjunto (``tune`` e ``validate``).

    Além do Recall@5 e do MRR de cada idioma, diz se o primeiro arquivo é o mesmo (``top1Same``) e quantos arquivos dos 5 primeiros
    repetem (``overlapAt5``): a mesma pergunta nos dois idiomas tem de dar a mesma evidência.
    """
    document = json.loads(dataset.read_text(encoding="utf-8"))
    # Os gabaritos ficam fora do índice: a pergunta escrita num JSON do repositório casa com ela mesma e vira o primeiro resultado em
    # qualquer idioma, o que mede o gabarito e não a busca. (Os conjuntos antigos, ``spock-questions.json`` e ``ide-questions.json``,
    # continuam indexados como sempre foram, para os números documentados seguirem comparáveis.)
    sources = project_sources(root, leave_out=(_DATASETS_DIR,))
    cases = []
    with tempfile.TemporaryDirectory() as index_root:
        rag.sync(index_root, _PROJECT, sources)
        for case in document["cases"]:
            row: dict[str, Any] = {"id": case["id"], "split": case["split"]}
            for language, key in (("pt", "query"), ("en", "queryEn")):
                hits = retrieval.search(index_root, _PROJECT, case[key], _LIMIT, expand_query=expand_query)
                paths = list(dict.fromkeys(hit["filePath"] for hit in hits))
                row[language] = {"rank": next((at for at, path in enumerate(paths, start=1) if path in case["expect"]), 0), "top": paths}
            row["top1Same"] = bool(row["pt"]["top"]) and row["pt"]["top"][:1] == row["en"]["top"][:1]
            row["overlapAt5"] = len(set(row["pt"]["top"]) & set(row["en"]["top"]))
            cases.append(row)
    return {"files": len(sources), "expandQuery": expand_query, "cases": cases, "bySplit": {name: _heldout_summary([c for c in cases if c["split"] == name]) for name in ("tune", "validate")}}


def _heldout_summary(rows: list[dict[str, Any]]) -> dict[str, Any]:
    count = max(len(rows), 1)
    summary: dict[str, Any] = {"questions": len(rows)}
    for language in ("pt", "en"):
        ranks = [row[language]["rank"] for row in rows]
        summary[f"{language}RecallAt5"] = round(sum(1 for rank in ranks if rank) / count, 4)
        summary[f"{language}Mrr"] = round(sum(1 / rank for rank in ranks if rank) / count, 4)
    summary["top1Same"] = round(sum(row["top1Same"] for row in rows) / count, 4)
    summary["overlapAt5"] = round(sum(row["overlapAt5"] for row in rows) / count, 2)
    return summary


def _list_files(root: Path, rev: str | None) -> list[str]:
    if rev is None:
        return subprocess.run(["git", "-C", str(root), "ls-files"], capture_output=True, text=True, check=True).stdout.split("\n")
    raw = subprocess.run(["git", "-C", str(root), "ls-tree", "-r", "--name-only", "-z", rev], capture_output=True, check=True).stdout
    return [path.decode("utf-8") for path in raw.split(b"\0") if path]


def _blobs_at(root: Path, rev: str, paths: list[str]) -> dict[str, bytes]:
    """Conteúdo de cada caminho na revisão, numa só chamada ao ``git cat-file --batch``."""
    request = "".join(f"{rev}:{path}\n" for path in paths).encode("utf-8")
    out = subprocess.run(["git", "-C", str(root), "cat-file", "--batch"], input=request, capture_output=True, check=True).stdout
    blobs: dict[str, bytes] = {}
    cursor = 0
    for path in paths:
        end = out.index(b"\n", cursor)
        header = out[cursor:end].split(b" ")
        cursor = end + 1
        if len(header) != 3:
            continue
        size = int(header[2])
        blobs[path] = out[cursor:cursor + size]
        cursor += size + 1
    return blobs


def _allowed(path: str) -> bool:
    parts = PurePosixPath(path).parts
    name = parts[-1]
    if name in _BLOCKED_NAMES or PurePosixPath(name).suffix.lower() in _BLOCKED_EXTENSIONS:
        return False
    if name.startswith(".env") or name.endswith((".min.js", ".min.css")):
        return False
    return not any(part in _BLOCKED_DIRS for part in parts[:-1])


def _rank(path: str) -> int:
    suffix = PurePosixPath(path).suffix.lower()
    if suffix == ".md":
        return 0
    if suffix == ".cs":
        return 1
    if suffix in {".ts", ".tsx", ".js", ".jsx", ".py"}:
        return 2
    if suffix in {".json", ".yml", ".yaml"}:
        return 3
    return 4


def _print_report(label: str, report: dict[str, Any]) -> None:
    print(f"== {label} ==")
    for case in report["cases"]:
        mark = f"#{case['rank']}" if case["rank"] else "fora"
        print(f"{mark:>5}  testes no topo: {case['tests']}  {case['id']}")
    summary = {key: report[key] for key in ("files", "chunks", "edges", "valid", "expandQuery", "relations", "neighborBoost", "recallAt5", "mrr", "testShareAt5")}
    print(json.dumps(summary, ensure_ascii=False))


def _print_heldout(label: str, report: dict[str, Any]) -> None:
    print(f"== {label} ==")
    for case in report["cases"]:
        pt, en = case["pt"]["rank"], case["en"]["rank"]
        print(f"{case['split']:>8}  pt {('#' + str(pt)) if pt else 'fora':>5}  en {('#' + str(en)) if en else 'fora':>5}  mesmo 1º: {'sim' if case['top1Same'] else 'não'}  em comum: {case['overlapAt5']}  {case['id']}")
    for name, summary in report["bySplit"].items():
        print(f"{name:>8}  " + json.dumps(summary, ensure_ascii=False))


if __name__ == "__main__":
    args = [arg for arg in sys.argv[1:] if not arg.startswith("-")]
    flags = {arg for arg in sys.argv[1:] if arg.startswith("-")}
    repo = Path(args[0]) if args else Path(__file__).resolve().parents[2]
    limit = next((int(flag.split("=", 1)[1]) for flag in flags if flag.startswith("--max-files=")), _MAX_FILES)
    if "--heldout" in flags:
        _print_heldout("sem glossário", run_heldout(repo, expand_query=False))
        _print_heldout("com glossário pt↔en", run_heldout(repo))
    elif "--compare-relations" in flags:
        plain = run(repo, relations=False, max_files=limit)
        _print_report("sem o mapa", plain)
        for label, boost in (("com o par teste e arquivo testado (padrão)", None), ("reforço de vizinhos 0,1", 0.1), ("reforço de vizinhos 0,25", 0.25)):
            report = run(repo, neighbor_boost=boost, max_files=limit)
            _print_report(label, report)
            print(json.dumps({
                "deltaRecallAt5": round(report["recallAt5"] - plain["recallAt5"], 4),
                "deltaMrr": round(report["mrr"] - plain["mrr"], 4),
                "changed": [case["id"] for before, case in zip(plain["cases"], report["cases"], strict=True) if before["top"] != case["top"]],
            }, ensure_ascii=False))
    elif "--compare" in flags:
        baseline = run(repo, expand_query=False)
        expanded = run(repo, expand_query=True)
        _print_report("baseline (sem glossário)", baseline)
        _print_report("com glossário pt↔en", expanded)
        print(json.dumps({
            "deltaRecallAt5": round(expanded["recallAt5"] - baseline["recallAt5"], 4),
            "deltaMrr": round(expanded["mrr"] - baseline["mrr"], 4),
        }, ensure_ascii=False))
    else:
        report = run(repo, expand_query="--no-expand" not in flags, max_files=limit)
        _print_report("project recall", report)
