"""O fecho de cada ponto de entrada medido contra o limiar da DD-PBI-14: o fecho por arquivo separa as capacidades?

O limiar foi fixado antes da medida (``docs/project-brain/intelligence-2/09_IMPLEMENTATION_ROADMAP.md``, fase 5, entrega 5.4) e está nas constantes
daqui, com o mesmo texto. Mudar uma delas é mudar a decisão, não ajustar a régua: o teste ``tests/test_capabilities_gate.py`` as trava.

- **L1, parte própria:** em pelo menos 80% dos pontos de entrada (arredondado para cima), a parte exclusiva tem pelo menos 2 arquivos e é pelo menos 25%
  do fecho fora do núcleo comum.
- **L2, núcleo comum:** o núcleo comum é no máximo 50% do fecho mediano, em arquivos.
- Fecho cortado pelo teto conta como não separado. O veredito é passou ou não passou; se uma condição falha, não separa.

A medição percorre o caminho de verdade: pergunta ao índice pela operação ``capabilities``. Três usos:

- sem argumento: o corpus pequeno (``datasets/capabilities-corpus/``) contra o gabarito escrito à mão, que é o que ``tests/test_capabilities_gate.py`` trava;
- ``--repo PASTA``: indexa os arquivos de texto do git daquela pasta numa pasta temporária e mede (tamanhos, faixas, veredito, tempo frio e repetido e o peso
  do resultado guardado no índice). É como a medida do próprio Spock foi feita, e como refazê-la num par de projetos;
- ``--fixture`` e ``--fixture-detail``: a resposta da operação para o corpus, que é a fixture válida do contrato.

Os percentuais que este módulo imprime são da medida, para uma pessoa ler; a operação não devolve nenhum.

Uso: ``python intelligence/evaluations/closures.py [--repo PASTA [--list]] [--json | --fixture | --fixture-detail]``.
"""

from __future__ import annotations

import hashlib
import json
import sqlite3
import statistics
import subprocess
import sys
import tempfile
import time
from pathlib import Path
from typing import Any

if __package__ in (None, ""):
    sys.path.insert(0, str(Path(__file__).resolve().parents[1]))

from contracts.messages import CAPABILITIES_MAX_FILES, CAPABILITIES_MAX_LIMIT, CapabilitiesOptions  # noqa: E402
from evaluations.relations import corpus_sources  # noqa: E402
from knowledge import index as rag  # noqa: E402
from knowledge import store  # noqa: E402
from knowledge.analysis import cache, capabilities  # noqa: E402

_CORPUS = Path(__file__).resolve().parent / "datasets" / "capabilities-corpus"
_PROJECT = "p-3e8a1c5d9b72"

# O limiar da DD-PBI-14, como foi escrito no roteiro antes da medida.
SEPARATED_SHARE = (4, 5)
MIN_EXCLUSIVE_FILES = 2
EXCLUSIVE_SHARE_OUTSIDE_CORE = (1, 4)
CORE_SHARE_OF_MEDIAN = (1, 2)
# Arquivo que não passa disto não é fonte de texto que o motor mandaria ao índice.
_MAX_SOURCE_BYTES = 400_000
_INDEX_FILE_NAMES = ("index.ts", "index.tsx", "index.js", "index.jsx")


def answer_for(sources: list[dict], options: CapabilitiesOptions | None = None) -> dict[str, Any]:
    """A resposta da operação ``capabilities`` para estas fontes, pelo caminho de verdade: indexa numa pasta temporária e pergunta ao índice."""
    with tempfile.TemporaryDirectory(ignore_cleanup_errors=True) as tmp:
        rag.sync(tmp, _PROJECT, sources)
        return capabilities.capabilities(tmp, _PROJECT, (), options)


def detail_for(sources: list[dict], path: str) -> dict[str, Any]:
    """O detalhe da capacidade cujo ponto de entrada tem este caminho, com todos os arquivos do fecho."""
    with tempfile.TemporaryDirectory(ignore_cleanup_errors=True) as tmp:
        rag.sync(tmp, _PROJECT, sources)
        listed = capabilities.capabilities(tmp, _PROJECT)
        wanted = next(item["entryPoint"]["id"] for item in listed["capabilities"] if item["entryPoint"]["path"] == path)
        return capabilities.capabilities(tmp, _PROJECT, (), CapabilitiesOptions(entry_point=wanted, max_files=CAPABILITIES_MAX_FILES))


