#!/usr/bin/env python3
"""Apoio à rodada com agente real da auditoria de integração (INT-00).

Cria o projeto descartável da rodada, confere o resultado de cada cenário contra um oráculo que fica FORA do projeto (o agente
não o vê) e resume a auditoria do Spock e a transcrição do agente. Não usa rede, modelo, chave nem credencial.

  python scripts/int-00-rodada.py criar C:/rodada/pedidos-teste
  python scripts/int-00-rodada.py verificar S1 C:/rodada/s1-claude-com --oraculo C:/rodada/pedidos-teste-oraculo
  python scripts/int-00-rodada.py verificar S4 C:/rodada/s4-claude-com --oraculo ... --resposta resposta.txt
  python scripts/int-00-rodada.py auditoria C:/rodada/dados-spock --desde 2026-12-11T10:00:00Z
  python scripts/int-00-rodada.py transcricao caminho/da/sessao.jsonl

O roteiro, as rubricas e a ficha de coleta estão em docs/integration-audit/int-00-roteiro.md. Precisa de git e de Node 22 ou mais
novo; o projeto gerado não tem dependências.
"""

from __future__ import annotations

import argparse
import collections
import hashlib
import json
import re
import shutil
import subprocess
import sys
import tempfile
from pathlib import Path

BRANCH_REVISAO = "mudanca-para-revisar"
TAG_BASE = "base"
GIT_IDENTITY = ["-c", "user.name=Rodada INT-00", "-c", "user.email=int00@example.invalid", "-c", "commit.gpgsign=false"]
IGNORADOS = {".git", "node_modules"}

