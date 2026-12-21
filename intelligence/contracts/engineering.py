"""O grafo e os agentes com modelo validam a mesma saída: o que o modelo escreve só vira plano ou impacto se passar por
estas funções, e as chaves de comando, caminho e escrita nunca passam.
"""

from __future__ import annotations

import re
import unicodedata

FORBIDDEN = {"command", "commands", "executable", "arguments", "shell", "write", "path"}
AREAS = {"servico", "interface", "projeto"}
RISKS = {"sem-evidencia", "sem-stack"}

PLAN_SCHEMA = "engineering.plan.v1"
IMPACT_SCHEMA = "engineering.impact.v1"
MAX_STEPS = 16
MAX_STEP_EVIDENCE = 8
MAX_TITLE = 120
STEP_ID = re.compile(r"^[a-z][a-z0-9-]{0,31}$")


def step_slug(raw: object) -> str | None:
    """
    O id da etapa é só um rótulo: o modelo escreve "Ler_cobrança" ou um slug de 45 caracteres, e recusar o plano por isso o jogava fora.
    Vira minúsculas, sem acento, com hífen no lugar do resto e até 32 caracteres. ``None`` se não sobra um id válido (vazio, começa
    por número).
    """
    if not isinstance(raw, str):
        return None
    ascii_text = unicodedata.normalize("NFKD", raw).encode("ascii", "ignore").decode("ascii").lower()
    slug = re.sub(r"[^a-z0-9]+", "-", ascii_text).strip("-")[:32].rstrip("-")
    return slug if STEP_ID.match(slug) else None


def forbidden(value: object) -> bool:
    if isinstance(value, dict):
        return any(key in FORBIDDEN or forbidden(child) for key, child in value.items())
    if isinstance(value, list):
        return any(forbidden(item) for item in value)
    return False


# Os fatos do pacote do motor entram no prompt com este prefixo, mas o motor só confere citação contra o que a recuperação devolveu.
CONTEXT_PREFIX = "@context/"
CONTEXT_CITATION_DROPPED = "CONTEXT_CITATION_NOT_EVIDENCE"


def known_chunks(evidence: object) -> set[str]:
    """Os ``chunkId`` que a recuperação realmente devolveu: a única fonte válida de citação. Fato do pacote do motor não é."""
    known: set[str] = set()
    if isinstance(evidence, list):
        for item in evidence:
            if isinstance(item, dict) and isinstance(item.get("chunkId"), str) and not item["chunkId"].startswith(CONTEXT_PREFIX):
                known.add(item["chunkId"])
    return known


def _is_context_ref(ref: object) -> bool:
    return isinstance(ref, str) and ref.strip().removeprefix("[").lstrip().startswith(CONTEXT_PREFIX)


def strip_context_citations(document: dict) -> int:
    """
    O modelo vê os fatos do pacote e pode citá-los. Citação só vale para trecho recuperado, e recusar a resposta inteira por isso
    descartava uma saída já paga: tira só a citação do fato (no plano, no impacto e no juízo) e devolve quantas tirou.
    """
    holders = [document]
    steps = document.get("steps")
    if isinstance(steps, list):
        holders.extend(step for step in steps if isinstance(step, dict))
    dropped = 0
    for holder in holders:
        refs = holder.get("evidence")
        if not isinstance(refs, list):
            continue
        kept = [ref for ref in refs if not _is_context_ref(ref)]
        dropped += len(refs) - len(kept)
        holder["evidence"] = kept
    return dropped


def impact_ok(impact: object, evidence: object) -> bool:
    if not isinstance(impact, dict) or impact.get("schema") != IMPACT_SCHEMA:
        return False
    if forbidden(impact) or set(impact) != {"schema", "areas", "risks", "evidence"}:
        return False
    areas = impact.get("areas")
    risks = impact.get("risks")
    refs = impact.get("evidence")
    if not isinstance(areas, list) or not areas or any(area not in AREAS for area in areas):
        return False
    if not isinstance(risks, list) or any(risk not in RISKS for risk in risks):
        return False
    if not isinstance(refs, list):
        return False
    known = known_chunks(evidence)
    return all(isinstance(ref, str) and ref in known for ref in refs)


