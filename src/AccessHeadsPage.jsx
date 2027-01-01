import React, { useEffect, useRef, useState } from 'react';
import { api } from './api';
import InvitationsPage from './InvitationsPage';

export default function AccessHeadsPage({ onOpenStudent }) {
  const [heads, setHeads] = useState([]), [groups, setGroups] = useState([]);
  const [savedHeads, setSavedHeads] = useState([]);
  const [form, setForm] = useState({ login: '', password: '', role: 'faculty_head' });
  const [message, setMessage] = useState('');
  const [deletingId, setDeletingId] = useState(null);
  const [faculties, setFaculties] = useState([]);
  const [faculty, setFaculty] = useState({ name: '', deanId: '', groupIds: [] });
  const [newDean, setNewDean] = useState({ login: '', password: '' });
  const [savingFaculty, setSavingFaculty] = useState(false);
  const [facultyFormOpen, setFacultyFormOpen] = useState(false);
  const facultyFormRef = useRef(null);
  function closeFacultyForm() {
    setFacultyFormOpen(false); setFaculty({ name: '', deanId: '', groupIds: [] });
    setNewDean({ login: '', password: '' });
  }
  function editFaculty(f) {
    setFaculty({ ...f, deanId: f.deanId || '' }); setNewDean({ login: '', password: '' });
    setFacultyFormOpen(true);
    requestAnimationFrame(() => facultyFormRef.current?.scrollIntoView({ behavior: 'smooth', block: 'center' }));
  }
  async function load() {
    try { const [h,g,f] = await Promise.all([api.heads(), api.invitations(), api.faculties()]); setHeads(h); setSavedHeads(h); setGroups(g); setFaculties(f); }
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
      await load();
    } catch (error) { setMessage('Не удалось удалить руководителя. ' + error.message); }
    finally { setDeletingId(null); }
  }
  function toggle(id, group) {
    setHeads(current => current.map(h => h.id !== id ? h : { ...h, groupIds: h.role === 'group_head'
      ? (h.groupIds.includes(group) ? [] : [group])
      : h.groupIds.includes(group) ? h.groupIds.filter(g => g !== group) : [...h.groupIds, group] }));
  }
  return <main className="teacher-page access-heads-page"><header className="access-heading"><h1>Подразделения</h1>
    <p>Декан управляет факультетом, староста — одной учебной группой.</p></header>
    <section className="access-panel"><h2>Факультеты</h2>
      {faculties.map(f => <details className="faculty-tree-item" key={f.id}><summary><strong>{f.name}</strong><span>Декан · {heads.find(h => h.id === f.deanId)?.displayName || 'Не назначен'} · групп: {f.groupIds.length}</span></summary><article className="access-faculty-row">
        <button className="secondary-button" onClick={() => editFaculty(f)}>Редактировать</button>
        <button className="teacher-student-delete" onClick={async () => {
          if (!window.confirm('Удалить факультет? Группы сохранятся.')) return;
          try { await api.deleteFaculty(f.id); if (faculty.id === f.id) closeFacultyForm(); setMessage('Факультет удалён.'); await load(); }
          catch (e) { setMessage(e.message); }
        }}>Удалить факультет</button>
      </article><InvitationsPage embedded groupIds={f.groupIds} onOpenStudent={onOpenStudent} onGroupsChanged={load}/></details>)}
      {!faculties.length && <p className="access-muted">Факультетов пока нет.</p>}
      {!facultyFormOpen && <div className="access-actions"><button type="button" className="primary-button" onClick={() => setFacultyFormOpen(true)}>Создать факультет</button></div>}
      {facultyFormOpen && <form ref={facultyFormRef} className="auth-form access-faculty-form" onSubmit={async e => {
        e.preventDefault();
        if (savingFaculty) return;
        setSavingFaculty(true);
        try {
          let deanId = faculty.deanId || null;
          if (deanId === 'new') {
            const dean = await api.createHead({ ...newDean, role: 'faculty_head' });
            deanId = dean.id;
            setFaculty(current => ({ ...current, deanId }));
            setNewDean({ login: '', password: '' });
            setHeads(current => [...current, dean]);
          }
          const groupIds = faculty.groupIds.filter(id => !faculties.some(f => f.id !== faculty.id && f.groupIds.includes(id)));
          await api.saveFaculty(faculty.id, { name: faculty.name, deanId, groupIds });
          closeFacultyForm(); setMessage('Факультет сохранён.'); await load(); }
        catch (error) { setMessage(error.message); }
        finally { setSavingFaculty(false); }
      }}>
        <h3>{faculty.id ? 'Редактировать факультет' : 'Создать факультет'}</h3>
        <label>Название факультета<input required maxLength={120} value={faculty.name} onChange={e => setFaculty({ ...faculty, name: e.target.value })}/></label>
        <label>Декан<select value={faculty.deanId} onChange={e => setFaculty({ ...faculty, deanId: e.target.value })}><option value="">Не назначен</option><option value="new">Создать декана</option>{heads.filter(h => h.role === 'faculty_head' && (!faculties.some(f => f.deanId === h.id && f.id !== faculty.id))).map(h => <option key={h.id} value={h.id}>{h.displayName}</option>)}</select></label>
        {faculty.deanId === 'new' && <fieldset className="access-dean-fields"><legend>Данные декана</legend>
          <label>Логин<input required minLength={3} maxLength={80} autoComplete="off" value={newDean.login} onChange={e => setNewDean({ ...newDean, login: e.target.value })}/></label>
          <label>Пароль<input required type="password" minLength={8} maxLength={128} autoComplete="new-password" value={newDean.password} onChange={e => setNewDean({ ...newDean, password: e.target.value })}/></label>
        </fieldset>}
        <fieldset className="access-group-picker"><legend>Группы факультета</legend><div className="access-group-options">
        {groups.map(g => {
          const owner = faculties.find(f => f.groupIds.includes(g.id) && f.id !== faculty.id);
          return <label key={g.id} className={owner ? 'access-group-unavailable' : ''}>
            <input type="checkbox" disabled={!!owner} checked={!owner && faculty.groupIds.includes(g.id)} onChange={e => {
              if (owner) return;
              setFaculty({ ...faculty, groupIds: e.target.checked ? [...faculty.groupIds, g.id] : faculty.groupIds.filter(id => id !== g.id) });
            }}/><span>{g.groupName}{owner && <small>Закреплена за факультетом «{owner.name}»</small>}</span>
          </label>;
        })}
        {groups.length === 0 && <span className="access-muted">Нет учебных групп</span>}
        </div></fieldset><div className="access-actions"><button className="primary-button" disabled={savingFaculty}>{savingFaculty ? 'Сохранение…' : faculty.id ? 'Сохранить изменения' : 'Создать факультет'}</button>
        <button type="button" className="secondary-button" onClick={closeFacultyForm}>Отмена</button>
        </div></form>}
    </section>
    <section className="access-panel"><h2>Учебные группы без факультета</h2>
      <InvitationsPage embedded allowCreate groupIds={groups.filter(g => !faculties.some(f => f.groupIds.includes(g.id))).map(g => g.id)} onOpenStudent={onOpenStudent} onGroupsChanged={load}/>
    </section>
    <section className="access-panel"><h2>Новый руководитель</h2><form className="auth-form access-create-form" onSubmit={create}>
      <label>Логин<input required minLength={3} value={form.login} onChange={e => setForm({...form, login:e.target.value})}/></label>
      <label>Пароль<input required type="password" minLength={8} autoComplete="new-password" value={form.password} onChange={e => setForm({...form, password:e.target.value})}/></label>
      <label className="access-role-field">Роль<select value={form.role} onChange={e => setForm({...form, role:e.target.value})}><option value="faculty_head">Декан</option><option value="group_head">Староста</option></select></label>
      <button className="primary-button">Создать руководителя</button>
    </form></section>
    {message && <p className="access-message" role="status">{message}</p>}<h2 className="access-list-title">Список руководителей</h2>
    {heads.map(h => <section className="access-panel access-head-card" key={h.id}><h3>{h.displayName}</h3>
      <p>{h.role === 'faculty_head' ? 'Декан' : 'Староста'} · {h.login}</p>
      {h.role === 'faculty_head' ? <p>Факультет · {faculties.find(f => f.deanId === h.id)?.name || 'Не назначен'}</p> : <>
      <fieldset className="access-group-picker"><legend>Учебная группа</legend><div className="access-group-options">{groups.map(g => {
        const owner = savedHeads.find(other => other.role === 'group_head' && other.id !== h.id && other.groupIds.includes(g.id));
        return <label key={g.id} className={owner ? 'access-group-unavailable' : ''}>
          <input type="checkbox" disabled={!!owner} checked={!owner && h.groupIds.includes(g.id)} onChange={() => { if (!owner) toggle(h.id,g.id); }}/>
          <span>{g.groupName}{owner && <small>Староста · {owner.displayName}</small>}</span>
        </label>;
      })}</div></fieldset>
      <div className="access-actions"><button className="secondary-button" onClick={() => save(h)}>Сохранить группу</button></div></>}
      <button type="button" className="teacher-student-delete" disabled={deletingId !== null} onClick={() => deleteHead(h)}>
        {deletingId === h.id ? 'Удаление…' : 'Удалить руководителя'}
      </button>
    </section>)}
  </main>;
}
