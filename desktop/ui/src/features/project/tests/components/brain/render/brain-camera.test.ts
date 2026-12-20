import { describe, expect, it } from 'vitest';

import {
  CAMERA,
  createCamera,
  flyTo,
  fromView,
  orbit,
  project,
  stepFlight,
  toView,
  pan,
  worldScale,
  zoomAt,
  type Vec3
} from '../../../../components/brain/render/brain-camera';

const [W, H] = [800, 600];

describe('câmera do mapa', () => {
  it('o alvo cai no centro do palco', () => {
    const camera = createCamera();
    const p = project(camera, camera.target, W, H);
    expect(p.off).toBe(false);
    expect(p.x).toBeCloseTo(W / 2);
    expect(p.y).toBeCloseTo(H / 2);
  });

  it('o que está atrás da câmera não é desenhado', () => {
    const camera = createCamera();
    expect(project(camera, fromView(camera, [0, 0, -CAMERA.home.distance - 1]), W, H).off).toBe(true);
  });

  it('ir à vista e voltar devolve o ponto', () => {
    const camera = orbit(createCamera(), 0.9, 0.4);
    const point: Vec3 = [0.1, -0.2, 0.3];
    const back = fromView(camera, toView(camera, point));
    back.forEach((value, i) => expect(value).toBeCloseTo(point[i]!));
  });

  it('o zoom segura o ponto sob o cursor onde ele está', () => {
    const camera = createCamera();
    const [sx, sy] = [600, 200];
    const scale = Math.min(W, H) * CAMERA.fill;
    // O ponto do mundo que está sob o cursor, no plano do alvo.
    const world = fromView(camera, [
      ((sx - W / 2) / (scale * CAMERA.focal)) * camera.distance,
      ((sy - H / 2) / (scale * CAMERA.focal)) * camera.distance,
      0
    ]);
    const before = project(camera, world, W, H);

    zoomAt(camera, sx, sy, 0.5, W, H);
    const after = project(camera, world, W, H);

    expect(after.x).toBeCloseTo(before.x, 4);
    expect(after.y).toBeCloseTo(before.y, 4);
  });

  it('o zoom respeita os limites de distância', () => {
    const camera = createCamera();
    zoomAt(camera, W / 2, H / 2, 0.0001, W, H);
    expect(camera.distance).toBe(CAMERA.minDistance);
    zoomAt(camera, W / 2, H / 2, 10_000, W, H);
    expect(camera.distance).toBe(CAMERA.maxDistance);
  });

  it('o alvo não sai do raio permitido, nem deslocando nem aproximando', () => {
    const camera = createCamera();
    for (let i = 0; i < 400; i += 1) pan(camera, 1, 1);
    expect(Math.hypot(...camera.target)).toBeLessThanOrEqual(CAMERA.maxTarget + 1e-9);
  });

  it('deslocar para a direita leva o alvo para a direita da vista, e para cima, para cima', () => {
    const camera = createCamera();
    const [x0, y0] = [camera.target[0], camera.target[1]];

    pan(camera, 1, 0);
    expect(camera.target[0]).toBeGreaterThan(x0);

    pan(camera, 0, 1);
    // O eixo y do mundo cresce para baixo na tela (a projeção soma), então "para cima" diminui y.
    expect(camera.target[1]).toBeLessThan(y0);
  });

  it('o passo do deslocamento cresce com o afastamento e interrompe um voo em andamento', () => {
    const near = createCamera();
    near.distance = 0.5;
    const far = createCamera();
    far.distance = 3;
    pan(near, 1, 0);
    pan(far, 1, 0);
    expect(Math.hypot(...far.target)).toBeGreaterThan(Math.hypot(...near.target));

    const flying = flyTo(createCamera(), [0.2, 0, 0], 0.5);
    expect(pan(flying, 1, 0).fly).toBeNull();
  });

  it('a inclinação nunca passa do limite', () => {
    const camera = orbit(createCamera(), 0, 9);
    expect(camera.tilt).toBe(CAMERA.maxTilt);
    expect(orbit(camera, 0, -9).tilt).toBe(-CAMERA.maxTilt);
  });

  it('o voo chega ao destino e termina', () => {
    const camera = flyTo(createCamera(), [0.2, 0.1, 0], 0.4);
    let steps = 0;
    while (stepFlight(camera) && steps < 200) steps += 1;
    expect(camera.fly).toBeNull();
    expect(camera.distance).toBeCloseTo(0.4);
    expect(camera.target[0]).toBeCloseTo(0.2);
    expect(steps).toBeGreaterThan(1);
  });

  it('com movimento reduzido o voo salta direto', () => {
    const camera = flyTo(createCamera(), [0.2, 0.1, 0], 0.4);
    expect(stepFlight(camera, { instant: true })).toBe(false);
    expect(camera.distance).toBeCloseTo(0.4);
  });

  it('o mapa inteiro cabe na esfera do mundo', () => {
    const positions = new Map<string, Vec3>([
      ['a', [300, 0, 0]],
      ['b', [0, -120, 200]]
    ]);
    const k = worldScale(positions);
    expect(300 * k).toBeLessThanOrEqual(0.5);
    expect(Math.hypot(0, 120, 200) * k).toBeLessThanOrEqual(0.5);
  });
});
