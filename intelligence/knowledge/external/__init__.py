"""As bordas do sistema lidas do código: as chamadas HTTP que ele faz para fora, com o verbo, o caminho e o lugar onde cada uma está escrita.

Sem modelo e sem executar nada, como ``knowledge.surface``: o texto é lido mascarado (comentário apagado, string trocada por número), então uma
chamada dentro de comentário ou de texto não vira borda. Cobre TypeScript e JavaScript (``fetch``, ``axios`` e instâncias, invólucro com método de
nome de verbo), Dart (``dio``, pacote ``http``, anotações do Retrofit, invólucro com ``url:`` nomeado) e C# (métodos do ``HttpClient`` e
``HttpRequestMessage``). Acesso a dados, filas e arquivos não são lidos aqui.

A leitura tem duas fases, como a de superfície:

- ``read`` lê **um arquivo** e devolve as chamadas dele com a URL como foi escrita (``Written``). Nada aqui depende de outro arquivo.
- ``linked`` resolve cada URL com as constantes de texto do projeto e a separa em servidor, caminho e parâmetros (``linking``).

Um módulo por responsabilidade: ``records`` (o que se guarda), ``expressions`` (a URL escrita, em pedaços), ``clients`` (o que diz que o receptor é
um cliente HTTP), ``sites`` (o lugar da chamada), um leitor por linguagem (``javascript``, ``dart``, ``csharp``) e ``linking`` (a segunda fase).
"""

from __future__ import annotations

from dataclasses import replace

from knowledge import surface
from knowledge.external import csharp, dart, javascript
from knowledge.external.linking import keys, linked, merge_constants, spelled
from knowledge.external.records import CONSTANT, LITERAL, PARAM, VERBS, Call, ExternalCall, FileCalls, Written
from knowledge.surface.source import CSHARP, DART, JS, shared_source

__all__ = ["CONSTANT", "LITERAL", "PARAM", "VERBS", "Call", "ExternalCall", "FileCalls", "Written", "extract", "keys", "linked", "merge_constants", "read", "spelled"]

_SIGNS = {JS: javascript.SIGNS, DART: dart.SIGNS, CSHARP: csharp.SIGNS}
_READERS = {JS: javascript.declare, DART: dart.declare, CSHARP: csharp.declare}


def read(path: str, text: str) -> FileCalls | None:
    """A primeira fase, de um arquivo só. ``None`` quando o arquivo não é lido (outra linguagem, teste, gerado, grande demais), pela mesma regra do leitor de superfície."""
    flavor = surface.reads(path, text)
    if flavor is None:
        return None
    found = FileCalls(path)
    # Montar o texto mascarado é o que custa: sem o sinal no texto cru não há o que ler.
    if _SIGNS[flavor].search(text) is None:
        return found
    source = shared_source(path, text, flavor)
    calls: list[Call] = []
    _READERS[flavor](source, calls)
    found.calls = _merged(calls)
    if flavor == CSHARP and found.calls:
        found.constants = csharp.constants(source)
    return found


def extract(files: list[dict]) -> list[ExternalCall]:
    """Os arquivos lidos juntos (``path`` e ``text``), sem índice: as duas fases de uma vez, na ordem dos arquivos e das linhas."""
    read_files: list[FileCalls] = []
    constants: dict[str, dict[str, str | None]] = {}
    for file in files:
        path, text = file["path"], file.get("text") or ""
        found = read(path, text)
        if found is None:
            continue
        read_files.append(found)
        declared = surface.read(path, text)
        constants[path] = {**(declared.constants if declared else {}), **found.constants}
    items = [item for _, item in linked(read_files, constants)]
    items.sort(key=lambda item: (item.file, item.line, item.path or ""))
    return items


def _merged(calls: list[Call]) -> list[Call]:
    """A mesma chamada escrita mais de uma vez no arquivo é uma borda só: fica o primeiro lugar e a contagem."""
    found: dict[str, Call] = {}
    for key, call in zip(keys(calls), calls, strict=True):
        found[key] = replace(found[key], sites=found[key].sites + 1) if key in found else call
    return sorted(found.values(), key=lambda call: (call.line, call.end_line))
