"""A régua do impacto: o que ``reach`` e o 1 salto preveem contra o que PRs e commits do Spock de fato alteraram.

Para cada caso do gabarito (``datasets/impact-cases.json``, montado por ``impact_cases``) o índice é o da **revisão anterior à mudança**: a árvore
dessa revisão, lida dos objetos do git, é indexada pelo mesmo ``knowledge.index.sync`` do produto. Um índice por revisão pesaria cerca de 200 MiB
cada, então um único índice acompanha os casos em ordem de data da base e só reextrai o que mudou entre uma base e a seguinte (um ``sync`` de
poucos arquivos custa pouco mais de 2 s, contra 15 s de um índice novo). Sete métodos por caso: o 1 salto de hoje (``graph.users``, a base do
``spock_impact``) e ``reach`` nas profundidades 1, 2 e 3, com os tetos padrão do contrato (o que o usuário recebe) e com os tetos no máximo (``Max``).

Recall e precisão por força e por linguagem saem de ``impact_score``. **O que a medida é e o que não é:** co-alteração, não dependência. Mistura
acoplamento real com hábito de commit (um PR que mexe em dois arquivos sem ligação entre eles conta como impacto perdido), por isso é um proxy
para comparar métodos entre si no mesmo gabarito, não uma verdade absoluta nem uma previsão de defeitos. Arquivos que o PR criou não entram (não
existem no índice da base), e a verdade são só arquivos de código de linguagem mapeada.

Uso (na pasta ``intelligence``): ``python -m evaluations.impact [--json] [--record] [--budget]``; ``--build [--pinned=SHA] [--prs=N] [--commits=N]``
refaz o gabarito a partir do histórico; ``--budget`` mede o orçamento de tempo (``impact_budget``).
"""

from __future__ import annotations

import hashlib
import json
import sys
import tempfile
import time
from collections.abc import Iterator
from pathlib import Path
from typing import Any

if __package__ in (None, ""):
    sys.path.insert(0, str(Path(__file__).resolve().parents[1]))

from contracts.messages import REACH_MAX_PER_DEPTH, REACH_MAX_TOTAL, ReachOptions  # noqa: E402
from evaluations import history, impact_cases, impact_score  # noqa: E402
from evaluations.impact_cases import Case  # noqa: E402
from evaluations.impact_score import UNGRADED, Outcome  # noqa: E402
from evaluations.project_recall import project_sources, revision_exists  # noqa: E402
from evaluations.relations import language_of  # noqa: E402
from knowledge import (
    graph,  # noqa: E402
    store,  # noqa: E402
)
from knowledge import index as rag  # noqa: E402
from knowledge.analysis import reach, strength  # noqa: E402
from knowledge.extract import REVISION as EXTRACTOR_REVISION  # noqa: E402

_ROOT = Path(__file__).resolve().parents[2]
_DATASET = Path(__file__).resolve().parent / "datasets" / "impact-cases.json"
PROJECT = "p-5b0c4a7e1d2f"
SUITE = "impact"
DEPTHS = (1, 2, 3)
ONE_HOP = "oneHop"
# Cada profundidade roda duas vezes: com os tetos padrão do contrato, que é o que o usuário recebe, e com os tetos no máximo que o contrato aceita
# (sufixo ``Max``), para separar o que a profundidade traz do que o teto corta.
VARIANTS = (("", {}), ("Max", {"max_per_depth": REACH_MAX_PER_DEPTH, "max_total": REACH_MAX_TOTAL}))
METHODS = (ONE_HOP, *(f"reach{depth}{suffix}" for suffix, _ in VARIANTS for depth in DEPTHS))
# Os métodos que o critério de aceite compara com o 1 salto, por variante de teto.
CANDIDATES = {suffix: tuple(f"reach{depth}{suffix}" for depth in DEPTHS if depth > 1) for suffix, _ in VARIANTS}
# Onde o impacto é medido por linguagem: as que o Spock tem em quantidade. Outras entram só no recorte ``all``.
LANGUAGES = ("csharp", "typescript", "python")
LIMITS = (
    "Co-alteração é proxy de dependência, não verdade: mistura acoplamento real com hábito de commit.",
    "Arquivos criados pela própria mudança não entram (não existem no índice da base); a verdade são arquivos de código de linguagem mapeada.",
    "recall é a média por caso (cada caso pesa igual); precision é por item, somada nos casos. Nenhuma saída é probabilidade.",
    "reach roda com os tetos padrão do contrato (100 por salto, 300 no total) e, nos métodos com sufixo Max, com os tetos no máximo do contrato "
    "(1000 e 2000); cutCases conta os casos em que o teto cortou algo na profundidade 3.",
)
_FINGERPRINTED = ("knowledge", "contracts")
_FINGERPRINT_FILES = ("evaluations/impact.py", "evaluations/impact_cases.py", "evaluations/impact_score.py", "evaluations/project_recall.py")


