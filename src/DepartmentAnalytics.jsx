import React, { useEffect, useState } from 'react';
import { api } from './api';

const percent = rows => {
  const total = rows.reduce((n, a) => n + a.totalQuestions, 0);
  return total ? Math.round(100 * rows.reduce((n, a) => n + a.correctAnswers, 0) / total) : null;
};
const score = rows => percent(rows) === null ? '—' : percent(rows) + '%';

export default function DepartmentAnalytics() {
  const [days, setDays] = useState(30), [data, setData] = useState(null), [error, setError] = useState('');
  const [faculty, setFaculty] = useState(''), [group, setGroup] = useState(''), [student, setStudent] = useState('');
  useEffect(() => {
    let active = true;
    setData(null); setError('');
    api.departmentAnalytics(days).then(result => { if (active) setData(result); })
      .catch(e => { if (active) setError(e.message); });
    return () => { active = false; };
  }, [days]);
  const groups = data?.groups || [];
  const visibleGroups = groups.filter(g => !faculty || g.facultyId === faculty);
  const students = (data?.students || []).filter(s => (!faculty || visibleGroups.some(g => g.id === s.studyGroupId)) && (!group || s.studyGroupId === group));
  const ids = new Set(students.map(s => s.id));
  const attempts = (data?.attempts || []).filter(a => ids.has(a.studentId));
  const coverage = (data?.coverage || []).filter(c => ids.has(c.studentId));
  const assigned = coverage.reduce((n, c) => n + c.assigned, 0);
  const completed = coverage.reduce((n, c) => n + c.completed, 0);
  const faculties = [...new Map(groups.filter(g => g.facultyId).map(g => [g.facultyId, g.facultyName])).entries()];
  const chosen = students.find(s => s.id === student);
  const studentAttempts = attempts.filter(a => a.studentId === student).sort((a, b) => a.completedAt.localeCompare(b.completedAt));
  const topics = (() => {
    const map = new Map();
    attempts.filter(a => a.topicId && a.totalQuestions > 0).forEach(a => {
      if (!map.has(a.topicId)) map.set(a.topicId, { title: a.topicTitle || a.topicId, rows: [] });
      map.get(a.topicId).rows.push(a);
    });
    return [...map.values()].sort((a, b) => (percent(a.rows) ?? 100) - (percent(b.rows) ?? 100));
  })();
  return <section className="department-analytics">
    <header><span className="eyebrow muted">АНАЛИТИКА</span><h2>Успеваемость подразделений</h2></header>
    <div className="analytics-filters">
      <label>Период результатов<select value={days} onChange={e => setDays(Number(e.target.value))}><option value={7}>7 дней</option><option value={30}>30 дней</option><option value={90}>90 дней</option></select></label>
      <label>Факультет<select value={faculty} onChange={e => { setFaculty(e.target.value); setGroup(''); setStudent(''); }}><option value="">Все доступные</option>{faculties.map(([id, name]) => <option key={id} value={id}>{name}</option>)}</select></label>
      <label>Группа<select value={group} onChange={e => { setGroup(e.target.value); setStudent(''); }}><option value="">Все доступные</option>{visibleGroups.map(g => <option key={g.id} value={g.id}>{g.name}</option>)}</select></label>
    </div>
    {error ? <p role="alert">{error}</p> : !data ? <p role="status">Загрузка аналитики…</p> : <>
      <div className="analytics-metrics">
        {[['Студенты', students.length], ['Охват назначений', assigned ? Math.round(100 * completed / assigned) + '%' : '—'],
          ['Средний результат', score(attempts)], ['Завершённые попытки', attempts.length]].map(([label, value]) =>
          <div key={label}><strong>{value}</strong><span>{label}</span></div>)}
      </div>
      <p className="analytics-note">Охват рассчитан по действующим назначениям. Результат — доля верных ответов за выбранный период с учётом повторных попыток.</p>
      <h3>Сравнение групп</h3>
      <div className="analytics-table"><table><thead><tr><th>Группа</th><th>Студенты</th><th>Попытки</th><th>Результат</th></tr></thead><tbody>
        {visibleGroups.filter(g => !group || g.id === group).map(g => {
          const members = students.filter(s => s.studyGroupId === g.id);
          const rows = attempts.filter(a => members.some(s => s.id === a.studentId));
          return <tr key={g.id}><td><button className="analytics-link" onClick={() => { setGroup(g.id); setStudent(''); }}>{g.name}</button></td><td>{members.length}</td><td>{rows.length}</td><td><div className="analytics-bar"><i style={{ width: (percent(rows) || 0) + '%' }}/><span>{score(rows)}</span></div></td></tr>;
        })}
      </tbody></table></div>
      <h3>Темы для повторения</h3>
      {topics.length ? <div className="analytics-topics">{topics.map(t => <div key={t.title}><span>{t.title}</span><strong>{score(t.rows)}</strong></div>)}</div> : <p className="analytics-note">За период нет результатов по темам.</p>}
      <h3>Карточка студента</h3>
      <label className="analytics-student-picker">Студент<select value={student} onChange={e => setStudent(e.target.value)}><option value="">Выберите студента</option>{students.map(s => <option key={s.id} value={s.id}>{s.displayName}</option>)}</select></label>
      {chosen && <div className="analytics-student-detail"><strong>{chosen.displayName}</strong><p>Средний результат · {score(studentAttempts)} · Попыток: {studentAttempts.length}</p>
        {studentAttempts.some(a => a.totalQuestions > 0) && <div className="analytics-trend" aria-label="Динамика результатов по попыткам">
          {studentAttempts.filter(a => a.totalQuestions > 0).map((a, i) => <div key={i} title={score([a]) + ' · ' + new Date(a.completedAt).toLocaleDateString('ru-RU')}><i style={{ height: Math.max(2, percent([a]) || 0) + '%' }}/><span>{score([a])}</span></div>)}
        </div>}
        {studentAttempts.map((a, i) => <div className="analytics-result" key={i}><span>{a.topicTitle || 'Проверка памяти'} · {new Date(a.completedAt).toLocaleDateString('ru-RU')}</span><strong>{score([a])}</strong>
          {(a.memoryFacesCorrect != null || a.memoryPlatesCorrect != null) && <small>Лица · {a.memoryFacesCorrect ?? '—'}/5 · Номера · {a.memoryPlatesCorrect ?? '—'}/5</small>}</div>)}
      </div>}
    </>}
  </section>;
}
