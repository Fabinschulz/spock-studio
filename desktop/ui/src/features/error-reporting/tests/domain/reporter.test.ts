import { describe, expect, it, vi } from 'vitest';

import { createReporter, type ReportingPort } from '../../domain/reporter';

const config = { dsn: 'https://chave@o1.ingest.example/2', release: '0.1.0', environment: 'production' };

function fakePort(overrides: Partial<ReportingPort> = {}) {
  const port: ReportingPort = {
    start: vi.fn().mockResolvedValue(undefined),
    stop: vi.fn().mockResolvedValue(undefined),
    capture: vi.fn(),
    ...overrides
  };
  return port;
}

describe('envio de erros · ativação', () => {
  it('desligado por padrão: nada é iniciado e nenhum erro vai ao serviço', () => {
    const port = fakePort();
    const reporter = createReporter(port, config);

    reporter.report(new Error('x'));

    expect(reporter.isActive()).toBe(false);
    expect(port.start).not.toHaveBeenCalled();
    expect(port.capture).not.toHaveBeenCalled();
  });

  it('ligado, inicia o serviço com o destino, a versão e o ambiente, e passa a enviar', async () => {
    const port = fakePort();
    const reporter = createReporter(port, config);

    await expect(reporter.enable()).resolves.toBe(true);
    const error = new Error('quebrou');
    reporter.report(error);

    expect(port.start).toHaveBeenCalledWith(config);
    expect(port.capture).toHaveBeenCalledWith(error);
  });

  it('ligar duas vezes inicia uma vez só', async () => {
    const port = fakePort();
    const reporter = createReporter(port, config);

    await Promise.all([reporter.enable(), reporter.enable()]);

    expect(port.start).toHaveBeenCalledTimes(1);
  });

  it('desligado de novo, para de enviar e fecha o serviço', async () => {
    const port = fakePort();
    const reporter = createReporter(port, config);
    await reporter.enable();

    await reporter.disable();
    reporter.report(new Error('depois'));

    expect(port.stop).toHaveBeenCalledTimes(1);
    expect(port.capture).not.toHaveBeenCalled();
    expect(reporter.isActive()).toBe(false);
  });

  it('desligar o que nunca foi ligado não faz nada', async () => {
    const port = fakePort();

    await createReporter(port, config).disable();

    expect(port.stop).not.toHaveBeenCalled();
  });

  it('ligar e desligar em seguida termina desligado, na ordem em que a pessoa pediu', async () => {
    const port = fakePort();
    const reporter = createReporter(port, config);

    const on = reporter.enable();
    const off = reporter.disable();
    await Promise.all([on, off]);

    expect(reporter.isActive()).toBe(false);
    expect(port.stop).toHaveBeenCalledTimes(1);
  });

  it('se o serviço falha ao iniciar, a falha sobe e o envio continua desligado', async () => {
    const port = fakePort({ start: vi.fn().mockRejectedValue(new Error('sem rede')) });
    const reporter = createReporter(port, config);

    await expect(reporter.enable()).rejects.toThrow('sem rede');
    reporter.report(new Error('x'));

    expect(reporter.isActive()).toBe(false);
    expect(port.capture).not.toHaveBeenCalled();
  });
});

describe('envio de erros · sem destino', () => {
  it.each([undefined, '', '   '])('com o destino %j, esta versão não tem para onde enviar', async (dsn) => {
    const port = fakePort();
    const reporter = createReporter(port, { ...config, dsn });

    expect(reporter.available).toBe(false);
    await expect(reporter.enable()).resolves.toBe(false);
    expect(port.start).not.toHaveBeenCalled();
  });
});
