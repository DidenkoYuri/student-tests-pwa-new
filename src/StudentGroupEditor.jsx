import React, { useEffect, useState } from 'react';
import { api } from './api';

export default function StudentGroupEditor({ student, onSaved }) {
  const [groups, setGroups] = useState([]);
  const [groupId, setGroupId] = useState(student.groupId || '');
  const [status, setStatus] = useState('');
  const [ready, setReady] = useState(false);
  const [busy, setBusy] = useState(false);
  useEffect(() => {
    let active = true;
    api.invitations().then(items => { if (active) { setGroups(items); setReady(true); } })
      .catch(() => { if (active) setStatus('Не удалось загрузить группы.'); });
    return () => { active = false; };
  }, []);
  async function save(event) {
    event.preventDefault();
    setBusy(true); setStatus('');
    try {
      await api.setStudentGroup(student.id, groupId || null);
      await onSaved(groupId || null, groups.find(g => g.id === groupId)?.groupName || null);
      setStatus('Группа сохранена.');
    } catch (error) { setStatus(error.message || 'Не удалось сохранить группу.'); }
    finally { setBusy(false); }
  }
  return <form className="student-group-editor" onSubmit={save}>
    <div className="student-group-heading"><strong>Учебная группа</strong><span>Выберите группу для доступа к её тестам.</span></div>
    <label>Группа
      <select value={groupId} onChange={event => setGroupId(event.target.value)} disabled={!ready || busy}>
        <option value="">Без группы</option>
        {groups.map(group => <option key={group.id} value={group.id}>{group.groupName}</option>)}
      </select>
    </label>
    <button className="primary-button" disabled={!ready || busy || groupId === (student.groupId || '')}>
      {busy ? 'Сохранение…' : 'Сохранить группу'}
    </button>
    <span role="status">{status}</span>
  </form>;
}
