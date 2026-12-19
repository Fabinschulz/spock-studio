import { describe, expect, it } from 'vitest';

import type { UsageProfileId } from '@/shared/usage-profile';

import { decideQaOffer, type QaChangeReading, type QaOfferDecision } from '../../domain/offer';

const PR = { number: 12 };
const WITH_UI: QaChangeReading = { status: 'ready', involvesFrontend: true };
const WITHOUT_UI: QaChangeReading = { status: 'ready', involvesFrontend: false };

interface Case {
  nome: string;
  pullRequest: { number: number } | null;
  change: QaChangeReading;
  profiles: UsageProfileId[];
  esperado: QaOfferDecision;
}

const CASOS: Case[] = [
  // (a) com Qualidade: oferece iniciar
  {
    nome: 'PR, interface mudou e Qualidade habilitada: oferece',
    pullRequest: PR,
    change: WITH_UI,
    profiles: ['quality'],
    esperado: { offer: 'oferecer', reason: 'perfil-habilitado' }
  },
  {
    nome: 'Qualidade junto com outros perfis: oferece',
    pullRequest: PR,
    change: WITH_UI,
    profiles: ['engineering', 'quality', 'management'],
    esperado: { offer: 'oferecer', reason: 'perfil-habilitado' }
  },
  // (b) sem Qualidade: sugere habilitar
  {
    nome: 'PR, interface mudou e só Engenharia: sugere o perfil',
    pullRequest: PR,
    change: WITH_UI,
    profiles: ['engineering'],
    esperado: { offer: 'sugerir-perfil', reason: 'perfil-ausente' }
  },
  {
    nome: 'Engenharia e Gestão, sem Qualidade: sugere o perfil',
    pullRequest: PR,
    change: WITH_UI,
    profiles: ['engineering', 'management'],
    esperado: { offer: 'sugerir-perfil', reason: 'perfil-ausente' }
  },
  {
    nome: 'nenhum perfil guardado: trata como não habilitado e sugere',
    pullRequest: PR,
    change: WITH_UI,
    profiles: [],
    esperado: { offer: 'sugerir-perfil', reason: 'perfil-ausente' }
  },
  // (c) a mudança não se beneficia: nada
  {
    nome: 'PR sem mudança de interface, com Qualidade: não aplica',
    pullRequest: PR,
    change: WITHOUT_UI,
    profiles: ['quality'],
    esperado: { offer: 'nao-aplica', reason: 'sem-interface' }
  },
  {
    nome: 'PR sem mudança de interface, sem Qualidade: não sugere o perfil',
    pullRequest: PR,
    change: WITHOUT_UI,
    profiles: ['engineering'],
    esperado: { offer: 'nao-aplica', reason: 'sem-interface' }
  },
  // ainda não é hora, ou não dá para saber
  {
    nome: 'sem PR, mesmo com interface e Qualidade: não aplica ainda',
    pullRequest: null,
    change: WITH_UI,
    profiles: ['quality'],
    esperado: { offer: 'nao-aplica', reason: 'sem-entrega' }
  },
  {
    nome: 'sem PR e sem Qualidade: não sugere o perfil antes da entrega',
    pullRequest: null,
    change: WITH_UI,
    profiles: ['engineering'],
    esperado: { offer: 'nao-aplica', reason: 'sem-entrega' }
  },
  {
    nome: 'PR, mas o motor ainda lê a mudança: espera em silêncio',
    pullRequest: PR,
    change: { status: 'loading' },
    profiles: ['quality'],
    esperado: { offer: 'nao-aplica', reason: 'lendo-mudanca' }
  },
  {
    nome: 'PR, mas a mudança não pôde ser lida: não chuta',
    pullRequest: PR,
    change: { status: 'unreadable' },
    profiles: ['engineering'],
    esperado: { offer: 'nao-aplica', reason: 'mudanca-ilegivel' }
  },
  {
    nome: 'sem PR e sem leitura: a falta de entrega vence',
    pullRequest: null,
    change: { status: 'unreadable' },
    profiles: ['quality'],
    esperado: { offer: 'nao-aplica', reason: 'sem-entrega' }
  }
];

describe('decideQaOffer', () => {
  it.each(CASOS)('$nome', ({ pullRequest, change, profiles, esperado }) => {
    expect(decideQaOffer({ pullRequest, change, profiles })).toEqual(esperado);
  });

  it('cobre as três ofertas', () => {
    expect(new Set(CASOS.map((caso) => caso.esperado.offer))).toEqual(
      new Set(['oferecer', 'sugerir-perfil', 'nao-aplica'])
    );
  });
});
