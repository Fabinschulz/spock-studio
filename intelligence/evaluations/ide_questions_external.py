"""Perguntas sobre um projeto qualquer no disco (o segundo projeto da PB-8), sem copiá-lo para o repositório.

O dataset do projeto real fica numa pasta local, fora do repositório (ele fala de código que pode ser de terceiros ou privado). Este
módulo define o formato, valida o arquivo e monta as fontes do índice com as mesmas regras do motor; quem mede é
``ide_questions_vector.py --external``.

Uso: ``python intelligence/evaluations/ide_questions_external.py DATASET --root PASTA_DO_PROJETO``. Sem dependências, sem modelo e
sem rede: só confere o arquivo contra o que o índice leria da pasta.
"""

from __future__ import annotations

import argparse
import json
import re
import subprocess
import sys
from pathlib import Path
from typing import Any

if __package__ in (None, ""):
    sys.path.insert(0, str(Path(__file__).resolve().parents[1]))

from evaluations.project_recall import project_sources  # noqa: E402

SCHEMA = "rag.ide-questions.external.v1"
TEMPLATE = Path(__file__).resolve().parent / "datasets" / "ide-questions-external.template.json"
TEMPLATE_ROOT = Path(__file__).resolve().parent / "datasets" / "ide-project" / "files"
# O projeto real só tem arquivos: versão, atividade, conhecimento aprovado e biblioteca são documentos que o motor monta e que só
# o projeto sintético simula. Decisão e histórico valem quando a resposta mora num arquivo (ADR, CHANGELOG, documentação).
TYPES = ("structure", "impact", "history", "decision", "convention")
NOT_APPLICABLE = ("release", "library")
PROJECT_ID = "p-0e0000000001"
_ID = re.compile(r"^[a-z0-9][a-z0-9-]{1,63}$")
_STACK = re.compile(r"^[a-z0-9-]{1,40}$")
_TOP_LEVEL = {"schema", "description", "project", "cases"}
_CASE_FIELDS = {"id", "type", "question", "expect", "reject", "focus", "note"}


def load(path: Path) -> dict[str, Any]:
    return json.loads(Path(path).read_text(encoding="utf-8"))


def tracked_files(root: Path) -> set[str] | None:
    """Os arquivos que o git do projeto conhece; ``None`` quando a pasta não é um repositório git."""
    try:
        listed = subprocess.run(["git", "-C", str(root), "ls-files"], capture_output=True, text=True, check=True).stdout
    except (OSError, subprocess.CalledProcessError):
        return None
    return {line for line in listed.split("\n") if line}


def indexable_files(root: Path) -> set[str]:
    """O que o índice lê da pasta: as regras de fonte do motor, as mesmas do Spock (``project_sources``)."""
    return {source["path"] for source in project_sources(root)}


def stacks_of(document: dict[str, Any]) -> tuple[str, ...]:
    return tuple(document.get("project", {}).get("stacks", ()))


def problems(document: Any, tracked: set[str] | None, indexable: set[str] | None) -> list[str]:
    """Tudo o que impede o dataset de medir de verdade. Lista vazia: pode rodar.

    ``tracked`` e ``indexable`` vêm da pasta do projeto (``tracked_files`` e ``indexable_files``); sem eles a existência dos
    arquivos não é conferida, e só a forma do arquivo é.
    """
    if not isinstance(document, dict):
        return ["o arquivo precisa ser um objeto JSON com schema, project e cases"]
    found: list[str] = []
    if document.get("schema") != SCHEMA:
        found.append(f"schema deve ser {SCHEMA!r}, veio {document.get('schema')!r}")
    found += [f"campo desconhecido no topo: {key}" for key in sorted(set(document) - _TOP_LEVEL)]
    found += _project_problems(document.get("project"))
    cases = document.get("cases")
    if not isinstance(cases, list) or not cases:
        return [*found, "cases precisa ser uma lista com ao menos uma pergunta"]
    ids = [case.get("id") for case in cases if isinstance(case, dict)]
    found += [f"id repetido: {case_id}" for case_id in sorted({case_id for case_id in ids if isinstance(case_id, str) and ids.count(case_id) > 1})]
    questions = [" ".join(str(case.get("question", "")).lower().split()) for case in cases if isinstance(case, dict)]
    for position, case in enumerate(cases, start=1):
        found += _case_problems(case, position, tracked, indexable)
        if isinstance(case, dict) and questions.count(" ".join(str(case.get("question", "")).lower().split())) > 1 and case.get("question"):
            found.append(f"{_label(case, position)}: pergunta repetida")
    return found


def _project_problems(project: Any) -> list[str]:
    if not isinstance(project, dict):
        return ["project precisa ser um objeto com name e, se quiser, stacks"]
    found = [f"campo desconhecido em project: {key}" for key in sorted(set(project) - {"name", "stacks"})]
    if not isinstance(project.get("name"), str) or not project["name"].strip():
        found.append("project.name vazio")
    stacks = project.get("stacks", [])
    if not isinstance(stacks, list) or any(not isinstance(item, str) or not _STACK.match(item) for item in stacks):
        found.append("project.stacks precisa ser uma lista de ids em minúsculas (por exemplo dotnet, react), ou ficar de fora")
    return found


