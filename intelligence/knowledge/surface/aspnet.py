"""ASP.NET lido de um arquivo: Minimal API (``MapGet`` e os demais, com ``MapGroup``) e controllers com atributo."""

from __future__ import annotations

import re

from knowledge.surface.records import ASPNET_CONTROLLER, ASPNET_MINIMAL, ENDPOINT, LITERAL, Declaration, Written
from knowledge.surface.source import PLACEHOLDER, Source, append, normalize, shallow

_MAP_VERB = re.compile(r"\.\s*Map(?P<verb>Get|Post|Put|Delete|Patch)\s*\(\s*(?:\"(?P<lit>\d+)\"|(?P<expr>[^,\"()]+?)\s*[,)])")
_MAP_METHODS = re.compile(r"\.\s*MapMethods\s*\(\s*\"(?P<lit>\d+)\"\s*,\s*(?:new\s*(?:string)?\s*\[\s*\]\s*)?[\[{](?P<verbs>[^\]}]*)[\]}]")
_MAP_GROUP = re.compile(r"\.\s*MapGroup\s*\(\s*\"(?P<lit>\d+)\"")
_GROUP_ASSIGN = re.compile(
    r"(?:\b(?:var|RouteGroupBuilder|IEndpointRouteBuilder)\s+)?(?P<name>\w+)\s*=\s*(?P<rhs>[^;=]*?\bMapGroup\b[^;]*);"
)
_ROOT_VARIABLE = re.compile(r"\s*(?:[\w<>]+\s+\w+\s*=\s*|\w+\s*=\s*)?(?P<root>\w+)")
_BUILDER_PARAMETER = re.compile(r"\b(?:RouteGroupBuilder|IEndpointRouteBuilder|WebApplication)\s+(?P<name>\w+)")
_CS_CLASS = re.compile(r"\bclass\s+(?P<name>\w+)(?P<header>[^{;]*)\{")
_CS_ROUTE = re.compile(r"\bRoute\s*\(\s*\"(?P<lit>\d+)\"")
_CS_ATTRIBUTE = re.compile(r"\b(?P<name>Http(?:Get|Post|Put|Delete|Patch|Head|Options)|Route|NonAction)\b(?:\s*\(\s*\"(?P<lit>\d+)\")?")
_CS_TOKEN_SEQUENCE = re.compile(
    r"\[(?P<attr>[^\[\]]*)\]|(?P<bound>[;{}])|(?P<name>[A-Za-z_]\w*)\s*(?:<[^<>()]*(?:<[^<>()]*>[^<>()]*)*>)?\s*\("
)
_CS_CONTROLLER_BASE = re.compile(r"\b(?:ControllerBase|Controller|ApiController)\b")


def declare(source: Source, items: list[Declaration]) -> None:
    _aspnet_minimal(source, items)
    _aspnet_controllers(source, items)


def _aspnet_endpoint(
    source: Source,
    position: int,
    framework: str,
    method: str | None,
    path: str | None,
    expression: str | None,
    handler: str | None = None,
    partial: bool = False,
) -> Declaration:
    line = source.line_of(position)
    if path is not None:
        normalized = normalize(path)
        own = Written(normalized, ((LITERAL, normalized),))
    else:
        own = Written(expression or "")
    return Declaration(
        kind=ENDPOINT, framework=framework, line=line, method=method, own=own, component=handler, partial=partial, evidence=source.evidence(line)
    )


def _statement_start(masked: str, position: int) -> int:
    return max(masked.rfind(char, 0, position) for char in ";{}") + 1


def _group_prefixes(source: Source) -> dict[str, str]:
    found: dict[str, str] = {}
    for match in _GROUP_ASSIGN.finditer(source.masked):
        found[match.group("name")] = _chain_prefix(source, match.group("rhs"), found)
    return found


def _chain_prefix(source: Source, text: str, groups: dict[str, str]) -> str:
    root = _ROOT_VARIABLE.match(text)
    prefix = groups.get(root.group("root"), "") if root else ""
    for group in _MAP_GROUP.finditer(text):
        prefix = append(prefix, source.literal(group.group("lit"))[0])
    return prefix


