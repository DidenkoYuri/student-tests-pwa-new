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

function attemptAnswers(value) {
  try {
    const items = typeof value === 'string' ? JSON.parse(value) : value;
    return Array.isArray(items) ? items.map(a => ({
      question: a.question ?? a.Question ?? '',
      answer: a.yourAnswer ?? a.YourAnswer ?? '',
      correctAnswer: a.correctAnswer ?? a.CorrectAnswer ?? '',
      correct: a.isCorrect ?? a.IsCorrect ?? false,
      review: a.needsReview ?? a.NeedsReview ?? false
    })) : [];
  } catch { return []; }
}

export default function InvitationsPage({ performanceOnly = false, embedded = false, groupIds = null, allowCreate = false, ungroupedStudents = [], onOpenStudent, onGroupsChanged }) {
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
  const [editingGroup, setEditingGroup] = useState(null);
  const [editName, setEditName] = useState('');
  const [available, setAvailable] = useState([]);
  const [editMembers, setEditMembers] = useState([]);
  const [chosenStudent, setChosenStudent] = useState('');
  const [creating, setCreating] = useState(false);
  const [heads, setHeads] = useState([]);
  const [codeGroup, setCodeGroup] = useState(null);
  const [headEditor, setHeadEditor] = useState(null);
  const [headForm, setHeadForm] = useState({ login: '', password: '', existingId: '' });
  async function changeHead(action, notice) {
    setBusy(true); setMessage('');
    try {
      await action();
      setHeads(await api.heads());
      setHeadEditor(null); setHeadForm({ login: '', password: '', existingId: '' });
      setMessage(notice); onGroupsChanged?.();
    } catch (e) { setMessage(e.message); }
    finally { setBusy(false); }
  }
  async function assignHead(groupId) {
    await changeHead(async () => {
      const id = headForm.existingId || (await api.createHead({ login: headForm.login, password: headForm.password, role: 'group_head' })).id;
      if (!headForm.existingId) setHeadForm({ login: '', password: '', existingId: id });
      await api.headGroups(id, [groupId]);
    }, 'Староста прикреплён.');
  }
  function detachHead(head) {
    if (window.confirm('Открепить старосту? Аккаунт сохранится.')) changeHead(() => api.headGroups(head.id, []), 'Староста откреплён.');
  }
  function deleteHead(head) {
    if (window.confirm('Удалить аккаунт старосты? Это действие необратимо. Группа и студенты сохранятся.')) changeHead(() => api.deleteHead(head.id), 'Аккаунт старосты удалён.');
  }
  async function editGroup(g) {
    if (editingGroup === g.id) { setEditingGroup(null); return; }
    setBusy(true); setMessage('');
    try {
      const [members, free] = await Promise.all([api.groupStudents(g.id), api.availableStudents()]);
      setEditMembers(members); setAvailable(free); setEditName(g.groupName); setChosenStudent('');
      setSelectedGroup(null); setEditingGroup(g.id);
    } catch (e) { setMessage(e.message); }
    finally { setBusy(false); }
  }
  async function changeMember(groupId, studentId, add) {
    if (!add && !window.confirm('Удалить студента из группы? Аккаунт и история сохранятся.')) return;
    setBusy(true); setMessage('');
    try {
      await (add ? api.addGroupStudent(groupId, studentId) : api.removeGroupStudent(groupId, studentId));
      const [members, free] = await Promise.all([api.groupStudents(groupId), api.availableStudents()]);
      setEditMembers(members); setAvailable(free); setChosenStudent('');
      setMessage(add ? 'Студент добавлен.' : 'Студент удалён из группы.');
    } catch (e) { setMessage(e.message); }
    finally { setBusy(false); }
  }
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
    if (!performanceOnly) api.heads().then(setHeads).catch(() => {});
  }, []);
  async function update(action, notice) {
    setBusy(true);
    try { await action(); setCode(''); setMessage(notice); await refresh(); onGroupsChanged?.(); }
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
      const members = id === 'ungrouped' ? ungroupedStudents : await api.groupStudents(id);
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
  const displayedGroups = groupIds === null ? groups : groups.filter(g => groupIds.includes(g.id));
  const Container = performanceOnly || embedded ? 'section' : 'main';
  const GroupItem = performanceOnly ? 'div' : 'details';
  return <Container className={performanceOnly ? 'group-list-view' : embedded ? 'groups-page embedded-groups' : 'teacher-page groups-page'}>{!performanceOnly && <>
    {(groupIds === null || allowCreate) && <><div className="groups-page-heading"><div>{embedded ? <h2>Учебные группы</h2> : <h1>Учебные группы</h1>}<p>Зарегистрированные группы и управление доступом.</p></div>
      <button type="button" className="primary-button" onClick={() => { setCreating(!creating); setGroup(''); setCode(''); setCodeGroup(null); }}>{creating ? 'Отмена' : 'Создать группу'}</button>
    </div>
    {creating && <form className="auth-form group-create-form" onSubmit={async event => {
      event.preventDefault();
      if (groups.some(g => g.groupName.toLocaleLowerCase('ru') === group.trim().toLocaleLowerCase('ru'))) {
        setMessage('Группа с таким названием уже существует. Измените её код в карточке группы.'); return;
      }
      await update(async () => { await api.issueInvitations({ groupName: group.trim(), code: code.trim() }); setCreating(false); setGroup(''); }, 'Группа создана.');
    }}>
      <h2>Новая группа</h2>
      <label>Название группы<input required maxLength={120} value={group} onChange={e => setGroup(e.target.value)}/></label>
      <label>Код регистрации<input required maxLength={64} value={code} onChange={e => setCode(e.target.value)} /></label>
      <button className="primary-button" disabled={busy || !group.trim() || !code.trim()}>Создать группу</button>
    </form>}
    </>}
    {groupIds === null && <h2 className="groups-list-title">Список групп · {displayedGroups.length}</h2>}
    {!displayedGroups.length && <p>{groupIds === null ? 'Групп пока нет. Создайте первую группу.' : 'Нет прикреплённых групп.'}</p>}
  </>}<p role="status">{message}</p>
    <div className="group-cards">{[...displayedGroups, ...(performanceOnly ? [{ id: 'ungrouped', groupName: 'Без группы' }] : [])].map(g => <GroupItem key={g.id} className={performanceOnly ? undefined : 'group-tree-item'} onToggle={e => {
      if (!performanceOnly && groupIds !== null && e.currentTarget.open && selectedGroup !== g.id && loadingGroup === null) showStudents(g.id);
    }}>{!performanceOnly && <summary><strong>{g.groupName}</strong><span>Староста · {heads.find(h => h.role === 'group_head' && h.groupIds.includes(g.id))?.displayName || 'Не назначен'}</span></summary>}<article className="group-card">
      <div className="group-card-heading"><strong>{g.groupName}</strong>{g.id !== 'ungrouped' && <span className={`group-registration ${g.active ? 'open' : 'closed'}`}>{g.active ? 'Регистрация открыта' : 'Регистрация закрыта'}</span>}</div>
      <div className="group-card-actions">
      {!performanceOnly && <button className="text-button" disabled={busy} onClick={() => { setCodeGroup(codeGroup === g.id ? null : g.id); setCode(''); }}>{codeGroup === g.id ? 'Отмена' : 'Изменить код'}</button>}
      <button className="text-button" disabled={busy || loadingGroup !== null} aria-expanded={selectedGroup === g.id} onClick={() => showStudents(g.id)}>{selectedGroup === g.id ? 'Скрыть студентов' : 'Студенты и успеваемость'}</button>
      {!performanceOnly && <>
      <button className="text-button" disabled={busy} onClick={() => editGroup(g)}>{editingGroup === g.id ? 'Закрыть редактирование' : 'Редактировать группу'}</button>
      {g.active && <button className="text-button" disabled={busy} onClick={() => showCode(g.id)}>{visible[g.id] ? 'Скрыть код' : 'Показать код'}</button>}
      <button className="text-button group-delete" disabled={busy} onClick={() => deleteGroup(g)}>Удалить группу</button>
      {g.active && <button className="text-button" disabled={busy} onClick={() => update(() => api.revokeInvitation(g.id), 'Регистрация по коду закрыта.')}>Отключить код</button>}</>}
      </div>
      {codeGroup === g.id && <form className="group-code-editor" onSubmit={async e => {
        e.preventDefault();
        await update(async () => { await api.setGroupCode(g.id, code.trim()); setCodeGroup(null); }, 'Код регистрации сохранён.');
      }}><label>Новый код регистрации<input required maxLength={64} value={code} onChange={e => setCode(e.target.value)}/></label><button className="text-button" disabled={busy || !code.trim()}>Сохранить код</button></form>}
      {!performanceOnly && <div className="group-heads"><strong>Прикреплённые руководители</strong>
        <span>{heads.filter(h => h.groupIds.includes(g.id)).map(h => `${h.displayName} · ${h.role === 'faculty_head' ? 'Декан' : 'Староста'}`).join(', ') || 'Нет прикреплённых руководителей'}</span>
        {heads.filter(h => h.role === 'group_head' && h.groupIds.includes(g.id)).map(h => <div className="access-actions" key={h.id}>
          <button type="button" className="text-button" disabled={busy} onClick={() => detachHead(h)}>Открепить старосту</button>
          <button type="button" className="text-button group-delete" disabled={busy} onClick={() => deleteHead(h)}>Удалить аккаунт старосты</button>
        </div>)}
        {!heads.some(h => h.role === 'group_head' && h.groupIds.includes(g.id)) && <>
          <button type="button" className="text-button" disabled={busy} onClick={() => { setHeadEditor(headEditor === g.id ? null : g.id); setHeadForm({ login: '', password: '', existingId: '' }); }}>{headEditor === g.id ? 'Отмена' : 'Назначить старосту'}</button>
          {headEditor === g.id && <form className="auth-form group-head-form" onSubmit={e => { e.preventDefault(); assignHead(g.id); }}>
            <label>Староста<select value={headForm.existingId} onChange={e => setHeadForm({ ...headForm, existingId: e.target.value })}>
              <option value="">Создать аккаунт</option>{heads.filter(h => h.role === 'group_head' && !h.groupIds.length).map(h => <option key={h.id} value={h.id}>{h.displayName}</option>)}
            </select></label>
            {!headForm.existingId && <><label>Логин<input required minLength={3} maxLength={80} value={headForm.login} onChange={e => setHeadForm({ ...headForm, login: e.target.value })}/></label>
              <label>Пароль<input required type="password" autoComplete="new-password" minLength={8} maxLength={128} value={headForm.password} onChange={e => setHeadForm({ ...headForm, password: e.target.value })}/></label></>}
            <button className="text-button" disabled={busy}>Прикрепить старосту</button>
          </form>}
        </>}
      </div>}
      {editingGroup === g.id && <div className="group-edit-panel">
        <form onSubmit={async e => { e.preventDefault(); await update(() => api.renameGroup(g.id, editName.trim()), 'Название группы сохранено.'); }}>
          <label>Название группы<input required maxLength={120} value={editName} onChange={e => setEditName(e.target.value)}/></label>
          <button className="text-button" disabled={busy || !editName.trim()}>Сохранить название</button>
        </form>
        <form onSubmit={e => { e.preventDefault(); changeMember(g.id, chosenStudent, true); }}>
          <label>Добавить студента<select required value={chosenStudent} onChange={e => setChosenStudent(e.target.value)}><option value="">Выберите студента</option>{available.map(s => <option key={s.id} value={s.id}>{s.displayName || s.login}</option>)}</select></label>
          <button className="text-button" disabled={busy || !chosenStudent}>Добавить участника</button>
        </form>
        <strong>Участники группы</strong>
        {!editMembers.length && <p>В группе пока нет студентов.</p>}
        {editMembers.map(s => <div className="group-edit-member" key={s.id}><button type="button" className="group-member-open" onClick={() => onOpenStudent?.(s)} disabled={!onOpenStudent}>{s.displayName || s.login}</button><button type="button" className="text-button group-delete" disabled={busy} onClick={() => changeMember(g.id, s.id, false)}>Удалить из группы</button></div>)}
      </div>}
      {visible[g.id] && <input className="group-code" readOnly aria-label="Код группы" value={visible[g.id]} onFocus={e => e.target.select()}/>}
      {selectedGroup === g.id && <div className="group-performance">
        {loadingGroup === g.id ? <p>Загрузка…</p> : students.length === 0 ? <p>{g.id === 'ungrouped' ? 'Все студенты прикреплены к группам.' : 'В группе пока нет студентов.'}</p> :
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
                    const answers = attemptAnswers(a.answerDetails);
                    return <article className="combined-attempt-card" key={a.id}>
                      <header className="attempt-card-heading"><strong>{a.topicId ? a.topicTitle || 'Тематический тест' : 'Проверка памяти'}</strong>
                        <time dateTime={a.completedAt}>{new Date(a.completedAt).toLocaleDateString('ru-RU', { day: 'numeric', month: 'long', year: 'numeric' })}</time></header>
                      <div className="attempt-card-metrics">
                        {a.topicId && <section><span>Тематический тест</span><strong>{resultLabel(a.correctAnswers, a.totalQuestions, scale)}</strong><small>Верных ответов: {a.correctAnswers} из {a.totalQuestions}</small></section>}
                        {memory.total > 0 && <section><span>Память</span><strong>{resultLabel(memory.correct, memory.total, scale)}</strong>
                          {memory.faces != null && <small>Лица · {memory.faces} из {memory.faceTotal}</small>}
                          {memory.plates != null && <small>Номера · {memory.plates} из 5</small>}
                        </section>}
                      </div>
                      {answers.length > 0 && <details className="attempt-answer-details">
                        <summary>Разбор ответов · {answers.length}</summary>
                        <div className="attempt-answer-list">{answers.map((answer, index) => <section key={index}>
                          <header><strong>{index + 1}. {answer.question || 'Вопрос'}</strong>
                            <span className={answer.review ? 'pending' : answer.correct ? 'correct' : 'incorrect'}>{answer.review ? 'На проверке' : answer.correct ? 'Верно' : 'Ошибка'}</span></header>
                          <p>Ответ обучающегося · {answer.answer || 'Нет ответа'}</p>
                          {answer.correctAnswer && !answer.correct && !answer.review && <p>Правильный ответ · {answer.correctAnswer}</p>}
                        </section>)}</div>
                      </details>}
                      <button type="button" className="teacher-student-delete" disabled={deletingAttempt !== null} onClick={() => deleteAttempt(a, student)}>Удалить результат</button>
                    </article>;
                  })}
              </div>}
            </section>;
          })}
      </div>}
    </article></GroupItem>)}</div>
  </Container>;
}
