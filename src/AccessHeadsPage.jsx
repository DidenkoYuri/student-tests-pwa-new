import React, { useEffect, useState } from 'react';
import { api } from './api';

export default function AccessHeadsPage() {
  const [heads, setHeads] = useState([]), [groups, setGroups] = useState([]);
  const [form, setForm] = useState({ login: '', displayName: '', password: '', role: 'faculty_head' });
  const [message, setMessage] = useState('');
  const [deletingId, setDeletingId] = useState(null);
  async function load() {
    try { const [h,g] = await Promise.all([api.heads(), api.invitations()]); setHeads(h); setGroups(g); }
    catch(e) { setMessage(e.message); }
  }
  useEffect(() => { load(); }, []);
  async function create(e) {
    e.preventDefault();
    try { await api.createHead(form); setForm({ login: '', displayName: '', password: '', role: 'faculty_head' }); setMessage('Руководитель создан.'); await load(); }
    catch(e) { setMessage(e.message); }
  }
  async function save(head) {
    try { await api.headGroups(head.id, head.groupIds); setMessage('Группы назначены.'); await load(); }
    catch(e) { setMessage(e.message); }
  }
  async function deleteHead(head) {
    if (!window.confirm(`Удалить аккаунт «${head.displayName}»? Все назначения групп этого руководителя будут сняты. Студенты и группы сохранятся.`)) return;
    setDeletingId(head.id);
    try {
      await api.deleteHead(head.id);
      setHeads(current => current.filter(item => item.id !== head.id));
      setMessage('Аккаунт руководителя удалён.');
    } catch (error) { setMessage('Не удалось удалить руководителя. ' + error.message); }
    finally { setDeletingId(null); }
  }
  function toggle(id, group) {
    setHeads(current => current.map(h => h.id !== id ? h : { ...h, groupIds: h.role === 'group_head'
      ? (h.groupIds.includes(group) ? [] : [group])
      : h.groupIds.includes(group) ? h.groupIds.filter(g => g !== group) : [...h.groupIds, group] }));
  }
  return <main className="teacher-page"><h1>Уровни доступа</h1>
    <p>Создавайте руководителей и закрепляйте за ними учебные группы.</p>
    <form className="auth-form" onSubmit={create}>
      <label>Имя руководителя<input required value={form.displayName} onChange={e => setForm({...form, displayName:e.target.value})}/></label>
      <label>Логин<input required minLength={3} value={form.login} onChange={e => setForm({...form, login:e.target.value})}/></label>
      <label>Пароль<input required type="password" minLength={8} autoComplete="new-password" value={form.password} onChange={e => setForm({...form, password:e.target.value})}/></label>
      <label className="access-role-field">Роль<select value={form.role} onChange={e => setForm({...form, role:e.target.value})}><option value="faculty_head">Руководитель факультета</option><option value="group_head">Руководитель группы</option></select></label>
      <button className="primary-button">Создать руководителя</button>
    </form>
    <p role="status">{message}</p><h2>Руководители</h2>
    {heads.map(h => <section className="assignment-section" key={h.id}><h3>{h.displayName}</h3>
      <p>{h.role === 'faculty_head' ? 'Руководитель факультета' : 'Руководитель группы'} · {h.login}</p>
      {groups.map(g => <label key={g.id} style={{display:'block', padding:'6px 0'}}><input type="checkbox" checked={h.groupIds.includes(g.id)} onChange={() => toggle(h.id,g.id)}/> {g.groupName}</label>)}
      <button className="secondary-button" onClick={() => save(h)}>Сохранить группы</button>
      <button type="button" className="teacher-student-delete" disabled={deletingId !== null} onClick={() => deleteHead(h)}>
        {deletingId === h.id ? 'Удаление…' : 'Удалить руководителя'}
      </button>
    </section>)}
  </main>;
}
