"""A ligação do alias de importação de TypeScript e JavaScript, feita na consulta com o que os ``tsconfig.json`` indexados declaram.

Um import que não é relativo (``@/lib/x``, ``@app/store``, ``utils/dates``, ``react``) chega aqui como a aresta ``ts:<texto>`` do
arquivo que importa. Pacote npm ou alias? O arquivo sozinho não sabe: quem sabe é o ``tsconfig.json`` mais próximo acima dele, que
outra camada (``knowledge.extract.tsconfig``) já deixou nas linhas do índice. Por isso a ligação mora na consulta, como a do
``package:`` de Dart (``graph._dart``): editar o tsconfig, ou indexar o arquivo alvo depois, muda a ligação de quem importa sem
reindexar quem importa, e um arquivo continua gerando só as linhas dele.

As regras são as do próprio compilador, no que dá para provar sem rodá-lo:

- Vale o tsconfig da pasta mais próxima acima do arquivo que tenha algum (``tsconfig.json``, depois ``jsconfig.json``, depois as
  variantes da mesma pasta, como ``tsconfig.app.json``). Um ``tests/tsconfig.json`` próprio manda em ``tests/``, e um ``tsconfig.json``
  de raiz ao lado de ``src`` e ``tests`` vale para os dois: é o que traz de volta os imports de ``tests/`` que a regra antiga
  (``@/`` contra a pasta ``src`` acima de quem importa) não achava.
- O ``extends`` relativo é seguido (o do pacote não está no projeto): ``baseUrl`` e ``paths`` herdados valem, o que a configuração
  de baixo declara vence, e ``paths`` substitui o do pai inteiro, não se mistura.
- Os alvos de ``paths`` valem contra o ``baseUrl`` da configuração final, ou, sem ele, contra a pasta de quem declarou o ``paths``.
  Entre os padrões que casam vale o de maior prefixo (``@app/ui/*`` antes de ``@app/*``), e dentro dele os alvos na ordem escrita.
- Sem padrão que case, o ``baseUrl`` liga ``utils/dates`` a ``<baseUrl>/utils/dates``. Quem não tem ``baseUrl`` nem padrão não liga
  nada: ``lodash`` é o pacote, mesmo existindo uma pasta ``lodash`` no projeto.
- Só vale o alvo que algum arquivo do índice oferece (``path:<alvo>``). Alias que não casa com nada, ou casa e aponta para fora do
  índice, não vira aresta.

O que sobra da regra antiga: sem tsconfig no caminho, ou com tsconfig em que nenhum padrão casa, ``@/`` e ``~/`` valem contra a pasta
``src`` mais próxima acima de quem importa. É a convenção dos modelos de projeto, e quem indexa sem o tsconfig continua com ela.
Se um padrão casou, vale o tsconfig e a regra de ``src`` não entra: o ``@/*`` apontado para ``./app/*`` não vira ``src/``.

A consulta inversa (``Aliases.specifiers``: quem importa este arquivo?) faz o caminho contrário, do arquivo para os textos que o
levariam até ele, e só gera **candidatos**: ``graph._incoming`` confirma cada um pela ligação normal, como já faz com as demais chaves.
"""

from __future__ import annotations

import posixpath
import sqlite3
from dataclasses import dataclass, field

from knowledge.extract import tsconfig
from knowledge.structure import ALIAS_PREFIX, without_js_extension

PATH_PREFIX = "path:"
_SRC = "src"
_ROOT_ALIASES = ("@/", "~/")


@dataclass
class _Config:
    path: str
    folder: str
    base: str | None = None
    paths: dict[str, list[str]] = field(default_factory=dict)
    extends: list[str] = field(default_factory=list)