def _aspnet_minimal(source: Source, items: list[Declaration]) -> None:
    masked = source.masked
    if ".Map" not in masked:
        return
    groups = _group_prefixes(source)
    parameters = {match.group("name") for match in _BUILDER_PARAMETER.finditer(masked)}

    def context(position: int) -> tuple[str, bool]:
        before = masked[_statement_start(masked, position) : position]
        root = _ROOT_VARIABLE.match(before)
        name = root.group("root") if root else ""
        return _chain_prefix(source, before, groups), name in parameters and name not in groups

    for match in _MAP_VERB.finditer(masked):
        prefix, partial = context(match.start())
        verb = match.group("verb").upper()
        if match.group("lit") is not None:
            text, dynamic = source.literal(match.group("lit"))
            path = None if dynamic else append(prefix, text)
            items.append(_aspnet_endpoint(source, match.start(), ASPNET_MINIMAL, verb, path, text if dynamic else None, partial=partial))
        else:
            items.append(_aspnet_endpoint(source, match.start(), ASPNET_MINIMAL, verb, None, match.group("expr").strip(), partial=partial))
    for match in _MAP_METHODS.finditer(masked):
        prefix, partial = context(match.start())
        text, dynamic = source.literal(match.group("lit"))
        path = None if dynamic else append(prefix, text)
        for verb in PLACEHOLDER.findall(match.group("verbs")):
            items.append(
                _aspnet_endpoint(
                    source, match.start(), ASPNET_MINIMAL, source.literal(verb)[0].upper(), path, text if dynamic else None, partial=partial
                )
            )


def _aspnet_controllers(source: Source, items: list[Declaration]) -> None:
    masked, pairs = source.masked, source.pairs
    for match in _CS_CLASS.finditer(masked):
        opening = match.end() - 1
        closing = pairs.get(opening)
        if closing is None:
            continue
        before = masked[_statement_start(masked, match.start()) : match.start()]
        name = match.group("name")
        controller = (
            name.endswith("Controller") or _CS_CONTROLLER_BASE.search(match.group("header")) or re.search(r"\bApiController\b", before)
        )
        if not controller or re.search(r"\babstract\b", before):
            continue
        base = re.sub(r"Controller$", "", name)
        route = _CS_ROUTE.search(before)
        class_template = source.literal(route.group("lit"))[0] if route else None
        body = shallow(masked, pairs, opening, closing, "{")
        _controller_actions(source, body, opening + 1, base, class_template, items)


def _controller_actions(
    source: Source, body: str, offset: int, controller: str, class_template: str | None, items: list[Declaration]
) -> None:
    pending: list[re.Match] = []
    chunk_start = 0
    position = 0
    while True:
        match = _CS_TOKEN_SEQUENCE.search(body, position)
        if match is None:
            return
        if match.group("attr") is not None:
            pending.extend(_CS_ATTRIBUTE.finditer(match.group("attr")))
            chunk_start = match.end()
            position = match.end()
        elif match.group("bound") is not None:
            pending, chunk_start, position = [], match.end(), match.end()
        else:
            modifiers = body[chunk_start : match.start()]
            closing = source.pairs.get(offset + match.end() - 1)
            position = max(match.end(), closing - offset + 1) if closing is not None else match.end()
            attributes, pending = pending, []
            chunk_start = position
            if not re.search(r"\bpublic\b", modifiers) or any(a.group("name") == "NonAction" for a in attributes):
                continue
            action = match.group("name")
            route = next((a for a in attributes if a.group("name") == "Route"), None)
            for attribute in attributes:
                if not attribute.group("name").startswith("Http"):
                    continue
                template = attribute.group("lit") if attribute.group("lit") is not None else (route.group("lit") if route else None)
                items.append(
                    _action_item(
                        source, offset + match.start(), controller, action, attribute.group("name")[4:].upper(), template, class_template
                    )
                )
            if route and not any(a.group("name").startswith("Http") for a in attributes):
                items.append(_action_item(source, offset + match.start(), controller, action, None, route.group("lit"), class_template))


def _action_item(
    source: Source, position: int, controller: str, action: str, method: str | None, template: str | None, class_template: str | None
) -> Declaration:
    action_text = source.literal(template)[0] if template is not None else None
    class_text = _tokens(class_template, controller, action) if class_template is not None else None
    if action_text is not None:
        action_text = _tokens(action_text, controller, action)
    if action_text is not None and (action_text.startswith(("/", "~/"))):
        path = action_text
    elif class_text is not None:
        path = f"{class_text}/{action_text}" if action_text else class_text
    elif action_text is not None:
        path = action_text
    else:
        path = f"{controller}/{action}"
    return _aspnet_endpoint(
        source,
        position,
        ASPNET_CONTROLLER,
        method,
        path,
        None,
        handler=f"{controller}Controller.{action}",
        partial=class_template is None and action_text is None,
    )


def _tokens(template: str, controller: str, action: str) -> str:
    return template.replace("[controller]", controller).replace("[action]", action)
