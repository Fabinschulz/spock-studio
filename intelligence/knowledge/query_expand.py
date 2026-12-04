"""Expansão determinística da consulta: português → termos em inglês que costumam aparecer no código.

Não chama modelo. O propósito ``rewrite-query`` continua disponível para uma reformulação agentic depois; este
passo barato cobre o gap medido (pergunta em PT, identificadores em EN) sem chave nem latência de LLM.
"""

from __future__ import annotations

import re
import unicodedata
from dataclasses import dataclass

# No máximo estes acréscimos entram na consulta expandida: demais termos diluem o BM25.
MAX_ADDED = 6

_TOKEN = re.compile(r"[A-Za-zÀ-ÿ_][\wÀ-ÿ\-]*")

# Frases (todas as palavras precisam aparecer) → expansões. Ordem: mais específicas primeiro.
_PHRASES: tuple[tuple[tuple[str, ...], tuple[str, ...]], ...] = (
    (("orcamento", "token"), ("budget", "modelbroker")),
    (("orcamento", "tokens"), ("budget", "modelbroker")),
    (("previsao", "entrega"), ("forecast", "forecastcalculator")),
    (("aprovacao", "humana"), ("approval", "approvedwriter")),
    (("antes", "gravar"), ("approval", "approvedwriter")),
    (("servidor", "mcp"), ("mcpserver", "mcp")),
    (("runtime", "python"), ("loopback", "langgraph")),
    (("divide", "trecho"), ("chunking",)),
    (("divide", "arquivo"), ("chunking",)),
    (("token", "github"), ("dpapi", "secretvault")),
    (("token", "windows"), ("dpapi", "secretvault")),
    (("modelo", "finalidade"), ("modelpurpose", "modelgateway")),
)

# Uma palavra (já sem acento, minúscula) → expansões em inglês úteis no código.
_WORDS: dict[str, tuple[str, ...]] = {
    "aprovacao": ("approval", "approve"),
    "aprovado": ("approval", "approve"),
    "auditoria": ("audit",),
    "chave": ("key", "apikey"),
    "checkpoint": ("checkpoint",),
    "cofre": ("vault",),
    "conexao": ("connection",),
    "contexto": ("context",),
    "credencial": ("credential", "secret"),
    "decisao": ("decision",),
    "descoberta": ("discovery",),
    "desfazer": ("revert", "undo"),
    "drift": ("drift",),
    "entrega": ("delivery",),
    "evidencia": ("evidence", "chunk"),
    "falha": ("fail", "failure"),
    "finalidade": ("purpose",),
    "fluxo": ("workflow", "flow"),
    "forecast": ("forecast",),
    "ferramenta": ("tool", "mcp"),
    "ferramentas": ("tool", "tools", "mcp"),
    "guarda": ("vault", "store"),
    "guardado": ("vault", "store"),
    "indice": ("index", "knowledge"),
    "integracao": ("integration", "connector"),
    "investigacao": ("investigation",),
    "juiz": ("judge",),
    "marco": ("milestone",),
    "metrica": ("metric", "flow"),
    "modelo": ("model", "gateway"),
    "orcamento": ("budget",),
    "pagina": ("page", "pagination"),
    "paginacao": ("pagination", "page"),
    "pedido": ("request", "goal"),
    "planejamento": ("planning", "plan"),
    "politica": ("policy",),
    "portfolio": ("portfolio",),
    "previsao": ("forecast",),
    "provedor": ("provider",),
    "provedores": ("provider", "providers"),
    "recuperacao": ("retrieval", "search"),
    "redigido": ("redact", "secret", "secretscanner"),
    "redigidos": ("redact", "secret", "secretscanner"),
    "retoma": ("resume", "retry"),
    "retomar": ("resume", "retry"),
    "reversao": ("revertservice", "revert"),
    "reverter": ("revertservice", "revert"),
    "risco": ("risk",),
    "segredo": ("secret", "secretscanner"),
    "segredos": ("secret", "secretscanner"),
    "sincronizacao": ("sync",),
    "sincronizar": ("sync",),
    "stdout": ("stdout", "process"),
    "trecho": ("chunk",),
    "trechos": ("chunk", "chunking"),
    "validacao": ("validation", "validate"),
    "vinculo": ("link", "integration"),
    "windows": ("dpapi",),
}


@dataclass(frozen=True)
class ExpandedQuery:
    original: str
    text: str
    added: tuple[str, ...]

    @property
    def changed(self) -> bool:
        return bool(self.added)


def fold(text: str) -> str:
    """Remove acentos para casar 'previsão' com a chave 'previsao'."""
    decomposed = unicodedata.normalize("NFD", text or "")
    return "".join(char for char in decomposed if unicodedata.category(char) != "Mn")


def expand(query: str) -> ExpandedQuery:
    """Devolve a consulta original acrescida dos sinônimos EN; se nada casar, devolve a própria consulta."""
    original = query or ""
    folded = fold(original).lower()
    tokens = [token.lower() for token in _TOKEN.findall(folded)]
    token_set = set(tokens)
    added: list[str] = []

    covered: set[str] = set()
    for phrase, expansions in _PHRASES:
        if all(word in token_set for word in phrase):
            _append(added, expansions)
            covered.update(phrase)
        if len(added) >= MAX_ADDED:
            break

    # Tokens já cobertos por uma frase não ganham expansão solta (evita 'modelo' diluir 'orçamento de tokens').
    if len(added) < MAX_ADDED:
        for token in tokens:
            if token in covered:
                continue
            if token in _WORDS:
                _append(added, _WORDS[token])
            if len(added) >= MAX_ADDED:
                break

    if not added:
        return ExpandedQuery(original, original, ())
    # Os acréscimos vão no fim: a pergunta da pessoa continua ditando a ordem dos primeiros termos do FTS.
    text = f"{original} {' '.join(added)}"
    return ExpandedQuery(original, text, tuple(added))


def _append(target: list[str], expansions: tuple[str, ...]) -> None:
    for term in expansions:
        if term not in target and len(target) < MAX_ADDED:
            target.append(term)


__all__ = ["ExpandedQuery", "MAX_ADDED", "expand", "fold"]