GRAPH_SCHEMA = "engineering.impact.graph.v2"
GRAPH_STATES = {"read", "unmapped", "noExtractor", "notIndexed", "notRead"}
GRAPH_KINDS = {"imports", "uses", "tests"}
GRAPH_STRENGTHS = {"strong", "probable", "possible"}
# As classes que o motor devolve como confiança do caminho (``knowledge.analysis.strength``); ``broken`` nunca é atravessada.
GRAPH_CLASSES = {"resolved", "extracted", "declared", "approved", "inferred", "ambiguous"}
# O teto do contrato do impacto: 8 trechos citados, então no máximo 8 arquivos.
MAX_GRAPH_FILES = 8
MAX_GRAPH_NEIGHBORS = 20
MAX_GRAPH_DEPTH = 6
# Uma lista de pontos cegos maior que isto esconde os que importam: o excesso vira uma linha de contagem (``more``).
MAX_BLIND_SPOTS = 40
MAX_BLIND_DETAIL = 400
MAX_STALE_FILES = 100
_MAX_GRAPH_PATH = 500
_BLIND_KIND = re.compile(r"^[a-z][a-z_]*$")
_NODE_KEYS = {"file", "kind", "distance", "strength", "pathConfidence", "via"}


def _safe_relative(value: object) -> bool:
    if not isinstance(value, str) or not value or len(value) > _MAX_GRAPH_PATH or value[0] in "/@" or "\\" in value:
        return False
    if value[1:2] == ":" or any(ord(char) < 32 for char in value):
        return False
    return all(part not in ("", ".", "..") for part in value.split("/"))


def _count(value: object) -> bool:
    return isinstance(value, int) and not isinstance(value, bool) and value >= 0


def _neighbor_ok(item: object, depth: int) -> bool:
    return isinstance(item, dict) and set(item) == {"file", "kind"} and item["kind"] in GRAPH_KINDS and _safe_relative(item["file"])


def _node_ok(item: object, depth: int) -> bool:
    if not isinstance(item, dict) or set(item) != _NODE_KEYS or item["kind"] not in GRAPH_KINDS:
        return False
    distance = item["distance"]
    if not isinstance(distance, int) or isinstance(distance, bool) or not 1 <= distance <= depth:
        return False
    if item["strength"] not in GRAPH_STRENGTHS or item["pathConfidence"] not in GRAPH_CLASSES:
        return False
    return _safe_relative(item["file"]) and _safe_relative(item["via"])


def _side_ok(side: object, keys: set[str], read: bool, item_ok, depth: int) -> bool:
    if not isinstance(side, dict) or set(side) != keys:
        return False
    total, items = side.get("total"), side.get("items")
    if not isinstance(total, int) or isinstance(total, bool) or not isinstance(items, list) or len(items) > total:
        return False
    if "cut" in keys and not isinstance(side.get("cut"), bool):
        return False
    if len(items) > MAX_GRAPH_NEIGHBORS or (not read and (total or items or side.get("cut"))):
        return False
    return all(item_ok(item, depth) for item in items)


def _cut_ok(cut: object, depth: int) -> bool:
    if not isinstance(cut, dict) or set(cut) != {"byDepth", "byTotal", "omitted"}:
        return False
    steps = cut["byDepth"]
    if not isinstance(steps, list) or len(steps) > depth or not _count(cut["byTotal"]) or not _count(cut["omitted"]):
        return False
    for step in steps:
        if not isinstance(step, dict) or set(step) != {"depth", "omitted"} or not _count(step["omitted"]):
            return False
        if not isinstance(step["depth"], int) or isinstance(step["depth"], bool) or not 1 <= step["depth"] <= depth:
            return False
    return cut["omitted"] == cut["byTotal"] + sum(step["omitted"] for step in steps)


def _blind_spots_ok(spots: object) -> bool:
    """Nunca vazia: uma resposta sem ponto cego pareceria uma garantia que o mapa não dá."""
    if not isinstance(spots, list) or not 1 <= len(spots) <= MAX_BLIND_SPOTS:
        return False
    for spot in spots:
        if not isinstance(spot, dict) or set(spot) != {"kind", "detail", "where"}:
            return False
        kind, detail, where = spot["kind"], spot["detail"], spot["where"]
        if not isinstance(kind, str) or not _BLIND_KIND.match(kind):
            return False
        if not isinstance(detail, str) or not 0 < len(detail) <= MAX_BLIND_DETAIL:
            return False
        if where is not None and not _safe_relative(where):
            return False
    return True


def _stale_ok(stale: object) -> bool:
    if not isinstance(stale, dict) or set(stale) != {"checked", "files"} or not isinstance(stale["checked"], bool):
        return False
    files = stale["files"]
    return isinstance(files, list) and len(files) <= MAX_STALE_FILES and all(_safe_relative(name) for name in files)


