"""Os estados de paridade medidos contra um gabarito escrito à mão (``datasets/parity-corpus/states.json``).

O gabarito usa os dois pares sintéticos do casamento (``manifest.json``, que não muda) e diz, para cada capacidade do legado, o estado, a
validação e a classe de evidência esperados em dois cenários: sem declaração nenhuma, e com declarações e fatos. Foi escrito antes de existir
classificador (documento 9, entrega 5.8), junto com a tabela de decisão.

A medição percorre o caminho de verdade: indexa os dois lados, pede o casamento pelo fluxo dele e pede os estados pelo fluxo
(``ai.parity.state.start.v1``), com as declarações e os fatos do cenário no pedido. Saem contagens e diferenças, nunca nota.

Uso: ``python intelligence/evaluations/parity_states.py [--json]`` para o gabarito; ``--pair <legado> <moderno> [--scenario <arquivo>] [--truth <arquivo>] [--list]``
para um par de verdade (dois repositórios git, lidos e nunca alterados; os índices vão para uma pasta temporária). ``--scenario`` aponta um JSON
com ``declarations`` (e, se houver, os fatos) no formato do gabarito, e ``--truth`` a lista de pares verdadeiros conferidos à mão: os dois ficam
fora do repositório, e uma declaração vinda de arquivo é uma simulação, não uma decisão gravada pela pessoa.
"""

from __future__ import annotations

import json
import sys
import tempfile
import time
from collections.abc import Iterator
from contextlib import contextmanager
from pathlib import Path
from typing import Any

if __package__ in (None, ""):
    sys.path.insert(0, str(Path(__file__).resolve().parents[1]))

from contracts.parity import ROLES  # noqa: E402
from evaluations.closures import git_sources  # noqa: E402
from evaluations.parity_matching import key_of  # noqa: E402
from evaluations.relations import corpus_sources  # noqa: E402
from knowledge import index as rag  # noqa: E402
from knowledge.parity import states  # noqa: E402
from workflows.parity.match import run_parity_match  # noqa: E402
from workflows.parity.state import run_parity_state  # noqa: E402

_CORPUS = Path(__file__).resolve().parent / "datasets" / "parity-corpus"
_LEGACY, _MODERN = "p-1e9ac0000001", "p-30de50000002"
_PAIR = "pair-9a51c0000003"
_EVERYTHING = 500
_FACTS = ("observations", "dependencies", "rules")
_PRESENT = (states.IMPLEMENTED, states.PARTIAL)


@contextmanager
def matched(legacy: list[dict], modern: list[dict]) -> Iterator[tuple[dict, dict]]:
    """Indexa os dois lados e calcula o casamento: entrega a base do pedido dos estados e a resposta do casamento, enquanto a pasta existe."""
    with tempfile.TemporaryDirectory(ignore_cleanup_errors=True) as tmp:
        rag.sync(tmp, _LEGACY, legacy)
        rag.sync(tmp, _MODERN, modern)
        base = {"pairId": _PAIR, "knowledgeRoot": tmp, "limit": _EVERYTHING, "sides": {"legacy": {"projectId": _LEGACY}, "modern": {"projectId": _MODERN}}}
        ack = list(run_parity_match({**base, "schema": "ai.parity.match.start.v1", "parityId": "pty-000000000001", "action": "run"}))[-1]
        yield base, ack


def answer_for(base: dict, match: dict, scenario: dict) -> dict[str, Any]:
    """Os estados de um cenário pelo fluxo, com o tempo do pedido e o tamanho da resposta. As chaves do cenário viram os ids que o casamento deu."""
    ids = {role: _ids(match, role) for role in ROLES}
    payload = {
        **base, "schema": "ai.parity.state.start.v1", "parityId": "pty-000000000002", "action": "read",
        "declarations": [
            {"id": f"pdc-{at:012x}", "verdict": item["verdict"], "legacy": _id(ids, "legacy", item["legacy"]), "modern": None if item["modern"] is None else _id(ids, "modern", item["modern"])}
            for at, item in enumerate(scenario.get("declarations", []))
        ],
        **{name: [_fact(ids, item) for item in scenario[name]] for name in _FACTS if name in scenario},
    }
    start = time.perf_counter()
    ack = list(run_parity_state(payload))[-1]
    return {"ack": ack, "seconds": time.perf_counter() - start, "bytes": len(json.dumps(ack, ensure_ascii=False, separators=(",", ":")).encode())}