def _label(case: dict, position: int) -> str:
    return str(case.get("id")) if isinstance(case.get("id"), str) and case["id"] else f"pergunta #{position}"


def _case_problems(case: Any, position: int, tracked: set[str] | None, indexable: set[str] | None) -> list[str]:
    if not isinstance(case, dict):
        return [f"pergunta #{position}: precisa ser um objeto"]
    label = _label(case, position)
    found = [f"{label}: campo desconhecido {key!r} (campos: {', '.join(sorted(_CASE_FIELDS))})" for key in sorted(set(case) - _CASE_FIELDS)]
    if not isinstance(case.get("id"), str) or not _ID.match(case["id"]):
        found.append(f"{label}: id precisa ter 2 a 64 caracteres entre letras minúsculas, dígitos e hífen")
    kind = case.get("type")
    if kind in NOT_APPLICABLE:
        found.append(f"{label}: o tipo {kind!r} depende de documentos que só o projeto sintético tem; use um de {', '.join(TYPES)}")
    elif kind not in TYPES:
        found.append(f"{label}: tipo desconhecido {kind!r}; use um de {', '.join(TYPES)}")
    question = case.get("question")
    if not isinstance(question, str) or not question.strip():
        found.append(f"{label}: pergunta vazia")
    elif not any(char.isalpha() for char in question):
        found.append(f"{label}: a pergunta não tem texto")
    expect, reject = case.get("expect"), case.get("reject", [])
    if not isinstance(expect, list) or not expect:
        found.append(f"{label}: expect precisa ser uma lista com ao menos um arquivo")
        expect = []
    if not isinstance(reject, list):
        found.append(f"{label}: reject precisa ser uma lista (pode ficar de fora)")
        reject = []
    for field, refs in (("expect", expect), ("reject", reject)):
        for ref in refs:
            found += _ref_problems(label, field, ref, tracked, indexable)
    if all(isinstance(ref, str) for ref in (*expect, *reject)) and set(expect) & set(reject):
        found.append(f"{label}: o mesmo arquivo é esperado e recusado")
    if len({ref for ref in expect if isinstance(ref, str)}) != len(expect):
        found.append(f"{label}: expect repete um arquivo")
    focus = case.get("focus")
    if focus is not None:
        found += _ref_problems(label, "focus", focus, tracked, indexable)
    if "note" in case and not isinstance(case["note"], str):
        found.append(f"{label}: note precisa ser texto")
    return found


def _ref_problems(label: str, field: str, ref: Any, tracked: set[str] | None, indexable: set[str] | None) -> list[str]:
    if not isinstance(ref, str) or not ref.strip():
        return [f"{label}: {field} tem um item que não é texto"]
    if ref.startswith("@"):
        return [f"{label}: {field} {ref!r} é um documento virtual do motor; num projeto real só há arquivos"]
    if "\\" in ref or ref.startswith("/") or ".." in ref.split("/"):
        return [f"{label}: {field} {ref!r} precisa ser caminho relativo à raiz do projeto, com barra normal"]
    if indexable is None and tracked is None:
        return []
    if tracked is not None and ref not in tracked:
        return [f"{label}: {field} inexistente no projeto (o git não conhece o arquivo): {ref}"]
    if indexable is not None and ref not in indexable:
        return [f"{label}: {field} existe mas o índice não o lê (extensão ou pasta bloqueada, arquivo vazio ou binário): {ref}"]
    return []


def validate(path: Path, root: Path | None) -> list[str]:
    """Lê o arquivo e o confere contra a pasta do projeto (``root``); sem ``root``, só a forma."""
    try:
        document = load(path)
    except (OSError, json.JSONDecodeError) as ex:
        return [f"não consegui ler {path}: {ex}"]
    tracked = indexable = None
    if root is not None:
        tracked = tracked_files(root)
        if tracked is None:
            return [f"{root} não é um repositório git: o índice lê os arquivos que o git do projeto conhece"]
        indexable = indexable_files(root)
    return problems(document, tracked, indexable)


def _main(argv: list[str]) -> int:
    parser = argparse.ArgumentParser(description="Valida um dataset de perguntas de um projeto qualquer no disco.")
    parser.add_argument("dataset", type=Path)
    parser.add_argument("--root", type=Path, help="pasta do projeto (um repositório git); sem ela só a forma do arquivo é conferida")
    args = parser.parse_args(argv)
    found = validate(args.dataset, args.root)
    for problem in found:
        print(f"erro: {problem}")
    if not found:
        where = f"contra os arquivos de {args.root}" if args.root else "só a forma (passe --root para conferir os arquivos)"
        print(f"ok: {len(load(args.dataset)['cases'])} perguntas, {where}")
    return 1 if found else 0


if __name__ == "__main__":
    sys.exit(_main(sys.argv[1:]))
