"""A força de um caminho do impacto: a menor classe de confiança entre as arestas dele, e a faixa nomeada que o leitor vê.

Só vocabulário e comparação: não sabe de grafo, de banco nem de travessia. A classe de uma aresta vem do índice (documento 4, seção 2); a faixa
(``strong``, ``probable``, ``possible``) é a do documento 6, seção 3, item 4. Nenhuma função devolve número de probabilidade, porque a regra do mapa
é dar classe e não nota.
"""

from __future__ import annotations

RESOLVED = "resolved"
EXTRACTED = "extracted"
DECLARED = "declared"
APPROVED = "approved"
INFERRED = "inferred"
AMBIGUOUS = "ambiguous"
BROKEN = "broken"

STRONG = "strong"
PROBABLE = "probable"
POSSIBLE = "possible"
STRENGTHS = (STRONG, PROBABLE, POSSIBLE)

# Quanto maior, mais firme. ``resolved`` e ``approved`` pesam o mesmo que o texto explícito para cima: nenhuma dessas classes é a mais fraca de um
# caminho que o texto já provou. ``broken`` fica em zero: é uma violação, nunca uma ligação que leva impacto.
_RANK = {RESOLVED: 4, APPROVED: 4, EXTRACTED: 3, DECLARED: 3, INFERRED: 2, AMBIGUOUS: 1, BROKEN: 0}
# Uma classe que o vocabulário ainda não conhece vale a afirmação mais fraca que um extrator faz (como ``graph_rows.DEFAULT_CONFIDENCE``):
# nunca sobe a força de um caminho, e também não o apaga.
_UNKNOWN = INFERRED

_STRONG_FROM = _RANK[EXTRACTED]
_PROBABLE_FROM = _RANK[INFERRED]

# Os pisos que quem pede pode escolher: abaixo do piso a aresta não é atravessada. Sem piso, só ``broken`` fica de fora.
FLOORS = (EXTRACTED, INFERRED)


def rank(confidence: str) -> int:
    return _RANK.get(confidence, _RANK[_UNKNOWN])


def weakest(left: str | None, right: str) -> str:
    """A menor classe entre duas (``left`` vazio é o começo do caminho). Em empate de peso, a primeira em ordem alfabética, para o resultado não depender da ordem das arestas."""
    if left is None:
        return right
    return min((left, right), key=lambda name: (rank(name), name))


def traversable(confidence: str, floor: str | None = None) -> bool:
    """Se uma aresta de ``confidence`` entra na travessia: nunca ``broken``, e nunca abaixo do ``floor`` pedido."""
    if confidence == BROKEN:
        return False
    return floor is None or rank(confidence) >= rank(floor)


def classify(path_confidence: str) -> str:
    """A faixa de um caminho, pela classe dele: ``strong`` com tudo explícito, ``probable`` com alguma inferência, ``possible`` com dúvida."""
    value = rank(path_confidence)
    if value >= _STRONG_FROM:
        return STRONG
    return PROBABLE if value >= _PROBABLE_FROM else POSSIBLE


def order(strength: str) -> int:
    """Para ordenar do mais firme para o mais fraco."""
    return STRENGTHS.index(strength)
