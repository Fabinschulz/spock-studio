"""A pontuação do impacto: recall e precisão por força e por linguagem, e o critério de aceite da fase 4.

Funções puras sobre conjuntos de arquivos: não leem git, banco nem disco, e por isso rodam igual sobre o gabarito real e sobre um caso escrito
no teste. Um ``Outcome`` é um caso medido: a verdade (arquivos que o PR ou o commit acabou alterando, sem as sementes) e o que um método previu,
cada arquivo com a força que o método deu (``ungraded`` para quem não dá força, como o 1 salto de ``graph.users``).

**Definições** (documento 6, seção 7):

* ``recall`` é a média, entre os casos que têm verdade no recorte, de achados sobre verdade. Cada caso pesa igual, então uma refatoração de
  centenas de arquivos não decide o número sozinha (é a ``recallMedio`` do PoC).
* ``precision`` é por item: acertos somados sobre itens previstos somados, nos casos todos (a ``acertoPorItem`` do PoC).
* Por força, ``recallBy`` é quanto da verdade os itens daquela força trouxeram (as três somam o ``recall``) e ``precisionBy`` é a precisão só
  deles. Por linguagem, o arquivo conta no recorte da linguagem dele, tanto na verdade quanto no previsto.
* Nenhuma saída é probabilidade: são frações de um conjunto medido, e a força é a faixa nomeada de ``knowledge.analysis.strength``.
"""

from __future__ import annotations

from collections.abc import Callable, Collection, Mapping
from dataclasses import dataclass
from typing import Any

# O método que não classifica (o 1 salto) põe todos os itens aqui, para a soma por força continuar fechando.
UNGRADED = "ungraded"

# A fase 4 aceita o impacto transitivo quando um dos candidatos supera o 1 salto em recall por no mínimo este ganho absoluto (DD-PBI-6)...
MIN_RECALL_GAIN = 0.10
# ...sem perder precisão por item além desta fração da precisão do 1 salto. Mais fundo, o alcance traz itens mais fracos e a precisão cai por natureza,
# então a tolerância é **relativa**: a precisão por item de quem prevê é baixa (a casa de 0,02 no Spock, porque o previsto é muito maior que a mudança),
# e uma tolerância absoluta de 0,02 nunca reprovaria ninguém. 0,75 deixa o alcance perder um quarto da precisão do 1 salto. É um número escolhido, não
# medido: com os tetos padrão o recall não chega ao ganho exigido e com os tetos no máximo a precisão cai a cerca de 0,41 da do 1 salto, então o
# veredito só mudaria com uma tolerância acima de 59% (documento 6, seção 7.2).
MIN_PRECISION_RATIO = 0.75
# Menos casos com verdade que isto numa linguagem e o veredito dela é "Sem dado": um recall de três casos não sustenta um aceite.
MIN_CASES_FOR_VERDICT = 8


@dataclass(frozen=True)
class Outcome:
    """Um caso medido para um método: ``truth`` o que mudou de fato e ``predicted`` arquivo para força, sem as sementes."""

    case_id: str
    truth: frozenset[str]
    predicted: Mapping[str, str]


def summarize(
    outcomes: list[Outcome], language_of: Callable[[str], str], languages: Collection[str], strengths: tuple[str, ...]
) -> dict[str, dict[str, Any]]:
    """As medidas de todo o conjunto (``all``) e de cada linguagem pedida."""
    scopes: dict[str, Callable[[str], bool]] = {"all": lambda _: True}
    scopes.update({language: _in_language(language, language_of) for language in sorted(languages)})
    return {name: _scope(outcomes, keep, strengths) for name, keep in scopes.items()}


