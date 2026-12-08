import { QuestionEdit, cleanQuestion, moveId, questionErrors, rangesAreContiguous, toSaveQuestion } from './question-set-edit';

function question(overrides: Partial<QuestionEdit> = {}): QuestionEdit {
  return {
    id: 7, code: 'custom/001', no: 1, order: 1, subcategory: null, section: '1', group: null, topic: null, text: 'Kapsam belli mi?',
    requirement: null, expectedInfo: null, riskDescription: null, suggestedAction: null, reference: null, isActive: true,
    answerCount: 2,
    ...overrides,
  };
}

describe('question set editing', () => {
  it('a new question starts empty and active; an existing one as it is', () => {
    const added = toSaveQuestion(null);
    expect(added.text).toBe('');
    expect(added.section).toBeNull();
    expect(added.isActive).toBe(true);

    expect(toSaveQuestion(question())).toMatchObject({ text: 'Kapsam belli mi?', section: '1', isActive: true });
  });

  it('cleaning trims texts, empties blanks and drops the topic outside risk analysis', () => {
    const body = { ...toSaveQuestion(null), text: '  Hedef? ', group: '  ', topic: 'Konu' };

    expect(cleanQuestion(body, 'request-analysis')).toMatchObject({ text: 'Hedef?', group: null, topic: null });
    expect(cleanQuestion(body, 'risk-analysis').topic).toBe('Konu');
  });

  it('checks the text', () => {
    expect(questionErrors(toSaveQuestion(question()))).toEqual({});
    expect(questionErrors({ ...toSaveQuestion(question()), text: ' ' })['text']).toEqual(['Soru metni zorunludur.']);
  });

  it('ranges follow each other with no gap or overlap', () => {
    expect(rangesAreContiguous([{ min: 1, max: 20 }, { min: 21, max: 40 }])).toBe(true);
    expect(rangesAreContiguous([{ min: 1, max: 20 }, { min: 22, max: 40 }])).toBe(false);
    expect(rangesAreContiguous([{ min: 1, max: 20 }, { min: 20, max: 40 }])).toBe(false);
    expect(rangesAreContiguous([{ min: 5, max: 1 }])).toBe(false);
    expect(rangesAreContiguous([{ min: null, max: 1 }])).toBe(false);
    expect(rangesAreContiguous([])).toBe(false);
  });

  it('moving swaps with the neighbour and stays put at either end', () => {
    expect(moveId([1, 2, 3], 2, -1)).toEqual([2, 1, 3]);
    expect(moveId([1, 2, 3], 2, 1)).toEqual([1, 3, 2]);
    const ids = [1, 2, 3];
    expect(moveId(ids, 1, -1)).toBe(ids);
    expect(moveId(ids, 3, 1)).toBe(ids);
  });
});
