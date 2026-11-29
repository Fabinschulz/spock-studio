# Semeia dados SINTÉTICOS da Gestão numa pasta MARILIZ_DATA_DIR descartável, para ver Portfólio, Acompanhamento e Relatório com
# números sem credencial do GitHub ou do Jira (os conectores têm endereço fixo e não há conector falso). Escreve só arquivos:
# `integrations/connections.json` e `integrations/data/<projeto>/<integração>.json`. Não há segredo no cofre, então qualquer
# sincronização ou teste de conexão falha antes de sair da máquina. Valida o que a Gestão lê e calcula, não a sincronização.
# Uso (com o aplicativo fechado ou aberto; a Gestão lê os arquivos a cada pedido):
#   .\scripts\seed-gestao-sintetica.ps1 -Data C:\temp\spock-dados -Paths C:\temp\projeto-a, C:\temp\projeto-b
# Os caminhos são as pastas dos projetos já abertos no aplicativo; o id do projeto é calculado como o motor calcula.
param(
    [Parameter(Mandatory)][string]$Data,
    [Parameter(Mandatory)][string[]]$Paths,
    [string[]]$ProjectIds = @()   # opcional: ids vistos no app; sem isso, calculados pelo caminho
)

function Sha12([string]$text) {
    $bytes = [System.Text.Encoding]::UTF8.GetBytes($text)
    $hash = [System.Security.Cryptography.SHA256]::Create().ComputeHash($bytes)
    (($hash | ForEach-Object { $_.ToString('x2') }) -join '')
}
function Ymd($d) { $d.ToString('yyyy-MM-dd') }
function Iso($d) { $d.ToUniversalTime().ToString('yyyy-MM-ddTHH:mm:ss.fffZ') }

$now = [DateTimeOffset]::UtcNow
$root = Join-Path $Data 'integrations'
New-Item -ItemType Directory -Force (Join-Path $root 'data') | Out-Null

function New-Item-Record($kind, $id, $title, $type, $status, $category, $assignees, $labels, $created, $closed, $due, $milestone, $blockedBy, $transitions) {
    $item = [ordered]@{
        kind = $kind; externalId = "$id"; title = $title; type = $type; status = $status; statusCategory = $category
        assignees = [object[]]$assignees; labels = [object[]]$labels
        createdAt = Iso $created; updatedAt = Iso ($(if ($closed) { $closed } else { $created.AddDays(1) }))
        closedAt = $(if ($closed) { Iso $closed } else { $null })
        dueDate = $due; parent = $null; url = "https://exemplo.invalid/sintetico/$id"
        transitions = [object[]]$transitions
        blockedBy = [object[]]$blockedBy
        milestones = [object[]]@($(if ($milestone) { [ordered]@{ name = $milestone.Name; dueDate = $milestone.Due } }))
    }
    [ordered]@{ item = $item; hash = (Sha12 "$kind$id$title"); firstSyncedAt = Iso $now.AddHours(-2); syncedAt = Iso $now.AddHours(-2) }
}
function Trans($at, $from, $to) { [ordered]@{ at = Iso $at; from = $from; to = $to } }