def dataset_path() -> Path:
    return _DATASET


def pinned_available(root: Path = _ROOT, dataset: Path = _DATASET) -> bool:
    """Se este clone tem o histórico que o gabarito usa (um clone raso de CI não tem): a revisão fixada e todas as bases."""
    document, cases = impact_cases.load(dataset)
    return (root / ".git").exists() and all(revision_exists(root, rev) for rev in {document["pinned"], *(case.base for case in cases)})


def run(root: Path = _ROOT, dataset: Path = _DATASET) -> dict[str, Any]:
    """Mede o gabarito inteiro. Leva alguns minutos na primeira vez: um índice da árvore do Spock e um ``sync`` por base."""
    document, cases = impact_cases.load(dataset)
    outcomes: dict[str, list[Outcome]] = {method: [] for method in METHODS}
    kinds: dict[str, str] = {}
    timings: dict[int, list[float]] = {depth: [] for depth in DEPTHS}
    skipped: list[str] = []
    cut_cases = {suffix: 0 for suffix, _ in VARIANTS}
    for case, index_root, indexed in _replay(root, cases):
        seeds = [path for path in case.seeds if path in indexed]
        truth = frozenset(path for path in case.truth if path in indexed) - set(seeds)
        if not seeds or not truth:
            skipped.append(case.id)
            continue
        kinds[case.id] = case.kind
        outcomes[ONE_HOP].append(Outcome(case.id, truth, _one_hop(index_root, seeds)))
        for suffix, caps in VARIANTS:
            for depth in DEPTHS:
                found, elapsed, omitted = _reach(index_root, seeds, ReachOptions(depth=depth, **caps))
                outcomes[f"reach{depth}{suffix}"].append(Outcome(case.id, truth, found))
                if not suffix:
                    timings[depth].append(elapsed)
                cut_cases[suffix] += depth == max(DEPTHS) and omitted > 0
    return _report(document, outcomes, kinds, timings, skipped, cut_cases)


def fingerprint(root: Path = _ROOT, dataset: Path = _DATASET) -> str:
    """Resume o que muda o resultado: o gabarito, o medidor e o código que ele mede. Mudou qualquer um, a medição guardada deixa de valer."""
    digest = hashlib.sha256()
    base = Path(__file__).resolve().parents[1]
    files = [base / name for name in _FINGERPRINT_FILES] + [dataset]
    for folder in _FINGERPRINTED:
        files.extend(sorted((base / folder).rglob("*.py")))
    for file in files:
        digest.update(file.relative_to(base).as_posix().encode() if file != dataset else b"dataset")
        digest.update(file.read_bytes())
    return digest.hexdigest()[:20]


def run_cached(root: Path = _ROOT, dataset: Path = _DATASET, cache_dir: Path | None = None) -> dict[str, Any]:
    """``run`` com a medição guardada por ``fingerprint`` numa pasta temporária: o gate roda na hora enquanto nada que a afeta mudou."""
    folder = cache_dir or Path(tempfile.gettempdir()) / "spock-impact-cache"
    file = folder / f"{fingerprint(root, dataset)}.json"
    if file.exists():
        return json.loads(file.read_text(encoding="utf-8"))
    found = run(root, dataset)
    folder.mkdir(parents=True, exist_ok=True)
    file.write_text(json.dumps(found, ensure_ascii=False), encoding="utf-8")
    return found


