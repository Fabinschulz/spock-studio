"""React Router lido de um arquivo: rotas em objeto (``createBrowserRouter``, ``RouteObject``) e em ``<Route>``."""

from __future__ import annotations

import re

from knowledge.surface.records import LAYOUT, LITERAL, PAGE, REACT_ROUTER, REDIRECT, Declaration, Written
from knowledge.surface.source import Source, as_written, shallow

ROUTER_FILE = re.compile(
    r"react-router|createBrowserRouter|createHashRouter|createMemoryRouter|createRoutesFromElements|\bRouteObject\b|<Route\b"
)
_ROUTE_KEYS = re.compile(r"(?<![\w.])(?:element|Component|lazy|children|index|loader|errorElement|action)\s*:")
_PATH_KEY = re.compile(r"(?<![\w.])path\s*:\s*(?P<expr>[^,\n]+?)\s*(?:,|$)", re.MULTILINE)
_INDEX_KEY = re.compile(r"(?<![\w.])index\s*:\s*true\b")
_CHILDREN_KEY = re.compile(r"(?<![\w.])children\s*:")
_NAVIGATE = re.compile(r'<Navigate\b[^>]*?\bto\s*=\s*(?:"(?P<lit>\d+)"|\{(?P<expr>[^{}]*)\})')
_ELEMENT_TAG = re.compile(r"(?<![\w.])element\s*:\s*<(?P<tag>[A-Z]\w*)")
_COMPONENT_KEY = re.compile(r"(?<![\w.])Component\s*:\s*(?P<name>[A-Z]\w*)")
_LAZY_IMPORT = re.compile(r'\bimport\s*\(\s*"(?P<lit>\d+)"\s*\)')
_JS_IMPORT = re.compile(r'\bimport\s+(?P<clause>[^;"]*?)\s*from\s*"(?P<lit>\d+)"')
_JSX_ROUTE = re.compile(r"<(?P<close>/?)Route\b")
_JSX_PATH = re.compile(r'\bpath\s*=\s*(?:"(?P<lit>\d+)"|\{(?P<expr>[^{}]*)\})')
_JSX_INDEX = re.compile(r"\bindex\b(?!\s*=\s*\{\s*false)")
_JSX_ELEMENT = re.compile(r"\belement\s*=\s*\{\s*<(?P<tag>[A-Z]\w*)")


def declare(source: Source, items: list[Declaration]) -> None:
    """As rotas que o arquivo declara, das duas formas. Um arquivo que só cita o roteador num comentário ou num texto não declara nada."""
    if ROUTER_FILE.search(source.masked):
        _react_objects(source, items)
        _react_jsx(source, items)


def _imports(source: Source) -> dict[str, tuple[str, ...]]:
    """Nome importado → os especificadores de onde ele vem, na ordem do arquivo. Qual deles leva a um arquivo do projeto é da segunda fase."""
    names: dict[str, tuple[str, ...]] = {}
    for match in _JS_IMPORT.finditer(source.masked):
        specifier = source.literal(match.group("lit"))[0]
        if not specifier.startswith(("./", "../", "@/", "~/")):
            continue
        clause = match.group("clause")
        default = re.match(r"\s*(\w+)", clause)
        if default and not clause.lstrip().startswith(("{", "*")):
            names[default.group(1)] = (*names.get(default.group(1), ()), specifier)
        for member in re.findall(r"\{([^}]*)\}", clause):
            for piece in member.split(","):
                alias = re.split(r"\s+as\s+", piece.strip())[-1].strip()
                if alias:
                    names[alias] = (*names.get(alias, ()), specifier)
    return names


def _route(source: Source, position: int, kind: str, parents: list[Written], own: Written | None, **extra: object) -> Declaration:
    line = source.line_of(position)
    return Declaration(kind=kind, framework=REACT_ROUTER, line=line, parents=tuple(parents), own=own, evidence=source.evidence(line), **extra)


def _redirect_target(source: Source, navigate: re.Match) -> Written:
    if navigate.group("lit"):
        text = source.literal(navigate.group("lit"))[0]
        return Written(text, ((LITERAL, text),))
    return as_written(navigate.group("expr") or "", source)


