import { OptionMeaning, QuestionRequirement, QuestionSet, Subcategory } from '../../../shared/question-bank/question-bank.models';

// Contract: docs/question-bank-api.md → Faz 8 · B6 (B6-7, B6-8a)

export interface SharedOptionEdit {
  id: number;
  code: string;
  label: string;
  meaning: OptionMeaning | null;
  isScored: boolean;
  requiresNote: boolean;
  answerCount: number;
}

export interface BandRangeEdit {
  min: number;
  max: number;
  result: string;
  priority: string | null;
}

export interface BandEdit {
  section: string | null;
  title: string;
  ranges: BandRangeEdit[];
}

export interface QuestionEdit {
  id: number;
  code: string;
  no: number;
  order: number;
  subcategory: Subcategory | null;
  section: string | null;
  group: string | null;
  topic: string | null;
  text: string;
  requirement: QuestionRequirement | null;
  expectedInfo: string | null;
  riskDescription: string | null;
  suggestedAction: string | null;
  reference: string | null;
  isActive: boolean;
  answerCount: number;
}

/** GET /question-sets/{setCode}/edit and the answer of every write. */
export interface QuestionSetEdit {
  set: QuestionSet;
  isCustomized: boolean;
  sharedOptions: SharedOptionEdit[];
  bands: BandEdit[];
  questions: QuestionEdit[];
}

export interface UpdateQuestionSet {
  sharedOptions?: { id: number; label: string; requiresNote: boolean }[];
  bands?: { section: string | null; ranges: { min: number; max: number }[] }[];
}

export interface SaveQuestion {
  subcategory: Subcategory | null;
  section: string | null;
  group: string | null;
  topic: string | null;
  text: string;
  requirement: QuestionRequirement | null;
  expectedInfo: string | null;
  riskDescription: string | null;
  suggestedAction: string | null;
  reference: string | null;
  isActive: boolean;
}

export const RISK_SET = 'risk-analysis';

/** What a shared option means for the summaries; fixed, only the label changes (B6-3). */
export const MEANING_LABELS: Record<OptionMeaning, string> = {
  Complete: 'Tamam',
  Partial: 'Kısmen',
  Open: 'Açık',
  Negative: 'Olumsuz',
  NotApplicable: 'Uygulanamaz',
};

/** The form of a question: an existing one as it is, a new one empty. */
export function toSaveQuestion(question: QuestionEdit | null): SaveQuestion {
  return {
    subcategory: question?.subcategory ?? null,
    section: question?.section ?? null,
    group: question?.group ?? null,
    topic: question?.topic ?? null,
    text: question?.text ?? '',
    requirement: question?.requirement ?? null,
    expectedInfo: question?.expectedInfo ?? null,
    riskDescription: question?.riskDescription ?? null,
    suggestedAction: question?.suggestedAction ?? null,
    reference: question?.reference ?? null,
    isActive: question?.isActive ?? true,
  };
}

/** Trimmed texts, empty ones as null; topic only in risk analysis (the API does not keep it elsewhere). */
export function cleanQuestion(question: SaveQuestion, setCode: string): SaveQuestion {
  const clean = (value: string | null) => (value?.trim() ? value.trim() : null);
  return {
    ...question,
    section: clean(question.section),
    group: clean(question.group),
    topic: setCode === RISK_SET ? clean(question.topic) : null,
    text: question.text.trim(),
    expectedInfo: clean(question.expectedInfo),
    riskDescription: clean(question.riskDescription),
    suggestedAction: clean(question.suggestedAction),
    reference: clean(question.reference),
  };
}

/** The errors the screen can tell before saving; the API checks the same (B6-8). */
export function questionErrors(question: SaveQuestion): Record<string, string[]> {
  const errors: Record<string, string[]> = {};
  if (!question.text.trim()) errors['text'] = ['Soru metni zorunludur.'];
  return errors;
}

/** Ranges in order, each going up, each starting right after the previous one (B6-4). */
export function rangesAreContiguous(ranges: { min: number | null; max: number | null }[]): boolean {
  return ranges.length > 0 && ranges.every((r, i) =>
    r.min !== null && r.max !== null && Number.isInteger(r.min) && Number.isInteger(r.max) && r.min <= r.max
    && (i === 0 || r.min === (ranges[i - 1].max ?? NaN) + 1));
}

/** The ids with one moved up (-1) or down (+1); unchanged at either end. */
export function moveId(ids: number[], id: number, delta: -1 | 1): number[] {
  const from = ids.indexOf(id);
  const to = from + delta;
  if (from < 0 || to < 0 || to >= ids.length) {
    return ids;
  }
  const result = [...ids];
  [result[from], result[to]] = [result[to], result[from]];
  return result;
}
