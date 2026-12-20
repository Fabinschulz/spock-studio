"""O contrato de um extrator de relações.

Um extrator lê **um arquivo** e devolve as linhas dele (``Relations``), sem olhar os outros: é o que mantém a reindexação de um
arquivo local. Cada extrator tem nome e versão, e a versão muda sempre que o que ele devolve muda, porque é por ela que se sabe
que as linhas gravadas de uma linguagem estão velhas.
"""

from __future__ import annotations

from typing import Protocol

from knowledge.structure import Relations


class Extractor(Protocol):
    name: str
    version: int
    # As linguagens (como ``chunking.language_of`` as nomeia) que este extrator lê.
    languages: frozenset[str]

    def extract(self, path: str, text: str) -> Relations: ...