@dataclass(frozen=True)
class _Effective:
    """A configuração depois do ``extends``: o ``baseUrl`` final e os padrões, com a pasta que serve de raiz aos alvos."""

    base: str | None
    paths: dict[str, list[str]]
    root: str

    def key(self, raw: str, capture: str | None = None) -> str | None:
        joined = _join(self.root, raw.replace("*", capture, 1) if capture is not None else raw)
        return None if joined is None else without_js_extension(joined)


_EMPTY = _Effective(None, {}, "")


class Aliases:
    def __init__(self, configs: dict[str, _Config]) -> None:
        self.configs = configs
        self._folders: dict[str, list[str]] = {}
        for path in sorted(configs, key=_preference):
            self._folders.setdefault(configs[path].folder, []).append(path)
        self._memo: dict[str, _Effective] = {}

    @classmethod
    def load(cls, conn: sqlite3.Connection) -> "Aliases":
        configs: dict[str, _Config] = {}
        rows = conn.execute("SELECT path, key, scope FROM provides WHERE key >= ? AND key < ?", (tsconfig.KEY_FROM, tsconfig.KEY_TO))
        for path, key, scope in rows:
            config = configs.setdefault(path, _Config(path, posixpath.dirname(path)))
            if key == tsconfig.BASE:
                config.base = scope
            elif key == tsconfig.EXTENDS:
                config.extends.append(scope)
            elif key.startswith(tsconfig.PATHS):
                config.paths.setdefault(key[len(tsconfig.PATHS):], []).append(scope)
        for config in configs.values():
            config.extends = _ordered(config.extends)
            config.paths = {pattern: _ordered(targets) for pattern, targets in config.paths.items()}
        return cls(configs)

    def candidates(self, source: str, specifier: str) -> list[str]:
        """As chaves ``path:`` que o import pode ser, em ordem de preferência; quem chama fica com a primeira que algum arquivo oferece."""
        keys: list[str] = []
        matched = False
        for config in self._governing(source):
            effective = self._effective(config)
            found = _best_pattern(effective.paths, specifier)
            if found is not None:
                matched = True
                pattern, capture = found
                keys.extend(self._keys(effective, effective.paths[pattern], capture))
            if effective.base is not None:
                joined = _join(effective.base, specifier)
                if joined is not None:
                    keys.append(PATH_PREFIX + without_js_extension(joined))
        if not matched:
            fallback = _source_root(source, specifier)
            if fallback:
                keys.append(PATH_PREFIX + fallback)
        return list(dict.fromkeys(keys))

    def specifiers(self, path_keys: list[str]) -> list[str]:
        """Os textos de import (``ts:...``) que levariam a algum destes arquivos. Candidatos: ``graph`` confirma cada um pela ligação."""
        found: list[str] = []
        for key in path_keys:
            if not key.startswith(PATH_PREFIX):
                continue
            target = key[len(PATH_PREFIX):]
            for path in self.configs:
                effective = self._effective(self.configs[path])
                for pattern, raws in effective.paths.items():
                    for raw in raws:
                        text = _reverse(effective, pattern, raw, target)
                        if text is not None:
                            found.append(text)
                if effective.base is not None:
                    text = _relative_to(effective.base, target)
                    if text:
                        found.append(text)
            parts = target.split("/")
            for index, part in enumerate(parts[:-1]):
                if part == _SRC:
                    found.extend(f"{prefix}{'/'.join(parts[index + 1:])}" for prefix in _ROOT_ALIASES)
        return [ALIAS_PREFIX + text for text in dict.fromkeys(found)]

    def _governing(self, source: str) -> list[_Config]:
        folder = posixpath.dirname(source)
        while True:
            if folder in self._folders:
                return [self.configs[path] for path in self._folders[folder]]
            if not folder:
                return []
            folder = posixpath.dirname(folder)

    def _effective(self, config: _Config, trail: tuple[str, ...] = ()) -> _Effective:
        if config.path in self._memo:
            return self._memo[config.path]
        base, paths, root = None, {}, config.folder
        for parent in config.extends:
            # Um ciclo de ``extends`` (a.json herda de b.json que herda de a.json) é erro do tsc; aqui só não gira.
            if parent in self.configs and parent not in trail and parent != config.path:
                inherited = self._effective(self.configs[parent], (*trail, config.path))
                base = inherited.base if inherited.base is not None else base
                if inherited.paths:
                    paths, root = inherited.paths, inherited.root
        if config.base is not None:
            base = config.base
        if config.paths:
            paths, root = config.paths, config.folder
        effective = _Effective(base, paths, base if base is not None else root)
        self._memo[config.path] = effective
        return effective

    def _keys(self, effective: _Effective, raws: list[str], capture: str) -> list[str]:
        keys = []
        for raw in raws:
            target = effective.key(raw, capture if "*" in raw else None)
            if target is not None:
                keys.append(PATH_PREFIX + target)
        return keys


