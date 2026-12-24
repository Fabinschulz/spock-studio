"""A identidade de uma rota, de uma chamada externa e de um nome, do jeito que os dois lados de um par conseguem ser comparados.

Função pura sobre texto: não lê índice. Cada framework escreve o parâmetro de caminho de um jeito (``:id``, ``[id]``, ``{id}``) e o nome dele não
é contrato, então todo parâmetro vira ``{}`` e o resto de caminho vira ``{*}``. Maiúscula, barra final e query não fazem parte da identidade. Nada
aqui adivinha verbo: uma chamada escrita por método sem nome de verbo continua sem verbo, e quem compara decide o que fazer com isso.
"""

from __future__ import annotations

import re
import unicodedata
from dataclasses import dataclass

PARAMETER = "{}"
REST = "{*}"

_REST = re.compile(r"^(?:\*.*|\[\[?\.\.\.[^\]]+\]\]?)$")
_WHOLE = re.compile(r"^(?::.+|\[[^\]]+\])$")
_BRACED = re.compile(r"\{[^}]*\}")
_WORD = re.compile(r"[A-Za-z]+")
_CAMEL = re.compile(r"(?<=[a-z])(?=[A-Z])")

# Palavras de moldura: dizem o papel do arquivo ou da rota, não de que a tela trata.
_FRAME = frozenset({
    "page", "pages", "screen", "tela", "telas", "view", "route", "routes", "index", "widget", "layout", "app", "src", "lib", "main", "home", "root",
    "new", "novo", "nova", "edit", "editar", "detail", "details", "detalhe", "detalhes", "list", "lista", "form", "create", "update", "api", "tsx", "jsx", "dart",
})
_MIN_TOKEN = 3


@dataclass(frozen=True, order=True)
class Call:
    """Uma chamada externa pelo que o contrato dela diz: o verbo (vazio quando o código não o escreve), o servidor quando escrito e o caminho normalizado."""

    path: str
    verb: str
    host: str

    @property
    def shape(self) -> tuple[str, int, int]:
        parts = [part for part in self.path.split("/") if part]
        return (self.verb or "?", len(parts), sum(1 for part in parts if part in (PARAMETER, REST)))


def route(path: str) -> str:
    """O caminho de uma rota ou de uma chamada na forma comparável."""
    plain = path.split("?", 1)[0].split("#", 1)[0].lower()
    return "/" + "/".join(_segment(part) for part in plain.split("/") if part)


def _segment(part: str) -> str:
    if _REST.match(part):
        return REST
    if _WHOLE.match(part):
        return PARAMETER
    return _BRACED.sub(PARAMETER, part)


def call(method: str | None, host: str | None, path: str) -> Call:
    return Call(route(path), (method or "").upper(), (host or "").lower())


def tokens(*texts: str | None) -> frozenset[str]:
    """As palavras que nomeiam uma capacidade: sem acento, sem plural simples e sem palavra de moldura. Parâmetro de rota não é nome."""
    found: set[str] = set()
    for text in texts:
        if not text:
            continue
        plain = "".join(char for char in unicodedata.normalize("NFKD", _named(text)) if not unicodedata.combining(char))
        for word in _WORD.findall(_CAMEL.sub(" ", plain)):
            token = word.lower()
            if token in _FRAME:
                continue
            if len(token) > _MIN_TOKEN and token.endswith("s"):
                token = token[:-1]
            if len(token) >= _MIN_TOKEN and token not in _FRAME:
                found.add(token)
    return frozenset(found)


def _named(text: str) -> str:
    """O texto sem os parâmetros de rota: ``[id]``, ``:id`` e ``{id}`` não dizem de que a tela trata."""
    kept = [part for part in re.split(r"[/\\]", text) if not (_REST.match(part) or _WHOLE.match(part))]
    return _BRACED.sub(" ", " ".join(kept))
