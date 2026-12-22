"""Um conferidor de JSON Schema só com a biblioteca padrão, para o que os schemas da fronteira usam (os testes do motor rodam a validação completa).

Devolve a lista de erros em vez de lançar, para o teste dizer **onde** a resposta saiu do schema. Cobre ``$ref`` local, ``type``, ``enum``, ``const``, ``pattern``,
limites de número, texto e lista, ``required``, ``properties``, ``additionalProperties``, ``propertyNames``, ``items``, ``oneOf``, ``anyOf``, ``allOf``, ``not`` e ``if``/``then``.
"""

from __future__ import annotations

import re

_TYPES = {
    "object": lambda value: isinstance(value, dict),
    "array": lambda value: isinstance(value, list),
    "string": lambda value: isinstance(value, str),
    "integer": lambda value: isinstance(value, int) and not isinstance(value, bool),
    "number": lambda value: isinstance(value, (int, float)) and not isinstance(value, bool),
    "boolean": lambda value: isinstance(value, bool),
    "null": lambda value: value is None,
}


def errors(schema: dict, value: object) -> list[str]:
    return _check(schema, value, schema, "$")


def _check(schema: dict, value: object, root: dict, where: str) -> list[str]:
    if "$ref" in schema:
        target = root
        for part in schema["$ref"].removeprefix("#/").split("/"):
            target = target[part]
        return _check(target, value, root, where)
    found: list[str] = []
    kind = schema.get("type")
    if kind is not None and not any(_TYPES[name](value) for name in ([kind] if isinstance(kind, str) else kind)):
        return [f"{where}: tipo {kind}"]
    if "const" in schema and value != schema["const"]:
        found.append(f"{where}: const")
    if "enum" in schema and value not in schema["enum"]:
        found.append(f"{where}: enum")
    if isinstance(value, str):
        if "pattern" in schema and not re.search(schema["pattern"], value):
            found.append(f"{where}: pattern")
        found.extend(_bounds(schema, len(value), where, "minLength", "maxLength"))
    if isinstance(value, (int, float)) and not isinstance(value, bool):
        found.extend(_bounds(schema, value, where, "minimum", "maximum"))
    if isinstance(value, list):
        found.extend(_bounds(schema, len(value), where, "minItems", "maxItems"))
        if "items" in schema:
            for position, item in enumerate(value):
                found.extend(_check(schema["items"], item, root, f"{where}[{position}]"))
    if isinstance(value, dict):
        found.extend(_object(schema, value, root, where))
    found.extend(_combined(schema, value, root, where))
    return found


def _bounds(schema: dict, size: float, where: str, low: str, high: str) -> list[str]:
    found = []
    if low in schema and size < schema[low]:
        found.append(f"{where}: {low}")
    if high in schema and size > schema[high]:
        found.append(f"{where}: {high}")
    return found


def _object(schema: dict, value: dict, root: dict, where: str) -> list[str]:
    found = [f"{where}.{name}: obrigatório" for name in schema.get("required", []) if name not in value]
    properties = schema.get("properties", {})
    for name, item in value.items():
        if name in properties:
            found.extend(_check(properties[name], item, root, f"{where}.{name}"))
        elif schema.get("additionalProperties") is False:
            found.append(f"{where}.{name}: campo fora do schema")
        elif isinstance(schema.get("additionalProperties"), dict):
            found.extend(_check(schema["additionalProperties"], item, root, f"{where}.{name}"))
        if "propertyNames" in schema:
            found.extend(_check(schema["propertyNames"], name, root, f"{where}.{name}(nome)"))
    return found


def _combined(schema: dict, value: object, root: dict, where: str) -> list[str]:
    found: list[str] = []
    for item in schema.get("allOf", []):
        found.extend(_check(item, value, root, where))
    if "anyOf" in schema and not any(not _check(item, value, root, where) for item in schema["anyOf"]):
        found.append(f"{where}: anyOf")
    if "oneOf" in schema and sum(1 for item in schema["oneOf"] if not _check(item, value, root, where)) != 1:
        found.append(f"{where}: oneOf")
    if "not" in schema and not _check(schema["not"], value, root, where):
        found.append(f"{where}: not")
    if "if" in schema and not _check(schema["if"], value, root, where) and "then" in schema:
        found.extend(_check(schema["then"], value, root, where))
    return found
