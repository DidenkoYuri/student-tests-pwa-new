import React, { useEffect, useState } from 'react';
import { api } from './api';
import { gradeFor } from './GradeScalePage';
import { memoryScore as combinedMemoryScore } from './memoryGrade';

function memoryScore(attempt) {
  const faces = attempt.memoryFacesCorrect;
  const plates = attempt.memoryPlatesCorrect;
  const { correct, total, faceTotal } = combinedMemoryScore(faces, plates, attempt.topicId, attempt.totalQuestions);
  return {
    correct, total,
    faces, plates, faceTotal
  };
}

function resultLabel(correct, total, scale) {
  if (!total) return '—';
  const percent = correct * 100 / total;
  return `${Math.round(percent)}%${scale ? ` · оценка ${gradeFor(percent, scale)}` : ''}`;
}

export default function InvitationsPage({ performanceOnly = false }) {
  const [group, setGroup] = useState('');
  const [code, setCode] = useState('');
  const [groups, setGroups] = useState([]);
  const [message, setMessage] = useState('');
  const [visible, setVisible] = useState({});
  const [selectedGroup, setSelectedGroup] = useState(null);
  const [students, setStudents] = useState([]);
  const [loadingGroup, setLoadingGroup] = useState(null);
  const [results, setResults] = useState({});
  const [scale, setScale] = useState(null);
  const [expandedStudent, setExpandedStudent] = useState(null);
  const [busy, setBusy] = useState(false);
  const [deletingAttempt, setDeletingAttempt] = useState(null);
  async function deleteAttempt(attempt, student) {
    if (!window.confirm(`Удалить результат «${attempt.topicTitle}» обучающегося «${student.displayName}»? Действие необратимо.`)) return;
    setDeletingAttempt(attempt.id);
    setMessage('');
    try {
      await api.deleteTeacherAttempt(attempt.id);
      setResults(current => ({ ...current, [student.id]: { attempts: (current[student.id]?.attempts ?? []).filter(a => a.id !== attempt.id) } }));
      setMessage('Результат удалён.');
    } catch (error) { setMessage(error.message || 'Не удалось удалить результат.'); }
    finally { setDeletingAttempt(null); }
  }
  async function refresh() { setGroups(await api.invitations()); }
  useEffect(() => {
    refresh().catch(e => setMessage(e.message));
    api.gradeScale().then(setScale).catch(() => {});
  }, []);
  async function update(action, notice) {
    setBusy(true);
    try { await action(); setCode(''); setMessage(notice); await refresh(); }
    catch (e) { setMessage(e.message); }
    finally { setBusy(false); }
  }
  async function deleteGroup(group) {
    if (!window.confirm(`Удалить группу «${group.groupName}»? Студенты и их результаты сохранятся, привязка к группе будет снята.`)) return;
    await update(() => api.deleteGroup(group.id), 'Группа удалена.');
    setVisible(current => ({ ...current, [group.id]: null }));
  }
  async function showCode(id) {
    if (visible[id]) { setVisible(current => ({ ...current, [id]: null })); return; }
    try {
      const result = await api.groupCode(id);
      setVisible(current => ({ ...current, [id]: result.code }));
    } catch (e) { setMessage(e.message); }
  }
  async function showStudents(id) {
    if (selectedGroup === id) { setSelectedGroup(null); return; }
    setSelectedGroup(id);
    setStudents([]);
    setResults({});
    setExpandedStudent(null);
    setLoadingGroup(id);
    setMessage('');
    try {
      const members = await api.groupStudents(id);
      setStudents(members);
      const entries = await Promise.all(members.map(async student => {
        try { return [student.id, { attempts: await api.teacherStudentAttempts(student.id) }]; }
        catch (error) { return [student.id, { error: error.message }]; }
      }));
      setResults(Object.fromEntries(entries));
    }
    catch (e) { setMessage(e.message); setSelectedGroup(null); }
    finally { setLoadingGroup(null); }
  }
  const Container = performanceOnly ? 'section' : 'main';
  return <Container className={performanceOnly ? 'group-list-view' : 'teacher-page groups-page'}>{!performanceOnly && <><h1>Учебные группы</h1>
    <form className="auth-form" onSubmit={event => {
      event.preventDefault();
      update(() => api.issueInvitations({ groupName: group.trim(), code: code.trim() }), 'Код сохранён. Передайте его студентам группы.');
    }}>
      <label>Название группы<input required maxLength={120} value={group} onChange={e => setGroup(e.target.value)}/></label>
      <label>Общий код регистрации<input required maxLength={64} value={code} onChange={e => setCode(e.target.value)} /></label>
      <p>Для существующей группы новый код заменит предыдущий.</p>
      <button className="primary-button" disabled={busy || !group.trim() || !code.trim()}>Сохранить код</button>
    </form></>}<p role="status">{message}</p>
    {performanceOnly && groups.length === 0 && !message && <p>Учебных групп пока нет.</p>}
    <div className="group-cards">{groups.map(g => <article key={g.id} className="group-card">
      <div className="group-card-heading"><strong>{g.groupName}</strong><span className={`group-registration ${g.active ? 'open' : 'closed'}`}>{g.active ? 'Регистрация открыта' : 'Регистрация закрыта'}</span></div>
      <div className="group-card-actions">
      {!performanceOnly && <button className="text-button" disabled={busy} onClick={() => {setGroup(g.groupName); setCode('');}}>Задать код</button>}
      <button className="text-button" disabled={busy || loadingGroup !== null} aria-expanded={selectedGroup === g.id} onClick={() => showStudents(g.id)}>{selectedGroup === g.id ? 'Скрыть студентов' : 'Студенты и успеваемость'}</button>
      {!performanceOnly && <>
      {g.active && <button className="text-button" disabled={busy} onClick={() => showCode(g.id)}>{visible[g.id] ? 'Скрыть код' : 'Показать код'}</button>}
      <button className="text-button group-delete" disabled={busy} onClick={() => deleteGroup(g)}>Удалить группу</button>
      {g.active && <button className="text-button" disabled={busy} onClick={() => update(() => api.revokeInvitation(g.id), 'Регистрация по коду закрыта.')}>Отключить код</button>}</>}
      </div>
      {visible[g.id] && <input className="group-code" readOnly aria-label="Код группы" value={visible[g.id]} onFocus={e => e.target.select()}/>}
      {selectedGroup === g.id && <div className="group-performance">
        {loadingGroup === g.id ? <p>Загрузка…</p> : students.length === 0 ? <p>В группе пока нет студентов.</p> :
          students.map(student => {
            const result = results[student.id];
            const attempts = result?.attempts?.filter(a => a.totalQuestions > 0) ?? [];
            const topicAttempts = attempts.filter(a => a.topicId);
            const topicCorrect = topicAttempts.reduce((sum, a) => sum + a.correctAnswers, 0);
            const topicTotal = topicAttempts.reduce((sum, a) => sum + a.totalQuestions, 0);
            const memoryAttempts = attempts.map(memoryScore).filter(a => a.total > 0);
            const memoryCorrect = memoryAttempts.reduce((sum, a) => sum + a.correct, 0);
            const memoryTotal = memoryAttempts.reduce((sum, a) => sum + a.total, 0);
            return <section className="group-performance-student" key={student.id}>
              <button type="button" className="group-performance-toggle" aria-expanded={expandedStudent === student.id} onClick={() => setExpandedStudent(expandedStudent === student.id ? null : student.id)}>
                <span><strong>{student.displayName}</strong><small>{student.login}</small></span>
                <span>{result?.error ? 'Ошибка загрузки' : !topicTotal && !memoryTotal ? 'Нет результатов' : <>
                  <span>Тесты по темам: {resultLabel(topicCorrect, topicTotal, scale)}</span><br/>
                  <span>Память: {resultLabel(memoryCorrect, memoryTotal, scale)}</span>
                </>}</span>
              </button>
              {expandedStudent === student.id && <div className="group-performance-details">
                {result?.error ? <p>{result.error}</p> : !attempts.length ? <p>Попыток пока нет.</p> :
                  attempts.map(a => {
                    const memory = memoryScore(a);
                    return <div key={a.id}>
                      {a.topicId && <p>{a.topicTitle || 'Тест'} · {a.correctAnswers}/{a.totalQuestions} · {resultLabel(a.correctAnswers, a.totalQuestions, scale)} · {new Date(a.completedAt).toLocaleDateString('ru-RU', { month: 'long', year: 'numeric' })}</p>}
                      {memory.total > 0 && <p>Память · {resultLabel(memory.correct, memory.total, scale)}
                        {memory.faces != null && ` · лица ${memory.faces}/${memory.faceTotal}`}
                        {memory.plates != null && ` · номера ${memory.plates}/5`}
                        {!a.topicId && ` · ${new Date(a.completedAt).toLocaleDateString('ru-RU', { month: 'long', year: 'numeric' })}`}
                      </p>}
                      <button type="button" className="teacher-student-delete" disabled={deletingAttempt !== null} onClick={() => deleteAttempt(a, student)}>Удалить результат</button>
                    </div>;
                  })}
              </div>}
            </section>;
          })}
      </div>}
    </article>)}</div>
  </Container>;
}