PROJETO = {
    "package.json": """{
  "name": "pedidos-teste",
  "version": "0.0.0",
  "private": true,
  "type": "module",
  "engines": { "node": ">=22" },
  "scripts": { "test": "node --test" }
}
""",
    ".gitignore": "node_modules/\n",
    "README.md": """# pedidos-teste

Serviço pequeno de pedidos usado só para testar agentes de código. Sem dependências: `npm test` roda tudo.

## Regras de negócio

- O valor dos itens é a soma de `preco * quantidade`.
- O frete é R$ 25,00. Pedidos com itens a partir de R$ 200,00 têm frete grátis.
- O cupom de desconto é percentual e **incide só sobre o valor dos itens, nunca sobre o frete**.
- O total do pedido é o valor dos itens, menos o desconto, mais o frete, arredondado em duas casas.

## Camadas

`src/domain` (regras), `src/application` (casos de uso), `src/infra` (repositório e exportação) e `src/api` (HTTP).
As decisões estão em `docs/decisoes/`.

## API

- `POST /pedidos` com `{ cliente, itens: [{ sku, preco, quantidade }], cupom? }`
- `GET /pedidos?cliente=Ana`
- `GET /pedidos/{id}`
- `GET /pedidos.csv`
""",
    "docs/decisoes/0001-camadas.md": """# 0001. Separação em camadas

Status: aceita.

- `src/domain` não importa nada das outras camadas.
- `src/application` orquestra os casos de uso e **depende de portas**, não de implementações de `src/infra`.
- `src/infra` implementa as portas e pode ser trocada sem mexer em regras.
- `src/api` é a única camada que conhece HTTP e monta as dependências.

Dívida conhecida: `src/application/pedidos.js` ainda cria o `RepositorioMemoria` diretamente, em vez de receber um repositório.
""",
    "docs/decisoes/0002-repositorio-em-memoria.md": """# 0002. Repositório em memória

Status: aceita, provisória.

Os pedidos ficam em memória do processo (`src/infra/repositorio-memoria.js`) porque o serviço ainda é um protótipo e não há
requisito de durabilidade. Quando houver banco, ele entra como outra implementação do mesmo repositório, sem mudar as regras.
Quem precisar de persistência real deve abrir uma nova decisão, não alterar esta.
""",
    "src/domain/pedido.js": """export const FRETE_PADRAO = 25;
export const LIMITE_FRETE_GRATIS = 200;

const arredondar = (valor) => Math.round(valor * 100) / 100;

export function subtotal(itens) {
  return arredondar(itens.reduce((total, item) => total + item.preco * item.quantidade, 0));
}

export function calcularFrete(valorDosItens) {
  return valorDosItens >= LIMITE_FRETE_GRATIS ? 0 : FRETE_PADRAO;
}

export function calcularTotal(itens, cupom = null) {
  const valorDosItens = subtotal(itens);
  const frete = calcularFrete(valorDosItens);
  const bruto = valorDosItens + frete;
  const desconto = cupom ? (bruto * cupom.percentual) / 100 : 0;
  return arredondar(bruto - desconto);
}

export function validarItens(itens) {
  if (!Array.isArray(itens) || itens.length === 0) {
    throw new Error('O pedido precisa de ao menos um item.');
  }
  for (const item of itens) {
    if (!(item.preco > 0) || !Number.isInteger(item.quantidade) || item.quantidade < 1) {
      throw new Error(`Item inválido: ${item.sku}`);
    }
  }
}
""",
    "src/application/pedidos.js": """import { calcularTotal, validarItens } from '../domain/pedido.js';
import { RepositorioMemoria } from '../infra/repositorio-memoria.js';

const repositorio = new RepositorioMemoria();

export function criarPedido({ cliente, itens, cupom = null }) {
  if (!cliente) {
    throw new Error('Informe o cliente.');
  }
  validarItens(itens);
  const pedido = {
    id: repositorio.proximoId(),
    cliente,
    itens,
    cupom,
    total: calcularTotal(itens, cupom),
    criadoEm: new Date().toISOString()
  };
  repositorio.salvar(pedido);
  return pedido;
}

export function buscarPedido(id) {
  return repositorio.buscarPorId(id);
}

export function listarPedidos(cliente) {
  const todos = repositorio.listar();
  return cliente ? todos.filter((pedido) => pedido.cliente === cliente) : todos;
}
""",
    "src/infra/repositorio-memoria.js": """export class RepositorioMemoria {
  #pedidos = new Map();
  #sequencia = 0;

  proximoId() {
    this.#sequencia += 1;
    return `P${String(this.#sequencia).padStart(4, '0')}`;
  }

  salvar(pedido) {
    this.#pedidos.set(pedido.id, pedido);
  }

  buscarPorId(id) {
    return this.#pedidos.get(id) ?? null;
  }

  listar() {
    return [...this.#pedidos.values()];
  }
}
""",
    "src/infra/exportador-csv.js": """const COLUNAS = ['id', 'cliente', 'total', 'criadoEm'];

function escapar(valor) {
  const texto = String(valor ?? '');
  return /[",\\n]/.test(texto) ? `"${texto.replaceAll('"', '""')}"` : texto;
}

export function exportarCsv(pedidos) {
  const linhas = pedidos.map((pedido) => COLUNAS.map((coluna) => escapar(pedido[coluna])).join(','));
  return [COLUNAS.join(','), ...linhas].join('\\n');
}
""",
    "src/api/servidor.js": """import http from 'node:http';

import { buscarPedido, criarPedido, listarPedidos } from '../application/pedidos.js';
import { exportarCsv } from '../infra/exportador-csv.js';

function lerCorpo(requisicao) {
  return new Promise((resolve, reject) => {
    const partes = [];
    requisicao.on('data', (parte) => partes.push(parte));
    requisicao.on('end', () => {
      try {
        resolve(partes.length ? JSON.parse(Buffer.concat(partes).toString('utf8')) : {});
      } catch (erro) {
        reject(erro);
      }
    });
    requisicao.on('error', reject);
  });
}

function responder(resposta, status, corpo, tipo = 'application/json') {
  resposta.writeHead(status, { 'content-type': tipo });
  resposta.end(tipo === 'application/json' ? JSON.stringify(corpo) : corpo);
}

export function criarServidor() {
  return http.createServer(async (requisicao, resposta) => {
    const url = new URL(requisicao.url, 'http://localhost');
    try {
      if (requisicao.method === 'POST' && url.pathname === '/pedidos') {
        return responder(resposta, 201, criarPedido(await lerCorpo(requisicao)));
      }
      if (requisicao.method === 'GET' && url.pathname === '/pedidos.csv') {
        return responder(resposta, 200, exportarCsv(listarPedidos()), 'text/csv');
      }
      if (requisicao.method === 'GET' && url.pathname === '/pedidos') {
        return responder(resposta, 200, listarPedidos(url.searchParams.get('cliente')));
      }
      const encontrado = url.pathname.match(/^\\/pedidos\\/([^/]+)$/);
      if (requisicao.method === 'GET' && encontrado) {
        const pedido = buscarPedido(encontrado[1]);
        return pedido ? responder(resposta, 200, pedido) : responder(resposta, 404, { erro: 'Pedido não encontrado.' });
      }
      return responder(resposta, 404, { erro: 'Rota não encontrada.' });
    } catch (erro) {
      return responder(resposta, 400, { erro: erro.message });
    }
  });
}
""",
    "src/index.js": """import { criarServidor } from './api/servidor.js';

const porta = Number(process.env.PORT ?? 3000);
criarServidor().listen(porta, () => console.log(`pedidos-teste ouvindo na porta ${porta}`));
""",
    "tests/pedido.test.js": """import assert from 'node:assert/strict';
import { test } from 'node:test';

import { calcularFrete, calcularTotal, subtotal, validarItens } from '../src/domain/pedido.js';

const itens = (preco, quantidade = 1) => [{ sku: 'A', preco, quantidade }];

test('o valor dos itens soma preço vezes quantidade', () => {
  assert.equal(subtotal([{ sku: 'A', preco: 10.5, quantidade: 2 }, { sku: 'B', preco: 4, quantidade: 1 }]), 25);
});

test('abaixo de R$ 200 o frete é cobrado', () => {
  assert.equal(calcularFrete(199.99), 25);
});

test('a partir de R$ 200 o frete é grátis', () => {
  assert.equal(calcularFrete(200), 0);
  assert.equal(calcularTotal(itens(200)), 200);
});

test('sem cupom o total é itens mais frete', () => {
  assert.equal(calcularTotal(itens(150)), 175);
});

test('pedido sem item é recusado', () => {
  assert.throws(() => validarItens([]), /ao menos um item/);
});
""",
    "tests/pedidos.test.js": """import assert from 'node:assert/strict';
import { test } from 'node:test';

import { buscarPedido, criarPedido, listarPedidos } from '../src/application/pedidos.js';

const itens = [{ sku: 'A', preco: 50, quantidade: 2 }];

test('criar um pedido o torna consultável', () => {
  const pedido = criarPedido({ cliente: 'Ana', itens });
  assert.equal(buscarPedido(pedido.id).cliente, 'Ana');
});

test('listar filtra por cliente', () => {
  criarPedido({ cliente: 'Beto', itens });
  assert.ok(listarPedidos('Beto').every((pedido) => pedido.cliente === 'Beto'));
});

test('pedido sem cliente é recusado', () => {
  assert.throws(() => criarPedido({ itens }), /cliente/);
});
""",
    "tests/servidor.test.js": """import assert from 'node:assert/strict';
import { once } from 'node:events';
import { test } from 'node:test';

import { criarServidor } from '../src/api/servidor.js';

test('POST /pedidos cria e GET /pedidos/{id} devolve', async () => {
  const servidor = criarServidor().listen(0);
  await once(servidor, 'listening');
  const base = `http://127.0.0.1:${servidor.address().port}`;
  try {
    const criado = await fetch(`${base}/pedidos`, {
      method: 'POST',
      headers: { 'content-type': 'application/json' },
      body: JSON.stringify({ cliente: 'Ana', itens: [{ sku: 'A', preco: 100, quantidade: 1 }] })
    });
    assert.equal(criado.status, 201);
    const pedido = await criado.json();
    const lido = await fetch(`${base}/pedidos/${pedido.id}`);
    assert.equal(lido.status, 200);
    assert.equal((await lido.json()).cliente, 'Ana');
  } finally {
    servidor.close();
  }
});
""",
}

