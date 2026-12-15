#!/usr/bin/env node
// Instala o llama-server (Vulkan x64) em runtime/native/llama-win-x64 — mesmo critério do Kaivor.
const fs = require('node:fs')
const fsp = require('node:fs/promises')
const path = require('node:path')
const { pipeline } = require('node:stream/promises')
const { spawnSync } = require('node:child_process')

const root = path.resolve(__dirname, '..')
const vendorDir = path.join(root, 'runtime', 'native', 'llama-win-x64')
const releaseTag = process.env.SPOCK_LLAMA_RELEASE || 'b9862'
const zipUrl =
  process.env.SPOCK_LLAMA_ZIP_URL ||
  `https://github.com/ggml-org/llama.cpp/releases/download/${releaseTag}/llama-${releaseTag}-bin-win-vulkan-x64.zip`
const zipPath = path.join(vendorDir, 'llama-bin.zip')
const extractDir = path.join(vendorDir, 'extract')

async function download(url, targetPath) {
  console.log(`Downloading ${url}`)
  const response = await fetch(url)
  if (!response.ok) throw new Error(`Download failed ${response.status}: ${url}`)
  await pipeline(response.body, fs.createWriteStream(targetPath))
}

function extractZip(zip, destination) {
  const ps = spawnSync(
    'powershell',
    [
      '-NoProfile',
      '-NonInteractive',
      '-Command',
      `Expand-Archive -LiteralPath '${zip}' -DestinationPath '${destination}' -Force`
    ],
    { stdio: 'inherit' }
  )
  if (ps.status !== 0) throw new Error('Failed to extract llama.cpp release zip.')
}

function findServerDir(base) {
  const queue = [base]
  while (queue.length) {
    const current = queue.shift()
    for (const entry of fs.readdirSync(current, { withFileTypes: true })) {
      const entryPath = path.join(current, entry.name)
      if (entry.isDirectory()) queue.push(entryPath)
      else if (/^llama-server\.exe$/i.test(entry.name)) return current
    }
  }
  throw new Error('llama-server.exe not found inside release zip.')
}

async function main() {
  if (process.platform !== 'win32') {
    console.log('Spock Windows llama.cpp install: skipped on this platform.')
    return
  }
  await fsp.mkdir(vendorDir, { recursive: true })
  await fsp.rm(extractDir, { recursive: true, force: true })
  await fsp.mkdir(extractDir, { recursive: true })
  await download(zipUrl, zipPath)
  extractZip(zipPath, extractDir)
  const serverDir = findServerDir(extractDir)
  for (const entry of fs.readdirSync(serverDir)) {
    await fsp.copyFile(path.join(serverDir, entry), path.join(vendorDir, entry))
  }
  await fsp.rm(extractDir, { recursive: true, force: true })
  await fsp.rm(zipPath, { force: true })
  console.log(`Installed llama-server to ${vendorDir}`)
}

main().catch((error) => {
  console.error(error)
  process.exit(1)
})
