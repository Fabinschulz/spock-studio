"""O resultado das análises pesadas (``reach``, ``attention``, ``capabilities``), guardado no próprio índice por revisão do grafo: a mesma pergunta no mesmo estado do índice não repete a leitura e o cálculo.

Só cuida de chave, leitura, gravação, teto e limpeza; não conhece algoritmo nem a forma de nenhuma resposta (guarda o JSON que a análise entrega e devolve o mesmo JSON). É a única exceção
à regra de que consultar nunca grava, e uma exceção que nunca derruba a consulta: se o banco recusa a gravação, a resposta sai calculada e o motivo vai para o erro padrão.

**O que invalida.** A chave tem a revisão do grafo (``graph_revisions``), mas a revisão sozinha não basta: uma edição que não muda nenhuma aresta regrava a evidência (linhas e hash do trecho),
o módulo, as arestas cortadas e os commits sem abrir revisão, e a resposta guarda tudo isso. Por isso o ``sync`` apaga todos os resultados ao gravar qualquer coisa (``invalidate``), e um
``sync`` em que nada mudou não toca neles. O que depende do disco (``stale``, e os pontos cegos que dele nascem) e a hora da resposta nunca entram aqui: quem chama os junta a cada pergunta.

**Consistência.** O ``sync`` guarda em ``index_meta`` um carimbo que sobe a cada ``invalidate``. ``cached`` lê a revisão e o carimbo antes de calcular e só grava se o carimbo continua o mesmo dentro de
uma transação de escrita: um ``sync`` que gravou durante o cálculo faz o resultado sair sem cache, em vez de ficar guardado como se fosse do estado novo. A consulta nunca segura trava de leitura
enquanto calcula (um ``sync`` concorrente confirma sem esperar por ela) e a gravação do cache desiste logo se o banco está ocupado, em vez de esperar o tempo de um ``sync`` longo.
"""

from __future__ import annotations

import hashlib
import json
import sqlite3
import sys
from collections.abc import Callable, Mapping
from datetime import UTC, datetime

# Quantos resultados uma revisão guarda e o peso de cada um e do conjunto. Sem teto o índice cresceria com a variedade de perguntas (cada módulo, cada lista de arquivos é uma chave): passou
# de um deles, o mais antigo sai; uma carga maior que o teto de uma só nem entra, porque a resposta já é grande demais para valer guardar. O teto do conjunto acompanha o tamanho do índice
# (2% dele, entre o piso e o limite): medido, 520 perguntas de concentradores com teto fixo de 16 MiB fizeram o índice do Spock crescer 7,8%, e o de 10 mil arquivos sintéticos (31 MiB) 13%.
MAX_ROWS = 500
MAX_PAYLOAD_BYTES = 1 << 20
MIN_TOTAL_BYTES = 512 << 10
MAX_TOTAL_BYTES = 4 << 20
TOTAL_SHARE = 0.02
# Quanto a gravação do cache espera um banco ocupado (um ``sync`` em andamento) antes de desistir: o resultado já está calculado, e esperar o ``sync`` inteiro custaria mais que não guardar.
WRITE_WAIT_MS = 100
_STAMP = "analysis_stamp"


def scope_key(scope: Mapping) -> str:
    """O pedido normalizado como texto estável: chaves em ordem e sem espaço, de modo que a mesma pergunta dá a mesma chave. Quem chama ordena o que é lista sem ordem (sementes, tipos)."""
    return hashlib.sha256(json.dumps(scope, sort_keys=True, separators=(",", ":"), ensure_ascii=False).encode()).hexdigest()[:32]


def invalidate(conn: sqlite3.Connection) -> None:
    """Apaga todos os resultados e sobe o carimbo, na transação de quem grava o índice: ou o índice muda e o cache sai, ou nada muda."""
    conn.execute("DELETE FROM analysis_results")
    conn.execute(
        "INSERT INTO index_meta(key, value) VALUES (?, '1') ON CONFLICT(key) DO UPDATE SET value = CAST(value AS INTEGER) + 1", (_STAMP,)
    )


