"""A camada do ``tsconfig.json``: o que o arquivo de configuração declara sobre alias de importação, para a consulta ligar o import.

O alias de TypeScript e JavaScript (``@/*``, ``@app/*``, um ``baseUrl``) está no ``tsconfig.json`` e não no arquivo que importa. O
extrator lê um arquivo só, então o ``.ts`` não tem como resolver o ``@/x``: ele deixa a aresta ``ts:@/x`` com o texto escrito
(``knowledge.structure``), e o ``tsconfig.json`` indexado oferece, por esta camada, o que declara. Quem liga é ``knowledge.tsalias``,
na consulta, escolhendo o tsconfig mais próximo acima de quem importa. É o desenho da camada de Dart (``dart-package``), e vale
pelo mesmo motivo: um arquivo novo, ou um tsconfig editado, muda a ligação de outros arquivos sem reindexá-los.

Cada arquivo de configuração (``tsconfig.json``, ``jsconfig.json`` e as variantes ``tsconfig.app.json``, ``tsconfig.base.json``)
oferece estas chaves, todas com o caminho do projeto no ``scope`` e nada que dependa de outro arquivo:

- ``tsconfig:file``: o arquivo é uma configuração. Sem ele uma pasta com ``tsconfig.json`` vazio não valeria como a mais próxima.
- ``tsconfig:base``: o ``baseUrl``, já resolvido contra a pasta do arquivo (``""`` é a raiz do projeto).
- ``tsconfig:paths:<padrão>``: um alvo do padrão de ``paths``, como foi escrito (``./src/*``), com a posição na frente
  (``0:./src/*``) porque o TypeScript tenta os alvos na ordem. Escrito cru porque o alvo é relativo ao ``baseUrl`` da configuração
  **final** (a que herda), e isso só a consulta sabe.
- ``tsconfig:extends``: o ``extends`` relativo, já resolvido contra a pasta (``../tsconfig.base.json`` vira o caminho do projeto),
  com a posição na frente (a lista do TypeScript 5 vale da esquerda para a direita, e a última vence). ``extends`` de pacote
  (``@tsconfig/node20``) não está no projeto e fica de fora.

O arquivo é JSONC (comentário e vírgula sobrando): lê-se tirando os dois antes do ``json.loads``. Arquivo ilegível devolve só
``tsconfig:file``, e quem importa cai na regra de ``src`` da consulta, em vez de ligar a um alvo que não se sabe.
"""

from __future__ import annotations

import json
import posixpath
import re

from knowledge.structure import Relations

CONFIG = "tsconfig:file"
BASE = "tsconfig:base"
EXTENDS = "tsconfig:extends"
PATHS = "tsconfig:paths:"
# Uma faixa de chaves, para a consulta ler tudo o que as configurações oferecem de uma vez (``;`` vem logo depois de ``:``).
KEY_FROM, KEY_TO = "tsconfig:", "tsconfig;"

# Um tsconfig com milhares de padrões é gerado ou é engano; o corte protege o índice, não o resultado.
MAX_PATTERNS = 200
_CONFIG_NAME = re.compile(r"^(?:ts|js)config(?:\.[\w.\-]+)?\.json$")


def is_config(path: str) -> bool:
    return bool(_CONFIG_NAME.match(path.rsplit("/", 1)[-1]))


def resolve(folder: str, relative: str) -> str | None:
    """Um caminho escrito na configuração, contra a pasta dela: o caminho do projeto (``""`` é a raiz), ou ``None`` se sai dele."""
    joined = posixpath.normpath(posixpath.join(folder, relative))
    if joined == "." or joined == "":
        return ""
    return None if joined == ".." or joined.startswith("../") else joined


class TsconfigExtractor:
    name = "tsconfig"
    version = 1
    languages = frozenset({"json"})

    def extract(self, path: str, text: str) -> Relations:
        relations = Relations()
        if not is_config(path):
            return relations
        relations.provides.append((CONFIG, ""))
        document = _parse(text)
        options = document.get("compilerOptions") if isinstance(document, dict) else None
        folder = posixpath.dirname(path)
        if isinstance(options, dict):
            base = options.get("baseUrl")
            if isinstance(base, str) and base:
                found = resolve(folder, base)
                if found is not None:
                    relations.provides.append((BASE, found))
            paths = options.get("paths")
            if isinstance(paths, dict):
                for pattern, targets in list(paths.items())[:MAX_PATTERNS]:
                    if isinstance(targets, str):
                        targets = [targets]
                    if isinstance(targets, list) and pattern.count("*") <= 1:
                        relations.provides.extend(
                            (f"{PATHS}{pattern}", f"{index}:{target}") for index, target in enumerate(targets) if isinstance(target, str) and target
                        )
        parents = document.get("extends") if isinstance(document, dict) else None
        for index, parent in enumerate([parents] if isinstance(parents, str) else parents if isinstance(parents, list) else []):
            if isinstance(parent, str) and parent.startswith("."):
                found = resolve(folder, parent if parent.lower().endswith(".json") else f"{parent}.json")
                if found:
                    relations.provides.append((EXTENDS, f"{index}:{found}"))
        relations.provides = list(dict.fromkeys(relations.provides))
        return relations


def _parse(text: str):
    try:
        return json.loads(strip_jsonc(text.lstrip("\ufeff")))
    except (ValueError, RecursionError):
        return None


def strip_jsonc(text: str) -> str:
    """O texto sem comentários (``//`` e ``/* */``) e sem vírgula antes de ``}`` ou ``]``, respeitando o que está entre aspas."""
    out: list[str] = []
    comma = -1
    size = len(text)
    i = 0
    while i < size:
        char = text[i]
        if char == '"':
            end = i + 1
            while end < size and text[end] != '"':
                end += 2 if text[end] == "\\" else 1
            out.append(text[i : end + 1])
            comma = -1
            i = end + 1
        elif text.startswith("//", i):
            end = text.find("\n", i)
            i = size if end < 0 else end
        elif text.startswith("/*", i):
            end = text.find("*/", i + 2)
            i = size if end < 0 else end + 2
            out.append(" ")
        elif char == ",":
            comma = len(out)
            out.append(char)
            i += 1
        elif char in "}]":
            if comma >= 0:
                out[comma] = " "
            comma = -1
            out.append(char)
            i += 1
        else:
            if not char.isspace():
                comma = -1
            out.append(char)
            i += 1
    return "".join(out)