def _preference(path: str) -> tuple[int, str]:
    name = path.rsplit("/", 1)[-1]
    return (0 if name == "tsconfig.json" else 1 if name == "jsconfig.json" else 2, path)


def _ordered(entries: list[str]) -> list[str]:
    """``"<posição>:<texto>"`` de volta à ordem escrita, sem a posição."""
    ranked = []
    for entry in entries:
        position, _, text = entry.partition(":")
        ranked.append((int(position) if position.isdigit() else 0, text))
    return [text for _, text in sorted(ranked)]


def _join(folder: str, relative: str) -> str | None:
    joined = posixpath.normpath(posixpath.join(folder, relative))
    if joined == ".":
        return ""
    return None if joined == ".." or joined.startswith("../") else joined


def _best_pattern(paths: dict[str, list[str]], specifier: str) -> tuple[str, str] | None:
    """O padrão de ``paths`` que casa com o texto e a parte que o ``*`` cobriu; o de maior prefixo vence, e o exato vence todos."""
    best: tuple[int, str, str] | None = None
    for pattern in paths:
        star = pattern.find("*")
        if star < 0:
            if pattern == specifier:
                return pattern, ""
            continue
        prefix, suffix = pattern[:star], pattern[star + 1 :]
        if len(specifier) >= len(prefix) + len(suffix) and specifier.startswith(prefix) and specifier.endswith(suffix):
            if best is None or len(prefix) > best[0]:
                best = (len(prefix), pattern, specifier[len(prefix) : len(specifier) - len(suffix)])
    return None if best is None else (best[1], best[2])


def _reverse(effective: _Effective, pattern: str, raw: str, target: str) -> str | None:
    """O texto de import que um padrão de ``paths`` faria chegar ao alvo, ou ``None`` se o alvo não é dele."""
    joined = _join(effective.root, raw)
    if joined is None:
        return None
    joined = without_js_extension(joined)
    star = joined.find("*")
    if star < 0:
        return pattern if "*" not in pattern and joined == target else None
    prefix, suffix = joined[:star], joined[star + 1 :]
    if "*" not in pattern or not target.startswith(prefix) or not target.endswith(suffix) or len(target) < len(prefix) + len(suffix):
        return None
    return pattern.replace("*", target[len(prefix) : len(target) - len(suffix)], 1)


def _relative_to(base: str, target: str) -> str | None:
    if not base:
        return target
    return target[len(base) + 1 :] if target.startswith(base + "/") else None


def _source_root(source: str, specifier: str) -> str | None:
    """A regra de antes do tsconfig: ``@/x`` e ``~/x`` são ``x`` sob a pasta ``src`` mais próxima acima de quem importa."""
    if not specifier.startswith(_ROOT_ALIASES):
        return None
    parts = posixpath.dirname(source).split("/")
    if _SRC not in parts:
        return None
    root = "/".join(parts[: len(parts) - parts[::-1].index(_SRC)])
    joined = _join(root, specifier[2:])
    return None if joined is None else without_js_extension(joined)


__all__ = ["PATH_PREFIX", "Aliases"]
