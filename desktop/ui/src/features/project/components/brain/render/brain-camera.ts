/**
 * A câmera do mapa: órbita em volta de um alvo, com zoom em direção ao cursor (o ponto sob o cursor fica onde está) e voo até um
 * nó. É matemática pura, sem DOM, para ser testada sem navegador. O mundo cabe numa esfera de raio 0,5.
 */

export type Vec3 = readonly [number, number, number];

export interface BrainCamera {
  target: Vec3;
  distance: number;
  /** Giro em torno do eixo vertical, em radianos. */
  rot: number;
  /** Inclinação, em radianos; limitada para a vista nunca virar de cabeça para baixo. */
  tilt: number;
  fly: Flight | null;
}

interface Flight {
  t: number;
  fromTarget: Vec3;
  fromDistance: number;
  toTarget: Vec3;
  toDistance: number;
}

export interface Projected {
  off: boolean;
  x: number;
  y: number;
  /** Profundidade na vista: menor é mais perto. */
  z: number;
  /** Distância ao plano da câmera; abaixo de um mínimo o ponto está atrás dela. */
  zc: number;
  /** Fator de perspectiva: maior é mais perto. */
  f: number;
}

export const CAMERA = {
  focal: 2.6,
  minDistance: 0.06,
  maxDistance: 4,
  maxTarget: 1.2,
  maxTilt: 1.2,
  /** Quanto da menor aresta do palco a esfera de raio 0,5 ocupa. */
  fill: 0.72,
  home: { target: [0, 0, 0] as Vec3, distance: 2.6, rot: 0, tilt: -0.2 }
} as const;

export const createCamera = (): BrainCamera => ({
  target: CAMERA.home.target,
  distance: CAMERA.home.distance,
  rot: CAMERA.home.rot,
  tilt: CAMERA.home.tilt,
  fly: null
});

const clamp = (value: number, min: number, max: number) => Math.max(min, Math.min(max, value));

export function toView(camera: BrainCamera, point: Vec3): Vec3 {
  const x = point[0] - camera.target[0];
  const y = point[1] - camera.target[1];
  const z = point[2] - camera.target[2];
  const [cr, sr, ct, st] = [Math.cos(camera.rot), Math.sin(camera.rot), Math.cos(camera.tilt), Math.sin(camera.tilt)];
  const x1 = x * cr + z * sr;
  const z1 = -x * sr + z * cr;
  return [x1, y * ct - z1 * st, y * st + z1 * ct];
}

export function fromView(camera: BrainCamera, vector: Vec3): Vec3 {
  const [cr, sr, ct, st] = [Math.cos(camera.rot), Math.sin(camera.rot), Math.cos(camera.tilt), Math.sin(camera.tilt)];
  const y = vector[1] * ct + vector[2] * st;
  const z1 = -vector[1] * st + vector[2] * ct;
  return [vector[0] * cr - z1 * sr, y, vector[0] * sr + z1 * cr];
}

export const screenScale = (width: number, height: number) => Math.min(width, height) * CAMERA.fill;

export function project(camera: BrainCamera, point: Vec3, width: number, height: number): Projected {
  const view = toView(camera, point);
  const zc = view[2] + camera.distance;
  if (zc < 0.025) return { off: true, x: 0, y: 0, z: view[2], zc, f: 0 };
  const f = CAMERA.focal / zc;
  const scale = screenScale(width, height);
  return { off: false, x: width / 2 + view[0] * scale * f, y: height / 2 + view[1] * scale * f, z: view[2], zc, f };
}

function clampTarget(target: Vec3): Vec3 {
  const length = Math.hypot(...target);
  if (length <= CAMERA.maxTarget) return target;
  const k = CAMERA.maxTarget / length;
  return [target[0] * k, target[1] * k, target[2] * k];
}

/** Aproxima (fator < 1) ou afasta (> 1) mantendo o ponto sob (sx, sy) parado na tela. */
export function zoomAt(
  camera: BrainCamera,
  sx: number,
  sy: number,
  factor: number,
  width: number,
  height: number
): BrainCamera {
  const next = clamp(camera.distance * factor, CAMERA.minDistance, CAMERA.maxDistance);
  const scale = screenScale(width, height);
  const world = fromView(camera, [
    ((sx - width / 2) / (scale * CAMERA.focal)) * camera.distance,
    ((sy - height / 2) / (scale * CAMERA.focal)) * camera.distance,
    0
  ]);
  const move = 1 - next / camera.distance;
  camera.target = clampTarget([
    camera.target[0] + world[0] * move,
    camera.target[1] + world[1] * move,
    camera.target[2] + world[2] * move
  ]);
  camera.distance = next;
  camera.fly = null;
  return camera;
}

/** Desloca o alvo no plano da vista: `right` para os lados e `up` para cima, em fração da distância (o passo cresce com o afastamento). */
export function pan(camera: BrainCamera, right: number, up: number): BrainCamera {
  const side = fromView(camera, [1, 0, 0]);
  const rise = fromView(camera, [0, -1, 0]);
  const step = camera.distance * 0.12;
  camera.target = clampTarget([
    camera.target[0] + (side[0] * right + rise[0] * up) * step,
    camera.target[1] + (side[1] * right + rise[1] * up) * step,
    camera.target[2] + (side[2] * right + rise[2] * up) * step
  ]);
  camera.fly = null;
  return camera;
}

export function orbit(camera: BrainCamera, rot: number, tilt: number): BrainCamera {
  camera.rot = rot;
  camera.tilt = clamp(tilt, -CAMERA.maxTilt, CAMERA.maxTilt);
  return camera;
}

export function flyTo(camera: BrainCamera, target: Vec3, distance: number): BrainCamera {
  camera.fly = {
    t: 0,
    fromTarget: camera.target,
    fromDistance: camera.distance,
    toTarget: target,
    toDistance: distance
  };
  return camera;
}

/** Avança o voo em andamento; `instant` salta direto (movimento reduzido). Devolve se ainda voa. */
export function stepFlight(camera: BrainCamera, { instant = false, speed = 0.05 } = {}): boolean {
  const fly = camera.fly;
  if (!fly) return false;
  fly.t = instant ? 1 : Math.min(1, fly.t + speed);
  const eased = 1 - (1 - fly.t) ** 3;
  camera.target = [
    fly.fromTarget[0] + (fly.toTarget[0] - fly.fromTarget[0]) * eased,
    fly.fromTarget[1] + (fly.toTarget[1] - fly.fromTarget[1]) * eased,
    fly.fromTarget[2] + (fly.toTarget[2] - fly.fromTarget[2]) * eased
  ];
  camera.distance = fly.fromDistance + (fly.toDistance - fly.fromDistance) * eased;
  if (fly.t >= 1) camera.fly = null;
  return camera.fly !== null;
}

/** O quanto encolher o layout para a nuvem inteira caber na esfera do mundo (raio 0,5). */
export function worldScale(positions: ReadonlyMap<string, Vec3>): number {
  let radius = 40;
  for (const [x, y, z] of positions.values()) radius = Math.max(radius, Math.hypot(x, y, z));
  return 1 / (radius * 2);
}
