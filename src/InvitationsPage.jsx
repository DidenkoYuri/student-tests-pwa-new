import React, { useEffect, useState } from 'react';
import { api } from './api';

export default function InvitationsPage() {
  const [group, setGroup] = useState('');
  const [code, setCode] = useState('');
  const [groups, setGroups] = useState([]);
  const [message, setMessage] = useState('');
  const [visible, setVisible] = useState({});
  const [selectedGroup, setSelectedGroup] = useState(null);
  const [students, setStudents] = useState([]);
  const [loadingGroup, setLoadingGroup] = useState(null);
  const [busy, setBusy] = useState(false);
  async function refresh() { setGroups(await api.invitations()); }
  useEffect(() => { refresh().catch(e => setMessage(e.message)); }, []);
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
    setLoadingGroup(id);
    setMessage('');
    try { setStudents(await api.groupStudents(id)); }
    catch (e) { setMessage(e.message); setSelectedGroup(null); }
    finally { setLoadingGroup(null); }
  }
  return <main className="teacher-page"><h1>Учебные группы</h1>
    <form className="auth-form" onSubmit={event => {
      event.preventDefault();
      update(() => api.issueInvitations({ groupName: group.trim(), code: code.trim() }), 'Код сохранён. Передайте его студентам группы.');
    }}>
      <label>Название группы<input required maxLength={120} value={group} onChange={e => setGroup(e.target.value)}/></label>
      <label>Общий код регистрации<input required maxLength={64} value={code} onChange={e => setCode(e.target.value)} /></label>
      <p>Для существующей группы новый код заменит предыдущий.</p>
      <button className="primary-button" disabled={busy || !group.trim() || !code.trim()}>Сохранить код</button>
    </form><p role="status">{message}</p>
    {groups.map(g => <article key={g.id} className="teacher-student-card"><strong>{g.groupName}</strong> · {g.active ? 'Регистрация открыта' : 'Регистрация закрыта'}
      <button className="text-button" disabled={busy} onClick={() => {setGroup(g.groupName); setCode('');}}>Задать код</button>
      <button className="text-button" disabled={busy || loadingGroup !== null} aria-expanded={selectedGroup === g.id} onClick={() => showStudents(g.id)}>{selectedGroup === g.id ? 'Скрыть студентов' : 'Студенты группы'}</button>
      {selectedGroup === g.id && <div>
        {loadingGroup === g.id ? <p>Загрузка…</p> : students.length === 0 ? <p>В группе пока нет студентов.</p> :
          <ul>{students.map(student => <li key={student.id}>{student.displayName} · {student.login}</li>)}</ul>}
      </div>}
      {g.active && <button className="text-button" disabled={busy} onClick={() => showCode(g.id)}>{visible[g.id] ? 'Скрыть код' : 'Показать код'}</button>}
      {visible[g.id] && <input readOnly aria-label="Код группы" value={visible[g.id]} onFocus={e => e.target.select()}/>}
      <button className="text-button" disabled={busy} onClick={() => deleteGroup(g)}>Удалить группу</button>
      {g.active && <button className="text-button" disabled={busy} onClick={() => update(() => api.revokeInvitation(g.id), 'Регистрация по коду закрыта.')}>Отключить код</button>}
    </article>)}
  </main>;
}
