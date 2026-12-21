"""A régua da camada de qualidade (entrega 4.8): o que os sinais ``untested``, ``size`` e ``complexity`` valem, medido, e o que eles custam.

**Sem teste.** O sinal é a ausência da relação ``tests``, então o que erra é a relação: um arquivo testado que o extrator não liga aparece como "sem teste". O gabarito
de ``relations`` já diz, por arquivo, quais testes o testam (direção ``tests``): ``tests_direction`` agrega acerto, sobra e falta, e o complemento do recall é a taxa de
falso "sem teste". O gabarito não diz quais arquivos **não** têm teste, então a precisão do "sem teste" não sai dele: ela vem da amostra conferida à mão (documento 6, seção 7.5).

**Tamanho e complexidade.** ``census`` conta quantos arquivos disparam cada sinal, por linguagem, e ``lift`` compara o churn de quem dispara com o de quem não dispara
(razão entre as duas proporções): é o único "ganho" que o índice permite medir sem inventar um gabarito de defeito, e diz se o sinal aponta para onde o código muda.
Os dois leem o índice que ``build_index`` monta de um repositório (arquivos mais os commits do ``git log``), pela mesma fatia e a mesma ``evidence_of`` da operação.

Uso: ``python -m evaluations.quality [--tests | --census] [raiz do repositório]``.
"""

from __future__ import annotations

import hashlib
import json
import subprocess
import sys
import tempfile
from collections import Counter
from pathlib import Path
from typing import Any

if __package__ in (None, ""):
    sys.path.insert(0, str(Path(__file__).resolve().parents[1]))

from evaluations import relations  # noqa: E402
from evaluations.project_recall import project_sources  # noqa: E402
from knowledge import index as rag  # noqa: E402
from knowledge.analysis import attention, quality, survey  # noqa: E402
from knowledge.analysis import slice as graph_slice  # noqa: E402
from knowledge.chunking import language_of  # noqa: E402

PROJECT = "p-a1b2c3d4e5f6"
# Os commits que o índice recebe: o bastante para a janela de 90 dias do churn terminar no commit mais novo, sem ler o histórico inteiro.
MAX_COMMITS = 1500
MAX_TOUCHES = 200


def tests_direction(report: dict[str, Any]) -> dict[str, Any]:
    """O acerto da relação ``tests`` num relatório de ``relations``: assuntos, esperados, achados certos, sobras, recall e a taxa de falso "sem teste"."""
    cases = [case for case in report["cases"] if case["direction"] == "tests"]
    expected = sum(case["expected"] for case in cases)
    hit = sum(case["hit"] for case in cases)
    found = sum(case["found"] for case in cases)
    extra = sum(case["extra"] for case in cases)
    recall = hit / expected if expected else None
    return {
        "subjects": len(cases), "expected": expected, "hit": hit, "found": found, "extra": extra,
        "recall": None if recall is None else round(recall, 4),
        "falseUntested": None if recall is None else round(1 - recall, 4),
        "precision": round(hit / found, 4) if found else None,
        "missed": sorted(path for case in cases for path in case["missing"]),
    }


def build_index(root: Path, index_root: str, project: str = PROJECT) -> None:
    """Os arquivos do repositório e os commits do ``git log`` num índice, como o motor faria."""
    rag.sync(index_root, project, project_sources(root))
    rag.sync(index_root, project, _commit_documents(root), scope="activity")


def _commit_documents(root: Path) -> list[dict]:
    log = subprocess.run(
        ["git", "-C", str(root), "log", "--no-merges", "-n", str(MAX_COMMITS), "--name-only", "--date=short", "--pretty=format:@@%h|%ad"],
        capture_output=True, text=True, encoding="utf-8", check=True,
    ).stdout
    commits: list[dict] = []
    for line in log.splitlines():
        if line.startswith("@@"):
            sha, day = line[2:].split("|")
            commits.append({"sha": sha, "day": day, "files": []})
        elif line.strip() and commits:
            commits[-1]["files"].append(line.strip())
    documents = []
    for commit in commits:
        text = f"# Commit {commit['sha']}\nData: {commit['day']}\n"
        documents.append({
            "path": f"@activity/{commit['sha']}.md", "hash": hashlib.sha256(text.encode()).hexdigest(), "text": text, "touches": commit["files"][:MAX_TOUCHES],
        })
    return documents


def census(index_root: str, project: str = PROJECT) -> dict[str, Any]:
    """Quantos arquivos de código (sem os de teste) disparam cada sinal, por linguagem, e o churn de quem dispara contra o de quem não dispara."""
    with graph_slice.open_slice(index_root, project) as found:
        if found is None:
            raise LookupError("índice não encontrado")
        evidence = survey.evidence_of(found)
    ranked = attention.assess(evidence)
    measured = {path for path in evidence.quality if not evidence.quality[path].generated}
    code = [item for item in ranked if item.file in measured]
    out: dict[str, Any] = {
        "files": len(ranked), "measured": len(code), "bands": dict(Counter(item.band for item in ranked)),
        "signals": {}, "history": {"commits": evidence.history.commits, "until": evidence.history.until},
    }
    for name in (quality.SIZE, quality.COMPLEXITY, attention.UNTESTED):
        firing = [item for item in ranked if any(signal.name == name for signal in item.signals)]
        out["signals"][name] = {
            "fires": len(firing), "share": round(len(firing) / len(ranked), 4) if ranked else None,
            "byLanguage": dict(Counter(language_of(item.file) for item in firing)),
            "lift": _lift(code if name != attention.UNTESTED else ranked, name, evidence),
        }
    return out


def _lift(items: list[attention.Attention], name: str, evidence: attention.Evidence) -> dict[str, Any]:
    """A proporção de arquivos que mudaram na janela (e que tiveram churn alto) entre os que disparam e entre os que não, e a razão entre as duas."""
    flagged = [item.file for item in items if any(signal.name == name for signal in item.signals)]
    others = [item.file for item in items if all(signal.name != name for signal in item.signals)]
    churn = evidence.history.churn

    def share(paths: list[str], threshold: int) -> float | None:
        return round(sum(1 for path in paths if churn.get(path, 0) >= threshold) / len(paths), 4) if paths else None

    rows: dict[str, Any] = {"flagged": len(flagged), "others": len(others)}
    for label, threshold in (("changed", 1), ("churn", attention.CHURN_MIN_COMMITS)):
        inside, outside = share(flagged, threshold), share(others, threshold)
        rows[label] = {"flagged": inside, "others": outside, "ratio": round(inside / outside, 2) if inside is not None and outside else None}
    return rows


def main(argv: list[str]) -> int:
    args = [arg for arg in argv if not arg.startswith("--")]
    root = Path(args[0]).resolve() if args else Path(__file__).resolve().parents[2]
    if "--census" in argv:
        with tempfile.TemporaryDirectory() as index_root:
            build_index(root, index_root)
            print(json.dumps(census(index_root), ensure_ascii=False, indent=2))
        return 0
    report = {"corpus": tests_direction(relations.run_corpus()), "repository": tests_direction(relations.run(root))}
    print(json.dumps(report, ensure_ascii=False, indent=2))
    return 0


if __name__ == "__main__":
    raise SystemExit(main(sys.argv[1:]))
