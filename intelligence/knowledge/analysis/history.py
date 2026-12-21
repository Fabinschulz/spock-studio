"""O que o histórico do git diz de cada arquivo: quantas vezes mudou há pouco (churn) e com quem costuma mudar junto (acoplamento por mudança conjunta).

Função pura sobre os commits que ``slice`` leu. A janela do churn termina no commit mais novo **do índice**, e não no relógio de hoje: o mesmo índice dá
o mesmo resultado em qualquer dia, e um projeto parado não aparece como calmo só porque o tempo passou. Commit que toca muitos arquivos de uma vez
(renomeação em massa, formatação, geração de código) não diz que os arquivos têm relação, então fica fora de tudo daqui e é contado em ``bulk``.
"""

from __future__ import annotations

from collections.abc import Collection, Iterable, Mapping
from dataclasses import dataclass
from datetime import date, timedelta
from itertools import combinations

from knowledge.analysis.records import Commit

# A janela do churn recente, em dias. Noventa dias é um trimestre: curto para o que já se estabilizou não aparecer como "mudou muito" e longo para
# pegar uma entrega inteira de uma equipe pequena.
WINDOW_DAYS = 90
# Um commit que toca mais arquivos que isto é mudança em massa. Trinta é bem acima do que uma mudança de uma pessoa costuma tocar e abaixo do que uma
# renomeação ou a formatação de uma pasta toca; o corte é contado e dito, nunca silencioso.
BULK_FILES = 30
# Quantos commits em comum fazem um par candidato a acoplamento: abaixo disto a coincidência explica.
MIN_TOGETHER = 4


@dataclass(frozen=True)
class Partner:
    """``file`` mudou junto do arquivo em ``together`` dos ``of`` commits em que o arquivo mudou."""

    file: str
    together: int
    of: int


@dataclass(frozen=True)
class History:
    """``churn`` conta commits da janela por arquivo; ``partners`` tem, por arquivo, quem mudou junto ao menos ``MIN_TOGETHER`` vezes, do mais frequente."""

    since: str | None
    until: str | None
    commits: int
    bulk: int
    churn: Mapping[str, int]
    partners: Mapping[str, tuple[Partner, ...]]


def analyse(commits: Iterable[Commit], known: Collection[str], window: int = WINDOW_DAYS) -> History:
    """O histórico de ``commits`` restrito a ``known`` (os arquivos de código que a análise conhece). Sem commits, ``since`` e ``until`` são ``None``."""
    kept: list[tuple[str, list[str]]] = []
    bulk = 0
    for commit in commits:
        files = [path for path in commit.files if path in known]
        if len(commit.files) > BULK_FILES:
            bulk += 1
        elif files:
            kept.append((commit.day, files))
    if not kept:
        return History(None, None, 0, bulk, {}, {})
    until = max(day for day, _ in kept)[:10]
    since = (date.fromisoformat(until) - timedelta(days=window)).isoformat()
    churn: dict[str, int] = {}
    changed: dict[str, int] = {}
    pairs: dict[tuple[str, str], int] = {}
    for day, files in kept:
        recent = day[:10] > since
        for path in files:
            changed[path] = changed.get(path, 0) + 1
            if recent:
                churn[path] = churn.get(path, 0) + 1
        for pair in combinations(sorted(set(files)), 2):
            pairs[pair] = pairs.get(pair, 0) + 1
    return History(since, until, len(kept), bulk, churn, _partners(pairs, changed))


def _partners(pairs: Mapping[tuple[str, str], int], changed: Mapping[str, int]) -> dict[str, tuple[Partner, ...]]:
    found: dict[str, list[Partner]] = {}
    for (left, right), together in pairs.items():
        if together >= MIN_TOGETHER:
            found.setdefault(left, []).append(Partner(right, together, changed[left]))
            found.setdefault(right, []).append(Partner(left, together, changed[right]))
    return {path: tuple(sorted(partners, key=lambda partner: (-partner.together, partner.file))) for path, partners in found.items()}
