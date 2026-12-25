using System.Text;
using System.Text.Json;
using Mariliz.Application.Design;

namespace Mariliz.Application.Scaffold;

// A conferência visual que vai junto do projeto (npm run check:visual): abre cada tela num navegador, em largura de celular e de computador (nos dois
// temas) e numa intermediária, e reprova corte, aperto, sobreposição, altura desigual, travessão no lugar de dado e rolagem horizontal. Vai no projeto porque o navegador da avaliação do Spock é opcional, fica fora do
// instalador e precisa do app já no ar; aqui o próprio script sobe o app, responde a API com dados de exemplo e usa o navegador da máquina.
internal static class ScaffoldVisual
{
    public const string CheckFile = "scripts/visual-check.mjs";
    public const string MeasureFile = "scripts/visual-measure.mjs";
    public const string ScreensFile = "scripts/visual-screens.mjs";

    /// <summary>O nome do script do package.json: é por ele que o Spock reconhece e roda a verificação.</summary>
    public const string Script = "check:visual";
    public const string Command = "node scripts/visual-check.mjs";

    /// <summary>A saída do script quando a máquina não tem navegador: não é reprovação, é verificação que não rodou.</summary>
    public const string MissingBrowser = "NAVEGADOR_AUSENTE";

    public static readonly (string Package, string Version) Driver = ("playwright-core", "1.66.1");

    /// <param name="keyGate">O app pede a chave de acesso: a conferência passa pela tela de acesso antes de cada tela.</param>
    /// <param name="contextRoute">Uma tela que depende do contexto: conferida também sem ele e com a troca aberta.</param>
    public static IReadOnlyList<(string File, string Title, string Content)> Files(InterfaceLayout? layout, bool keyGate = false, bool existingApi = false,
        ScaffoldContextParameter? context = null, string? contextRoute = null, IReadOnlyList<string>? codes = null) =>
    [
        (CheckFile, "Gravar a conferência visual: cada tela em celular, janela intermediária e computador", Check),
        (MeasureFile, "Gravar as medições da conferência visual: corte, aperto, sobreposição, altura, travessão e rolagem", Measure),
        (ScreensFile, "Gravar o que a conferência visual abre, com os dados de exemplo da API", Screens(layout, keyGate, existingApi, context, contextRoute, codes ?? []))
    ];

