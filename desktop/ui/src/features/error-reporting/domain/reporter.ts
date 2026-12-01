export interface ReportingConfig {
  dsn: string;
  release: string;
  environment: string;
}

/**
 * A fronteira com o serviço de monitoramento. O domínio e a interface só conhecem esta porta: quem importa o SDK é a
 * implementação, e trocar de serviço não muda a regra de consentimento nem a de limpeza.
 */
export interface ReportingPort {
  start(config: ReportingConfig): Promise<void>;
  stop(): Promise<void>;
  capture(error: unknown): void;
}

export interface Reporter {
  /** Esta versão tem para onde enviar. Sem destino, ligar não adianta e a tela diz isso. */
  readonly available: boolean;
  isActive(): boolean;
  /** Falso quando não há destino. Falha do serviço sobe como erro: a preferência da pessoa só muda se deu certo. */
  enable(): Promise<boolean>;
  disable(): Promise<void>;
  /** Não faz nada enquanto desligado: é seguro chamar de qualquer lugar. */
  report(error: unknown): void;
}

export function createReporter(
  port: ReportingPort,
  config: { dsn: string | undefined; release: string; environment: string }
): Reporter {
  let active = false;
  // Ligar e desligar em sequência não se cruzam: o último pedido da pessoa é o que vale.
  let queue: Promise<unknown> = Promise.resolve();
  const serialize = <T>(task: () => Promise<T>): Promise<T> => {
    const run = queue.then(task, task);
    queue = run.catch(() => undefined);
    return run;
  };
  const dsn = config.dsn?.trim() ? config.dsn.trim() : undefined;

  return {
    available: dsn !== undefined,
    isActive: () => active,
    enable: () =>
      serialize(async () => {
        if (dsn === undefined) return false;
        if (active) return true;
        await port.start({ dsn, release: config.release, environment: config.environment });
        active = true;
        return true;
      }),
    disable: () =>
      serialize(async () => {
        if (!active) return;
        // O relatório para na hora; fechar o serviço, que envia o que ficou na fila, vem depois.
        active = false;
        await port.stop();
      }),
    report: (error) => {
      if (active) port.capture(error);
    }
  };
}
