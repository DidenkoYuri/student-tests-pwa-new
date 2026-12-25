import React, { useEffect, useState } from 'react';
import { api } from './api';

export function gradeFor(percent, scale) {
  if (!scale) return null;
  return percent >= scale.grade5 ? 5 : percent >= scale.grade4 ? 4 : percent >= scale.grade3 ? 3 : 2;
}

export default function GradeScalePage({ onBack, onSaved }) {
  const [scale, setScale] = useState(null);
  const [message, setMessage] = useState('');
  const [busy, setBusy] = useState(false);
  useEffect(() => { api.gradeScale().then(setScale).catch(e => setMessage(e.message)); }, []);
  async function save(event) {
    event.preventDefault();
    const values = Object.fromEntries([3, 4, 5].map(grade => ['grade' + grade, Number(scale['grade' + grade])]));
    if (![3, 4, 5].every(grade => Number.isInteger(values['grade' + grade])) ||
        !(values.grade3 >= 1 && values.grade3 < values.grade4 && values.grade4 < values.grade5 && values.grade5 <= 100)) {
      setMessage('Укажите возрастающие пороги от 1 до 100%.'); return;
    }
    setBusy(true);
    try { const saved = await api.saveGradeScale(values); setScale(saved); onSaved(saved); setMessage('Шкала сохранена.'); }
    catch (e) { setMessage(e.message); }
    finally { setBusy(false); }
  }
  return <main className="teacher-page grade-scale-page">
    <h1>Шкала оценок</h1>
    <p>Укажите минимальный процент правильных ответов для каждой оценки. Шкала общая для всех тематических тестов.</p>
    {scale && <form className="auth-form" onSubmit={save}>
      {[3, 4, 5].map(grade => <label key={grade}>Оценка {grade} от (%)
        <input type="text" inputMode="numeric" pattern="[0-9]+" required value={scale['grade' + grade]}
          onFocus={e => e.target.select()}
          onChange={e => {
            const value = e.target.value.replace(/\D/g, '').replace(/^0+(?=\d)/, '');
            setScale(current => ({ ...current, ['grade' + grade]: value })); setMessage('');
          }}/>
      </label>)}
      <p>Оценка 2 — ниже {scale.grade3 || '…'}%.</p>
      <button className="primary-button" disabled={busy}>Сохранить шкалу</button>
    </form>}
    <p role="status">{message}</p>
    <button className="secondary-button" onClick={onBack}>В кабинет</button>
  </main>;
}