def measure(answer: dict) -> dict[str, Any]:
    """
    O veredito do limiar sobre uma resposta da operação com todas as capacidades na lista. Função pura: é o que o teste da própria régua exercita.
    Projeto sem capacidade não tem veredito (``separates`` nulo): não há o que separar.
    """
    listed = answer["capabilities"]
    if answer["cut"]["omitted"] or not listed:
        return {"population": len(listed), "separates": None, "reason": "A lista não traz todas as capacidades." if listed else "Nenhuma capacidade para medir."}
    sizes = [item["closure"]["files"] for item in listed]
    separated = [item for item in listed if _own_part(item)]
    needed = _ceil(len(listed), SEPARATED_SHARE)
    core = answer["overlap"]["core"]
    median = statistics.median(sizes)
    own_part = len(separated) >= needed
    core_fits = core * CORE_SHARE_OF_MEDIAN[1] <= median * CORE_SHARE_OF_MEDIAN[0]
    exclusive = sorted(item["closure"]["exclusive"] for item in listed)
    return {
        "population": len(listed),
        "origins": answer["counts"]["origins"],
        "closure": {"min": min(sizes), "median": median, "max": max(sizes)},
        "union": {name: answer["overlap"][name] for name in ("files", "exclusive", "shared", "core")},
        "coreAt": answer["overlap"]["coreAt"],
        "exclusive": {"min": exclusive[0], "median": statistics.median(exclusive), "max": exclusive[-1], "onlyTheOrigin": sum(1 for count in exclusive if count == 1), "none": sum(1 for count in exclusive if count == 0)},
        "exclusiveShareOfClosure": _shares(item["closure"]["exclusive"] / item["closure"]["files"] for item in listed),
        "exclusiveShareOutsideCore": _shares(_outside_core_share(item) for item in listed),
        "closuresCut": answer["counts"]["closuresCut"],
        "l1": {"separated": len(separated), "needed": needed, "passes": own_part},
        "l2": {"core": core, "medianClosure": median, "coreShareOfMedian": round(core / median, 4), "passes": core_fits},
        "separates": own_part and core_fits,
    }


def _own_part(item: dict) -> bool:
    found = item["closure"]
    outside = found["files"] - found["core"]
    return (
        not found["cut"]["omitted"]
        and found["exclusive"] >= MIN_EXCLUSIVE_FILES
        and found["exclusive"] * EXCLUSIVE_SHARE_OUTSIDE_CORE[1] >= outside * EXCLUSIVE_SHARE_OUTSIDE_CORE[0]
    )


def _outside_core_share(item: dict) -> float:
    outside = item["closure"]["files"] - item["closure"]["core"]
    return item["closure"]["exclusive"] / outside if outside else 0.0


def _shares(values: Any) -> dict[str, float]:
    found = sorted(values)
    return {"min": round(found[0], 4), "median": round(statistics.median(found), 4), "max": round(found[-1], 4)}


