"""A segunda fase da leitura: junta o que cada arquivo declara e resolve os caminhos com o projeto inteiro (as constantes de todos os arquivos e a lista de arquivos)."""

from __future__ import annotations

import posixpath
from collections.abc import Iterable
from dataclasses import replace

from knowledge.surface import nextjs
from knowledge.surface.records import (
    APPENDS,
    AUTO_ROUTE,
    BY_FILE,
    CONSTANT,
    LITERAL,
    MAX_KEY_CHARS,
    RELATIVE_TARGET,
    Declaration,
    FileSurface,
    SurfaceItem,
    Written,
)
from knowledge.surface.source import append, join, normalize


def link(files: Iterable[FileSurface], known: set[str]) -> list[SurfaceItem]:
    """A segunda fase: resolve cada caminho com as constantes de todos os arquivos e cada componente com os arquivos do projeto (``known``)."""
    items = [item for _, item in linked(files, known)]
    items.sort(key=lambda item: (item.file, item.line, item.path or ""))
    return items


def linked(files: Iterable[FileSurface], known: set[str]) -> list[tuple[str, SurfaceItem]]:
    """Como ``link``, na ordem dos arquivos e com a chave de cada declaração dentro do arquivo dela (``keys``)."""
    read_files = list(files)
    constants = _merge_constants(found.constants for found in read_files)
    screens = _screens(read_files)
    items: list[tuple[str, SurfaceItem]] = []
    for found in read_files:
        folder = posixpath.dirname(found.path)
        for key, declaration in zip(keys(found.declarations), found.declarations, strict=True):
            # O que o arquivo de uma rota por arquivo escreve (os verbos) só vira ponto de entrada se o projeto confirmar a pasta: é ``nextjs.linked``.
            if declaration.framework not in BY_FILE:
                items.append((key, _item(found.path, folder, declaration, constants, known, screens)))
    items.extend(nextjs.linked(read_files, known))
    return items


def keys(declarations: list[Declaration]) -> list[str]:
    """
    O nome de cada declaração dentro do arquivo, estável enquanto o que está escrito não muda: o verbo (ou o tipo) e o caminho como foi
    escrito, com as constantes entre chaves. Não leva a linha: mover a rota de lugar no arquivo não a torna outra. Duas iguais ganham ``#2``, ``#3``.
    """
    found: list[str] = []
    seen: dict[str, int] = {}
    for declaration in declarations:
        pieces = [*declaration.parents, *([declaration.own] if declaration.own is not None else [])]
        if all(piece.parts is not None and all(kind == LITERAL for kind, _ in piece.parts) for piece in pieces):
            value = "/"
            for piece in pieces:
                value = _combine(declaration)(value, "".join(text for _, text in piece.parts or ()))
            spelled = normalize(value)
        else:
            spelled = "/".join(_spelled(piece) for piece in pieces)
        key = f"{declaration.method or declaration.kind} {spelled}"[:MAX_KEY_CHARS]
        seen[key] = seen.get(key, 0) + 1
        found.append(key if seen[key] == 1 else f"{key} #{seen[key]}")
    return found


def _spelled(written: Written) -> str:
    if written.parts is None:
        return "{" + " ".join(written.text.split()) + "}"
    return "".join(text if kind == LITERAL else "{" + text + "}" for kind, text in written.parts)


def _item(path: str, folder: str, declaration: Declaration, constants: dict[str, str | None], known: set[str], screens: dict[str, str | None]) -> SurfaceItem:
    value, blamed = _resolve(declaration, constants)
    module = None
    if declaration.lazy is not None:
        module = _module_path(folder, declaration.lazy, known) or declaration.lazy
    else:
        for specifier in declaration.modules:
            module = _module_path(folder, specifier, known) or module
    if module is None and declaration.framework == AUTO_ROUTE and declaration.component is not None:
        module = screens.get(declaration.component)
    target = _value(declaration.target, constants) if declaration.target is not None else None
    if target is not None and declaration.framework in RELATIVE_TARGET and not target.startswith("/"):
        outer = _resolve(replace(declaration, own=None), constants)[0]
        target = join(outer, target) if outer is not None else None
    return SurfaceItem(
        kind=declaration.kind,
        framework=declaration.framework,
        path=normalize(value) if value is not None else None,
        file=path,
        line=declaration.line,
        method=declaration.method,
        resolved=value is not None,
        expression=None if value is not None or blamed is None else blamed.text,
        component=declaration.component,
        module=module,
        target=normalize(target) if target else None,
        partial=declaration.partial,
        evidence=declaration.evidence,
    )


def _resolve(declaration: Declaration, constants: dict[str, str | None]) -> tuple[str | None, Written | None]:
    """O caminho inteiro, ou ``None`` com o pedaço escrito que não resolveu."""
    value = "/"
    for parent in declaration.parents:
        part = _value(parent, constants)
        if part is None:
            return None, declaration.own if declaration.blames_own else parent
        value = _combine(declaration)(value, part)
    if declaration.own is not None:
        part = _value(declaration.own, constants)
        if part is None:
            return None, declaration.own
        value = _combine(declaration)(value, part)
    return value, None


def _combine(declaration: Declaration):
    return append if declaration.framework in APPENDS else join


def _value(written: Written, constants: dict[str, str | None]) -> str | None:
    if written.parts is None:
        return None
    value = ""
    for kind, text in written.parts:
        if kind == CONSTANT:
            found = constants.get(text)
            if found is None:
                return None
            value += found
        else:
            value += text
    return value


def _screens(files: list[FileSurface]) -> dict[str, str | None]:
    """A rota gerada e o arquivo da tela que a gera; o mesmo nome em dois arquivos fica sem arquivo (ninguém sabe qual o roteador usa)."""
    found: dict[str, str | None] = {}
    for file in files:
        for name in file.screens:
            found[name] = file.path if name not in found else None
    return found


def _merge_constants(per_file: Iterable[dict[str, str | None]]) -> dict[str, str | None]:
    """O mesmo nome com valores diferentes (ou sem valor em algum arquivo) vira ``None``: ninguém sabe qual é o que a rota usa."""
    found: dict[str, str | None] = {}
    for constants in per_file:
        for name, value in constants.items():
            found[name] = value if found.get(name, value) == value else None
    return found


def _module_path(folder: str, specifier: str, known: set[str]) -> str | None:
    if specifier.startswith(("./", "../")):
        base = posixpath.normpath(posixpath.join(folder, specifier))
    elif specifier.startswith(("@/", "~/")):
        parts = folder.split("/")
        if "src" not in parts:
            return None
        root = "/".join(parts[: len(parts) - parts[::-1].index("src")])
        base = posixpath.normpath(posixpath.join(root, specifier[2:]))
    else:
        return None
    for suffix in ("", ".tsx", ".ts", ".jsx", ".js", "/index.tsx", "/index.ts", "/index.jsx", "/index.js"):
        if base + suffix in known:
            return base + suffix
    return None