def _react_objects(source: Source, items: list[Declaration]) -> None:
    masked, pairs = source.masked, source.pairs
    objects = sorted(index for index, char in enumerate(masked) if char == "{" and index in pairs)
    parents: dict[int, int | None] = {}
    stack: list[int] = []
    for opening in objects:
        while stack and pairs[stack[-1]] < opening:
            stack.pop()
        parents[opening] = stack[-1] if stack else None
        stack.append(opening)

    details: dict[int, dict] = {}
    for opening in objects:
        closing = pairs[opening]
        own = shallow(masked, pairs, opening, closing, "{[")
        if not _ROUTE_KEYS.search(own):
            continue
        path = _PATH_KEY.search(own)
        index = _INDEX_KEY.search(own) is not None
        if path is None and not index:
            continue
        details[opening] = {
            "expression": path.group("expr") if path else None,
            "index": index,
            "children": _CHILDREN_KEY.search(own) is not None,
            "text": shallow(masked, pairs, opening, closing, "["),
        }
    imports = _imports(source)
    written = {opening: as_written(info["expression"], source) for opening, info in details.items() if info["expression"] is not None}

    for opening, info in details.items():
        chain: list[int] = []
        parent = parents[opening]
        while parent is not None:
            if parent in written:
                chain.append(parent)
            parent = parents[parent]
        text = info["text"]
        navigate = _NAVIGATE.search(text)
        component = _ELEMENT_TAG.search(text) or _COMPONENT_KEY.search(text)
        lazy = _LAZY_IMPORT.search(text)
        extra: dict[str, object] = {}
        if component:
            name = component.groupdict().get("tag") or component.groupdict().get("name")
            extra["component"] = name
            extra["modules"] = imports.get(name, ())
        if lazy:
            extra["lazy"] = source.literal(lazy.group("lit"))[0]
        if info["index"]:
            kind = PAGE
        elif navigate:
            kind = REDIRECT
        elif info["children"]:
            kind = LAYOUT
        else:
            kind = PAGE
        if navigate:
            extra = {"target": _redirect_target(source, navigate)}
        items.append(_route(source, opening, kind, [written[ancestor] for ancestor in reversed(chain)], written.get(opening), **extra))


def _react_jsx(source: Source, items: list[Declaration]) -> None:
    masked = source.masked
    imports = _imports(source)
    stack: list[dict] = []

    def declare(frame: dict, kind: str) -> Declaration:
        return _route(source, frame["position"], kind, frame["parents"], frame["own"], blames_own=True, **frame["extra"])

    for match in _JSX_ROUTE.finditer(masked):
        if match.group("close"):
            if not stack:
                continue
            frame = stack.pop()
            items.append(declare(frame, LAYOUT if frame["children"] else frame["kind"]))
            continue
        end, depth = match.end(), 0
        while end < len(masked):
            char = masked[end]
            if char == "{":
                depth += 1
            elif char == "}":
                depth -= 1
            elif char == ">" and depth <= 0:
                break
            end += 1
        tag = masked[match.end() : end]
        self_closing = tag.rstrip().endswith("/")
        parents = [frame["own"] for frame in stack if frame["own"] is not None]
        path = _JSX_PATH.search(tag)
        expression = None
        if path:
            expression = f'"{path.group("lit")}"' if path.group("lit") is not None else path.group("expr")
        navigate = _NAVIGATE.search(tag)
        extra: dict[str, object] = {}
        element = _JSX_ELEMENT.search(tag)
        if element:
            extra["component"] = element.group("tag")
            extra["modules"] = imports.get(element.group("tag"), ())
        kind = REDIRECT if navigate else PAGE
        if navigate:
            extra = {"target": _redirect_target(source, navigate)}
        if stack:
            stack[-1]["children"] = True
        frame = {
            "position": match.start(),
            "parents": parents,
            "own": as_written(expression, source) if expression else None,
            "children": False,
            "kind": kind,
            "extra": extra,
        }
        if self_closing:
            if path or _JSX_INDEX.search(tag):
                items.append(declare(frame, kind))
            continue
        stack.append(frame)
    # Uma tag aberta que nunca fechou é um arquivo que o texto não deixa ler direito: o que se sabe dela é o que está escrito.
    for frame in stack:
        items.append(declare(frame, frame["kind"]))
