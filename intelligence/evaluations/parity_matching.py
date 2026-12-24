"""O casamento determinístico da paridade medido contra um gabarito escrito à mão (``datasets/parity-corpus/``).

O corpus são três lados sintéticos de um mesmo produto: um legado em Flutter com ``auto_route`` em que cada tela importa o repositório dela, o
mesmo legado com toda tela chegando às chamadas por um registro de injeção (o que a medida no par real mostrou), e um moderno em Next.js. O
``manifest.json`` diz, para cada par, quais correspondências são verdadeiras, as armadilhas e o tipo exato que cada uma tem de receber. A verdade
e os tipos foram escritos antes de existir casador (documento 9, entrega 5.7).

A medição percorre o caminho de verdade: indexa os dois lados (``knowledge.index.sync``) e pede o casamento pelo fluxo (``ai.parity.match.start.v1``).
Saem contagens, nunca nota. Uma razão é sempre um par de inteiros ``[parte, todo]``:

- ``matchedPrecision``: das correspondências ``matched``, quantas são verdadeiras;
- ``matchedRecall``: dos pares verdadeiros, quantos saíram ``matched``;
- ``coverage``: dos pares verdadeiros, quantos saíram ``matched`` ou ``grouped`` (o contrato chegou neles, ainda que sem separar do rival);
- ``truthAsCandidate`` e ``truthMissed``: os verdadeiros que só viraram candidato e os que não apareceram.

Uso: ``python intelligence/evaluations/parity_matching.py [--json]`` para o gabarito; ``--pair <legado> <moderno> [--truth <arquivo>] [--list]``
para medir um par de verdade (dois repositórios git, lidos e nunca alterados; os índices vão para uma pasta temporária). ``--truth`` aponta um
JSON com a lista de pares verdadeiros conferidos à mão (``[{"legacy": "page /a", "modern": "page /b"}]``), que fica fora do repositório.
"""

from __future__ import annotations

import json
import sys
import tempfile
import time
from pathlib import Path
from typing import Any

if __package__ in (None, ""):
    sys.path.insert(0, str(Path(__file__).resolve().parents[1]))

from evaluations.closures import git_sources  # noqa: E402
from evaluations.relations import corpus_sources  # noqa: E402
from knowledge import index as rag  # noqa: E402
from knowledge.parity import matcher, store  # noqa: E402
from workflows.parity.match import run_parity_match  # noqa: E402

_CORPUS = Path(__file__).resolve().parent / "datasets" / "parity-corpus"
_LEGACY, _MODERN = "p-1e9ac0000001", "p-30de50000002"
_PAIR = "pair-9a51c0000003"
_EVERYTHING = 500
_UNMATCHED = {"legacy": "unmatchedLegacy", "modern": "unmatchedModern"}


def answer_for(legacy: list[dict], modern: list[dict]) -> dict[str, Any]:
    """O casamento destas fontes pelo caminho de verdade, com o tempo do pedido e o tamanho do espaço que ficou guardado."""
    with tempfile.TemporaryDirectory(ignore_cleanup_errors=True) as tmp:
        rag.sync(tmp, _LEGACY, legacy)
        rag.sync(tmp, _MODERN, modern)
        payload = {
            "schema": "ai.parity.match.start.v1", "parityId": "pty-000000000001", "pairId": _PAIR, "action": "run", "knowledgeRoot": tmp, "limit": _EVERYTHING,
            "sides": {"legacy": {"projectId": _LEGACY}, "modern": {"projectId": _MODERN}},
        }
        start = time.perf_counter()
        ack = list(run_parity_match(payload))[-1]
        seconds = time.perf_counter() - start
        start = time.perf_counter()
        read = list(run_parity_match({**payload, "action": "read"}))[-1]
        return {"ack": ack, "seconds": seconds, "readSeconds": time.perf_counter() - start, "sameWhenRead": _body(read) == _body(ack), "spaceBytes": store.space_file(tmp, _PAIR).stat().st_size}


