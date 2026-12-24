"""A camada das bordas: as chamadas HTTP que o arquivo faz para fora, lidas por ``knowledge.external`` na primeira fase (um arquivo por vez).

Produz um nó ``external_api`` por chamada distinta e a aresta ``calls_external`` do arquivo para ele, com a linha. O verbo, quem recebe a chamada e a URL
como foi escrita vão em ``Relations.external``, que o índice grava à parte (``knowledge.external_rows``): a URL só se resolve na consulta, com as
constantes de todos os arquivos. A classe da aresta é ``inferred``: a chamada está escrita, mas que o receptor é um cliente HTTP é dedução do leitor.

Lê TypeScript, JavaScript, Dart e C#. Arquivo de teste e arquivo gerado não são lidos. Acesso a dados, filas e arquivos não entram.
"""

from __future__ import annotations

from knowledge import external
from knowledge.structure import DeclaredNode, Relations, mark

EXTERNAL_API = "external_api"
CALLS_EXTERNAL = "calls_external"
# A chave da aresta e do nó: nenhuma chave de ``provides`` começa assim, então a consulta do mapa nunca a liga a um arquivo.
KEY_PREFIX = "xa:"
# Somado ao teto da camada dos pontos de entrada, fica em ``structure.MAX_EDGES``: as duas vêm primeiro em ``LAYERS`` e o corte do conjunto nunca tira
# uma aresta delas. Um arquivo escrito à mão com mais chamadas distintas do que isso é raro; o que passar é contado.
MAX_CALLS = 100
MAX_CONSTANTS = 200


class ExternalCallExtractor:
    name = "external-calls"
    # Sobe quando o que ``external.read`` devolve muda (um cliente novo, uma regra nova de URL) ou quando a chave da chamada muda.
    # 1: fetch, axios e invólucros com método de verbo (TypeScript e JavaScript); dio, pacote http, Retrofit e invólucro com ``url:`` (Dart);
    #    HttpClient e HttpRequestMessage (C#), com as constantes de texto de C#.
    version = 1
    languages = frozenset({"typescript", "javascript", "csharp", "dart"})

    def extract(self, path: str, text: str) -> Relations:
        relations = Relations()
        found = external.read(path, text)
        if found is None or not found.calls:
            return relations
        kept = external.FileCalls(path, found.calls[:MAX_CALLS], dict(list(found.constants.items())[:MAX_CONSTANTS]), max(0, len(found.calls) - MAX_CALLS))
        relations.external = kept
        relations.dropped = kept.calls_cut
        for name, call in zip(external.keys(kept.calls), kept.calls, strict=True):
            key = KEY_PREFIX + name
            relations.nodes.append(DeclaredNode(EXTERNAL_API, key, name, call.line))
            relations.edges.append((CALLS_EXTERNAL, key))
            mark(relations, CALLS_EXTERNAL, key, call.line, call.end_line or call.line)
        return relations
