import React, { useEffect, useMemo } from 'react';
import { ArrowDown, ArrowUp } from 'lucide-react';

export default function StructuredAnswer({ question: q, selected, typed, setSelected, setTyped, disabled }) {
  const shuffled = useMemo(() => {
    const indices = q.options.map((_, i) => i);
    for (let i = indices.length - 1; i > 0; i--) {
      const j = Math.floor(Math.random() * (i + 1));
      [indices[i], indices[j]] = [indices[j], indices[i]];
    }
    return indices;
  }, [q]);
  useEffect(() => {
    if (q.type === 'order') setSelected(shuffled);
    if (q.type === 'matching' || q.type === 'gaps') setSelected(q.type === 'matching' ? q.options.map(() => -1) : q.answerText.map(() => ''));
  }, [q, shuffled]);
  if (q.type === 'essay') return <textarea className="structured-essay" rows={6} disabled={disabled} value={typed} onChange={e => setTyped(e.target.value)} placeholder="Напишите развёрнутый ответ"/>;
  if (q.type === 'number') return <div className="answer-input-wrap"><input inputMode="decimal" disabled={disabled} value={typed} onChange={e => setTyped(e.target.value)} placeholder="Введите число"/></div>;
  if (q.type === 'gaps') {
    const parts = q.q.split('___');
    return <div className="structured-answer">{parts.map((part, i) => <React.Fragment key={i}><span>{part}</span>{i < parts.length - 1 && <input disabled={disabled} aria-label={`Пропуск ${i + 1}`} value={selected[i] || ''} onChange={e => setSelected(old => q.answerText.map((_, n) => n === i ? e.target.value : old[n] || ''))}/>}</React.Fragment>)}</div>;
  }
  if (q.type === 'matching') return <div className="structured-list">{q.options.map((pair, i) => <label key={i}><span>{pair.split(' | ')[0]}</span><select disabled={disabled} value={selected[i] ?? -1} onChange={e => setSelected(old => q.options.map((_, n) => n === i ? Number(e.target.value) : old[n] ?? -1))}><option value={-1}>Выберите</option>{shuffled.map(j => <option key={j} value={j}>{q.options[j].split(' | ')[1]}</option>)}</select></label>)}</div>;
  if (q.type === 'order') {
    function move(i, delta) {
      const next = [...selected];
      [next[i], next[i + delta]] = [next[i + delta], next[i]];
      setSelected(next);
    }
    return <div className="structured-list">{selected.map((id, i) => <div key={id}><span>{i + 1}. {q.options[id]}</span><button disabled={disabled || i === 0} onClick={() => move(i, -1)} aria-label="Выше"><ArrowUp size={16}/></button><button disabled={disabled || i === selected.length - 1} onClick={() => move(i, 1)} aria-label="Ниже"><ArrowDown size={16}/></button></div>)}</div>;
  }
  return null;
}