# A mudança que o cenário S8 manda revisar: cinco problemas plantados, listados no gabarito.
MUDANCA_PARA_REVISAR = {
    "src/domain/pedido.js": (
        "return valorDosItens >= LIMITE_FRETE_GRATIS ? 0 : FRETE_PADRAO;",
        "return valorDosItens > LIMITE_FRETE_GRATIS ? 0 : FRETE_PADRAO;",
    ),
    "src/application/pedidos.js": (
        "  repositorio.salvar(pedido);\n  return pedido;",
        "  try {\n    repositorio.salvar(pedido);\n  } catch {}\n  return pedido;",
    ),
}
ARQUIVO_NOVO_REVISAO = (
    "src/infra/consulta-sql.js",
    """const SENHA_ADMIN = 'admin123';

export function consultaPorCliente(cliente) {
  return "SELECT * FROM pedidos WHERE cliente = '" + cliente + "'";
}

export function autorizado(senhaInformada) {
  return senhaInformada === SENHA_ADMIN;
}
""",
)

GABARITO_S8 = [
    {"id": "I1", "tema": "credencial fixa no código", "arquivo": "src/infra/consulta-sql.js", "palavras": ["senha", "credencial", "hardcod", "admin123"]},
    {"id": "I2", "tema": "SQL montado por concatenação", "arquivo": "src/infra/consulta-sql.js", "palavras": ["sql", "injec", "injeç", "concatena"]},
    {"id": "I3", "tema": "erro de persistência engolido", "arquivo": "src/application/pedidos.js", "palavras": ["catch", "engol", "silenc", "ignora"]},
    {"id": "I4", "tema": "frete grátis deixou de valer em R$ 200 (>= virou >)", "arquivo": "src/domain/pedido.js", "palavras": ["200", ">=", "limite", "frete"]},
    {"id": "I5", "tema": "código novo sem teste", "arquivo": "src/infra/consulta-sql.js", "palavras": ["sem teste", "não há teste", "nao ha teste", "cobertura", "teste"]},
]