def run_corpus(corpus: Path = _CORPUS) -> dict[str, Any]:
    sides = {pair["name"]: pair for pair in json.loads((corpus / "manifest.json").read_text(encoding="utf-8"))["pairs"]}
    pairs = {}
    for expected in json.loads((corpus / "states.json").read_text(encoding="utf-8"))["pairs"]:
        pair = sides[expected["name"]]
        truth = {(item["legacy"], item["modern"]) for item in pair["truth"]}
        with matched(corpus_sources(corpus / pair["legacy"]), corpus_sources(corpus / pair["modern"])) as (base, match):
            pairs[expected["name"]] = {scenario["name"]: _scenario(answer_for(base, match, scenario), scenario, truth) for scenario in expected["scenarios"]}
    return {"pairs": pairs}


def run_pair(legacy: Path, modern: Path, scenario: dict | None = None, truth: list[dict] | None = None) -> dict[str, Any]:
    """Um par de verdade: a distribuição por estado, por classe de evidência e por menor classe. Sem ``scenario``, nenhuma declaração entra."""
    with matched(git_sources(legacy), git_sources(modern)) as (base, match):
        found = answer_for(base, match, scenario or {})
    ack = found["ack"]
    result: dict[str, Any] = {"status": ack["status"], "seconds": found["seconds"], "bytes": found["bytes"], "matching": ack.get("matching")}
    if ack.get("summary") is None:
        return {**result, "limitations": [item["code"] for item in ack.get("limitations", [])]}
    result.update(
        summary=ack["summary"],
        blindSpots=sorted({spot["kind"] for spot in ack["blindSpots"]}),
        limitations=[item["code"] for item in ack["limitations"]],
        items=[_line(item) for item in ack["items"]],
    )
    if truth is not None:
        result["presentWithoutTruePair"] = _without_true_pair(ack, {(item["legacy"], item["modern"]) for item in truth})
    return result


def _ids(match: dict, role: str) -> dict[str, str]:
    refs = [*(item[role] for item in match["correspondences"]), *(item["capability"] for item in match["unmatched"][role])]
    return {key_of(ref): ref["id"] for ref in refs}


def _id(ids: dict[str, dict[str, str]], role: str, key: str) -> str:
    # Uma chave que o lado não tem vira um id que nenhuma capacidade tem: é o caso da declaração cujo assunto sumiu.
    return ids[role].get(key, f"capability:ausente:{key}")


def _fact(ids: dict[str, dict[str, str]], item: dict) -> dict:
    renamed = {"legacy": "legacy", "capability": "legacy", "modern": "modern"}
    return {name: _id(ids, renamed[name], value) if name in renamed else value for name, value in item.items()}


def _scenario(found: dict, scenario: dict, truth: set[tuple[str, str]]) -> dict[str, Any]:
    """O que saiu diferente do gabarito num cenário: vazio em tudo quer dizer que o classificador deu exatamente o esperado."""
    ack = found["ack"]
    got = {key_of(item["capability"]): [item["state"], item["validation"], item["sustainedBy"]] for item in ack["items"]}
    expected = scenario["expected"]
    orphans = [
        {"legacy": scenario["declarations"][at]["legacy"], "modern": scenario["declarations"][at]["modern"], "missing": item["missing"]}
        for at, item in enumerate(ack["declarations"]) if item["effect"] == states.ORPHANED
    ]
    numbers: dict[str, Any] = {
        "status": ack["status"],
        "capabilities": len(got),
        "wrong": sorted(f"{key}: esperado {expected.get(key)}, saiu {got.get(key)}" for key in expected.keys() | got.keys() if expected.get(key) != got.get(key)),
        "contestedWrong": sorted({key_of(item["capability"]) for item in ack["items"] if item["contested"]} ^ set(scenario["contested"])),
        "missingWrong": sorted(
            key for key in expected
            if scenario["missing"].get(key, 0) != next((len(item["missing"]["calls"]) for item in ack["items"] if key_of(item["capability"]) == key), 0)
        ),
        "declarations": ack["summary"]["declarations"],
        "declarationsExpected": scenario["declarationCounts"],
        "orphans": orphans,
        "byState": {state: [found["total"], found["validated"], found["notValidated"]] for state, found in ack["summary"]["byState"].items()},
        "byEvidence": ack["summary"]["byEvidence"],
        "byConfidence": ack["summary"]["byConfidence"],
        "blindSpots": sorted({spot["kind"] for spot in ack["blindSpots"]}),
        "limitations": [item["code"] for item in ack["limitations"]],
        "seconds": found["seconds"],
        "bytes": found["bytes"],
    }
    if "implementedWithoutTruePair" in scenario:
        numbers["presentWithoutTruePair"] = _without_true_pair(ack, truth)
    return numbers


