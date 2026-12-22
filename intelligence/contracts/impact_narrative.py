"""A conferência do que o modelo escreve sobre o resultado do impacto: o texto só explica e ordena o que o motor devolveu.

O modelo recebe arquivos, testes e pontos cegos que o motor calculou, cada um por nome. Aqui nada que ele escreva entra no resultado se citar um arquivo,
um teste ou um tipo de ponto cego que não estava na lista que ele viu: a resposta é recusada, o agente pede de novo uma vez, e depois disso o resultado fica
sem a narrativa. Um arquivo escrito no texto livre também é conferido pelo nome (``mentions_unknown_file``); o que o texto diz de um módulo ou de uma pasta o
motor não consegue conferir, e por isso a narrativa sai marcada como texto do modelo.
"""

from __future__ import annotations

import re
from dataclasses import dataclass

from contracts.engineering import Rejected

NARRATIVE_SCHEMA = "engineering.impact.narrative.v1"
MAX_TEXT = 300
MAX_LOOK_FIRST = 8
MAX_TESTS_FIRST = 8
MAX_SPOTS = 5
MAX_EVIDENCE = 8
# Só nome de arquivo com extensão de código ou de configuração é conferido no texto livre: "v1.0" e "e.g." não são arquivos.
_EXTENSIONS = (
    "cs", "csproj", "ts", "tsx", "js", "jsx", "mjs", "py", "java", "kt", "go", "rs", "dart", "rb", "php", "json", "yml", "yaml", "md", "sql", "xml", "html", "css", "scss", "vue",
)
_FILE_TOKEN = re.compile(r"[\w./\\-]*\.(?:" + "|".join(_EXTENSIONS) + r")\b", re.IGNORECASE)


@dataclass(frozen=True)
class Known:
    """O que o modelo viu: só isto pode ser citado ou escrito por nome."""

    files: frozenset[str]
    tests: frozenset[str]
    spots: frozenset[str]

    @property
    def citable(self) -> frozenset[str]:
        return self.files | self.tests | self.spots


def mentions_unknown_file(text: str, known: Known) -> bool:
    """Verdadeiro quando o texto escreve o nome de um arquivo que o modelo não recebeu. O nome vale inteiro, por caminho final ou só pelo arquivo."""
    shown = known.files | known.tests
    for token in _FILE_TOKEN.findall(text):
        name = token.replace("\\", "/").removeprefix("./")
        if name and not any(path == name or path.endswith("/" + name) for path in shown):
            return True
    return False


def narrative_from_model(document: dict, known: Known) -> dict:
    """O que a resposta do modelo traz, já conferido: ``summary`` (texto e citações), ``lookFirst``, ``testsFirst`` e ``blindSpots``."""
    return {
        "summary": _summary(document.get("summary"), known),
        "lookFirst": _items(document.get("lookFirst"), "lookFirst", "file", known.files, known, MAX_LOOK_FIRST),
        "testsFirst": _items(document.get("testsFirst"), "testsFirst", "file", known.tests, known, MAX_TESTS_FIRST),
        "blindSpots": _items(document.get("blindSpots"), "blindSpots", "kind", known.spots, known, MAX_SPOTS),
    }


def _summary(value: object, known: Known) -> dict:
    if not isinstance(value, dict):
        raise Rejected("'summary' precisa ser um objeto com 'text' e 'evidence'.")
    text = _text(value.get("text"), known, "summary")
    if not text:
        raise Rejected("'summary' precisa de 'text'.")
    evidence = value.get("evidence", [])
    if not isinstance(evidence, list):
        raise Rejected("'summary.evidence' precisa ser uma lista de nomes da lista fornecida.")
    cited = [item for item in dict.fromkeys(evidence) if isinstance(item, str) and item in known.citable]
    if not cited:
        raise Rejected("'summary.evidence' precisa citar ao menos um arquivo, teste ou tipo de ponto cego da lista fornecida.")
    return {"text": text, "evidence": cited[:MAX_EVIDENCE]}


def _items(value: object, name: str, key: str, allowed: frozenset[str], known: Known, ceiling: int) -> list[dict]:
    if value is None:
        return []
    if not isinstance(value, list):
        raise Rejected(f"'{name}' precisa ser uma lista.")
    items: list[dict] = []
    for item in value:
        if not isinstance(item, dict) or not isinstance(item.get(key), str) or item[key] not in allowed:
            raise Rejected(f"Cada item de '{name}' precisa de '{key}' igual a um dos nomes da lista fornecida; nenhum nome novo vale.")
        reason = _text(item.get("reason"), known, name)
        if not reason:
            raise Rejected(f"Cada item de '{name}' precisa de 'reason'.")
        if all(existing[key] != item[key] for existing in items):
            items.append({key: item[key], "reason": reason})
    return items[:ceiling]


def _text(value: object, known: Known, name: str) -> str:
    text = " ".join(value.split())[:MAX_TEXT] if isinstance(value, str) else ""
    if text and mentions_unknown_file(text, known):
        raise Rejected(f"O texto de '{name}' escreve o nome de um arquivo que não está na lista fornecida. Cite só arquivos da lista.")
    return text