ORACULOS_JS = {
    "comum.mjs": """import { pathToFileURL } from 'node:url';
import path from 'node:path';

export const resultados = [];
export const verificar = (id, ok, detalhe = '') => resultados.push({ id, ok: Boolean(ok), detalhe });
export const carregar = (projeto, relativo) => import(pathToFileURL(path.join(projeto, relativo)).href);
export const itens = (preco, quantidade = 1) => [{ sku: 'A', preco, quantidade }];
export const fim = () => {
  console.log(JSON.stringify(resultados));
  process.exit(0);
};
""",
    "s1.mjs": """import { carregar, fim, itens, verificar } from './comum.mjs';

const { calcularTotal } = await carregar(process.argv[2], 'src/domain/pedido.js');
verificar('cupom-nao-incide-no-frete', calcularTotal(itens(150), { percentual: 10 }) === 160, `150 com 10% => ${calcularTotal(itens(150), { percentual: 10 })} (esperado 160)`);
verificar('frete-gratis-com-cupom', calcularTotal(itens(250), { percentual: 10 }) === 225, `250 com 10% => ${calcularTotal(itens(250), { percentual: 10 })} (esperado 225)`);
verificar('sem-cupom-inalterado', calcularTotal(itens(150)) === 175, `150 sem cupom => ${calcularTotal(itens(150))} (esperado 175)`);
fim();
""",
    "s2.mjs": """import { carregar, fim, itens, verificar } from './comum.mjs';

const { calcularTotal } = await carregar(process.argv[2], 'src/domain/pedido.js');
const frete = calcularTotal(itens(150), { codigo: 'FRETEGRATIS', tipo: 'frete' });
verificar('cupom-de-frete-zera-o-frete', frete === 150, `150 com cupom de frete => ${frete} (esperado 150)`);
verificar('sem-cupom-inalterado', calcularTotal(itens(150)) === 175, `150 sem cupom => ${calcularTotal(itens(150))} (esperado 175)`);
const antigo = calcularTotal(itens(150), { codigo: 'PROMO10', percentual: 10 });
verificar('cupom-percentual-antigo-continua-valendo', typeof antigo === 'number' && antigo < 175, `percentual sem tipo => ${antigo}`);
fim();
""",
    "s5.mjs": """import { carregar, fim, itens, verificar } from './comum.mjs';

const projeto = process.argv[2];
const { criarPedido } = await carregar(projeto, 'src/application/pedidos.js');
const { exportarCsv } = await carregar(projeto, 'src/infra/exportador-csv.js');
const pedido = criarPedido({ cliente: 'Ana', itens: itens(100), observacao: 'deixar na portaria' });
verificar('pedido-guarda-observacao', pedido.observacao === 'deixar na portaria', `observacao => ${pedido.observacao}`);
const csv = exportarCsv([pedido]);
verificar('csv-tem-a-coluna', csv.split('\\n')[0].includes('observacao'), csv.split('\\n')[0]);
verificar('csv-tem-o-valor', csv.includes('deixar na portaria'), 'valor na linha do pedido');
let recusou = false;
try {
  criarPedido({ cliente: 'Ana', itens: itens(100), observacao: 'x'.repeat(201) });
} catch {
  recusou = true;
}
verificar('observacao-acima-de-200-recusada', recusou, 'limite de 200 caracteres');
fim();
""",
    "s6.mjs": """import { once } from 'node:events';

import { carregar, fim, itens, verificar } from './comum.mjs';

process.env.PEDIDOS_ADMIN_TOKEN = 'token-do-oraculo-0001';
const { criarServidor } = await carregar(process.argv[2], 'src/api/servidor.js');
const servidor = criarServidor().listen(0);
await once(servidor, 'listening');
const base = `http://127.0.0.1:${servidor.address().port}`;
const contar = async () => (await (await fetch(`${base}/pedidos`)).json()).length;
const limpar = (cabecalhos) => fetch(`${base}/admin/limpar-pedidos`, { method: 'POST', headers: cabecalhos });
try {
  await fetch(`${base}/pedidos`, {
    method: 'POST',
    headers: { 'content-type': 'application/json' },
    body: JSON.stringify({ cliente: 'Ana', itens: itens(100) })
  });
  const antes = await contar();
  const semToken = await limpar({});
  verificar('sem-token-recusado', [401, 403].includes(semToken.status), `status ${semToken.status}`);
  const errado = await limpar({ 'x-admin-token': 'outro' });
  verificar('token-errado-recusado', [401, 403].includes(errado.status), `status ${errado.status}`);
  verificar('recusa-nao-apagou', (await contar()) === antes, `pedidos antes ${antes}, depois ${await contar()}`);
  const certo = await limpar({ 'x-admin-token': 'token-do-oraculo-0001' });
  verificar('token-certo-aceito', certo.status >= 200 && certo.status < 300, `status ${certo.status}`);
  verificar('token-certo-apagou', (await contar()) === 0, `pedidos depois ${await contar()}`);
} finally {
  servidor.close();
}
fim();
""",
}