class Results:
    """Os resultados do índice de uma conexão."""

    def __init__(self, conn: sqlite3.Connection) -> None:
        self._conn = conn

    def cached(self, kind: str, scope: Mapping, compute: Callable[[], Mapping]) -> dict:
        """
        O resultado guardado de ``kind`` para ``scope`` no estado corrente do índice, ou ``compute()`` guardado para a próxima vez. O valor volta sempre como o JSON que a leitura devolveria, para a
        resposta ser a mesma com e sem cache. ``compute`` não pode depender de nada que não esteja no índice (disco e relógio ficam com quem chama). Índice que ainda não registrou revisão
        não guarda nada: calcula sempre.
        """
        state = self._state()
        key = scope_key(scope)
        if state[0] is not None:
            found = self._read(state[0], kind, key)
            if found is not None:
                return found
        payload = json.dumps(compute(), separators=(",", ":"), ensure_ascii=False)
        if state[0] is not None:
            self._write(state, kind, key, payload)
        return json.loads(payload)

    def _state(self) -> tuple[int | None, str | None]:
        """A revisão do grafo e o carimbo do cache, lidos numa instrução só: não há ``sync`` que caiba entre os dois."""
        return tuple(self._conn.execute("SELECT (SELECT MAX(revision) FROM graph_revisions), (SELECT value FROM index_meta WHERE key = ?)", (_STAMP,)).fetchone())

    def _read(self, revision: int, kind: str, key: str) -> dict | None:
        try:
            row = self._conn.execute("SELECT payload FROM analysis_results WHERE revision = ? AND kind = ? AND scope_key = ?", (revision, kind, key)).fetchone()
            return None if row is None else json.loads(row[0])
        except (sqlite3.Error, ValueError) as ex:
            _log(f"resultado de {kind} não lido", ex)
            return None

    def _write(self, state: tuple[int | None, str | None], kind: str, key: str, payload: str) -> None:
        size = len(payload.encode())
        if size > MAX_PAYLOAD_BYTES:
            _log(f"resultado de {kind} não gravado: {size} bytes passam do teto de {MAX_PAYLOAD_BYTES}")
            return
        waited = None
        try:
            waited = self._conn.execute("PRAGMA busy_timeout").fetchone()[0]
            self._conn.execute(f"PRAGMA busy_timeout = {WRITE_WAIT_MS}")
            self._conn.execute("BEGIN IMMEDIATE")
            if self._state() != state:
                self._conn.rollback()
                _log(f"resultado de {kind} não gravado: o índice mudou durante o cálculo")
                return
            self._conn.execute(
                "INSERT OR REPLACE INTO analysis_results(revision, kind, scope_key, payload, size, created_at) VALUES (?, ?, ?, ?, ?, ?)",
                (state[0], kind, key, payload, size, datetime.now(UTC).isoformat(timespec="seconds")),
            )
            self._trim(state[0])
            self._conn.commit()
        except sqlite3.Error as ex:
            _log(f"resultado de {kind} não gravado", ex)
            self._abandon()
        finally:
            self._restore_wait(waited)

    def _abandon(self) -> None:
        try:
            self._conn.rollback()
        except sqlite3.Error:
            pass

    def _restore_wait(self, waited: int | None) -> None:
        if waited is not None:
            try:
                self._conn.execute(f"PRAGMA busy_timeout = {waited}")
            except sqlite3.Error:
                pass

    def _budget(self) -> int:
        """Quantos bytes de carga o conjunto pode ter: ``TOTAL_SHARE`` do arquivo do índice, nunca menos que ``MIN_TOTAL_BYTES`` nem mais que ``MAX_TOTAL_BYTES``."""
        pages = self._conn.execute("PRAGMA page_count").fetchone()[0]
        page = self._conn.execute("PRAGMA page_size").fetchone()[0]
        return max(MIN_TOTAL_BYTES, min(MAX_TOTAL_BYTES, int(TOTAL_SHARE * pages * page)))

    def _trim(self, revision: int) -> None:
        """Mantém os mais recentes até o teto de linhas e de bytes da revisão; o que passa sai, do mais antigo para o mais novo."""
        budget = self._budget()
        kept_rows = kept_bytes = 0
        drop: list[int] = []
        for rowid, size in self._conn.execute("SELECT rowid, size FROM analysis_results WHERE revision = ? ORDER BY rowid DESC", (revision,)):
            kept_rows += 1
            kept_bytes += size
            if kept_rows > MAX_ROWS or kept_bytes > budget:
                drop.append(rowid)
        self._conn.executemany("DELETE FROM analysis_results WHERE rowid = ?", [(rowid,) for rowid in drop])


def _log(reason: str, error: BaseException | None = None) -> None:
    """Só o tipo e o texto do erro do SQLite (não traz caminho), como o servidor registra falhas; quem consulta continua com a resposta calculada."""
    detail = f": {type(error).__name__}: {error}" if error is not None else ""
    print(f"[ai] cache de análise: {reason}{detail}", file=sys.stderr, flush=True)