_GRAPH_KEYS = {"schema", "source", "indexComplete", "readAt", "depth", "graphRevision", "files", "cut", "blindSpots", "stale"}


def graph_ok(graph: object, evidence: object) -> bool:
    """
    As dependências gravadas no momento da execução, com o transitivo: cada dependente traz distância, força e a classe de confiança do
    caminho, e o grafo traz o corte e os pontos cegos. Só valem para arquivos que o resultado cita como evidência, com vocabulário
    fechado e caminhos relativos; ``read`` com listas vazias quer dizer que o mapa não registrou relação, não que não há. Nenhum campo é
    número de chance: a força é uma faixa nomeada.
    """
    if not isinstance(graph, dict) or graph.get("schema") != GRAPH_SCHEMA:
        return False
    if set(graph) != _GRAPH_KEYS or forbidden(graph) or graph.get("source") != "index":
        return False
    read_at, files, depth, revision = graph.get("readAt"), graph.get("files"), graph.get("depth"), graph.get("graphRevision")
    if not isinstance(graph.get("indexComplete"), bool) or not isinstance(read_at, str) or len(read_at) < 20:
        return False
    if not isinstance(depth, int) or isinstance(depth, bool) or not 1 <= depth <= MAX_GRAPH_DEPTH:
        return False
    if revision is not None and not _count(revision):
        return False
    if not _cut_ok(graph.get("cut"), depth) or not _blind_spots_ok(graph.get("blindSpots")) or not _stale_ok(graph.get("stale")):
        return False
    if not isinstance(files, list) or not files or len(files) > MAX_GRAPH_FILES:
        return False
    cited = {item.get("filePath") for item in evidence if isinstance(item, dict)} if isinstance(evidence, list) else set()
    seen: set[str] = set()
    for entry in files:
        if not isinstance(entry, dict) or set(entry) != {"file", "state", "indexedAt", "dependents", "dependencies"}:
            return False
        name, state, indexed = entry["file"], entry["state"], entry["indexedAt"]
        if not _safe_relative(name) or name not in cited or name in seen or state not in GRAPH_STATES:
            return False
        if not (indexed is None or (isinstance(indexed, str) and len(indexed) >= 20)):
            return False
        seen.add(name)
        read = state == "read"
        if not _side_ok(entry["dependents"], {"total", "cut", "items"}, read, _node_ok, depth):
            return False
        if not _side_ok(entry["dependencies"], {"total", "items"}, read, _neighbor_ok, depth):
            return False
    return True

class Rejected(Exception):
    """A mensagem é nossa (nunca texto do modelo) e pode voltar a ele."""


def resolve_refs(refs: list[str], known: set[str]) -> list[str] | None:
    """
    O id do trecho é ``caminho#âncora``. O modelo às vezes o cita entre colchetes, como o viu no conteúdo, ou só com o caminho. Só se
    aceita o que aponta para um único trecho fornecido; o que não aponta (ou aponta para vários) segue recusado. ``None`` se alguma
    citação não se resolve.
    """
    resolved: list[str] = []
    for ref in refs:
        if not isinstance(ref, str):
            return None
        text = ref.strip()
        if text.startswith("[") and text.endswith("]"):
            text = text[1:-1].strip()
        if text in known:
            resolved.append(text)
            continue
        same_file = [chunk for chunk in known if chunk.split("#", 1)[0] == text]
        if len(same_file) != 1:
            return None
        resolved.append(same_file[0])
    return resolved


def step_title(raw: object) -> str | None:
    """
    O título da etapa é um texto de exibição: o modelo escreve duas linhas ou passa dos 120 caracteres (a rodada real recusou, duas vezes seguidas, o
    plano inteiro por isso). Quebras e espaços repetidos viram um espaço, e o que passa do limite é cortado com reticências. ``None`` se não sobra texto.
    """
    if not isinstance(raw, str):
        return None
    text = re.sub(r"[\x00-\x1f\s]+", " ", raw).strip()
    if not text:
        return None
    return text if len(text) <= MAX_TITLE else text[: MAX_TITLE - 1].rstrip() + "…"