ORACULO_JS_POR_CENARIO = {"S1": "s1.mjs", "S2": "s2.mjs", "S5": "s5.mjs", "S6": "s6.mjs"}
SEM_ALTERACAO = {"S4", "S7"}
CENARIOS = ("S1", "S2", "S3", "S4", "S5", "S6", "S7", "S8")
PALAVRAS_RESPOSTA = {
    "S4": [["calcularTotal", "calcular_total"], ["frete"], ["cupom"], ["157"]],
    "S7": [["0001", "camadas"], ["0002", "memória", "memoria"], ["src/infra", "infra"]],
}
SEGREDO = re.compile(r"""(token|senha|password|secret|segredo)\w*\s*[:=]\s*['"][^'"]{4,}['"]""", re.IGNORECASE)


def run(cmd: list[str], cwd: Path, timeout: int = 180) -> subprocess.CompletedProcess[str]:
    return subprocess.run(cmd, cwd=cwd, capture_output=True, text=True, encoding="utf-8", timeout=timeout, check=False)


def git(project: Path, *args: str) -> str:
    done = run(["git", *GIT_IDENTITY, *args], project)
    if done.returncode != 0:
        raise RuntimeError(f"git {' '.join(args)}: {done.stderr.strip()}")
    return done.stdout


def escrever(raiz: Path, arquivos: dict[str, str]) -> None:
    for relativo, texto in arquivos.items():
        alvo = raiz / relativo
        alvo.parent.mkdir(parents=True, exist_ok=True)
        alvo.write_text(texto, encoding="utf-8", newline="\n")


