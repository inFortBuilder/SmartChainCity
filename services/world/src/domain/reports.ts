import { randomUUID } from 'node:crypto';

import { AppError } from '@scc/shared';

import { hasModel } from './building-model.js';
import type { Building, BuildingStore } from './buildings.js';
import { isProjectBuilding } from './lot-projects.js';

/**
 * Denúncia de prédio (E3.12, doc 13 §4 e §9). O alvará confere o modelo antes
 * de ele aparecer na cidade; a denúncia é o que vale depois.
 *
 * 1. Um jogador denuncia o prédio, com um motivo e um comentário opcional.
 * 2. A Prefeitura vê a fila por prédio e decide: arquivar ou esconder o modelo.
 *
 * Esconder o modelo tira só o desenho do construtor: a rua mostra um volume
 * simples no lugar. O prédio, as unidades, os aluguéis e o dinheiro não mudam,
 * e a Prefeitura pode mostrar o modelo de novo. A remoção do prédio, com
 * reembolso parcial, é outra etapa.
 *
 * O prédio do projeto (ADR-0018) é feito só de peças do catálogo e não tem o
 * que denunciar. O dono não fica sabendo quem denunciou.
 */
export const REPORT_REASONS = ['offensive', 'trademark', 'copied', 'other'] as const;
export type ReportReason = (typeof REPORT_REASONS)[number];
export type ReportStatus = 'open' | 'dismissed' | 'upheld';

export const MAX_REPORTS_PER_DAY = 10; // PREMISSA
export const MAX_REPORT_TEXT = 300; // PREMISSA
const DAY_MS = 86_400_000;

export interface BuildingReport {
  id: string;
  buildingId: string;
  reporterAccountId: string;
  reason: ReportReason;
  details: string | null;
  status: ReportStatus;
  note: string | null;
  createdAt: Date;
  resolvedAt: Date | null;
}

export interface ReportStore {
  /**
   * `already_reported` (409) se a conta já denunciou este prédio, em qualquer situação;
   * `report_limit` (429) se ela já fez `max` denúncias desde `since`.
   */
  addReport(r: BuildingReport, max: number, since: Date): Promise<void>;
  hasReported(buildingId: string, accountId: string): Promise<boolean>;
  /** As denúncias abertas, da mais antiga para a mais nova. */
  openReports(limit: number): Promise<BuildingReport[]>;
  /** Fecha as denúncias abertas do prédio até `until`; devolve quantas. */
  resolveReports(buildingId: string, status: Exclude<ReportStatus, 'open'>, note: string | null, until: Date): Promise<number>;
}

/** O que o jogador vê antes de denunciar: se pode e, se não, por quê. */
export type ReportState = 'can_report' | 'already_reported' | 'own_building' | 'nothing_to_report';

const stateOf = (b: Building, accountId: string, reported: boolean): ReportState =>
  b.ownerAccountId === accountId ? 'own_building' : isProjectBuilding(b) || b.modelHiddenAt ? 'nothing_to_report' : reported ? 'already_reported' : 'can_report';

async function approvedBuilding(store: BuildingStore, id: string): Promise<Building> {
  const b = await store.getBuilding(id);
  if (!b || b.status !== 'approved') throw new AppError('not_found', 'Prédio não encontrado.', 404);
  return b;
}

export async function reportState(buildings: BuildingStore, reports: ReportStore, buildingId: string, accountId: string): Promise<ReportState> {
  const b = await approvedBuilding(buildings, buildingId);
  return stateOf(b, accountId, await reports.hasReported(b.id, accountId));
}

export async function reportBuilding(
  buildings: BuildingStore,
  reports: ReportStore,
  input: { buildingId: string; accountId: string; reason: ReportReason; details?: string },
  now: Date,
): Promise<BuildingReport> {
  const b = await approvedBuilding(buildings, input.buildingId);
  const state = stateOf(b, input.accountId, false);
  if (state === 'own_building') throw new AppError('own_building', 'Este prédio é seu.', 409);
  if (state === 'nothing_to_report') throw new AppError('nothing_to_report', 'Este prédio não mostra um modelo de construtor.', 409);
  const r: BuildingReport = {
    id: randomUUID(),
    buildingId: b.id,
    reporterAccountId: input.accountId,
    reason: input.reason,
    details: input.details?.trim() || null,
    status: 'open',
    note: null,
    createdAt: now,
    resolvedAt: null,
  };
  await reports.addReport(r, MAX_REPORTS_PER_DAY, new Date(now.getTime() - DAY_MS));
  return r;
}

export interface ReportedBuilding {
  building: Building;
  reports: BuildingReport[];
}

/** A fila da Prefeitura: um item por prédio, os mais denunciados primeiro e, no empate, o que espera há mais tempo. */
export async function reportQueue(buildings: BuildingStore, reports: ReportStore, limit = 500): Promise<ReportedBuilding[]> {
  const byBuilding = new Map<string, BuildingReport[]>();
  for (const r of await reports.openReports(limit)) byBuilding.set(r.buildingId, [...(byBuilding.get(r.buildingId) ?? []), r]);
  const queue: ReportedBuilding[] = [];
  for (const [id, list] of byBuilding) {
    const building = await buildings.getBuilding(id);
    if (building) queue.push({ building, reports: list });
  }
  return queue.sort((a, b) => b.reports.length - a.reports.length || a.reports[0]!.createdAt.getTime() - b.reports[0]!.createdAt.getTime());
}

export type ModerationAction = 'dismiss' | 'hide_model' | 'restore_model';

/**
 * A decisão da Prefeitura sobre o prédio. Arquivar e esconder fecham as denúncias que o moderador
 * viu (até `seenUntil`); as que chegaram depois continuam na fila.
 */
export async function moderateBuilding(
  buildings: BuildingStore,
  reports: ReportStore,
  input: { buildingId: string; action: ModerationAction; note: string | null; seenUntil?: Date },
  now: Date,
): Promise<{ building: Building; resolved: number }> {
  const b = await approvedBuilding(buildings, input.buildingId);
  const until = input.seenUntil && input.seenUntil < now ? input.seenUntil : now;
  let resolved = 0;
  if (input.action === 'restore_model') {
    if (!b.modelHiddenAt) throw new AppError('model_not_hidden', 'O modelo deste prédio não está escondido.', 409);
    await buildings.setModelHidden(b.id, null, null);
  } else if (input.action === 'hide_model') {
    if (!b.modelHiddenAt && !hasModel(b)) throw new AppError('nothing_to_hide', 'Este prédio não tem modelo para esconder.', 409);
    // Primeiro o modelo: se algo falhar no meio, as denúncias continuam na fila.
    await buildings.setModelHidden(b.id, now, input.note);
    // Com o modelo fora da rua, nenhuma denúncia dele fica por analisar.
    resolved = await reports.resolveReports(b.id, 'upheld', input.note, now);
  } else {
    resolved = await reports.resolveReports(b.id, 'dismissed', input.note, until);
    if (!resolved) throw new AppError('no_open_reports', 'Este prédio não tem denúncia aberta.', 409);
  }
  return { building: (await buildings.getBuilding(b.id))!, resolved };
}
