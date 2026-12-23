"""O que há de difícil em ler um texto de Dart sem analisador: o comentário de bloco, que aninha, e a string, com as quatro formas dela.

Serve a quem mascara o arquivo antes de procurar uma construção: as diretivas (``knowledge.extract.dart``) e as rotas (``knowledge.surface``).
"""

from __future__ import annotations


def word_before(text: str, index: int) -> bool:
    return index > 0 and (text[index - 1].isalnum() or text[index - 1] in "_$")


def skip_block(text: str, start: int) -> int:
    """Comentário de bloco: em Dart ele aninha, então ``/* a /* b */ c */`` é um comentário só."""
    depth = 0
    i = start
    while i < len(text):
        if text.startswith("/*", i):
            depth += 1
            i += 2
        elif text.startswith("*/", i):
            depth -= 1
            i += 2
            if depth == 0:
                return i
        else:
            i += 1
    return len(text)


def read_string(text: str, start: int, raw: bool) -> tuple[str, int]:
    quote = text[start]
    delimiter = quote * 3 if text.startswith(quote * 3, start) else quote
    i = start + len(delimiter)
    begin = i
    while i < len(text):
        if text.startswith(delimiter, i):
            return text[begin:i], i + len(delimiter)
        char = text[i]
        if not raw and char == "\\":
            i += 2
        elif not raw and char == "$" and text.startswith("{", i + 1):
            i = skip_interpolation(text, i + 2)
        elif char == "\n" and len(delimiter) == 1:
            # String simples não passa de linha: a que ficou aberta termina ali, e o resto do arquivo segue lido.
            return text[begin:i], i
        else:
            i += 1
    return text[begin:], len(text)


def skip_interpolation(text: str, start: int) -> int:
    """O código dentro de ``${ ... }`` pode ter chaves e outras strings; devolve a posição depois da chave que fecha."""
    depth = 1
    i = start
    while i < len(text) and depth:
        char = text[i]
        if char in "'\"" or (char == "r" and text[i + 1 : i + 2] in ("'", '"') and not word_before(text, i)):
            raw = char == "r"
            _, i = read_string(text, i + 1 if raw else i, raw)
            continue
        depth += char == "{"
        depth -= char == "}"
        i += 1
    return i