    private static string Screens(InterfaceLayout? layout, bool keyGate, bool existingApi, ScaffoldContextParameter? context, string? contextRoute, IReadOnlyList<string> codes)
    {
        var examples = layout is null ? [] : ScaffoldScreens.Examples(layout, existingApi);
        var api = new StringBuilder();
        var screens = new StringBuilder();
        foreach (var example in examples)
        {
            var slug = example.Resource.Slug;
            var route = example.Screen.Route;
            api.Append($"  'GET /api/{slug}': {{ items{(example.Flags.Contains("paginated") ? ", total: 23" : "")} }},\n");
            if (example.Flags.Contains("detail"))
            {
                api.Append($"  'GET /api/{slug}/1': items[0],\n");
                screens.Append($"  {{ name: '{slug}-detalhe', route: '{route}', open: [{{ role: 'button', name: /^Ver / }}] }},\n");
            }
            var create = "{ role: 'button', name: 'Criar' }, ";
            if (example.Flags.Overlaps(["createModal", "createDrawer"]))
                screens.Append($"  {{ name: '{slug}-criar', route: '{route}', open: [{create.TrimEnd(',', ' ')}] }},\n");
            if (example.Flags.Contains("createPage")) screens.Append($"  {{ name: '{slug}-criar', route: '{route}/novo' }},\n");
            if (example.Flags.Contains("create"))
                screens.Append($"  {{ name: '{slug}-criar-com-erro', route: '{(example.Flags.Contains("createPage") ? route + "/novo" : route)}', open: [{(example.Flags.Overlaps(["createModal", "createDrawer"]) ? create : "")}{{ role: 'button', name: 'Salvar' }}] }},\n");
            if (example.Flags.Contains("delete"))
                screens.Append($"  {{ name: '{slug}-apagar', route: '{route}', open: [{{ role: 'button', name: /^Apagar / }}] }},\n");
        }

        var text = new StringBuilder();
        text.Append("// O que a conferência visual (npm run check:visual) abre além das rotas do menu, com as respostas de exemplo da API.\n");
        text.Append("// Toda tela nova que busca dados ganha a resposta em api; toda janela, gaveta ou formulário novo ganha uma entrada em screens.\n\n");
        if (api.Length > 0)
        {
            text.Append("// Nomes compridos de propósito: é o que quebra o layout.\n");
            text.Append("const items = Array.from({ length: 10 }, (_, index) => ({ id: String(index + 1), name: `Registro de exemplo com um nome bem comprido ${index + 1}` }))\n\n");
        }
        text.Append("// A chave é \"MÉTODO /caminho\", como a chamada sai do app. Resposta que nenhuma tela pede reprova: a tela foi conferida sem o dado.\n");
        text.Append("export const api = {\n").Append(api).Append("}\n\n");
        text.Append("// \"open\" são os cliques, pelo papel e pelo nome acessível, até o estado a conferir.\n");
        // No celular o menu abre numa gaveta: confere também aberto.
        if (layout is not null) screens.Insert(0, "  { name: 'menu', route: '/', only: 'celular', open: [{ role: 'button', name: 'Abrir menu de navegação' }] },\n");
        if (contextRoute is not null)
        {
            var route = JsonSerializer.Serialize(contextRoute);
            screens.Append($"  {{ name: 'sem-contexto', route: {route}, storage: {{}} }},\n");
            screens.Append($"  {{ name: 'trocar-contexto', route: {route}, open: [{{ role: 'button', name: /Trocar$/ }}] }},\n");
        }
        // A tela de acesso é conferida como está, sem passar por ela.
        if (keyGate) screens.Insert(0, "  { name: 'acesso', route: '/', public: true },\n");
        text.Append("export const screens = [\n").Append(screens).Append("]\n\n");
        text.Append("// Os passos que passam pela tela de acesso, antes de cada tela que não é public: { label, value } preenche o campo e { role, name } clica.\n");
        text.Append("// O app que passar a pedir acesso escreve os passos aqui, ou nenhuma tela além dele é conferida.\n");
        text.Append("export const access = [").Append(keyGate
            ? $"\n  {{ label: '{ScaffoldAccess.KeyLabel}', value: 'chave-de-exemplo' }},\n  {{ role: 'button', name: '{ScaffoldAccess.SubmitLabel}' }},\n"
            : "").Append("]\n\n");
        text.Append("// Os passos que escolhem o contexto sem o qual a tela fica vazia (tenant, empresa, unidade), depois do acesso e no mesmo formato.\n");
        text.Append("export const prepare = []\n\n");
        text.Append("// O que a tela lê do sessionStorage antes de abrir (o contexto escolhido). Uma entrada de screens pode trazer o próprio storage.\n");
        text.Append("export const storage = {").Append(context is null ? "" : $"\n  '{ScaffoldContext.StorageKey(context)}': '{ScaffoldContext.Example}',\n").Append("}\n\n");
        text.Append("// Os códigos do contrato: um deles escrito na tela reprova. Nos dados de exemplo, use os códigos como a API os devolve.\n");
        text.Append("export const codes = [").Append(string.Join(", ", codes.Where(Unmistakable).Select(code => $"'{code}'"))).Append("]\n");
        return text.ToString();
    }

    // Só o que não se confunde com uma palavra da tela: com separador, todo em maiúsculas ou duas palavras coladas.
    private static bool Unmistakable(string code) =>
        code.Contains('_') || code.Contains('-') || code.Length >= 3 && code.All(char.IsAsciiLetterUpper)
        || code.Zip(code.Skip(1)).Any(pair => char.IsAsciiLetterLower(pair.First) && char.IsAsciiLetterUpper(pair.Second));