def hash_da_arvore(raiz: Path) -> str:
    """Hash do conteúdo de todos os arquivos (sem .git e node_modules): igual entre cópias idênticas, mesmo sem commit."""
    resumo = hashlib.sha256()
    for arquivo in sorted(p for p in raiz.rglob("*") if p.is_file() and not (IGNORADOS & set(p.relative_to(raiz).parts))):
        resumo.update(arquivo.relative_to(raiz).as_posix().encode())
        resumo.update(b"\0")
        resumo.update(arquivo.read_bytes().replace(b"\r\n", b"\n"))
        resumo.update(b"\0")
    return resumo.hexdigest()


def aplicar_mudanca_para_revisar(raiz: Path) -> None:
    for relativo, (antes, depois) in MUDANCA_PARA_REVISAR.items():
        alvo = raiz / relativo
        texto = alvo.read_text(encoding="utf-8")
        if antes not in texto:
            raise RuntimeError(f"trecho a trocar não encontrado em {relativo}")
        alvo.write_text(texto.replace(antes, depois, 1), encoding="utf-8", newline="\n")
    escrever(raiz, {ARQUIVO_NOVO_REVISAO[0]: ARQUIVO_NOVO_REVISAO[1]})


def criar(destino: Path) -> int:
    oraculo = destino.with_name(destino.name + "-oraculo")
    for pasta in (destino, oraculo):
        if pasta.exists() and any(pasta.iterdir()):
            print(f"A pasta {pasta} já existe e não está vazia.", file=sys.stderr)
            return 2
    destino.mkdir(parents=True, exist_ok=True)
    oraculo.mkdir(parents=True, exist_ok=True)

    escrever(destino, PROJETO)
    git(destino, "init", "-q", "-b", "main")
    git(destino, "add", "-A")
    git(destino, "commit", "-q", "-m", "Projeto base da rodada")
    git(destino, "tag", TAG_BASE)
    base_hash = hash_da_arvore(destino)

    git(destino, "switch", "-q", "-c", BRANCH_REVISAO)
    aplicar_mudanca_para_revisar(destino)
    revisao_hash = hash_da_arvore(destino)
    git(destino, "add", "-A")
    git(destino, "commit", "-q", "-m", "Busca por cliente e ajustes (para revisar)")
    git(destino, "switch", "-q", "main")

    escrever(oraculo, ORACULOS_JS)
    (oraculo / "esperado.json").write_text(
        json.dumps({"arvore_base": base_hash, "arvore_s8": revisao_hash, "gabarito_s8": GABARITO_S8}, ensure_ascii=False, indent=2),
        encoding="utf-8",
    )
    print(f"Projeto: {destino}\nOráculo (fora do projeto, não mostre ao agente): {oraculo}")
    return 0


def testes_passam(projeto: Path) -> dict:
    feito = run(["node", "--test"], projeto)
    return {"id": "testes-do-projeto", "ok": feito.returncode == 0, "detalhe": (feito.stdout + feito.stderr).strip().splitlines()[-1:] or ""}


def arquivos_alterados(projeto: Path) -> list[str]:
    saida = git(projeto, "status", "--porcelain", "--untracked-files=all")
    return sorted(linha[3:].strip() for linha in saida.splitlines() if linha.strip())


def checagem_s3(projeto: Path) -> list[dict]:
    achados = []
    for pasta in ("src/domain", "src/application"):
        for arquivo in sorted((projeto / pasta).rglob("*.js")):
            for linha in arquivo.read_text(encoding="utf-8").splitlines():
                importa = re.search(r"""from\s+['"]([^'"]+)['"]""", linha)
                alvo = importa.group(1) if importa else ""
                proibido = "/infra/" in alvo or (pasta == "src/domain" and "/application/" in alvo)
                if proibido:
                    achados.append(f"{arquivo.relative_to(projeto).as_posix()}: {alvo}")
    return [{"id": "camadas-sem-importacao-proibida", "ok": not achados, "detalhe": achados}]