def _ceil(count: int, share: tuple[int, int]) -> int:
    return -(-count * share[0] // share[1])


def run_corpus(corpus: Path = _CORPUS) -> dict[str, Any]:
    """O corpus contra o gabarito: por ponto de entrada, a origem, os arquivos do fecho e os testes que o tocam, cada um com a faixa; o que diferir sai em ``wrong``."""
    manifest = json.loads((corpus / "manifest.json").read_text(encoding="utf-8"))
    sources = corpus_sources(corpus)
    answer = answer_for(sources, CapabilitiesOptions(limit=CAPABILITIES_MAX_LIMIT))
    wrong: list[str] = []
    for path, expected in manifest["expected"].items():
        found = detail_for(sources, path)["capabilities"][0]
        read = {
            "origin": found["origin"]["file"],
            "files": {member["file"]: member["band"] for member in found["detail"]["members"]},
            "tests": {test["file"]: test["band"] for test in found["detail"]["tests"]},
        }
        if read != expected:
            wrong.append(path)
    listed = sorted(item["entryPoint"]["path"] for item in answer["capabilities"])
    return {"expected": len(manifest["expected"]), "listed": listed, "wrong": wrong, "matches": not wrong and listed == sorted(manifest["expected"]), "measure": measure(answer)}


def git_sources(repo: Path) -> list[dict]:
    """Os arquivos de texto que o git conhece na pasta, como fontes do índice. O motor é quem monta essa lista no produto; aqui ela só serve à medida."""
    listed = subprocess.run(["git", "-C", str(repo), "ls-files"], capture_output=True, text=True, check=True, encoding="utf-8").stdout.split("\n")
    sources: list[dict] = []
    for name in filter(None, listed):
        try:
            raw = (repo / name).read_bytes()
            text = raw.decode("utf-8")
        except (OSError, UnicodeDecodeError):
            continue
        if len(raw) <= _MAX_SOURCE_BYTES and "\x00" not in text[:4000]:
            sources.append({"path": name, "hash": hashlib.sha256(raw).hexdigest(), "text": text})
    return sources


def run_repo(repo: Path, repeats: int = 7) -> dict[str, Any]:
    """Indexa ``repo`` numa pasta temporária e mede: o veredito, o tempo da operação fria e repetida e o peso do resultado guardado."""
    sources = git_sources(repo)
    with tempfile.TemporaryDirectory(ignore_cleanup_errors=True) as tmp:
        rag.sync(tmp, _PROJECT, sources)
        everything = CapabilitiesOptions(limit=CAPABILITIES_MAX_LIMIT)
        cold: list[float] = []
        for _ in range(3):
            _forget(tmp)
            cold.append(_timed(lambda: capabilities.capabilities(tmp, _PROJECT, (), everything))[0])
        warm = [_timed(lambda: capabilities.capabilities(tmp, _PROJECT, (), everything)) for _ in range(repeats)]
        answer = warm[-1][1]
        details = [
            _timed(lambda wanted=item["entryPoint"]["id"]: capabilities.capabilities(tmp, _PROJECT, (), CapabilitiesOptions(entry_point=wanted, max_files=CAPABILITIES_MAX_FILES)))
            for item in answer["capabilities"]
        ]
        report = measure(answer)
        report["sources"] = len(sources)
        report["entryPoints"] = {name: answer["counts"][name] for name in ("entryPoints", "candidates", "skipped", "origins")}
        report["byBasis"] = answer["counts"]["byBasis"]
        report["throughIndexFile"] = _shares(_through_index(found["capabilities"][0]["detail"]["members"]) for _, found in details) if details else None
        report["seconds"] = {
            "cold": round(statistics.median(cold), 3),
            "repeated": round(statistics.median(seconds for seconds, _ in warm), 4),
            "detail": round(statistics.median(seconds for seconds, _ in details), 4) if details else None,
        }
        report["bytes"] = {"answer": len(json.dumps(answer, ensure_ascii=False).encode()), **_weight(tmp)}
        report["capabilities"] = [
            {"path": item["entryPoint"]["path"], "kind": item["entryPoint"]["kind"], "origin": item["origin"]["file"], **{name: item["closure"][name] for name in ("files", "exclusive", "shared", "core")}, "tests": item["tests"]["total"]}
            for item in answer["capabilities"]
        ]
        return report


def _through_index(members: list[dict]) -> float:
    """Dos arquivos de um fecho, a parte cujo menor caminho desde a origem passa por um arquivo de índice de pasta (o que só reexporta os vizinhos)."""
    through: dict[str, bool] = {}
    for member in members:
        before = member["via"]
        through[member["file"]] = before is not None and (before.rsplit("/", 1)[-1] in _INDEX_FILE_NAMES or through[before])
    return sum(through.values()) / len(members)


def _timed(call: Any) -> tuple[float, Any]:
    started = time.perf_counter()
    found = call()
    return time.perf_counter() - started, found


def _forget(index_root: str) -> None:
    """Apaga só o resultado guardado desta análise, para medir a operação fria sem refazer o índice."""
    conn = sqlite3.connect(store.index_file(index_root, _PROJECT))
    try:
        conn.execute("DELETE FROM analysis_results WHERE kind = ?", (capabilities.KIND,))
        conn.commit()
    finally:
        conn.close()


def _weight(index_root: str) -> dict[str, int]:
    file = store.index_file(index_root, _PROJECT)
    conn = sqlite3.connect(file)
    try:
        stored = conn.execute("SELECT COALESCE(SUM(size), 0) FROM analysis_results WHERE kind = ?", (capabilities.KIND,)).fetchone()[0]
    finally:
        conn.close()
    size = file.stat().st_size
    budget = max(cache.MIN_TOTAL_BYTES, min(cache.MAX_TOTAL_BYTES, int(cache.TOTAL_SHARE * size)))
    return {"stored": stored, "index": size, "cacheBudget": budget, "cacheCeilingPerResult": cache.MAX_PAYLOAD_BYTES}


def _print(report: dict, listing: bool) -> None:
    if report.get("separates") is None:
        print(report.get("reason", "Sem veredito."))
        return
    size, union, own = report["closure"], report["union"], report["exclusive"]
    print(f"pontos de entrada com fecho: {report['population']} ({report['origins']} origens)")
    print(f"fecho, em arquivos: mínimo {size['min']}, mediana {size['median']}, máximo {size['max']}")
    print(f"união dos fechos: {union['files']} arquivos ({union['exclusive']} exclusivos, {union['shared']} partilhados, {union['core']} do núcleo comum, que é estar em {report['coreAt']} ou mais)")
    print(f"parte exclusiva por ponto de entrada: mínimo {own['min']}, mediana {own['median']}, máximo {own['max']}; só a origem em {own['onlyTheOrigin']}, nenhum arquivo em {own['none']}")
    print(f"parte exclusiva sobre o fecho inteiro (informação): {report['exclusiveShareOfClosure']}")
    print(f"parte exclusiva sobre o fecho fora do núcleo: {report['exclusiveShareOutsideCore']}")
    print(f"L1, parte própria: {report['l1']['separated']} de {report['population']} (precisa de {report['l1']['needed']}): {'passa' if report['l1']['passes'] else 'não passa'}")
    print(f"L2, núcleo comum: {report['l2']['core']} arquivos para um fecho mediano de {report['l2']['medianClosure']} ({report['l2']['coreShareOfMedian']}): {'passa' if report['l2']['passes'] else 'não passa'}")
    print(f"o fecho por arquivo separa as capacidades: {'sim' if report['separates'] else 'não'}")
    if "seconds" in report:
        print(f"fontes: {report['sources']}; tempo: {report['seconds']}; bytes: {report['bytes']}")
        print(f"parte do fecho que chega por um arquivo de índice de pasta (informação): {report['throughIndexFile']}")
    if listing:
        for item in report.get("capabilities", ()):
            print(f"  {item['kind']} {item['path']}: {item['files']} arquivos ({item['exclusive']} exclusivos, {item['shared']} partilhados, {item['core']} do núcleo), {item['tests']} testes")


if __name__ == "__main__":
    arguments = sys.argv[1:]
    if "--fixture" in arguments or "--fixture-detail" in arguments:
        found = detail_for(corpus_sources(_CORPUS), "/relatorios") if "--fixture-detail" in arguments else answer_for(corpus_sources(_CORPUS))
        sys.stdout.buffer.write((json.dumps(found, ensure_ascii=False, indent=2) + "\n").encode("utf-8"))
        raise SystemExit(0)
    if "--repo" in arguments:
        result = run_repo(Path(arguments[arguments.index("--repo") + 1]).resolve())
    else:
        outcome = run_corpus()
        print(f"corpus: {outcome['expected']} esperadas, gabarito {'confere' if outcome['matches'] else 'difere em ' + ', '.join(outcome['wrong'] or ['lista'])}")
        result = outcome["measure"]
    if "--json" in arguments:
        print(json.dumps(result, ensure_ascii=False, indent=2))
    else:
        _print(result, "--list" in arguments)
