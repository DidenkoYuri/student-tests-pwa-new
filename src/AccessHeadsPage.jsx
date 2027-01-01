import React, { useEffect, useRef, useState } from 'react';
import { api } from './api';
import InvitationsPage from './InvitationsPage';

export default function AccessHeadsPage({ onOpenStudent }) {
  const [heads, setHeads] = useState([]), [groups, setGroups] = useState([]);
  const [message, setMessage] = useState('');
  const [faculties, setFaculties] = useState([]);
  const [faculty, setFaculty] = useState({ name: '', deanId: 'new', groupIds: [] });
  const [newDean, setNewDean] = useState({ login: '', password: '' });
  const [savingFaculty, setSavingFaculty] = useState(false);
  const [facultyFormOpen, setFacultyFormOpen] = useState(false);
  const facultyFormRef = useRef(null);
  function closeFacultyForm() {
    setFacultyFormOpen(false); setFaculty({ name: '', deanId: 'new', groupIds: [] });
    setNewDean({ login: '', password: '' });
  }
  function editFaculty(f) {
    setFaculty({ ...f, deanId: f.deanId || '' }); setNewDean({ login: '', password: '' });
    setFacultyFormOpen(true);
    requestAnimationFrame(() => facultyFormRef.current?.scrollIntoView({ behavior: 'smooth', block: 'center' }));
  }
  async function load() {
    try { const [h,g,f] = await Promise.all([api.heads(), api.invitations(), api.faculties()]); setHeads(h); setGroups(g); setFaculties(f); }
    catch(e) { setMessage(e.message); }
  }
  useEffect(() => { load(); }, []);
  async function deleteDean(f) {
    const dean = heads.find(h => h.id === f.deanId);
    if (!dean || !window.confirm(`Удалить аккаунт декана «${dean.displayName}»? Факультет и группы сохранятся.`)) return;
    try { await api.deleteHead(dean.id); setMessage('Аккаунт декана удалён.'); await load(); }
    catch (e) { setMessage(e.message); }
  }
  return <main className="teacher-page access-heads-page"><header className="access-heading"><h1>Подразделения</h1>
    <p>Декан управляет факультетом, староста — одной учебной группой.</p></header>
    <section className="access-panel"><h2>Факультеты</h2>
      {faculties.map(f => <details className="faculty-tree-item" key={f.id}><summary><strong>{f.name}</strong><span>Декан · {heads.find(h => h.id === f.deanId)?.displayName || 'Не назначен'} · групп: {f.groupIds.length}</span></summary><article className="access-faculty-row">
        <button className="secondary-button" onClick={() => editFaculty(f)}>Редактировать</button>
        {f.deanId && <button className="teacher-student-delete" onClick={() => deleteDean(f)}>Удалить аккаунт декана</button>}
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
        <label>Декан<select required value={faculty.deanId} onChange={e => setFaculty({ ...faculty, deanId: e.target.value })}>{!faculty.deanId && <option value="">Не назначен</option>}<option value="new">Создать декана</option>{heads.filter(h => h.role === 'faculty_head' && (!faculties.some(f => f.deanId === h.id && f.id !== faculty.id))).map(h => <option key={h.id} value={h.id}>{h.displayName}</option>)}</select></label>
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
    {message && <p className="access-message" role="status">{message}</p>}
  </main>;
}