def run_corpus(corpus: Path = _CORPUS) -> dict[str, Any]:
    manifest = json.loads((corpus / "manifest.json").read_text(encoding="utf-8"))
    pairs = {}
    for pair in manifest["pairs"]:
        answer = answer_for(corpus_sources(corpus / pair["legacy"]), corpus_sources(corpus / pair["modern"]))
        pairs[pair["name"]] = {**measure(answer["ack"], pair), "floors": pair["floors"], "seconds": answer["seconds"], "spaceBytes": answer["spaceBytes"], "sameWhenRead": answer["sameWhenRead"]}
    return {"pairs": pairs}


def run_pair(legacy: Path, modern: Path, truth: list[dict] | None = None) -> dict[str, Any]:
    """Um par de verdade: o que o casador acha, as contagens por evidência e, com ``truth``, a precisão e o recall contra o rótulo feito à mão."""
    answer = answer_for(git_sources(legacy), git_sources(modern))
    ack = answer["ack"]
    found = {"status": ack["status"], "seconds": answer["seconds"], "readSeconds": answer["readSeconds"], "spaceBytes": answer["spaceBytes"]}
    if ack["status"] in ("failed", "rejected"):
        return found
    return {
        **found,
        "capabilities": ack["capabilities"],
        "counts": ack["counts"],
        "unmatched": {role: len(ack["unmatched"][role]) + ack["cut"]["unmatched"][role] for role in _UNMATCHED},
        "blindSpots": [{"kind": spot["kind"], "where": spot["where"]} for spot in ack["blindSpots"]],
        "limitations": [item["code"] for item in ack["limitations"]],
        "correspondences": [_line(item) for item in ack["correspondences"]],
        **({"measure": measure(ack, {"truth": truth})} if truth is not None else {}),
    }


def measure(ack: dict, pair: dict) -> dict[str, Any]:
    """As contagens de um casamento contra a verdade de ``pair`` e, quando ele traz ``expected``, o que saiu diferente do tipo esperado."""
    by_kind: dict[str, list[tuple[str, str]]] = {kind: [] for kind in matcher.KINDS}
    for item in ack["correspondences"]:
        by_kind[item["kind"]].append((key_of(item["legacy"]), key_of(item["modern"])))
    truth = {(item["legacy"], item["modern"]) for item in pair["truth"]}
    matched, grouped, candidate = (set(by_kind[kind]) for kind in (matcher.MATCHED, matcher.GROUPED, matcher.CANDIDATE))
    listed = {found for kind in matcher.KINDS for found in by_kind[kind]}
    numbers: dict[str, Any] = {
        "truth": len(truth),
        "byKind": {kind: len(found) for kind, found in by_kind.items()},
        "byEvidence": ack["counts"]["byEvidence"],
        "routeOnly": ack["counts"]["routeOnly"],
        "matchedPrecision": [len(matched & truth), len(matched)],
        "matchedRecall": [len(matched & truth), len(truth)],
        "coverage": [len((matched | grouped) & truth), len(truth)],
        "groupedTrue": [len(grouped & truth), len(grouped)],
        "matchedFalse": sorted(_label(found) for found in matched - truth),
        "truthAsCandidate": sorted(_label(found) for found in (candidate & truth) - matched - grouped),
        "truthMissed": sorted(_label(found) for found in truth - listed),
        "unmatched": {role: sorted(key_of(item["capability"]) for item in ack["unmatched"][role]) for role in _UNMATCHED},
        "blindSpots": sorted({spot["kind"] for spot in ack["blindSpots"]}),
    }
    expected = pair.get("expected")
    if expected is not None:
        numbers["wrongKind"] = {
            kind: {"missing": sorted(_label(found) for found in {tuple(item) for item in expected[kind]} - set(by_kind[kind])), "unexpected": sorted(_label(found) for found in set(by_kind[kind]) - {tuple(item) for item in expected[kind]})}
            for kind in matcher.KINDS
        }
        numbers["wrongUnmatched"] = {role: sorted(set(numbers["unmatched"][role]) ^ set(expected[name])) for role, name in _UNMATCHED.items()}
        numbers["blindSpotsMissing"] = sorted(set(expected["blindSpots"]) - set(numbers["blindSpots"]))
    return numbers


def at_least(found: list[int], floor: list[int]) -> bool:
    """Se a razão ``found`` não fica abaixo de ``floor``, pela conta inteira: nenhuma divisão entra na medida."""
    return found[1] > 0 and found[0] * floor[1] >= floor[0] * found[1]