def _replay(root: Path, cases: list[Case]) -> Iterator[tuple[Case, str, set[str]]]:
    """Os casos em ordem de data da base, cada um com o índice dessa base pronto e o conjunto de arquivos que ele leu."""
    dates = {base: int(impact_cases.git(root, "show", "-s", "--format=%ct", base).strip()) for base in {case.base for case in cases}}
    with tempfile.TemporaryDirectory() as index_root:
        current = ""
        indexed: set[str] = set()
        for case in sorted(cases, key=lambda item: (dates[item.base], item.base, item.id)):
            if case.base != current:
                sources = project_sources(root, rev=case.base, max_files=100_000)
                rag.sync(index_root, PROJECT, sources)
                indexed = {item["path"] for item in sources}
                current = case.base
            yield case, index_root, indexed


def _one_hop(index_root: str, seeds: list[str]) -> dict[str, str]:
    """O que ``spock_impact`` devolve hoje: os dependentes diretos das sementes, sem classificar."""
    found = graph.users(index_root, PROJECT, seeds)
    return {item["path"]: UNGRADED for entry in found.values() for item in entry["dependents"] if item["path"] not in seeds}


def _reach(index_root: str, seeds: list[str], options: ReachOptions) -> tuple[dict[str, str], float, int]:
    started = time.perf_counter()
    answer = reach.reach(index_root, PROJECT, seeds, options)
    elapsed = time.perf_counter() - started
    return {item["file"]: item["strength"] for item in answer["affected"]}, elapsed, answer["cut"]["omitted"]


def _report(
    document: dict, outcomes: dict[str, list[Outcome]], kinds: dict[str, str], timings: dict[int, list[float]], skipped: list[str], cut_cases: dict[str, int]
) -> dict[str, Any]:
    present = sorted({language_of(path) for found in outcomes[ONE_HOP] for path in found.truth} & set(LANGUAGES))
    methods = {name: impact_score.summarize(found, language_of, present, _strengths(name)) for name, found in outcomes.items()}
    by_kind = {
        kind: {name: impact_score.summarize([item for item in found if kinds[item.case_id] == kind], language_of, [], _strengths(name))["all"]
               for name, found in outcomes.items()}
        for kind in sorted(set(kinds.values()))
    }
    return {
        "schema": "rag.impact-report.v1",
        "pinned": document["pinned"],
        # O recall do impacto vale para esta versão do extrator e deste esquema (documento 6, seção 9).
        "extractorRevision": EXTRACTOR_REVISION,
        "schemaVersion": store.SCHEMA_VERSION,
        "cases": {"measured": len(kinds), "skipped": skipped, **{kind: list(kinds.values()).count(kind) for kind in sorted(set(kinds.values()))}},
        "cutCases": {"default": cut_cases[""], "max": cut_cases["Max"]},
        "methods": methods,
        "byKind": by_kind,
        "acceptance": impact_score.acceptance(methods, CANDIDATES[""]),
        "acceptanceMax": impact_score.acceptance(methods, CANDIDATES["Max"]),
        "timingMs": {f"reach{depth}": _timing(values) for depth, values in timings.items()},
        "limits": list(LIMITS),
    }


def _strengths(method: str) -> tuple[str, ...]:
    return (UNGRADED,) if method == ONE_HOP else strength.STRENGTHS