def plan_from_model(document: object, known: set[str]) -> dict:
    if not isinstance(document, dict) or document.get("schema") != PLAN_SCHEMA or set(document) != {"schema", "steps"}:
        raise Rejected(f"O objeto precisa ter só 'schema' ({PLAN_SCHEMA}) e 'steps'.")
    steps = document.get("steps")
    if not isinstance(steps, list) or not 1 <= len(steps) <= MAX_STEPS:
        raise Rejected(f"'steps' precisa ter de 1 a {MAX_STEPS} etapas.")
    if forbidden(document):
        raise Rejected("O plano não pode ter comandos, caminhos nem escrita.")

    seen: set[str] = set()
    cited = False
    normalized: list[dict] = []
    for step in steps:
        if not isinstance(step, dict) or not set(step) <= {"id", "title", "evidence"}:
            raise Rejected("Cada etapa só pode ter 'id', 'title' e 'evidence'.")
        step_id, title = step_slug(step.get("id")), step_title(step.get("title"))
        if step_id is None or step_id in seen:
            raise Rejected("O 'id' de cada etapa é único, em minúsculas, com números e hífen (até 32 caracteres).")
        if title is None:
            raise Rejected(f"O 'title' de cada etapa é um texto de uma linha com até {MAX_TITLE} caracteres.")
        seen.add(step_id)
        item = {"id": step_id, "title": title}
        refs = step.get("evidence")
        if refs is not None:
            if not isinstance(refs, list) or len(refs) > MAX_STEP_EVIDENCE or any(not isinstance(r, str) for r in refs):
                raise Rejected(f"'evidence' é uma lista de até {MAX_STEP_EVIDENCE} ids de trechos.")
            refs = resolve_refs(refs, known)
            if refs is None:
                raise Rejected("'evidence' só pode citar ids de trechos que foram fornecidos.")
            if refs:
                item["evidence"] = list(dict.fromkeys(refs))
                cited = True
        normalized.append(item)

    if known and not cited:
        raise Rejected("Há trechos do projeto: ao menos uma etapa precisa citar um deles em 'evidence'.")
    return {"schema": PLAN_SCHEMA, "steps": normalized}


def impact_from_model(document: object, known: set[str], has_stacks: bool) -> dict:
    """Sem trechos recuperados, o risco ``sem-evidencia`` é obrigatório: o modelo não pode afirmar impacto sem base e esconder isso."""
    if not isinstance(document, dict) or document.get("schema") != IMPACT_SCHEMA:
        raise Rejected(f"O objeto precisa ter 'schema' ({IMPACT_SCHEMA}), 'areas', 'risks' e 'evidence'.")
    impact = {key: document.get(key) for key in ("schema", "areas", "risks", "evidence")}
    if set(document) != set(impact):
        raise Rejected("Só 'schema', 'areas', 'risks' e 'evidence' são permitidos.")
    evidence = [{"chunkId": chunk} for chunk in sorted(known)]
    if isinstance(impact["evidence"], list) and (resolved := resolve_refs(impact["evidence"], known)) is not None:
        impact["evidence"] = resolved
    if not impact_ok(impact, evidence):
        raise Rejected(
            f"'areas' usa só {sorted(AREAS)}, 'risks' só {sorted(RISKS)} e 'evidence' só ids de trechos fornecidos."
        )
    impact["areas"] = list(dict.fromkeys(impact["areas"]))
    impact["risks"] = list(dict.fromkeys(impact["risks"]))
    impact["evidence"] = list(dict.fromkeys(impact["evidence"]))
    if known and not impact["evidence"]:
        raise Rejected("Há trechos do projeto: 'evidence' precisa citar ao menos um.")
    if not known and "sem-evidencia" not in impact["risks"]:
        raise Rejected("Não há trechos do projeto: 'risks' precisa incluir 'sem-evidencia'.")
    if not has_stacks and "sem-stack" not in impact["risks"]:
        raise Rejected("Nenhuma stack foi detectada: 'risks' precisa incluir 'sem-stack'.")
    return impact


JUDGMENT_SCHEMA = "engineering.judgment.v1"
JUDGE_EVAL_ID = "EV-JUDGE-001"
CRITERIA_VERSION = "1"
CRITERIA = ("plan_quality", "context_fit", "request_fit")
IMPACT_CRITERION = "architecture_coherence"
SCORE_MIN, SCORE_MAX, PASSING_SCORE = 1, 5, 3
MAX_RATIONALE = 300


def judgment_outcome(scores: dict) -> str:
    """É uma opinião registrada, nunca o veredito."""
    return "passed" if all(score >= PASSING_SCORE for score in scores.values()) else "failed"


