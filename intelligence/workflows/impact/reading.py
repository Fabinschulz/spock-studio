"""Monta o resultado do impacto de uma mudança grande a partir do que ``reach``, ``attention`` e ``boundaries`` devolveram.

Função pura sobre dicionários em memória: não abre o índice, não chama o modelo e não inventa arquivo nem relação. Cada lista do resultado é um recorte do que
o motor devolveu, com o teto dito em ``cut`` (zero é "nada cortado"); a ordem de atenção é a do próprio ``attention``. **Nenhum campo é probabilidade**: a força
de um dependente é a faixa do ``reach`` (strong, probable, possible) e a atenção é a faixa de ``attention`` (baixa, média, alta atenção), cada uma com o texto
da regra que a produziu em ``attention.rules``. Os pontos cegos nunca saem vazios, porque as três análises já os trazem.
"""

from __future__ import annotations

from dataclasses import dataclass

from contracts.impact_flow import Change
from contracts.messages import ATTENTION_MAX_TOP, ReachOptions
from knowledge.analysis import attention as attention_rules
from knowledge.analysis import blind_spots, strength
from workflows.engineering import reach_graph
from workflows.impact.scope import Scope

# Três saltos é o padrão do impacto; o recorte de dois saltos é a soma dos dois primeiros de ``byDistance``, da mesma travessia e sem refazê-la. O teto por salto e o total são o dobro
# do padrão do motor: uma mudança grande alcança mais arquivos, e o que passar disto sai contado em ``cut.reach``.
DEPTH = 3
REACH_OPTIONS = ReachOptions(depth=DEPTH, max_per_depth=200, max_total=600)
ATTENTION_TOP = ATTENTION_MAX_TOP

MAX_SEEDS_LISTED = 100
MAX_DEPENDENTS = 100
MAX_ORDER = 60
MAX_TESTS = 60
MAX_WITHOUT_TESTS = 30
MAX_CROSSINGS = 30
MAX_CYCLES = 5
MAX_SIGNAL_VALUE = 300

CHANGED = "changed"
DEPENDENT = "dependent"
UNTESTED = attention_rules.UNTESTED

STRENGTH_RULES = {
    strength.STRONG: "Todas as relações do caminho estão explícitas no código (importação ou declaração).",
    strength.PROBABLE: "Alguma relação do caminho foi inferida pelo nome do tipo usado, sem importação explícita.",
    strength.POSSIBLE: "Há dúvida: a chave leva a mais de um arquivo, e a travessia não segue por este dependente.",
}
SCOPE_LIMITS = "scope_limits"
SCOPE_LIMITS_DETAIL = (
    "O impacto lido aqui é o estrutural que o índice liga (importação, uso e teste por convenção de nome): não prevê defeito, não mede comportamento e não "
    "vê o que o índice não liga."
)


@dataclass(frozen=True)
class Answers:
    """O que as operações do motor devolveram; ``attention`` e ``boundaries`` ficam ``None`` quando o tempo acabou antes delas."""

    reach: dict
    attention: dict | None = None
    boundaries: dict | None = None


def assemble(change: Change, scope: Scope, answers: Answers, notes: list[dict]) -> dict:
    """``notes`` são os pontos cegos do próprio fluxo (módulo desconhecido, sementes cortadas, etapa que o tempo cortou)."""
    graph = _graph(answers.reach)
    nodes = {item["file"]: item for item in graph["dependents"]["items"]}
    order = _order(answers.attention, set(scope.seeds), nodes)
    spots = [
        *answers.reach["blindSpots"],
        *((answers.attention or {}).get("blindSpots") or []),
        *((answers.boundaries or {}).get("blindSpots") or []),
        *notes,
        reach_graph.blind_spot(SCOPE_LIMITS, SCOPE_LIMITS_DETAIL, None),
    ]
    tests = _tests(answers.reach)
    without = _without_tests(answers.attention)
    crossings = _crossings(answers.boundaries, order)
    return {
        "change": {
            "files": len(change.files),
            "modules": len(change.modules),
            "seeds": len(scope.seeds),
            "fromModules": scope.from_modules,
            "unknownModules": list(scope.unknown_modules),
        },
        "graph": graph,
        "attention": {
            "order": order[:MAX_ORDER],
            "withoutTests": {"total": len(without), "files": without[:MAX_WITHOUT_TESTS]},
            "cycles": _cycles(answers.attention),
            "rules": _rules(answers.attention, order[:MAX_ORDER]),
        },
        "boundaries": {"crossings": {"total": len(crossings), "items": crossings[:MAX_CROSSINGS]}},
        "tests": {"total": len(tests), "items": tests[:MAX_TESTS]},
        "cut": _cut(answers, graph, order, tests, without, crossings, scope),
        "blindSpots": reach_graph.merge_spots(spots),
    }


def attention_paths(scope: Scope, reach_answer: dict) -> list[str]:
    """Os arquivos que a atenção olha: as sementes e os dependentes que o resultado vai mostrar (a ordem e o grafo têm de falar dos mesmos arquivos)."""
    return [*scope.seeds, *(item["file"] for item in _nearest(reach_answer)[:MAX_DEPENDENTS])]


def _nearest(answer: dict) -> list[dict]:
    return sorted(answer["affected"], key=lambda item: (item["distance"], strength.order(item["strength"]), item["kind"], item["file"]))


