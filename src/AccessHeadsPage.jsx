import React, { useEffect, useState } from 'react';
import { api } from './api';

export default function AccessHeadsPage() {
  const [heads, setHeads] = useState([]), [groups, setGroups] = useState([]);
  const [form, setForm] = useState({ login: '', password: '', role: 'faculty_head' });
  const [message, setMessage] = useState('');
  const [deletingId, setDeletingId] = useState(null);
  const [faculties, setFaculties] = useState([]);
  const [faculty, setFaculty] = useState({ name: '', deanId: '', groupIds: [] });
  async function load() {
    try { const [h,g,f] = await Promise.all([api.heads(), api.invitations(), api.faculties()]); setHeads(h); setGroups(g); setFaculties(f); }
    catch(e) { setMessage(e.message); }
  }
  useEffect(() => { load(); }, []);
  async function create(e) {
    e.preventDefault();
    try { await api.createHead(form); setForm({ login: '', password: '', role: 'faculty_head' }); setMessage('Руководитель создан.'); await load(); }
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
  return <main className="teacher-page"><h1>Руководители</h1>
    <p>Декан управляет факультетом, староста — одной учебной группой.</p>
    <section className="assignment-section"><h2>Факультеты</h2>
      {faculties.map(f => <article className="group-edit-member" key={f.id}>
        <div><strong>{f.name}</strong><p>Декан · {heads.find(h => h.id === f.deanId)?.displayName || 'Не назначен'}</p>
        <p>{f.groupIds.map(id => groups.find(g => g.id === id)?.groupName).filter(Boolean).join(', ') || 'Нет групп'}</p></div>
        <button className="secondary-button" onClick={() => setFaculty({ ...f, deanId: f.deanId || '' })}>Редактировать</button>
        <button className="teacher-student-delete" onClick={async () => {
          if (!window.confirm('Удалить факультет? Группы сохранятся.')) return;
          try { await api.deleteFaculty(f.id); setFaculty({ name: '', deanId: '', groupIds: [] }); await load(); }
          catch (e) { setMessage(e.message); }
        }}>Удалить факультет</button>
      </article>)}
      <form className="auth-form" onSubmit={async e => {
        e.preventDefault();
        try { await api.saveFaculty(faculty.id, { name: faculty.name, deanId: faculty.deanId || null, groupIds: faculty.groupIds });
          setFaculty({ name: '', deanId: '', groupIds: [] }); setMessage('Факультет сохранён.'); await load(); }
        catch (error) { setMessage(error.message); }
      }}>
        <h3>{faculty.id ? 'Редактировать факультет' : 'Создать факультет'}</h3>
        <label>Название факультета<input required maxLength={120} value={faculty.name} onChange={e => setFaculty({ ...faculty, name: e.target.value })}/></label>
        <label>Декан<select value={faculty.deanId} onChange={e => setFaculty({ ...faculty, deanId: e.target.value })}><option value="">Не назначен</option>{heads.filter(h => h.role === 'faculty_head').map(h => <option key={h.id} value={h.id}>{h.displayName}</option>)}</select></label>
        <strong>Группы факультета</strong>
        {groups.map(g => <label key={g.id}><input type="checkbox" checked={faculty.groupIds.includes(g.id)} onChange={e => setFaculty({ ...faculty, groupIds: e.target.checked ? [...faculty.groupIds, g.id] : faculty.groupIds.filter(id => id !== g.id) })}/> {g.groupName}</label>)}
        <button className="primary-button">Сохранить факультет</button>
        {faculty.id && <button type="button" className="secondary-button" onClick={() => setFaculty({ name: '', deanId: '', groupIds: [] })}>Отмена</button>}
      </form>
    </section>
    <form className="auth-form" onSubmit={create}>
      <label>Логин<input required minLength={3} value={form.login} onChange={e => setForm({...form, login:e.target.value})}/></label>
      <label>Пароль<input required type="password" minLength={8} autoComplete="new-password" value={form.password} onChange={e => setForm({...form, password:e.target.value})}/></label>
      <label className="access-role-field">Роль<select value={form.role} onChange={e => setForm({...form, role:e.target.value})}><option value="faculty_head">Декан</option><option value="group_head">Староста</option></select></label>
      <button className="primary-button">Создать руководителя</button>
    </form>
    <p role="status">{message}</p><h2>Руководители</h2>
    {heads.map(h => <section className="assignment-section" key={h.id}><h3>{h.displayName}</h3>
      <p>{h.role === 'faculty_head' ? 'Декан' : 'Староста'} · {h.login}</p>
      {h.role === 'faculty_head' ? <p>Факультет · {faculties.find(f => f.deanId === h.id)?.name || 'Не назначен'}</p> : <>
      {groups.map(g => <label key={g.id} style={{display:'block', padding:'6px 0'}}><input type="checkbox" checked={h.groupIds.includes(g.id)} onChange={() => toggle(h.id,g.id)}/> {g.groupName}</label>)}
      <button className="secondary-button" onClick={() => save(h)}>Сохранить группы</button></>}
      <button type="button" className="teacher-student-delete" disabled={deletingId !== null} onClick={() => deleteHead(h)}>
        {deletingId === h.id ? 'Удаление…' : 'Удалить руководителя'}
      </button>
    </section>)}
  </main>;
}
