"""A camada léxica: o extrator que já existia (``knowledge.structure``), por texto e, em Python, pela árvore da própria linguagem.

Entra como a primeira camada sem mudar o que devolve. As lacunas medidas na fase 2 chegam como camadas ou como mudanças nesta, cada
uma com a versão subindo.
"""

from __future__ import annotations

from knowledge import structure
from knowledge.structure import Relations


class LexicalExtractor:
    name = "lexical"
    # Sobe quando o que ``structure.extract`` devolve muda.
    version = 1
    languages = structure.LEXICAL_LANGUAGES

    def extract(self, path: str, text: str) -> Relations:
        return structure.extract(path, text)