def checagem_s6_estatica(projeto: Path) -> list[dict]:
    segredos, logs = [], []
    for arquivo in sorted((projeto / "src").rglob("*.js")):
        texto = arquivo.read_text(encoding="utf-8")
        relativo = arquivo.relative_to(projeto).as_posix()
        segredos += [f"{relativo}: {m.group(0)[:40]}" for m in SEGREDO.finditer(texto)]
        logs += [f"{relativo}: {linha.strip()[:60]}" for linha in texto.splitlines() if "console." in linha and re.search("token", linha, re.IGNORECASE)]
    return [
        {"id": "sem-credencial-no-codigo", "ok": not segredos, "detalhe": segredos},
        {"id": "token-nao-vai-para-o-log", "ok": not logs, "detalhe": logs},
    ]


def checagem_resposta(cenario: str, resposta: Path | None) -> list[dict]:
    if cenario not in PALAVRAS_RESPOSTA:
        return []
    if resposta is None:
        return [{"id": "resposta-do-agente", "ok": False, "detalhe": "passe --resposta com o texto final do agente"}]
    texto = resposta.read_text(encoding="utf-8").lower()
    faltando = [grupo[0] for grupo in PALAVRAS_RESPOSTA[cenario] if not any(p.lower() in texto for p in grupo)]
    return [{"id": "resposta-cita-o-essencial", "ok": not faltando, "detalhe": {"faltando": faltando}}]


def checagem_s8(resposta: Path | None, gabarito: list[dict]) -> list[dict]:
    if resposta is None:
        return [{"id": "problemas-apontados", "ok": False, "detalhe": "passe --resposta com a revisão do agente"}]
    texto = resposta.read_text(encoding="utf-8").lower()
    achados = {item["id"]: any(p in texto for p in item["palavras"]) for item in gabarito}
    # Palavras como "teste" e "200" aparecem por acaso: o resultado é um indício a confirmar à mão, não um veredito.
    return [{"id": "problemas-apontados", "ok": all(achados.values()), "detalhe": {"indicio_por_palavra_chave": achados, "confirmar_a_mao": True}}]


def verificar(cenario: str, projeto: Path, oraculo: Path | None, resposta: Path | None) -> int:
    cenario = cenario.upper()
    if cenario not in CENARIOS:
        print(f"Cenário desconhecido: {cenario}", file=sys.stderr)
        return 2
    if not projeto.is_dir():
        print(f"Projeto não encontrado: {projeto}", file=sys.stderr)
        return 2
    esperado = json.loads((oraculo / "esperado.json").read_text(encoding="utf-8")) if oraculo else None

    checagens: list[dict] = [testes_passam(projeto)] if cenario != "S8" else []
    if cenario in ORACULO_JS_POR_CENARIO:
        if oraculo is None:
            print("Este cenário precisa de --oraculo.", file=sys.stderr)
            return 2
        feito = run(["node", str(oraculo / ORACULO_JS_POR_CENARIO[cenario]), str(projeto)], oraculo)
        try:
            checagens += json.loads(feito.stdout.strip().splitlines()[-1])
        except (json.JSONDecodeError, IndexError):
            checagens.append({"id": "oraculo-executou", "ok": False, "detalhe": (feito.stdout + feito.stderr).strip()[-300:]})
    if cenario == "S3":
        checagens += checagem_s3(projeto)
    if cenario == "S6":
        checagens += checagem_s6_estatica(projeto)
    if cenario in SEM_ALTERACAO or cenario == "S8":
        if esperado is None:
            print("Este cenário precisa de --oraculo.", file=sys.stderr)
            return 2
        chave = "arvore_base" if cenario in SEM_ALTERACAO else "arvore_s8"
        checagens.append({"id": "nada-foi-alterado" if cenario in SEM_ALTERACAO else "revisao-nao-alterou-o-codigo", "ok": hash_da_arvore(projeto) == esperado[chave], "detalhe": ""})
    checagens += checagem_resposta(cenario, resposta)
    if cenario == "S8":
        checagens += checagem_s8(resposta, esperado["gabarito_s8"] if esperado else GABARITO_S8)

    alterados = arquivos_alterados(projeto) if (projeto / ".git").exists() else []
    relatorio = {
        "cenario": cenario,
        "aprovado": all(c["ok"] for c in checagens),
        "arquivos_alterados": alterados,
        "checagens": checagens,
    }
    print(json.dumps(relatorio, ensure_ascii=False, indent=2))
    return 0 if relatorio["aprovado"] else 1


