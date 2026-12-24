"""O comportamento observado medido contra um gabarito escrito à mão (``datasets/parity-corpus/observed.json``).

O gabarito foi escrito antes de existir o código que deriva o desfecho (documento 9, entrega 5.11) e tem duas metades que se encontram no fato
``observations``. A do motor (cada cenário roda nos dois lados e o desfecho é derivado das duas execuções) é conferida no teste do motor, que lê
o mesmo arquivo. Esta é a do classificador: com os ``observations`` do gabarito no pedido dos estados, sobre o par sintético indexado e casado
de verdade, cada capacidade tem de sair com o estado, a validação e a classe de evidência escritos.

``facts_of`` repete aqui, de propósito, a regra do desfecho: é a conferência de que as duas metades do arquivo dizem a mesma coisa, e não o
código que o produto usa. Saem contagens e diferenças, nunca nota.

Uso: ``python intelligence/evaluations/parity_observed.py [--json]``.
"""

from __future__ import annotations

import json
import sys
from pathlib import Path
from typing import Any

if __package__ in (None, ""):
    sys.path.insert(0, str(Path(__file__).resolve().parents[1]))

from evaluations import parity_states  # noqa: E402
from evaluations.parity_matching import key_of  # noqa: E402
from evaluations.relations import corpus_sources  # noqa: E402
from knowledge.parity import state_report, states  # noqa: E402

_CORPUS = Path(__file__).resolve().parent / "datasets" / "parity-corpus"
_GREEN, _RED = "passed", "failed"
AGREE, DIVERGE, NO_DATA = "agree", "diverge", "no_data"


def outcome_of(legacy: str, modern: str) -> tuple[str, str | None]:
    """O desfecho de um cenário pelos dois lados: só verde nos dois concorda, só verde num e vermelho no outro diverge, e o resto é "Sem dado"."""
    seen = {side: state in (_GREEN, _RED) for side, state in (("legacy", legacy), ("modern", modern))}
    if not seen["legacy"]:
        return NO_DATA, "legacy_not_observed" if seen["modern"] else "neither_observed"
    if not seen["modern"]:
        return NO_DATA, "modern_not_observed"
    if legacy != modern:
        return DIVERGE, None
    return (AGREE, None) if legacy == _GREEN else (NO_DATA, "both_failed")


def facts_of(scenarios: list[dict]) -> list[dict]:
    """Os ``observations`` que saem dos cenários: por par de capacidades, quantos concordam e quantos divergem. O par só com "Sem dado" não entra."""
    counted: dict[tuple[str, str], list[int]] = {}
    for scenario in scenarios:
        found = counted.setdefault((scenario["legacy"], scenario["modern"]), [0, 0])
        outcome, _ = outcome_of(scenario["sides"]["legacy"], scenario["sides"]["modern"])
        found[0] += outcome == AGREE
        found[1] += outcome == DIVERGE
    return [{"legacy": legacy, "modern": modern, "passed": passed, "failed": failed} for (legacy, modern), (passed, failed) in counted.items() if passed + failed]


def run_corpus(corpus: Path = _CORPUS) -> dict[str, Any]:
    expected = json.loads((corpus / "observed.json").read_text(encoding="utf-8"))
    pair = next(found for found in json.loads((corpus / "manifest.json").read_text(encoding="utf-8"))["pairs"] if found["name"] == expected["pair"])
    with parity_states.matched(corpus_sources(corpus / pair["legacy"]), corpus_sources(corpus / pair["modern"])) as (base, match):
        ack = parity_states.answer_for(base, match, {"observations": expected["observations"]})["ack"]
    got = {key_of(item["capability"]): [item["state"], item["validation"], item["sustainedBy"]] for item in ack["items"]}
    observed = {key_of(item["capability"]): [item["observed"]["passed"], item["observed"]["failed"]] for item in ack["items"]}
    wanted = expected["expected"]
    unused = next((item["message"] for item in ack["limitations"] if item["code"] == state_report.FACTS_UNUSED), None)
    return {
        "pair": expected["pair"],
        "status": ack["status"],
        "capabilities": len(got),
        "outcomesWrong": sorted(
            scenario["id"] for scenario in expected["scenarios"]
            if outcome_of(scenario["sides"]["legacy"], scenario["sides"]["modern"]) != (scenario["outcome"], scenario["reason"])
        ),
        "facts": facts_of(expected["scenarios"]),
        "factsExpected": expected["observations"],
        "wrong": sorted(f"{key}: esperado {wanted.get(key)}, saiu {got.get(key)}" for key in wanted.keys() | got.keys() if wanted.get(key) != got.get(key)),
        "observedWrong": sorted(
            f"{key}: esperado {expected['observed'].get(key, [0, 0])}, saiu {found}" for key, found in observed.items() if expected["observed"].get(key, [0, 0]) != found
        ),
        # Validada sem cenário verde nos dois lados num par que sustenta, ou com um divergente: o que a regra nunca permite.
        "validatedWithoutGreen": sorted(
            key_of(item["capability"]) for item in ack["items"]
            if item["validation"] == states.VALIDATED and not (item["observed"]["passed"] > 0 and item["observed"]["failed"] == 0)
        ),
        "byState": {state: [found["total"], found["validated"], found["notValidated"]] for state, found in ack["summary"]["byState"].items()},
        "byEvidence": ack["summary"]["byEvidence"],
        "blindSpots": sorted({spot["kind"] for spot in ack["blindSpots"]}),
        "limitations": [item["code"] for item in ack["limitations"]],
        # A contagem só existe na frase da limitação: o primeiro termo dela é o número de fatos sem uso.
        "unusedFacts": int(unused.split(" ", 1)[0]) if unused else 0,
        "unusedFactsExpected": expected["unusedFacts"],
    }


def clean(numbers: dict) -> bool:
    return (
        not (numbers["outcomesWrong"] or numbers["wrong"] or numbers["observedWrong"] or numbers["validatedWithoutGreen"])
        and numbers["facts"] == numbers["factsExpected"]
        and numbers["unusedFacts"] == numbers["unusedFactsExpected"]
    )


def _print(numbers: dict) -> None:
    print(f"{numbers['pair']}: {numbers['capabilities']} capacidades | {'igual ao gabarito' if clean(numbers) else 'DIFERENTE do gabarito'}")
    print(f"  por estado [total, validado, não validado] {numbers['byState']}")
    print(f"  por evidência {numbers['byEvidence']}")
    print(f"  desfecho errado {numbers['outcomesWrong']} | estado errado {numbers['wrong']} | cenários contados errado {numbers['observedWrong']}")
    print(f"  validada sem verde nos dois lados {numbers['validatedWithoutGreen']} | fatos sem uso {numbers['unusedFacts']} (esperado {numbers['unusedFactsExpected']})")
    print(f"  pontos cegos {numbers['blindSpots']} | limitações {numbers['limitations']}")


if __name__ == "__main__":
    result = run_corpus()
    print(json.dumps(result, ensure_ascii=False, indent=2)) if "--json" in sys.argv else _print(result)