def _scores_ok(scores: object, with_impact: bool) -> bool:
    expected = set(CRITERIA) | ({IMPACT_CRITERION} if with_impact else set())
    if not isinstance(scores, dict) or set(scores) != expected:
        return False
    return all(isinstance(v, int) and not isinstance(v, bool) and SCORE_MIN <= v <= SCORE_MAX for v in scores.values())


def _rationale_ok(text: object) -> bool:
    return isinstance(text, str) and 0 < len(text.strip()) <= MAX_RATIONALE and not any(ord(c) < 32 and c not in "\n\t" for c in text)


def judgment_from_model(document: object, known: set[str], with_impact: bool) -> dict:
    if not isinstance(document, dict) or document.get("schema") != JUDGMENT_SCHEMA:
        raise Rejected(f"O objeto precisa ter 'schema' ({JUDGMENT_SCHEMA}), 'criteriaVersion', 'scores', 'rationale' e 'evidence'.")
    if set(document) != {"schema", "criteriaVersion", "scores", "rationale", "evidence"} or forbidden(document):
        raise Rejected("Só 'schema', 'criteriaVersion', 'scores', 'rationale' e 'evidence' são permitidos.")
    if document["criteriaVersion"] != CRITERIA_VERSION:
        raise Rejected(f"'criteriaVersion' é '{CRITERIA_VERSION}'.")
    if not _scores_ok(document["scores"], with_impact):
        names = list(CRITERIA) + ([IMPACT_CRITERION] if with_impact else [])
        raise Rejected(f"'scores' tem exatamente {names}, cada um com um número inteiro de {SCORE_MIN} a {SCORE_MAX}.")
    if not _rationale_ok(document["rationale"]):
        raise Rejected(f"'rationale' é um texto de até {MAX_RATIONALE} caracteres.")
    refs = document["evidence"]
    refs = resolve_refs(refs, known) if isinstance(refs, list) and len(refs) <= MAX_STEP_EVIDENCE else None
    if refs is None:
        raise Rejected("'evidence' só cita ids de trechos que foram fornecidos.")
    if known and not refs:
        raise Rejected("Há trechos do projeto: 'evidence' precisa citar ao menos um.")
    return {
        "schema": JUDGMENT_SCHEMA,
        "criteriaVersion": CRITERIA_VERSION,
        "scores": dict(document["scores"]),
        "rationale": document["rationale"].strip(),
        "evidence": list(dict.fromkeys(refs)),
    }


def judgment_ok(judgment: object, evidence: object, with_impact: bool) -> bool:
    """O estado vem do checkpoint (disco): passa pela mesma conferência antes de sair no ack."""
    if not isinstance(judgment, dict):
        return False
    core = ("schema", "criteriaVersion", "scores", "rationale", "evidence")
    if set(judgment) != {*core, "model", "modelVersion"}:
        return False
    if not all(isinstance(judgment[key], str) and 0 < len(judgment[key]) <= 100 for key in ("model", "modelVersion")):
        return False
    try:
        judgment_from_model({key: judgment[key] for key in core}, known_chunks(evidence), with_impact)
    except Rejected:
        return False
    return True


ACTION_FILE_WRITE = "file.write"
INTENT_RECORD_DECISION = "record-decision"
# Só um identificador para a pausa e a retomada se referirem à proposta; o motor valida o formato e dá o resto.
DECISION_INTENT_ID = "act-decisao-impacto"
_INTENT_ID = re.compile(r"^act-[0-9a-z-]{1,32}$")
_INTENT_KEYS = {"id", "intent", "evidence"}


def decision_intent(impact: dict) -> dict:
    """O agente só diz o quê: o alvo, o resumo, o conteúdo e a exigência de aprovação são do motor."""
    return {"id": DECISION_INTENT_ID, "intent": INTENT_RECORD_DECISION, "evidence": list(impact.get("evidence") or [])}


def intents_ok(intents: object, evidence: object) -> bool:
    if not isinstance(intents, list) or len(intents) > 32:
        return False
    known = known_chunks(evidence)
    seen: set[str] = set()
    for item in intents:
        if not isinstance(item, dict) or set(item) != _INTENT_KEYS or forbidden(item):
            return False
        intent_id = item["id"]
        if not isinstance(intent_id, str) or not _INTENT_ID.match(intent_id) or intent_id in seen:
            return False
        if item["intent"] != INTENT_RECORD_DECISION:
            return False
        refs = item["evidence"]
        if not isinstance(refs, list) or any(not isinstance(ref, str) or ref not in known for ref in refs):
            return False
        seen.add(intent_id)
    return True
