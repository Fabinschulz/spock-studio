"""O que no arquivo diz que quem recebe a chamada é um cliente HTTP: o nome, o tipo declarado, de onde foi criado e de onde foi importado.

``mapa.get('/x')`` e ``api.get('/x')`` são o mesmo texto com outro nome. O leitor só afirma a borda quando há um sinal, no próprio arquivo, de que o
receptor fala HTTP; sem sinal nenhum a chamada fica de fora, e isso é dito nos pontos cegos. É a escolha pela precisão: uma borda falsa viraria
evidência falsa de contrato entre dois projetos.
"""

from __future__ import annotations

import re

from knowledge.surface.source import CSHARP, DART, JS, Source

# As palavras que nomeiam um cliente HTTP ou o invólucro dele, em qualquer das três linguagens.
CLIENT_WORDS = frozenset({"axios", "http", "https", "api", "client", "dio", "fetcher", "request", "requests", "rest", "ky"})
# Com uma destas no nome ou no tipo, ``get`` e ``put`` são de coleção, de cache, de registro de rota ou de uma camada acima do cliente (o repositório
# de clientes, em que ``client`` é o freguês), mesmo ao lado de uma palavra de cliente.
NOT_CLIENT_WORDS = frozenset({
    "cache", "map", "store", "storage", "params", "headers", "cookies", "registry", "router", "route", "routes", "mock", "mocks",
    "repository", "repositories", "repo", "dao", "usecase", "bloc", "cubit",
})

_WORD = re.compile(r"[A-Z]+(?![a-z])|[A-Z]?[a-z]+|\d+")
_SEGMENT = re.compile(r"[\w$]+")
_TYPED = {
    JS: re.compile(r"([\w$]+)\s*[?!]?\s*:\s*([A-Za-z_$][\w$.]*)"),
    DART: re.compile(r"\b((?:\w+\.)?[A-Z]\w*)(?:<[^<>;(){}]*>)?\??\s+(\w+)\s*(?=[;=,)])"),
    CSHARP: re.compile(r"\b([A-Z][\w.]*)(?:<[^<>;(){}]*>)?\??\s+(\w+)\s*(?=[;=,)])"),
}
_CREATED = re.compile(r"([\w$]+)\s*=\s*(?:await\s+)?(?:const\s+|new\s+)?([\w$.]+)\s*(?:<[^<>;(){}=]*>)?\s*\(")
_IMPORT = re.compile(r'\bimport\s+(?:type\s+)?([^;"]*?)\s+from\s*"(\d+)"')
_FUNCTION = {
    JS: re.compile(r"(?:async\b\s*)?(?:function\b|\([^)]*\)\s*(?::[^=]+)?=>|[\w$]+\s*=>)"),
    DART: re.compile(r"\([^)]*\)\s*(?:async\s*)?(?:=>|\{)"),
    CSHARP: re.compile(r"(?:async\s+)?(?:\([^)]*\)|\w+)\s*=>"),
}


def words(name: str) -> frozenset[str]:
    """As palavras de um nome: ``axiosApi`` é ``axios`` e ``api``, ``_baseRequest`` é ``base`` e ``request``."""
    return frozenset(word.lower() for word in _WORD.findall(name))


def is_function(argument: str, flavor: str) -> bool:
    """O argumento é uma função escrita no lugar: quem recebe um caminho e uma função registra uma rota ou uma simulação, não chama."""
    return _FUNCTION[flavor].match(argument) is not None


class Clients:
    """Os sinais de um arquivo, montados só quando alguma chamada pergunta."""

    def __init__(self, source: Source) -> None:
        self._source = source
        self._known: dict[str, frozenset[str]] | None = None

    def is_client(self, receiver: str) -> bool:
        segments = [segment for segment in _SEGMENT.findall(receiver) if segment != "this"]
        if not segments:
            return False
        named = [words(segment) for segment in segments]
        if named[-1] & NOT_CLIENT_WORDS:
            return False
        if any(found & CLIENT_WORDS for found in named):
            return True
        told = self._signs().get(segments[-1], frozenset())
        return bool(told & CLIENT_WORDS) and not told & NOT_CLIENT_WORDS

    def _signs(self) -> dict[str, frozenset[str]]:
        """Por nome do arquivo, as palavras do tipo declarado, de quem o criou e do módulo de onde foi importado."""
        if self._known is None:
            found: dict[str, frozenset[str]] = {}
            masked, flavor = self._source.masked, self._source.flavor
            for match in _TYPED[flavor].finditer(masked):
                name, kind = (match.group(1), match.group(2)) if flavor == JS else (match.group(2), match.group(1))
                found[name] = found.get(name, frozenset()) | words(kind)
            for match in _CREATED.finditer(masked):
                found[match.group(1)] = found.get(match.group(1), frozenset()) | words(match.group(2))
            if flavor == JS:
                for match in _IMPORT.finditer(masked):
                    told = words(self._source.literal(match.group(2))[0])
                    for name in _imported(match.group(1)):
                        found[name] = found.get(name, frozenset()) | told
            self._known = found
        return self._known


def _imported(clause: str) -> list[str]:
    """Os nomes que um ``import`` traz para o arquivo: o padrão, os de dentro das chaves (o apelido, quando há) e o do ``* as``."""
    names: list[str] = []
    for piece in clause.replace("{", ",").replace("}", ",").split(","):
        tokens = piece.split()
        if tokens:
            names.append(tokens[-1])
    return names