function New-Project-Items([string]$flavor) {
    $items = @()
    $n = 100
    if ($flavor -eq 'pedidos') {
        # 24 entregues em 8 semanas, 3 por semana, com tempos de ciclo e de espera variados
        for ($w = 0; $w -lt 8; $w++) {
            for ($k = 0; $k -lt 3; $k++) {
                $n++
                $closed = $now.AddDays(-7 * $w - 1 - 2 * $k)
                $lead = 3 + (($n * 7) % 9)
                $created = $closed.AddDays(-$lead)
                $started = $created.AddDays([Math]::Max(1, [Math]::Floor($lead / 3)))
                $tr = @((Trans $started 'todo' 'inProgress'), (Trans $closed 'inProgress' 'done'))
                $items += , (New-Item-Record 'issues' $n "Entregue $n - ajuste no cálculo de pedido" 'Task' 'closed' 'done' @('ana') @('pedidos') $created $closed $null $null $null $tr)
            }
        }
        # em andamento, uma parada e uma bloqueada
        $n++; $items += , (New-Item-Record 'issues' $n "Recalcular frete por região" 'Task' 'open' 'inProgress' @('bia') @('frete') $now.AddDays(-9) $null $null @{Name='Release 1.2';Due=(Ymd ($now.UtcDateTime.AddDays(7)))} $null @((Trans $now.AddDays(-6) 'todo' 'inProgress')))
        $n++; $items += , (New-Item-Record 'issues' $n "Migrar tabela de descontos" 'Task' 'open' 'inProgress' @('caio') @('descontos', 'blocked') $now.AddDays(-25) $null (Ymd ($now.UtcDateTime.AddDays(-4))) @{Name='Release 1.2';Due=(Ymd ($now.UtcDateTime.AddDays(7)))} $null @((Trans $now.AddDays(-20) 'todo' 'inProgress')))
        $n++; $items += , (New-Item-Record 'issues' $n "Corrigir arredondamento de centavos" 'Bug' 'open' 'inProgress' @('ana') @('bug') $now.AddDays(-40) $null $null $null $null @((Trans $now.AddDays(-35) 'todo' 'inProgress')))
        $n++; $items += , (New-Item-Record 'issues' $n "Integração com gateway de pagamento" 'Task' 'open' 'inProgress' @('bia') @('pagamento') $now.AddDays(-12) $null $null @{Name='Beta';Due=(Ymd ($now.UtcDateTime.AddDays(-10)))} @('conn-bloqueio-externo') @((Trans $now.AddDays(-8) 'todo' 'inProgress')))
        # a fazer, alguns atrasados
        for ($i = 0; $i -lt 8; $i++) {
            $n++
            $due = if ($i -lt 3) { Ymd ($now.UtcDateTime.AddDays(-2 - $i)) } elseif ($i -lt 6) { Ymd ($now.UtcDateTime.AddDays(5 + $i)) } else { $null }
            $ms = if ($i -lt 4) { @{Name='Beta';Due=(Ymd ($now.UtcDateTime.AddDays(-10)))} } elseif ($i -lt 7) { @{Name='Release 1.2';Due=(Ymd ($now.UtcDateTime.AddDays(7)))} } else { $null }
            $items += , (New-Item-Record 'issues' $n "Pendente $n - requisito de pedido" 'Task' 'open' 'todo' @() @('backlog') $now.AddDays(-10 - $i) $null $due $ms $null @())
        }
    } else {
        for ($i = 0; $i -lt 4; $i++) {
            $n++
            $closed = $now.AddDays(-5 - 9 * $i); $created = $closed.AddDays(-6)
            $items += , (New-Item-Record 'issues' $n "Catálogo $n - ajuste de slug" 'Task' 'closed' 'done' @('duda') @('catalogo') $created $closed $null $null $null @((Trans $created.AddDays(2) 'todo' 'inProgress'), (Trans $closed 'inProgress' 'done')))
        }
        for ($i = 0; $i -lt 3; $i++) {
            $n++
            $items += , (New-Item-Record 'issues' $n "Catálogo $n - filtro por categoria" 'Task' 'open' 'todo' @() @('backlog') $now.AddDays(-3 - $i) $null $null $null $null @())
        }
        $n++
        $items += , (New-Item-Record 'pullRequests' $n "PR $n - normaliza acentos no slug" 'PullRequest' 'merged' 'done' @('duda') @() $now.AddDays(-20) $now.AddDays(-18) $null $null $null @())
    }
    $items
}

$connections = @()
$integrations = @()
for ($p = 0; $p -lt $Paths.Count; $p++) {
    $path = $Paths[$p].TrimEnd('\', '/')
    $projId = if ($ProjectIds.Count -gt $p) { $ProjectIds[$p] } else { 'p-' + (Sha12 $path.ToUpperInvariant()).Substring(0, 12) }
    $suffix = (Sha12 "conn$path").Substring(0, 12)
    $connId = "conn-$suffix"
    $intId = 'pint-' + (Sha12 "int$path").Substring(0, 12)
    $flavor = if ($p -eq 0) { 'pedidos' } else { 'catalogo' }
    $connections += , ([ordered]@{
            id = $connId; provider = 'github'; name = "SINTETICO $flavor (nao e servico real)"; account = 'sintetico'
            status = 'connected'; scopes = [object[]]@(); settings = [ordered]@{}
            connectedAt = Iso $now.AddDays(-30); checkedAt = Iso $now.AddHours(-2); lastSyncAt = Iso $now.AddHours(-2); lastError = $null; connectorVersion = '1'
        })
    $integrations += , ([ordered]@{
            id = $intId; projectId = $projId; connectionId = $connId; provider = 'github'
            scope = [ordered]@{ resource = "sintetico/$flavor"; resourceName = "sintetico/$flavor"; dataKinds = [object[]]@('issues', 'pullRequests') }
            policy = [ordered]@{ feedsKnowledge = $false }; linkedAt = Iso $now.AddDays(-30)
        })
    $itemRecords = New-Project-Items $flavor
    $map = [ordered]@{}
    foreach ($r in $itemRecords) { $map["$($r.item.kind):$($r.item.externalId)"] = $r }
    $exec = [ordered]@{
        id = "sync-$suffix"; startedAt = Iso $now.AddHours(-2).AddMinutes(-1); finishedAt = Iso $now.AddHours(-2); status = 'succeeded'
        incremental = $false; pages = 1; fetched = $itemRecords.Count; created = $itemRecords.Count; updated = 0; unchanged = 0; error = $null
    }
    $synced = [ordered]@{ checkpoint = Iso $now.AddHours(-2); items = $map; history = [object[]]@($exec) }
    $dir = Join-Path $root "data\$projId"
    New-Item -ItemType Directory -Force $dir | Out-Null
    $json = $synced | ConvertTo-Json -Depth 12
    [System.IO.File]::WriteAllText((Join-Path $dir "$intId.json"), $json, (New-Object System.Text.UTF8Encoding($false)))
    Write-Output "$flavor -> projeto $projId, $($itemRecords.Count) itens"
}
$doc = [ordered]@{ connections = [object[]]$connections; integrations = [object[]]$integrations }
[System.IO.File]::WriteAllText((Join-Path $root 'connections.json'), ($doc | ConvertTo-Json -Depth 12), (New-Object System.Text.UTF8Encoding($false)))
Write-Output 'ok'
