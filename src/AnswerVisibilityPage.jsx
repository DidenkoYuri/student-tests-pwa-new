import React, { useEffect, useState } from 'react';
import { ArrowLeft, Eye, RotateCcw, Users } from 'lucide-react';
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
    <header className="visibility-heading">
      <span className="visibility-heading-icon"><Eye size={24}/></span>
      <div><h1>Просмотр правильных ответов</h1>
      <p>Настройте доступ студентов к правильным ответам после завершения теста.</p></div>
    </header>
    {settings && <>
      <section className="visibility-panel">
        <h2>Общая настройка</h2>
        <label className="visibility-global">
          <span><strong>Разрешить всем по умолчанию</strong><small>Индивидуальные настройки имеют приоритет.</small></span>
          <input type="checkbox" checked={settings.allowed} disabled={busy}
            onChange={event => saveGlobal(event.target.checked)}/>
        </label>
      </section>
      <section className="visibility-panel">
        <div className="visibility-panel-heading">
          <div><h2><Users size={20}/> Настройки студентов</h2><p>Выберите отдельное правило для каждого студента.</p></div>
          <button type="button" className="visibility-reset" disabled={busy || !settings.overrides.length}
            onClick={() => saveGlobal(settings.allowed, true)}><RotateCcw size={16}/> Сбросить исключения</button>
        </div>
        {students.length === 0 && <p>Студентов пока нет.</p>}
        <div className="visibility-students">{students.map(student => {
          const override = settings.overrides.find(item => item.studentId === student.id);
          return <label className="visibility-student" key={student.id}>
            <span className="visibility-student-info"><strong>{student.displayName}</strong><small>{student.groupName || 'Без группы'} · {student.login}</small></span>
            <select disabled={busy} value={override ? String(override.allowed) : 'default'}
              onChange={event => saveStudent(student.id, event.target.value === 'default' ? null : event.target.value === 'true')}>
              <option value="default">По общей настройке</option><option value="true">Разрешить</option><option value="false">Запретить</option>
            </select>
          </label>;
        })}</div>
      </section>
    </>}
    {message && <p className="visibility-status" role="status">{message}</p>}
    <button className="secondary-button visibility-back" onClick={onBack}><ArrowLeft size={17}/> Назад в настройки</button>
  </main>;
}
