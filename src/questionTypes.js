export const questionTypes = {
  single: 'Один вариант', multi: 'Несколько вариантов', text: 'Ввод текста', image: 'Вопрос с изображением',
  boolean: 'Да / Нет', matching: 'Соответствие', order: 'Порядок', gaps: 'Пропуски',
  number: 'Числовой ответ', essay: 'Развёрнутый ответ',
};
export const choiceTypes = ['single', 'multi', 'image', 'boolean'];
export const structuredTypes = ['matching', 'order', 'gaps', 'number', 'essay'];
export const splitLines = value => String(value || '').split(/\r?\n/).map(x => x.trim()).filter(Boolean);
export const normalizeAnswer = value => String(value ?? '').trim().toLocaleLowerCase('ru').replace(/ё/g, 'е');
export function hasAnswer(q, typed, selected) {
  if (['text', 'number', 'essay'].includes(q.type)) return Boolean(typed.trim());
  if (q.type === 'gaps') return selected.length === (q.gapCount || q.answerText.length) && selected.every(x => String(x).trim());
  if (q.type === 'matching') return selected.length === q.options.length && selected.every(x => x >= 0);
  return selected.length > 0;
}
export function evaluateAnswer(q, value) {
  if (q.type === 'essay') return false;
  if (q.type === 'text') return q.answerText.some(a => normalizeAnswer(a) === normalizeAnswer(value));
  if (q.type === 'number') {
    const [target, tolerance = '0'] = q.answerText;
    const n = Number(String(value).replace(',', '.'));
    return String(value).trim() !== '' && Number.isFinite(n) && Math.abs(n - Number(target.replace(',', '.'))) <= Number(tolerance.replace(',', '.'));
  }
  if (q.type === 'gaps') return Array.isArray(value) && value.length === q.answerText.length && value.every((v, i) => normalizeAnswer(v) === normalizeAnswer(q.answerText[i]));
  if (q.type === 'order') return Array.isArray(value) && value.length === q.options.length && value.every((v, i) => v === i);
  if (q.type === 'matching') return Array.isArray(value) && value.length === q.options.length && value.every((v, i) => v === i);
  return value.length === q.answer.length && value.every(v => q.answer.includes(v));
}
export function describeAnswer(q, value) {
  if (value == null) return 'Нет ответа';
  if (q.type === 'matching') return q.options.map((pair, i) => `${pair.split(' | ')[0]} — ${q.definitions?.[value[i]] ?? q.options[value[i]]?.split(' | ')[1] ?? '—'}`).join('; ');
  if (q.type === 'order') return value.map(i => q.options[i]).join(' → ');
  if (q.type === 'gaps') return value.join('; ');
  if (typeof value === 'string') return value;
  return value.map(i => q.options[i]).join(' · ');
}
export function correctDescription(q) {
  if (q.type === 'matching') return q.options.join('; ');
  if (q.type === 'order') return q.options.join(' → ');
  if (['text', 'gaps', 'number'].includes(q.type)) return q.answerText.join('; ');
  if (q.type === 'essay') return 'Проверяет преподаватель';
  return q.answer.map(i => q.options[i]).join(' · ');
}
