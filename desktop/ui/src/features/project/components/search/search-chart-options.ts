import { barClasses } from '@mui/x-charts/BarChart';
import type { CSSProperties } from 'react';

import styles from './search.module.scss';

// O que a navegação por teclado anuncia num ponto sem valor. O resto do anúncio sai dos rótulos e formatadores de cada gráfico.
export const localeText = { a11yNoValue: 'sem valor', noData: 'Sem dados para exibir' };

// O eixo com título precisa de altura para os dois: com a altura padrão a biblioteca esconde os números das marcas.
export const LABELED_AXIS = 56;

// Um fio da cor da superfície separa os segmentos empilhados, para a divisa não depender só da troca de cor.
export const SEGMENT_GAP = { [`& .${barClasses.element}`]: { stroke: 'var(--color-surface)', strokeWidth: 2 } };

export const TALL_TABLE = `${styles.tableScroll} ${styles.tableTall}`;

/** A cor de uma barra em HTML, lida pelo estilo da barra. */
export const barColor = (color: string): CSSProperties => ({ '--bar-color': color }) as CSSProperties;