    private const string Check = """
        // Conferência visual: abre cada tela num navegador de verdade, em largura de celular e de computador (no tema claro e no escuro) e numa
        // intermediária, e reprova corte, aperto, sobreposição, campo e botão de alturas diferentes, travessão no lugar de dado e rolagem horizontal. Uso: npm run check:visual (ou, só as telas cujo nome tem um trecho: npm run check:visual -- vagas).
        // As capturas ficam em visual-report/, fora do git.
        import { mkdir, rm, writeFile } from 'node:fs/promises'
        import { chromium } from 'playwright-core'
        import { createServer } from 'vite'
        import { measure } from './visual-measure.mjs'
        import * as project from './visual-screens.mjs'

        const viewports = [
          { id: 'celular', width: 390, height: 844 },
          { id: 'computador', width: 1366, height: 820 },
          // Janela pela metade do monitor, com o menu ao lado: onde abas e filtros apertam. O tema não muda o layout, um basta.
          { id: 'intermediaria', width: 1000, height: 820, themes: ['light'] },
        ]
        const themes = ['light', 'dark']
        const report = 'visual-report'
        const { access, api, screens, prepare = [], storage = {}, codes = [] } = project
        const PARALLEL = 4

        // O navegador do próprio computador serve: nada é baixado.
        async function launch() {
          for (const options of [{}, { channel: 'chrome' }, { channel: 'msedge' }]) {
            try {
              return await chromium.launch(options)
            } catch {
              // tenta o próximo
            }
          }
          console.error('NAVEGADOR_AUSENTE: instale o Chrome ou o Edge, ou rode "npx playwright-core install chromium".')
          process.exit(2)
        }

        // Só as chamadas de dados são respondidas aqui: a conferência não precisa do servidor e nunca grava nada nele.
        const used = new Set()

        async function answer(route, server, missing) {
          const request = route.request()
          if (!['xhr', 'fetch'].includes(request.resourceType())) return route.continue()
          // Chamada para fora do app não é dado da tela: não sai do computador.
          if (new URL(request.url()).origin !== new URL(server).origin) return route.abort()
          const key = `${request.method()} ${new URL(request.url()).pathname}`
          if (key in api) {
            used.add(key)
            return route.fulfill({ json: api[key] })
          }
          missing.add(key)
          return route.fulfill({ status: 404, json: { message: 'Sem resposta de exemplo em scripts/visual-screens.mjs' } })
        }

        // { label, value } preenche o campo e { role, name } clica. Devolve o último elemento usado.
        async function run(page, steps) {
          let last
          for (const step of steps) {
            if (step.value === undefined) {
              last = page.getByRole(step.role, { name: step.name }).first()
              await last.click({ timeout: 10_000 })
            } else {
              last = page.getByLabel(step.label).first()
              await last.fill(step.value, { timeout: 10_000 })
            }
          }
          return last
        }

        // Cada aba nasce sem sessão: passa pela tela de acesso com os passos de access e só então escolhe o contexto com os de prepare.
        async function enter(page) {
          const last = await run(page, access)
          await last?.waitFor({ state: 'hidden', timeout: 10_000 })
        }

        async function open(browser, server, viewport, theme, screen, missing) {
          const context = await browser.newContext({ viewport, colorScheme: theme, reducedMotion: 'reduce' })
          await context.addInitScript((entries) => {
            for (const [key, value] of Object.entries(entries)) sessionStorage.setItem(key, value)
          }, screen.storage ?? storage)
          const page = await context.newPage()
          const errors = []
          page.on('pageerror', (error) => errors.push(`erro na tela: ${error.message}`))
          await page.route('**/*', (intercepted) => answer(intercepted, server, missing))
          await page.goto(new URL(screen.route, server).href)
          await page.locator('h1').first().waitFor({ timeout: 30_000 })
          if (!screen.public && access.length) {
            await enter(page)
            await page.locator('h1').first().waitFor({ timeout: 30_000 })
          }
          await settle(page)
          if (!screen.public && prepare.length) {
            await run(page, prepare)
            await settle(page)
          }
          return { context, page, errors }
        }

        async function settle(page) {
          await page.waitForLoadState('networkidle')
          await page.evaluate(() => document.fonts.ready)
          // Janela, gaveta e esqueleto terminam de entrar.
          await page.waitForTimeout(400)
        }

        // Os dados vão para o próprio endereço do app, onde a conferência responde.
        process.env.VITE_API_BASE_URL = ''
        const vite = await createServer({ server: { port: 5199, strictPort: false, forwardConsole: false }, logLevel: 'error' })
        await vite.listen()
        const server = vite.resolvedUrls.local[0]
        const browser = await launch()
        await rm(report, { recursive: true, force: true })
        await mkdir(report, { recursive: true })
        await writeFile(`${report}/.gitignore`, '*\n')

        const failures = []
        const missing = new Set()
        let checked = 0

        try {
          // Os destinos do menu entram sozinhos.
          const home = await open(browser, server, viewports[1], 'light', { route: '/' }, missing)
          const links = await home.page.locator('nav a[href^="/"]').evaluateAll((all) => all.map((link) => link.getAttribute('href')))
          if (!access.length && !links.length && (await home.page.locator('input[type="password"]').count()))
            failures.push('a tela pede acesso: escreva os passos em access de scripts/visual-screens.mjs, ou nenhuma outra tela é conferida')
          await home.context.close()
          const routes = [...new Set(['/', ...links])].filter((route) => !screens.some((screen) => screen.route === route && !screen.open && !screen.public && !screen.storage))
          const only = process.argv[2]
          const all = [...routes.map((route) => ({ name: route === '/' ? 'inicio' : route.slice(1).replaceAll('/', '-'), route })), ...screens].filter(
            (screen) => !only || screen.name.includes(only),
          )

          async function check(viewport, theme, screen) {
            const label = `${screen.name} (${viewport.id}, ${theme === 'light' ? 'claro' : 'escuro'})`
            let opened
            try {
              opened = await open(browser, server, viewport, theme, screen, missing)
              for (const step of screen.open ?? []) {
                await opened.page.getByRole(step.role, { name: step.name }).first().click({ timeout: 10_000 })
                await settle(opened.page)
              }
              const problems = [...opened.errors, ...(await opened.page.evaluate(measure, codes))]
              await opened.page.screenshot({ path: `${report}/${screen.name}-${viewport.id}-${theme}.png` })
              failures.push(...problems.map((problem) => `${label}: ${problem}`))
              checked++
            } catch (error) {
              failures.push(`${label}: não abriu (${error.message.split('\n')[0]})`)
            } finally {
              await opened?.context.close()
            }
          }

          // Poucas abas de cada vez: cabe no tempo sem afogar a máquina.
          const queue = viewports.flatMap((viewport) =>
            (viewport.themes ?? themes).flatMap((theme) => all.filter((screen) => !screen.only || screen.only === viewport.id).map((screen) => [viewport, theme, screen])),
          )
          await Promise.all(
            Array.from({ length: PARALLEL }, async () => {
              for (let next = queue.shift(); next; next = queue.shift()) await check(...next)
            }),
          )
        } finally {
          await browser.close()
          await vite.close()
        }

        // Sem a resposta, a tela conferida foi a de erro: acrescente os dados de exemplo.
        for (const key of missing) failures.push(`sem resposta de exemplo para ${key}: acrescente em scripts/visual-screens.mjs`)
        // Resposta que ninguém pediu é tela conferida vazia: o dado só aparece depois de um passo que falta (escolher o tenant, abrir a aba).
        if (!process.argv[2])
          for (const key of Object.keys(api))
            if (!used.has(key)) failures.push(`${key} tem resposta de exemplo e nenhuma tela a pediu: acrescente o passo em prepare ou em screens, ou tire a resposta`)
        for (const failure of failures.sort()) console.log(`FALHOU ${failure}`)
        console.log(`${checked} telas conferidas, ${failures.length} problema(s). Capturas em ${report}/.`)
        process.exit(failures.length ? 1 : 0)

        """;

