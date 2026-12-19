import { describe, expect, it } from 'vitest';

import { scrubEvent, scrubLocation, scrubText } from '../../domain/scrub';

describe('scrubText · segredos', () => {
  it.each([
    ['falhou com sk-abc123def456ghi789 no envio', 'falhou com [segredo] no envio'],
    ['token ghp_abcdefghijklmnop1234 recusado', 'token [segredo] recusado'],
    ['api_key=meuvalor ok=1', 'api_key=[segredo] ok=1'],
    ['password: "uma senha com espaços"', 'password: [segredo]'],
    ['Server=x;Password=p;', 'Server=x;Password=[segredo];'],
    ['chave 0123456789abcdef0123456789abcdef usada', 'chave [segredo] usada'],
    ['jwt eyJhbGciOiJIUzI1NiJ9.eyJzdWIiOiIxMjM0NTY3ODkwIn0.abcDEF123 fim', 'jwt [segredo] fim']
  ])('%s', (input, expected) => {
    expect(scrubText(input)).toBe(expected);
  });

  it('o valor depois de Bearer some, também quando vem num cabeçalho Authorization', () => {
    expect(scrubText('Authorization: Bearer abc.def.ghi')).not.toContain('abc.def.ghi');
    expect(scrubText('Authorization: Bearer abc.def.ghi')).toContain('[segredo]');
    expect(scrubText('enviou Bearer xyz123')).toBe('enviou Bearer [segredo]');
  });

  it('o texto comum passa como veio', () => {
    const text = 'Cannot read properties of undefined (reading "name") em ProjectCard';
    expect(scrubText(text)).toBe(text);
  });
});

describe('scrubLocation · caminhos e e-mails', () => {
  it.each([
    [String.raw`abrindo C:\Users\ana\loja agora`, 'abrindo [caminho] agora'],
    [String.raw`\\servidor\pasta\projeto falhou`, '[caminho] falhou'],
    ['abrindo /home/ana/loja agora', 'abrindo [caminho] agora'],
    ['em /Users/ana/Documents/app', 'em [caminho]'],
    ['contato ana@example.com falhou', 'contato [email] falhou']
  ])('%s', (input, expected) => {
    expect(scrubLocation(input)).toBe(expected);
  });

  it('o endereço do próprio aplicativo e os arquivos do pacote não são caminhos de pessoa', () => {
    const url = 'tauri://localhost/assets/index-AbC123.js';
    expect(scrubLocation(url)).toBe(url);
    expect(scrubLocation('http://localhost:1420/src/features/home/home-page.tsx')).toBe(
      'http://localhost:1420/src/features/home/home-page.tsx'
    );
  });
});

describe('scrubEvent', () => {
  const frame = {
    filename: String.raw`C:\Users\ana\loja\src\app.tsx`,
    function: 'render',
    lineno: 10,
    vars: { token: 'x' }
  };
  const event = {
    event_id: 'abc',
    message: 'falhou em /home/ana/loja com sk-abc123def456ghi789',
    exception: {
      values: [
        {
          type: 'TypeError',
          value: 'sem acesso a C:\\Users\\ana\\loja',
          stacktrace: { frames: [frame, { filename: 'tauri://localhost/assets/index-1.js', function: 'main' }] }
        }
      ]
    },
    request: { url: 'http://x/?token=1', headers: { cookie: 'a=b' } },
    user: { email: 'ana@example.com', ip_address: '1.2.3.4' },
    server_name: 'NOTEBOOK-DA-ANA',
    breadcrumbs: [{ message: 'clicou em Salvar' }],
    extra: { projeto: 'loja-api' },
    contexts: {
      os: { name: 'Windows' },
      browser: { name: 'Edge' },
      device: { memory_size: 1 },
      culture: { locale: 'pt-BR' }
    },
    tags: { component: 'ui', release: '0.1.0', pasta: '/home/ana/loja' },
    level: 'error'
  };

  const clean = scrubEvent(event);

  it('limpa a mensagem, o texto da exceção e os nomes de arquivo, e tira as variáveis locais', () => {
    expect(clean.message).toBe('falhou em [caminho] com [segredo]');
    expect(clean.exception.values[0]!.value).toBe('sem acesso a [caminho]');
    const frames = clean.exception.values[0]!.stacktrace.frames;
    expect(frames[0]).toEqual({ filename: '[caminho]', function: 'render', lineno: 10 });
    expect(frames[1]!.filename).toBe('tauri://localhost/assets/index-1.js');
  });

  it('remove o que identifica a pessoa, a máquina ou o que ela fazia', () => {
    for (const field of ['user', 'server_name', 'breadcrumbs', 'extra']) expect(clean, field).not.toHaveProperty(field);
  });

  it('da requisição guarda só o identificador do navegador, sem URL, referência nem cookies', () => {
    const withAgent = scrubEvent({
      request: {
        url: 'tauri://localhost/#/execucao/run-1',
        headers: {
          Referer: 'tauri://localhost/#/projeto',
          cookie: 'a=b',
          'User-Agent': 'Mozilla/5.0 (Windows NT 10.0) Edg/142'
        }
      }
    });

    expect(withAgent.request).toEqual({ headers: { 'User-Agent': 'Mozilla/5.0 (Windows NT 10.0) Edg/142' } });
    expect(clean.request).toBeUndefined();
    expect(scrubEvent({ request: { url: 'http://x', headers: {} } })).not.toHaveProperty('request');
  });

  it('guarda só sistema e navegador entre os contextos, e limpa as etiquetas', () => {
    expect(Object.keys(clean.contexts)).toEqual(['os', 'browser']);
    expect(clean.tags).toEqual({ component: 'ui', release: '0.1.0', pasta: '[caminho]' });
  });

  it('mantém o resto do evento e não altera o original', () => {
    expect(clean.event_id).toBe('abc');
    expect(clean.level).toBe('error');
    expect(event.user.email).toBe('ana@example.com');
    expect(event.exception.values[0]!.stacktrace.frames[0]).toHaveProperty('vars');
  });

  it('um evento só com mensagem, sem exceção nem contextos, também passa', () => {
    expect(scrubEvent({ message: 'ok em /home/a/b' })).toEqual({ message: 'ok em [caminho]' });
  });
});