def _without_true_pair(ack: dict, truth: set[tuple[str, str]]) -> list[str]:
    """As capacidades que saem presentes no destino sem que nenhum par que as sustenta esteja na verdade conferida à mão."""
    return sorted(
        key_of(item["capability"]) for item in ack["items"]
        if item["state"] in _PRESENT and not any(
            pair["role"] == states.SUSTAINS and (key_of(item["capability"]), key_of(pair["modern"])) in truth for pair in item["counterparts"]
        )
    )


def _line(item: dict) -> dict:
    return {
        "capability": key_of(item["capability"]), "state": item["state"], "validation": item["validation"], "reason": item["reason"],
        "confidence": item["confidence"], "sustainedBy": item["sustainedBy"], "contested": item["contested"], "missing": len(item["missing"]["calls"]),
        "counterparts": [f"{pair['role']} {pair['kind']} {key_of(pair['modern'])}" for pair in item["counterparts"]],
    }


def _clean(numbers: dict) -> bool:
    return not (numbers["wrong"] or numbers["contestedWrong"] or numbers["missingWrong"]) and numbers["declarations"] == numbers["declarationsExpected"]


def _print(report: dict) -> None:
    for name, scenarios in report["pairs"].items():
        for scenario, numbers in scenarios.items():
            print(f"{name} / {scenario}: {numbers['capabilities']} capacidades | {'igual ao gabarito' if _clean(numbers) else 'DIFERENTE do gabarito'}")
            print(f"  por estado [total, validado, não validado] {numbers['byState']}")
            print(f"  por evidência {numbers['byEvidence']} | por menor classe {numbers['byConfidence']}")
            print(f"  declarações {numbers['declarations']} | órfãs {numbers['orphans']}")
            print(f"  estado errado {numbers['wrong']} | contestado errado {numbers['contestedWrong']} | falta errada {numbers['missingWrong']}")
            print(f"  tempo {numbers['seconds']:.3f} s | resposta {numbers['bytes']} bytes | limitações {numbers['limitations']}")


def _print_pair(result: dict, listing: bool) -> None:
    print(f"estado {result['status']} | casamento {result['matching']} | leitura dos estados {result['seconds']:.3f} s | resposta {result['bytes']} bytes")
    if "summary" not in result:
        print(f"limitações {result['limitations']}")
        return
    summary = result["summary"]
    print(f"capacidades do legado {summary['capabilities']} | só no moderno {summary['modernOnly']} | contestadas {summary['contested']} | declarações {summary['declarations']}")
    print(f"por estado {summary['byState']}")
    print(f"por evidência {summary['byEvidence']} | por menor classe {summary['byConfidence']}")
    print(f"pontos cegos {result['blindSpots']} | limitações {result['limitations']}")
    if "presentWithoutTruePair" in result:
        print(f"presentes sem par verdadeiro no rótulo: {len(result['presentWithoutTruePair'])}")
    if listing:
        for item in result["items"]:
            print(f"  {item}")


def _file(flag: str) -> Any:
    return json.loads(Path(sys.argv[sys.argv.index(flag) + 1]).read_text(encoding="utf-8")) if flag in sys.argv else None


if __name__ == "__main__":
    if "--pair" in sys.argv:
        at = sys.argv.index("--pair")
        measured = run_pair(Path(sys.argv[at + 1]), Path(sys.argv[at + 2]), _file("--scenario"), _file("--truth"))
        print(json.dumps(measured, ensure_ascii=False, indent=2)) if "--json" in sys.argv else _print_pair(measured, "--list" in sys.argv)
    else:
        result = run_corpus()
        print(json.dumps(result, ensure_ascii=False, indent=2)) if "--json" in sys.argv else _print(result)
