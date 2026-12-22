import React, { useEffect, useState } from 'react';
import { api } from './api';

export default function InvitationsPage() {
  const [group, setGroup] = useState('');
  const [code, setCode] = useState('');
  const [groups, setGroups] = useState([]);
  const [message, setMessage] = useState('');
  const [busy, setBusy] = useState(false);
  async function refresh() { setGroups(await api.invitations()); }
  useEffect(() => { refresh().catch(e => setMessage(e.message)); }, []);
  async function update(action, notice) {
    setBusy(true);
    try { await action(); setCode(''); setMessage(notice); await refresh(); }
    catch (e) { setMessage(e.message); }
    finally { setBusy(false); }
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
      {g.active && <button className="text-button" disabled={busy} onClick={() => update(() => api.revokeInvitation(g.id), 'Регистрация по коду закрыта.')}>Отключить код</button>}
    </article>)}
  </main>;
}
