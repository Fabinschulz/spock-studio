import type { NavArea } from '../types';
import { CONNECTIONS } from './connections';
import { HOME } from './home';
import { INTELLIGENCE } from './intelligence';
import { PROJECTS } from './projects';
import { QUALITY } from './quality';
import { SETTINGS } from './settings';

/** Na ordem da sidebar. As Configurações ficam no pé: são preferência do aplicativo, não tela de trabalho. */
export const WORK_AREAS: readonly NavArea[] = [HOME, INTELLIGENCE, PROJECTS, QUALITY, CONNECTIONS];
export const AREAS: readonly NavArea[] = [...WORK_AREAS, SETTINGS];
