import React, { useEffect, useState } from 'react';
import { api } from './api';

export default function AnswerVisibilityPage({ onBack }) {
  const [settings, setSettings] = useState(null);
  const [students, setStudents] = useState([]);
  const [message, setMessage] = useState('');
  const [busy, setBusy] = useState(false);
  useEffect(() => {
    Promise.all([api.answerVisibilitySettings(), api.teacherStudents()])
      .then(([value, list]) => { setSettings(value); setStudents(list); })
      .catch(error => setMessage(error.message));
  }, []);
  async function saveGlobal(allowed, clearOverrides = false) {
    setBusy(true);
    try {
      await api.saveAnswerVisibility(allowed, clearOverrides);
      setSettings(await api.answerVisibilitySettings());
      setMessage('Настройки сохранены.');
    } catch (error) { setMessage(error.message); }
    finally { setBusy(false); }
  }
  async function saveStudent(id, allowed) {
    setBusy(true);
    try {
      await api.saveStudentAnswerVisibility(id, allowed);
      setSettings(await api.answerVisibilitySettings());
      setMessage('Настройка студента сохранена.');
    } catch (error) { setMessage(error.message); }
    finally { setBusy(false); }
  }
  return <main className="teacher-page answer-visibility-page">
    <h1>Просмотр правильных ответов</h1>
    <p>Разрешите студентам открывать правильные ответы после завершения теста.</p>
    {settings && <>
      <label className="visibility-global"><input type="checkbox" checked={settings.allowed} disabled={busy}
        onChange={event => saveGlobal(event.target.checked)}/> Разрешить всем по умолчанию</label>
      <p>Индивидуальные настройки имеют приоритет.</p>
      <button className="secondary-button" disabled={busy || !settings.overrides.length}
        onClick={() => saveGlobal(settings.allowed, true)}>Сбросить индивидуальные настройки</button>
      <h2>Настройки студентов</h2>
      {students.length === 0 && <p>Студентов пока нет.</p>}
      {students.map(student => {
        const override = settings.overrides.find(item => item.studentId === student.id);
        return <label className="visibility-student" key={student.id}>
          <span><strong>{student.displayName}</strong><small>{student.groupName || 'Без группы'} · {student.login}</small></span>
          <select disabled={busy} value={override ? String(override.allowed) : 'default'}
            onChange={event => saveStudent(student.id, event.target.value === 'default' ? null : event.target.value === 'true')}>
            <option value="default">По общей настройке</option><option value="true">Разрешить</option><option value="false">Запретить</option>
          </select>
        </label>;
      })}
    </>}
    <p role="status">{message}</p>
    <button className="secondary-button" onClick={onBack}>Назад в настройки</button>
  </main>;
}