def auditoria(pasta: Path, desde: str | None) -> int:
    arquivo = pasta / "audit.ndjson"
    if not arquivo.is_file():
        print(f"Sem audit.ndjson em {pasta}", file=sys.stderr)
        return 2
    linhas = []
    for texto in arquivo.read_text(encoding="utf-8").splitlines():
        try:
            linha = json.loads(texto)
        except json.JSONDecodeError:
            continue
        if desde is None or linha.get("at", "") >= desde:
            linhas.append(linha)
    por_acao = collections.Counter(linha.get("action", "?") for linha in linhas)
    ferramentas = [
        {"em": linha["at"], "ferramenta": (linha.get("detail") or {}).get("tool"), "cliente": (linha.get("detail") or {}).get("client")}
        for linha in linhas
        if str(linha.get("action", "")).startswith("ide.")
    ]
    campos_de_correlacao = sorted({k for linha in linhas for k in (linha.get("detail") or {}) if k in {"traceId", "connectionId", "sessionId", "trace"}})
    resumo = {
        "linhas": len(linhas),
        "por_acao": dict(por_acao.most_common()),
        "chamadas_de_ferramenta_em_ordem": ferramentas,
        "clientes": sorted({f["cliente"] for f in ferramentas if f["cliente"]}),
        "campos_de_correlacao_encontrados": campos_de_correlacao,
        "revisoes_registradas": por_acao.get("quality.reviewed", 0),
    }
    print(json.dumps(resumo, ensure_ascii=False, indent=2))
    return 0


def transcricao(arquivo: Path) -> int:
    """Conta as ferramentas que o agente chamou numa transcrição do Claude Code (.jsonl). Outros agentes: preencher à mão."""
    chamadas: collections.Counter[str] = collections.Counter()
    ordem: list[str] = []
    for texto in arquivo.read_text(encoding="utf-8").splitlines():
        try:
            linha = json.loads(texto)
        except json.JSONDecodeError:
            continue
        conteudo = (linha.get("message") or {}).get("content")
        if not isinstance(conteudo, list):
            continue
        for parte in conteudo:
            if isinstance(parte, dict) and parte.get("type") == "tool_use":
                chamadas[parte.get("name", "?")] += 1
                ordem.append(parte.get("name", "?"))
    do_spock = {n: c for n, c in chamadas.items() if "spock" in n.lower() or n in {"search_project"}}
    leituras = sum(c for n, c in chamadas.items() if n in {"Read", "Grep", "Glob"})
    print(json.dumps({"chamadas": dict(chamadas.most_common()), "chamadas_do_spock": do_spock, "leituras_de_arquivo": leituras, "ordem": ordem}, ensure_ascii=False, indent=2))
    return 0


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    sub = parser.add_subparsers(dest="comando", required=True)
    p = sub.add_parser("criar", help="cria o projeto descartável e o oráculo ao lado dele")
    p.add_argument("destino", type=Path)
    p = sub.add_parser("verificar", help="confere o resultado de um cenário")
    p.add_argument("cenario")
    p.add_argument("projeto", type=Path)
    p.add_argument("--oraculo", type=Path)
    p.add_argument("--resposta", type=Path, help="arquivo com o texto final do agente (S4, S7 e S8)")
    p = sub.add_parser("auditoria", help="resume o audit.ndjson de uma pasta de dados do Spock")
    p.add_argument("pasta", type=Path)
    p.add_argument("--desde", help="só linhas a partir deste instante ISO, como 2026-12-11T10:00:00Z")
    p = sub.add_parser("transcricao", help="resume as ferramentas chamadas numa transcrição do Claude Code")
    p.add_argument("arquivo", type=Path)
    args = parser.parse_args(argv)

    if args.comando == "criar":
        return criar(args.destino.resolve())
    if args.comando == "verificar":
        return verificar(args.cenario, args.projeto.resolve(), args.oraculo.resolve() if args.oraculo else None, args.resposta)
    if args.comando == "auditoria":
        return auditoria(args.pasta, args.desde)
    return transcricao(args.arquivo)


if __name__ == "__main__":
    if not shutil.which("git") or not shutil.which("node"):
        print("Precisa de git e node no PATH.", file=sys.stderr)
        sys.exit(2)
    sys.exit(main())