def key_of(reference: dict) -> str:
    return f"{reference['kind']} {reference['path']}"


def _label(found: tuple[str, str]) -> str:
    return f"{found[0]} <> {found[1]}"


def _body(ack: dict) -> dict:
    return {key: ack.get(key) for key in ("capabilities", "counts", "correspondences", "unmatched")}


def _line(item: dict) -> dict:
    return {
        "kind": item["kind"], "confidence": item["confidence"], "basis": item["basis"], "legacy": key_of(item["legacy"]), "modern": key_of(item["modern"]),
        "for": [f"{found['finding']}:{found['count']}" for found in item["evidence"]["for"]], "against": [f"{found['finding']}:{found['count']}" for found in item["evidence"]["against"]],
        "rivals": item["rivals"], "notCompared": item["notCompared"],
    }


def _shown(found: list[int]) -> str:
    return f"{found[0]} de {found[1]}"


def _print(report: dict) -> None:
    for name, pair in report["pairs"].items():
        print(f"{name}: verdade {pair['truth']} | por tipo {pair['byKind']} | por evidência {pair['byEvidence']}")
        print(f"  precisão das casadas {_shown(pair['matchedPrecision'])} (piso {_shown(pair['floors']['matchedPrecision'])}) | recall das casadas {_shown(pair['matchedRecall'])} (piso {_shown(pair['floors']['matchedRecall'])}) | cobertura {_shown(pair['coverage'])} (piso {_shown(pair['floors']['coverage'])})")
        print(f"  casada falsa {pair['matchedFalse']} | verdadeiro só candidato {pair['truthAsCandidate']} | verdadeiro fora {pair['truthMissed']}")
        wrong = {kind: found for kind, found in pair["wrongKind"].items() if found["missing"] or found["unexpected"]}
        print(f"  tipo diferente do esperado {wrong} | sem par diferente {pair['wrongUnmatched']} | ponto cego faltando {pair['blindSpotsMissing']}")
        print(f"  tempo {pair['seconds']:.3f} s | espaço {pair['spaceBytes']} bytes | igual ao ler de novo {pair['sameWhenRead']}")


def _print_pair(result: dict, listing: bool) -> None:
    print(f"estado {result['status']} | casamento {result['seconds']:.3f} s | leitura {result['readSeconds']:.3f} s | espaço {result['spaceBytes']} bytes")
    if "counts" not in result:
        return
    for role, side in result["capabilities"].items():
        print(f"{role}: {side}")
    print(f"por tipo {result['counts']['byKind']} | por evidência {result['counts']['byEvidence']} | só pela rota {result['counts']['routeOnly']} | sem par {result['unmatched']}")
    print(f"pontos cegos {[(spot['kind'], spot['where']) for spot in result['blindSpots']]} | limitações {result['limitations']}")
    if "measure" in result:
        found = result["measure"]
        print(f"contra o rótulo: verdade {found['truth']} | precisão das casadas {_shown(found['matchedPrecision'])} | recall das casadas {_shown(found['matchedRecall'])} | cobertura {_shown(found['coverage'])}")
        print(f"  casada falsa {found['matchedFalse']} | verdadeiro só candidato {found['truthAsCandidate']} | verdadeiro fora {found['truthMissed']}")
    if listing:
        for item in result["correspondences"]:
            print(f"  {item['kind']:11s} {item['confidence']:9s} {item['legacy']} <> {item['modern']} | base {item['basis']} | a favor {item['for']} | contra {item['against']} | rivais {item['rivals']} | não comparado {item['notCompared']}")


if __name__ == "__main__":
    if "--pair" in sys.argv:
        at = sys.argv.index("--pair")
        label = json.loads(Path(sys.argv[sys.argv.index("--truth") + 1]).read_text(encoding="utf-8")) if "--truth" in sys.argv else None
        measured = run_pair(Path(sys.argv[at + 1]), Path(sys.argv[at + 2]), label)
        print(json.dumps(measured, ensure_ascii=False, indent=2)) if "--json" in sys.argv else _print_pair(measured, "--list" in sys.argv)
    else:
        result = run_corpus()
        print(json.dumps(result, ensure_ascii=False, indent=2)) if "--json" in sys.argv else _print(result)
