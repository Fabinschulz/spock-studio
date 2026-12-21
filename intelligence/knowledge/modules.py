"""O módulo de cada arquivo: o do manifesto mais próximo acima dele, ou a regra de pasta quando não há nenhum.

O manifesto indexado oferece o que declara (``knowledge.extract.manifest``), e a atribuição é feita aqui, no índice, e não pelo extrator
de cada arquivo, que lê um arquivo só. ``ModuleMap`` é a foto dos manifestos no momento; ``knowledge.index`` grava o módulo no documento e
nos nós, e refaz o de todos quando o conjunto de manifestos muda (um manifesto novo, editado ou removido).

Regras, em ordem:

1. O manifesto mais próximo acima do arquivo (na própria pasta ou numa pasta de cima) com um nome dá o módulo. Numa pasta com mais de um,
   vale a ordem de ``extract.manifest.KIND_ORDER`` e, dentro do mesmo tipo, o nome do arquivo.
2. Um manifesto na raiz do índice nunca dá módulo: o projeto inteiro seria um módulo só, e a pasta descreve melhor o que há nele.
3. Um ``package.json`` dentro de um workspace (``workspaces`` do ``package.json`` de uma pasta de cima ou ``pnpm-workspace.yaml``) que
   nenhum padrão do workspace alcança não é um pacote dele, e não dá módulo.
4. Dois manifestos com o mesmo nome dão ``nome (pasta)``, para dois projetos distintos não virarem um módulo só.
5. Sem manifesto, a regra de pasta de sempre (``folder_module``). Os documentos do motor (``@...``) usam só ela.
"""

from __future__ import annotations

import posixpath
import re
import sqlite3

from knowledge.extract import manifest

_FALLBACK_CONTAINERS = frozenset({"src", "web", "app", "lib", "packages", "apps"})
_PRIORITY = {kind: position for position, kind in enumerate(manifest.KIND_ORDER)}


def folder_module(path: str) -> str:
    """A regra de pasta: a pasta de primeiro nível, ou duas para os contêineres comuns (``packages/x``). Na raiz, ``""``."""
    parts = path.split("/")
    if len(parts) == 1:
        return ""
    if parts[0] in _FALLBACK_CONTAINERS and len(parts) > 2:
        return f"{parts[0]}/{parts[1]}"
    return parts[0]


class ModuleMap:
    def __init__(self, declared: dict[str, tuple[str, str]], workspaces: dict[str, list[str]]) -> None:
        """``declared``: pasta do manifesto -> ``(arquivo, nome)`` do que vale ali; ``workspaces``: pasta -> padrões, na ordem escrita."""
        self._workspaces = workspaces
        self._ids = _unique_ids(declared)
        self._declared = declared
        self._folders: dict[str, str | None] = {}

    @classmethod
    def load(cls, conn: sqlite3.Connection) -> "ModuleMap":
        rows = conn.execute(
            "SELECT path, key, scope FROM provides WHERE key >= ? AND key < ? ORDER BY path, rowid", (manifest.KEY_FROM, manifest.KEY_TO)
        ).fetchall()
        return cls.from_rows(rows)

    @classmethod
    def from_rows(cls, rows: list[tuple[str, str, str]]) -> "ModuleMap":
        candidates: dict[str, list[tuple[int, str, str]]] = {}
        workspaces: dict[str, list[str]] = {}
        for path, key, scope in rows:
            kind = manifest.kind_of(path)
            if kind is None:
                continue
            folder = posixpath.dirname(path)
            if key == manifest.MODULE and kind in _PRIORITY:
                candidates.setdefault(folder, []).append((_PRIORITY[kind], path, scope))
            elif key == manifest.WORKSPACE:
                workspaces.setdefault(folder, []).append(scope)
        # A raiz do índice não dá módulo (regra 2), mas a lista de workspace dela ainda vale para os pacotes de baixo.
        declared = {folder: (found[0][1], found[0][2]) for folder, found in ((f, sorted(c)) for f, c in candidates.items()) if folder}
        return cls(declared, workspaces)

    @property
    def signature(self) -> tuple:
        """Muda quando o módulo de algum arquivo pode mudar. É o que decide se o índice refaz os módulos."""
        return (
            tuple(sorted((folder, found) for folder, found in self._declared.items())),
            tuple(sorted((folder, tuple(patterns)) for folder, patterns in self._workspaces.items())),
        )

    def manifests(self) -> dict[str, str]:
        """O manifesto que dá o nome a cada módulo declarado (``{módulo: arquivo}``); o módulo de regra de pasta não tem."""
        return {self._ids[folder]: found[0] for folder, found in self._declared.items() if self._is_package(folder)}

    def module_of(self, path: str) -> str:
        if path.startswith("@"):
            return folder_module(path)
        found = self._folder(posixpath.dirname(path))
        return found if found is not None else folder_module(path)

    def _folder(self, folder: str) -> str | None:
        if folder in self._folders:
            return self._folders[folder]
        found: str | None = None
        if folder in self._declared and self._is_package(folder):
            found = self._ids[folder]
        elif folder:
            found = self._folder(posixpath.dirname(folder))
        self._folders[folder] = found
        return found

    def _is_package(self, folder: str) -> bool:
        """Regra 3: só um ``package.json`` é conferido contra o workspace que o contém."""
        if manifest.kind_of(self._declared[folder][0]) != "package.json":
            return True
        parent = posixpath.dirname(folder)
        while True:
            patterns = self._workspaces.get(parent)
            if patterns:
                return _matches(posixpath.relpath(folder, parent or "."), patterns)
            if not parent:
                return True
            parent = posixpath.dirname(parent)


def _unique_ids(declared: dict[str, tuple[str, str]]) -> dict[str, str]:
    count: dict[str, int] = {}
    for _, name in declared.values():
        count[name] = count.get(name, 0) + 1
    return {folder: (name if count[name] == 1 else f"{name} ({folder})") for folder, (_, name) in declared.items()}


def _matches(relative: str, patterns: list[str]) -> bool:
    """O npm lê os padrões em ordem e vale o último que casa; um ``!`` desfaz o que o anterior pegou."""
    matched = False
    for pattern in patterns:
        negated = pattern.startswith("!")
        if _regex(pattern[1:] if negated else pattern).match(relative):
            matched = not negated
    return matched


_REGEX_CACHE: dict[str, re.Pattern[str]] = {}


def _regex(pattern: str) -> re.Pattern[str]:
    compiled = _REGEX_CACHE.get(pattern)
    if compiled is None:
        out = []
        index = 0
        while index < len(pattern):
            if pattern.startswith("**/", index):
                out.append("(?:.*/)?")
                index += 3
            elif pattern.startswith("**", index):
                out.append(".*")
                index += 2
            elif pattern[index] == "*":
                out.append("[^/]*")
                index += 1
            elif pattern[index] == "?":
                out.append("[^/]")
                index += 1
            else:
                out.append(re.escape(pattern[index]))
                index += 1
        compiled = _REGEX_CACHE[pattern] = re.compile("".join(out) + r"\Z")
    return compiled