def acceptance(summaries: Mapping[str, Mapping[str, dict[str, Any]]], candidates: tuple[str, ...], baseline: str = "oneHop") -> dict[str, dict[str, Any]]:
    """
    O critério de aceite por recorte. ``summaries`` é método para recorte para medidas. ``met`` é ``True`` quando algum método de ``candidates`` passa
    nos dois limites contra o ``baseline`` (``MIN_RECALL_GAIN`` e ``MIN_PRECISION_RATIO``), ``False`` quando nenhum passa e ``None`` (Sem dado) quando o recorte tem poucos casos. ``method`` é o
    que passou, ou, sem nenhum, o de maior ganho de recall.
    """
    verdicts: dict[str, dict[str, Any]] = {}
    for scope, base in summaries[baseline].items():
        if base["cases"] < MIN_CASES_FOR_VERDICT or base["recall"] is None or base["precision"] is None:
            verdicts[scope] = {"met": None, "cases": base["cases"]}
            continue
        tried = {name: _compare(base, summaries[name][scope]) for name in candidates}
        passing = [name for name, found in tried.items() if found["passes"]]
        best = max(passing or tried, key=lambda name: (tried[name]["recallGain"] or 0.0, name))
        verdicts[scope] = {"met": bool(passing), "cases": base["cases"], "method": best, **{key: tried[best][key] for key in ("recallGain", "precisionRatio")}}
    return verdicts


def _compare(base: Mapping[str, Any], other: Mapping[str, Any]) -> dict[str, Any]:
    gain = _delta(other["recall"], base["recall"])
    ratio = _ratio_of(other["precision"], base["precision"])
    passes = gain is not None and ratio is not None and gain >= MIN_RECALL_GAIN and ratio >= MIN_PRECISION_RATIO
    return {"recallGain": gain, "precisionRatio": ratio, "passes": passes}


def _delta(value: float | None, reference: float | None) -> float | None:
    return None if value is None or reference is None else round(value - reference, 4)


def _ratio_of(value: float | None, reference: float | None) -> float | None:
    """Quanto da precisão de ``reference`` ``value`` mantém. Uma referência zero não pode ser perdida, então vale 1."""
    if value is None or reference is None:
        return None
    return 1.0 if reference == 0 else round(value / reference, 4)


def _in_language(language: str, language_of: Callable[[str], str]) -> Callable[[str], bool]:
    return lambda path: language_of(path) == language


def _scope(outcomes: list[Outcome], keep: Callable[[str], bool], strengths: tuple[str, ...]) -> dict[str, Any]:
    recalls: list[float] = []
    by_strength: dict[str, list[float]] = {name: [] for name in strengths}
    predicted_by: dict[str, int] = dict.fromkeys(strengths, 0)
    hits_by: dict[str, int] = dict.fromkeys(strengths, 0)
    sizes: list[int] = []
    truth_total = 0
    for outcome in outcomes:
        truth = {path for path in outcome.truth if keep(path)}
        predicted = {path: strength for path, strength in outcome.predicted.items() if keep(path)}
        found = {path: strength for path, strength in predicted.items() if path in truth}
        sizes.append(len(predicted))
        for path, strength in predicted.items():
            predicted_by[strength] += 1
            hits_by[strength] += path in found
        if truth:
            truth_total += len(truth)
            recalls.append(len(found) / len(truth))
            for name in strengths:
                by_strength[name].append(sum(1 for strength in found.values() if strength == name) / len(truth))
    items, hits = sum(predicted_by.values()), sum(hits_by.values())
    return {
        "cases": len(recalls),
        "truth": truth_total,
        "items": items,
        "hits": hits,
        "recall": _mean(recalls),
        "precision": _ratio(hits, items),
        "size": _mean(sizes),
        "recallBy": {name: _mean(by_strength[name]) for name in strengths},
        "precisionBy": {name: _ratio(hits_by[name], predicted_by[name]) for name in strengths},
    }


def _mean(values: list[float] | list[int]) -> float | None:
    return round(sum(values) / len(values), 4) if values else None


def _ratio(part: int, whole: int) -> float | None:
    return round(part / whole, 4) if whole else None