def _graph(answer: dict) -> dict:
    ordered = _nearest(answer)
    omitted = answer["cut"]["omitted"]
    skipped = {step["depth"]: step["omitted"] for step in answer["cut"]["byDepth"]}
    index_cut = any(spot["kind"] == blind_spots.DEPENDENTS_CUT for spot in answer["blindSpots"])
    return {
        "depth": answer["depth"],
        "graphRevision": answer["graphRevision"],
        "seeds": {"total": len(answer["seeds"]), "items": [{"file": item["file"], "state": item["state"]} for item in answer["seeds"][:MAX_SEEDS_LISTED]]},
        "byDistance": [
            {"distance": depth, "total": sum(1 for item in ordered if item["distance"] == depth) + skipped.get(depth, 0)} for depth in range(1, answer["depth"] + 1)
        ],
        "dependents": {
            "total": len(ordered) + omitted,
            "cut": index_cut or omitted > 0,
            "items": [reach_graph.graph_node(item) for item in ordered[:MAX_DEPENDENTS]],
        },
        "stale": answer["stale"],
    }


def _order(answer: dict | None, seeds: set[str], nodes: dict[str, dict]) -> list[dict]:
    """A ordem do ``attention`` (faixa mais alta primeiro), com o papel de cada arquivo. Só o que a lista do grafo mostra entra, para as duas falarem dos mesmos arquivos."""
    if answer is None:
        return []
    found = []
    for entry in answer["attention"]:
        if entry["file"] in seeds:
            role = CHANGED
        elif entry["file"] in nodes:
            role = DEPENDENT
        else:
            continue
        found.append({
            "file": entry["file"], "role": role, "module": entry["module"], "band": entry["band"],
            "signals": [{"name": signal["name"], "value": signal["value"][:MAX_SIGNAL_VALUE]} for signal in entry["signals"]],
        })
    return found


def _tests(answer: dict) -> list[dict]:
    """Os testes que a travessia alcançou, do mais perto e firme ao mais longe: são os que valem rodar antes de aceitar a mudança."""
    return sorted(
        ({"file": item["file"], "reason": item["reason"], "strength": item["strength"]} for item in answer["tests"]),
        key=lambda item: (item["reason"] != "direct", strength.order(item["strength"]), item["file"]),
    )


def _without_tests(answer: dict | None) -> list[str]:
    if answer is None:
        return []
    return [entry["file"] for entry in answer["attention"] if any(signal["name"] == UNTESTED for signal in entry["signals"])]


def _crossings(answer: dict | None, order: list[dict]) -> list[dict]:
    """As ligações entre módulos por onde a mudança passa: um módulo que depende de um módulo alterado, com a contagem por classe de confiança."""
    if answer is None:
        return []
    changed = {item["module"] for item in order if item["role"] == CHANGED}
    dependent = {item["module"] for item in order if item["role"] == DEPENDENT}
    return [
        {"dependentModule": link["source"], "changedModule": link["target"], "relations": link["total"], "byConfidence": link["byConfidence"]}
        for link in answer["links"]
        if link["target"] in changed and link["source"] in dependent and link["source"] != link["target"]
    ]


def _cycles(answer: dict | None) -> dict:
    empty = {"total": 0, "omitted": 0, "components": []}
    if answer is None:
        return {"files": empty, "modules": empty}
    return {kind: _components(answer["cycles"][kind]) for kind in ("files", "modules")}


def _components(found: dict) -> dict:
    listed = found["components"][:MAX_CYCLES]
    return {"total": found["total"], "omitted": found["total"] - len(listed), "components": listed}


def _rules(answer: dict | None, shown: list[dict]) -> dict:
    """O texto de cada regra que aparece no resultado, uma vez só: a faixa de cada arquivo e o sinal de cada um dos sinais mostrados."""
    names = {signal["name"] for item in shown for signal in item["signals"]}
    rules = (answer or {}).get("rules")
    return {
        "bands": rules["bands"] if rules else [],
        "signals": [item for item in rules["signals"] if item["name"] in names] if rules else [],
        "informative": rules["informative"]["rule"] if rules else "",
        "strengths": [{"strength": name, "rule": STRENGTH_RULES[name]} for name in strength.STRENGTHS],
    }


def _cut(answers: Answers, graph: dict, order: list[dict], tests: list[dict], without: list[str], crossings: list[dict], scope: Scope) -> dict:
    """Zero é nada cortado: ``reach`` diz o que a travessia viu e não mostrou; o resto diz o que a própria resposta deixou de listar pelos tetos dela."""
    available = answers.attention["cut"]["total"] if answers.attention else 0
    return {
        "reach": answers.reach["cut"],
        "listed": {
            "seeds": max(0, graph["seeds"]["total"] - len(graph["seeds"]["items"])),
            "dependents": max(0, graph["dependents"]["total"] - len(graph["dependents"]["items"]) - answers.reach["cut"]["omitted"]),
            "order": max(0, available - min(len(order), MAX_ORDER)),
            "tests": max(0, len(tests) - MAX_TESTS),
            "withoutTests": max(0, len(without) - MAX_WITHOUT_TESTS),
            "crossings": max(0, len(crossings) - MAX_CROSSINGS),
        },
        "seedsDropped": scope.cut,
    }


__all__ = ["Answers", "assemble", "attention_paths"]