def _timing(values: list[float]) -> dict[str, float | None]:
    ordered = sorted(values)
    if not ordered:
        return {"p50": None, "p95": None, "max": None}
    return {"p50": round(1000 * ordered[len(ordered) // 2], 1), "p95": round(1000 * ordered[min(len(ordered) - 1, int(0.95 * len(ordered)))], 1),
            "max": round(1000 * ordered[-1], 1)}


def metrics_for_history(report: dict[str, Any]) -> dict[str, Any]:
    """O resumo que vai para ``history.jsonl``: recall e precisão por método, no total e por linguagem, e o veredito do aceite."""
    flat: dict[str, Any] = {"cases": report["cases"]["measured"]}
    for method, scopes in report["methods"].items():
        for scope, found in scopes.items():
            flat[f"{method}.{scope}.recall"] = found["recall"]
            flat[f"{method}.{scope}.precision"] = found["precision"]
    for key in ("acceptance", "acceptanceMax"):
        for scope, verdict in report[key].items():
            flat[f"{key}.{scope}"] = verdict["met"]
    return flat


def _fmt(value: float | None) -> str:
    return "Sem dado" if value is None else f"{value:.3f}"


def print_report(report: dict[str, Any]) -> None:
    cases = report["cases"]
    print(f"revisão fixada {report['pinned'][:10]}, extrator {report['extractorRevision']}, esquema {report['schemaVersion']}; casos medidos {cases['measured']} (pr {cases.get('pr', 0)}, commit {cases.get('commit', 0)}); "
          f"sem o que prever: {len(cases['skipped'])}; casos cortados pelo teto na profundidade 3: {report['cutCases']['default']} "
          f"(com os tetos no máximo: {report['cutCases']['max']})")
    for scope in ("all", *LANGUAGES):
        if scope not in report["methods"][ONE_HOP]:
            continue
        head = report["methods"][ONE_HOP][scope]
        print(f"\n{scope}: {head['cases']} casos com verdade, {head['truth']} arquivos a achar")
        print(f"  {'método':<8} {'recall':>8} {'precisão':>9} {'tamanho':>8}   recall por força (strong, probable, possible)   precisão por força")
        for method, scopes in report["methods"].items():
            found = scopes[scope]
            print(f"  {method:<8} {_fmt(found['recall']):>8} {_fmt(found['precision']):>9} {_fmt(found['size']):>8}   "
                  f"{' '.join(_fmt(found['recallBy'][name]) for name in _strengths(method))}   {' '.join(_fmt(found['precisionBy'][name]) for name in _strengths(method))}")
    print("\npor tipo de caso (recall, precisão):")
    for kind, methods in report["byKind"].items():
        print(f"  {kind:<7}", "; ".join(f"{name} {_fmt(found['recall'])}/{_fmt(found['precision'])}" for name, found in methods.items()))
    for label, key in (("tetos padrão", "acceptance"), ("tetos no máximo do contrato", "acceptanceMax")):
        print(f"\naceite com {label} (ganho de recall de pelo menos {impact_score.MIN_RECALL_GAIN}, precisão de pelo menos {impact_score.MIN_PRECISION_RATIO} da do 1 salto):")
        for scope, verdict in report[key].items():
            mark = {True: "atendido", False: "não atendido", None: "Sem dado"}[verdict["met"]]
            detail = "" if verdict["met"] is None else f" ({verdict['method']}: recall {verdict['recallGain']:+.3f}, precisão {verdict['precisionRatio']:.2f} da do 1 salto)"
            print(f"  {scope:<11} {mark}{detail}")
    print("\ntempo de reach por caso (ms):", json.dumps(report["timingMs"]))
    print("limites:", *report["limits"], sep="\n  ")


def _flag(args: list[str], name: str) -> str | None:
    return next((arg.split("=", 1)[1] for arg in args if arg.startswith(f"--{name}=")), None)


def main(args: list[str]) -> None:
    if "--build" in args:
        pinned = _flag(args, "pinned") or impact_cases.git(_ROOT, "rev-parse", "HEAD").strip()
        document = impact_cases.build(_ROOT, pinned, pull_requests=int(_flag(args, "prs") or 40), commits=int(_flag(args, "commits") or 40))
        impact_cases.save(document, _DATASET)
        print(f"gabarito gravado em {_DATASET}: {len(document['cases'])} casos na revisão {pinned}")
        return
    if "--budget" in args:
        from evaluations import impact_budget

        impact_budget.print_report(impact_budget.run())
        return
    report = run()
    if "--json" in args:
        print(json.dumps(report, ensure_ascii=False, indent=2))
    else:
        print_report(report)
    if "--record" in args:
        history.record(SUITE, metrics_for_history(report))


if __name__ == "__main__":
    main(sys.argv[1:])
