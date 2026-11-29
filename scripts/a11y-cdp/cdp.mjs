// Cliente CDP mínimo (Node 22+, WebSocket global). A porta vem de CDP_PORT (padrão 9333), a mesma de
// WEBVIEW2_ADDITIONAL_BROWSER_ARGUMENTS=--remote-debugging-port=<porta>.
export async function connect(port = Number(process.env.CDP_PORT ?? 9333)) {
  const list = await (await fetch(`http://127.0.0.1:${port}/json`)).json();
  const page = list.find((t) => t.type === 'page' && t.url.includes('localhost:1420')) ?? list.find((t) => t.type === 'page');
  if (!page) throw new Error('sem página: ' + JSON.stringify(list.map((t) => t.url)));
  const ws = new WebSocket(page.webSocketDebuggerUrl);
  await new Promise((r, j) => { ws.onopen = r; ws.onerror = j; });
  let id = 0;
  const pending = new Map();
  const events = [];
  ws.onmessage = (m) => {
    const d = JSON.parse(m.data);
    if (d.id && pending.has(d.id)) { const { res, rej } = pending.get(d.id); pending.delete(d.id); d.error ? rej(new Error(d.error.message)) : res(d.result); }
    else if (d.method) events.push(d);
  };
  const send = (method, params = {}) => new Promise((res, rej) => { const i = ++id; pending.set(i, { res, rej }); ws.send(JSON.stringify({ id: i, method, params })); });
  const evalJs = async (expr) => {
    const r = await send('Runtime.evaluate', { expression: expr, awaitPromise: true, returnByValue: true });
    if (r.exceptionDetails) throw new Error(JSON.stringify(r.exceptionDetails.exception?.description ?? r.exceptionDetails.text));
    return r.result.value;
  };
  const sleep = (ms) => new Promise((r) => setTimeout(r, ms));
  const key = async (k, opts = {}) => {
    const map = { Tab: { code: 'Tab', vk: 9 }, Escape: { code: 'Escape', vk: 27 }, Enter: { code: 'Enter', vk: 13 }, ArrowDown: { code: 'ArrowDown', vk: 40 }, ' ': { code: 'Space', vk: 32 } };
    const m = map[k] ?? { code: k, vk: k.toUpperCase().charCodeAt(0) };
    const modifiers = (opts.shift ? 8 : 0) | (opts.ctrl ? 2 : 0);
    const base = { key: k, code: m.code, windowsVirtualKeyCode: m.vk, nativeVirtualKeyCode: m.vk, modifiers };
    const text = k === 'Enter' ? '\r' : k === ' ' ? ' ' : undefined;
    await send('Input.dispatchKeyEvent', { type: text ? 'keyDown' : 'rawKeyDown', ...base, ...(text ? { text } : {}) });
    await send('Input.dispatchKeyEvent', { type: 'keyUp', ...base });
  };
  return { ws, send, evalJs, sleep, key, events, close: () => ws.close() };
}
