// Embrulha o CLI do Tauri: em `tauri dev` o motor (sidecar) é reconstruído antes de abrir o aplicativo, para a janela nunca
// subir com um motor mais velho que o código. O Cargo copia o sidecar durante a compilação do host, por isso a reconstrução
// vem antes dele e não dentro do `beforeDevCommand` (que roda junto com o Cargo e deixaria o motor antigo ser copiado).
// Qualquer outro subcomando (`build`, `info`, ...) passa direto. `SPOCK_SKIP_ENGINE_BUILD=1` pula a reconstrução.
import { spawnSync } from 'node:child_process';
import { copyFileSync, existsSync, mkdirSync, statSync } from 'node:fs';
import { dirname, join, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';

const root = resolve(dirname(fileURLToPath(import.meta.url)), '..');
const host = join(root, 'desktop', 'host');
const binaries = join(host, 'src-tauri', 'binaries');

// RID do .NET e o triple que o Tauri espera no nome do sidecar, como em scripts/build-runtime.ps1.
const TARGETS = {
  'win32-x64': {
    rid: 'win-x64',
    triple: 'x86_64-pc-windows-msvc',
    ext: '.exe'
  },
  'linux-x64': {
    rid: 'linux-x64',
    triple: 'x86_64-unknown-linux-gnu',
    ext: ''
  },
  'darwin-arm64': { rid: 'osx-arm64', triple: 'aarch64-apple-darwin', ext: '' },
  'darwin-x64': { rid: 'osx-x64', triple: 'x86_64-apple-darwin', ext: '' }
};

function run(command, args, options = {}) {
  const result = spawnSync(command, args, {
    stdio: 'inherit',
    cwd: root,
    shell: process.platform === 'win32',
    ...options
  });
  return result.status ?? 1;
}

function rebuildEngine() {
  const target = TARGETS[`${process.platform}-${process.arch}`];
  if (!target) {
    console.warn(`[spock] Sem reconstrução automática do motor em ${process.platform}-${process.arch}.`);
    return;
  }

  const out = join(root, 'dist', 'runtime', target.rid);
  console.log('[spock] Reconstruindo o motor antes de abrir o aplicativo (SPOCK_SKIP_ENGINE_BUILD=1 pula)...');
  const status = run('dotnet', [
    'publish',
    join(root, 'runtime', 'Mariliz.Runtime', 'Mariliz.Runtime.csproj'),
    '-c',
    'Release',
    '-r',
    target.rid,
    '--self-contained',
    'true',
    '-p:PublishSingleFile=true',
    '-p:IncludeNativeLibrariesForSelfExtract=true',
    '-p:DebugType=none',
    '-p:SpockEdition=development',
    '-nologo',
    '-v',
    'q',
    '-o',
    out
  ]);
  if (status !== 0) {
    console.error(
      '[spock] O build do motor falhou; o aplicativo não foi aberto para não subir com um motor desatualizado.'
    );
    process.exit(status);
  }

  const built = join(out, `Mariliz.Runtime${target.ext}`);
  const sidecar = join(binaries, `mariliz-runtime-${target.triple}${target.ext}`);
  mkdirSync(binaries, { recursive: true });
  // Só copia quando mudou: tocar o arquivo à toa faria o Cargo recopiar e recompilar o host.
  if (
    !existsSync(sidecar) ||
    statSync(built).size !== statSync(sidecar).size ||
    statSync(built).mtimeMs > statSync(sidecar).mtimeMs
  ) {
    copyFileSync(built, sidecar);
    console.log(`[spock] Motor atualizado em ${sidecar}`);
  } else {
    console.log('[spock] Motor já estava atualizado.');
  }

  // O lançador `spock` também é sidecar e o Tauri recusa compilar sem ele; só é gerado se faltar.
  const launcher = join(binaries, `spock-${target.triple}${target.ext}`);
  if (!existsSync(launcher)) {
    console.log('[spock] Gerando o lançador spock, que ainda não existe...');
    const launcherDir = join(root, 'desktop', 'launcher');
    const cargo = run('cargo', [
      'build',
      '--release',
      '--locked',
      '--manifest-path',
      join(launcherDir, 'Cargo.toml'),
      '--target',
      target.triple
    ]);
    if (cargo !== 0) process.exit(cargo);
    copyFileSync(join(launcherDir, 'target', target.triple, 'release', `spock${target.ext}`), launcher);
  }
}

const args = process.argv.slice(2);
if (args[0] === 'dev' && process.env.SPOCK_SKIP_ENGINE_BUILD !== '1') rebuildEngine();

process.exit(run('pnpm', ['exec', 'tauri', ...args], { cwd: host }));