    private const string Measure = """
        // Roda dentro da página (page.evaluate): mede o que o teste com jsdom não vê. Cada problema é uma frase; lista vazia é tela sem corte, aperto nem sobreposição.
        export function measure(codes = []) {
          const EDGE = 4
          const problems = []
          const width = document.documentElement.clientWidth

          const visible = (element) => {
            const style = getComputedStyle(element)
            const box = element.getBoundingClientRect()
            if (style.visibility === 'hidden' || style.display === 'none' || Number(style.opacity) < 0.05) return false
            // 1px é o texto só para leitor de tela; muito à esquerda é o atalho que só aparece no foco; aria-hidden é a camada atrás de uma janela.
            return box.width > 2 && box.height > 2 && box.right > -500 && !element.closest('[aria-hidden="true"]')
          }
          const name = (element) => {
            const text = (element.getAttribute('aria-label') || element.textContent || '').replace(/\s+/g, ' ').trim()
            return `${element.tagName.toLowerCase()} "${text.slice(0, 40)}"`
          }
          const scrolls = (element) => {
            for (let parent = element.parentElement; parent && parent !== document.body; parent = parent.parentElement)
              if (/(auto|scroll)/.test(getComputedStyle(parent).overflowX) && parent.scrollWidth > parent.clientWidth) return true
            return false
          }
          const textRects = (element) => {
            const rects = []
            const walker = document.createTreeWalker(element, NodeFilter.SHOW_TEXT)
            for (let node = walker.nextNode(); node; node = walker.nextNode()) {
              if (!node.textContent.trim() || !node.parentElement || !visible(node.parentElement)) continue
              const range = document.createRange()
              range.selectNodeContents(node)
              rects.push(...[...range.getClientRects()].filter((rect) => rect.width > 1))
            }
            return rects
          }

          if (document.documentElement.scrollWidth > width + 1) problems.push(`rolagem horizontal de ${document.documentElement.scrollWidth - width}px`)

          // No celular o cabeçalho é uma linha só: menu, nome do produto e as ações que couberem.
          const header = document.querySelector('header')
          if (width < 600 && header && visible(header) && header.getBoundingClientRect().height > 80)
            problems.push(`cabeçalho com ${Math.round(header.getBoundingClientRect().height)}px no celular: o que não couber numa linha vai para o menu`)

          // Código do contrato escrito na tela: a pessoa lê o nome, não o valor que a API devolve.
          const known = new Set(codes)
          const rawCode = (text) => (known.has(text) ? text : /\b[A-Z]{2,}(?:_[A-Z]{2,})+\b/.exec(text)?.[0])

          // Botões e abas: rótulo numa linha só, dentro do botão, e o ícone com folga da borda.
          for (const button of document.querySelectorAll('button, [role="button"], a.MuiButton-root, [role="tab"]')) {
            if (!visible(button) || button.getBoundingClientRect().height > 120) continue
            const box = button.getBoundingClientRect()
            const rects = textRects(button)
            const lines = []
            for (const rect of rects) if (!lines.some((top) => Math.abs(top - rect.top) < rect.height / 2)) lines.push(rect.top)
            if (lines.length > 1 && button.matches('.MuiButton-root, [role="tab"]')) problems.push(`${name(button)}: rótulo quebrado em ${lines.length} linhas`)
            if (button.scrollWidth > button.clientWidth + 1) problems.push(`${name(button)}: o conteúdo não cabe no botão`)
            const icon = button.querySelector('svg')
            if (icon && rects.length && visible(icon.parentElement)) {
              const glyph = icon.getBoundingClientRect()
              if (glyph.width > 1 && Math.min(glyph.left - box.left, box.right - glyph.right) < EDGE) problems.push(`${name(button)}: ícone colado na borda`)
            }
          }

          // Texto cortado (sem rolagem para alcançar) ou para fora da tela.
          for (const element of document.body.querySelectorAll('*')) {
            if (!visible(element) || element.closest('svg')) continue
            if (![...element.childNodes].some((node) => node.nodeType === Node.TEXT_NODE && node.textContent.trim())) continue
            const own = [...element.childNodes].filter((node) => node.nodeType === Node.TEXT_NODE).map((node) => node.textContent).join('').trim()
            const code = element.closest('code, pre') ? undefined : rawCode(own)
            if (code) problems.push(`"${code}": código cru na tela; mostre o rótulo (src/shared/labels/code-labels.ts)`)
            // Dado ausente é "Sem dado": um texto que é só travessão ou meia-risca não diz nada.
            if (/^[\u2012-\u2015]+$/.test(element.textContent.trim())) problems.push(`${name(element.parentElement)}: só um traço no lugar do dado; escreva "Sem dado"`)
            const style = getComputedStyle(element)
            const clippedX = /(hidden|clip)/.test(style.overflowX) && element.scrollWidth > element.clientWidth + 1
            const clippedY = /(hidden|clip)/.test(style.overflowY) && element.scrollHeight > element.clientHeight + 3
            const heading = element.closest('h1, h2, h3, button, label, th, [role="columnheader"]')
            if (clippedY || (clippedX && (style.textOverflow !== 'ellipsis' || heading))) problems.push(`${name(element)}: texto cortado`)
            const box = element.getBoundingClientRect()
            if ((box.right > width + 1 || box.left < -1) && !scrolls(element)) problems.push(`${name(element)}: fora da tela`)
          }

          // Tabela no computador cabe na largura; no celular ela pode rolar dentro do próprio quadro.
          if (width >= 1200)
            for (const table of document.querySelectorAll('.MuiDataGrid-virtualScroller, .MuiTableContainer-root'))
              if (visible(table) && table.scrollWidth > table.clientWidth + 1) problems.push('tabela com rolagem horizontal no computador')

          // Aba cortada pela faixa de rolagem sem uma seta que a alcance.
          for (const tabs of document.querySelectorAll('.MuiTabs-root')) {
            const scroller = tabs.querySelector('.MuiTabs-scroller')
            if (!scroller || !visible(scroller) || [...tabs.querySelectorAll('.MuiTabScrollButton-root:not(.Mui-disabled)')].some(visible)) continue
            const frame = scroller.getBoundingClientRect()
            for (const tab of tabs.querySelectorAll('[role="tab"]')) {
              const box = tab.getBoundingClientRect()
              if (box.left < frame.left - 1 || box.right > frame.right + 1) problems.push(`${name(tab)}: aba cortada, sem seta para alcançar`)
            }
          }

          // Sobreposição entre controles da mesma camada (página, janela ou gaveta).
          const layer = (element) => element.closest('[role="dialog"], .MuiDrawer-paper, .MuiPopover-paper') ?? document.body
          const controls = [...document.querySelectorAll('a[href], button, input, select, textarea, [role="button"], [role="checkbox"], [role="combobox"]')].filter(visible)
          for (let first = 0; first < controls.length; first++)
            for (let second = first + 1; second < controls.length; second++) {
              const [a, b] = [controls[first], controls[second]]
              if (a.contains(b) || b.contains(a) || layer(a) !== layer(b)) continue
              // Os botões dentro de um campo (limpar, abrir) ficam por cima dele de propósito.
              if (a.closest('.MuiInputBase-root') && a.closest('.MuiInputBase-root') === b.closest('.MuiInputBase-root')) continue
              const [one, two] = [a.getBoundingClientRect(), b.getBoundingClientRect()]
              const across = Math.min(one.right, two.right) - Math.max(one.left, two.left)
              const down = Math.min(one.bottom, two.bottom) - Math.max(one.top, two.top)
              if (across > 2 && down > 2) problems.push(`${name(a)} e ${name(b)}: um por cima do outro`)
            }

          // Campo e botão lado a lado têm a mesma altura. O que cresce pelo conteúdo (várias linhas, etiquetas) e a tabela ficam de fora.
          const boxes = [...document.querySelectorAll('.MuiInputBase-root, .MuiButton-root')].filter(
            (control) => visible(control) && !control.matches('.MuiInputBase-multiline') && !control.querySelector('.MuiChip-root') && !control.closest('.MuiDataGrid-root'),
          )
          const isField = (control) => control.matches('.MuiInputBase-root')
          const title = (control) => {
            if (!isField(control)) return name(control)
            const label = control.closest('.MuiFormControl-root')?.querySelector('label')?.textContent ?? control.querySelector('input')?.getAttribute('aria-label') ?? ''
            return `campo "${label.replace(/\s+/g, ' ').trim().slice(0, 40)}"`
          }
          for (let first = 0; first < boxes.length; first++)
            for (let second = first + 1; second < boxes.length; second++) {
              const [a, b] = [boxes[first], boxes[second]]
              if ((!isField(a) && !isField(b)) || a.contains(b) || b.contains(a) || layer(a) !== layer(b)) continue
              const [one, two] = [a.getBoundingClientRect(), b.getBoundingClientRect()]
              const gap = Math.max(two.left - one.right, one.left - two.right)
              const shared = Math.min(one.bottom, two.bottom) - Math.max(one.top, two.top)
              if (gap < 0 || gap > 48 || shared < Math.min(one.height, two.height) / 2 || Math.abs(one.height - two.height) <= 2) continue
              problems.push(`${title(a)} com ${Math.round(one.height)}px e ${title(b)} com ${Math.round(two.height)}px na mesma linha`)
            }

          return [...new Set(problems)]
        }

        """;
}
