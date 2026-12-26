import React, { useEffect, useState } from 'react';
import { api } from './api';
import { BarChart3, BookOpen, CalendarDays, ClipboardList, Clock3, Users } from 'lucide-react';

const modes = { memory: 'Память', normative: 'Нормативный', full: 'Полный', extended: 'Расширенный' };
const memoryModes = { memory: 'Лица и номера', memory_faces: 'Только лица', memory_plates: 'Только номера' };
const assignmentMode = mode => memoryModes[mode] ? 'Память · ' + memoryModes[mode] : modes[mode];
export function TeacherAssignments({ topics }) {
  const [students, setStudents] = useState([]);
  const [recipient, setRecipient] = useState('group');
  const [groups, setGroups] = useState([]), [items, setItems] = useState([]), [selected, setSelected] = useState(null);
  const [monitor, setMonitor] = useState([]), [analytics, setAnalytics] = useState(null), [message, setMessage] = useState('');
  const [form, setForm] = useState({ kind: 'topic', memoryMode: 'memory', includeMemory: true, topicId: '', groupId: '', mode: 'normative', count: 10, minutes: 20, maxAttempts: 1, startsAt: '', endsAt: '' });
  const update = (key, value) => setForm(f => ({ ...f, [key]: value }));
  async function load() {
    try { const [g, a, s] = await Promise.all([api.invitations(), api.teacherAssignments(), api.teacherStudents().catch(() => [])]); setGroups(g); setItems(a); setStudents(s.filter(x => !x.groupId)); }
    catch (e) { setMessage(e.message); }
  }
  useEffect(() => { load(); }, []);
  async function inspect(id) {
    setSelected(id);
    try { setMonitor(await api.monitor(id)); } catch (e) { setMessage(e.message); }
  }
  useEffect(() => {
    if (!selected) return;
    const timer = setInterval(() => api.monitor(selected).then(setMonitor).catch(e => setMessage(e.message)), 5000);
    return () => clearInterval(timer);
  }, [selected]);
  async function save(e) {
    e.preventDefault();
    try {
      const result = await api.createAssignment({ ...form, groupId: recipient === 'group' ? form.groupId : null, studentId: recipient === 'student' ? form.studentId : null, allUngrouped: recipient === 'ungrouped', topicId: form.kind === 'memory' ? '__memory__' : form.topicId, mode: form.kind === 'memory' ? form.memoryMode : form.mode, count: form.kind === 'memory' || form.mode === 'full' ? null : Number(form.count), minutes: Number(form.minutes),
        maxAttempts: Number(form.maxAttempts), startsAt: form.startsAt ? new Date(form.startsAt).toISOString() : null,
        endsAt: form.endsAt ? new Date(form.endsAt).toISOString() : null });
      setMessage(result.assigned != null ? `Тест назначен студентам без группы: ${result.assigned}.` : 'Тест назначен.'); await load();
    } catch (e) { setMessage(e.message); }
  }
  async function pause(id) {
    try { await api.pauseAssignment(id); await inspect(selected); setMessage('Попытка приостановлена.'); }
    catch (e) { setMessage(e.message); }
  }
  async function resume(id) {
    try { await api.resumeAssignment(id); await inspect(selected); setMessage('Продолжение разрешено.'); }
    catch (e) { setMessage(e.message); }
  }
  async function removeAssignment(item) {
    if (!window.confirm(`Удалить назначение «${item.title}» для «${item.groupName}»? История завершённых тестов сохранится.`)) return;
    try {
      await api.deleteAssignment(item.id);
      if (selected === item.id) { setSelected(null); setMonitor([]); }
      setItems(current => current.filter(a => a.id !== item.id));
      setMessage('Назначение удалено.');
    } catch (e) { setMessage(e.message); }
  }
  return <main className="teacher-page assignments-page">
    <span className="eyebrow muted">КАБИНЕТ ПРЕПОДАВАТЕЛЯ</span>
    <h1>Назначения тестов</h1>
    <p className="assignments-intro">Назначайте тесты учебным группам и следите за прохождением.</p>
    <form className="assignment-form" onSubmit={save}>
      <section className="assignment-section">
        <h2><BookOpen size={20}/> Тест и группа</h2>
        <div className="assignment-fields">
          <label>Вид теста<select value={form.kind} onChange={e => update('kind', e.target.value)}><option value="topic">Общий тест</option><option value="memory">Память</option></select></label>
          {form.kind === 'memory' && <label>Режим памяти<select value={form.memoryMode} onChange={e => update('memoryMode', e.target.value)}>{Object.entries(memoryModes).map(([v,l]) => <option key={v} value={v}>{l}</option>)}</select></label>}
          {form.kind === 'topic' && <label>Тест<select required value={form.topicId} onChange={e => update('topicId', e.target.value)}><option value="">Выберите тест</option>{topics.map(t => <option key={t.id} value={t.id}>{t.title}</option>)}</select></label>}
          <label>Получатель<select value={recipient} onChange={e => setRecipient(e.target.value)}><option value="group">Группа</option><option value="student">Студент без группы</option><option value="ungrouped">Все студенты без группы</option></select></label>
          {recipient === 'group' && <label>Группа<select required value={form.groupId} onChange={e => update('groupId', e.target.value)}><option value="">Выберите группу</option>{groups.map(g => <option key={g.id} value={g.id}>{g.groupName}</option>)}</select></label>}
          {recipient === 'student' && <label>Студент<select required value={form.studentId || ''} onChange={e => update('studentId', e.target.value)}><option value="">Выберите студента</option>{students.map(s => <option key={s.id} value={s.id}>{s.displayName} · {s.login}</option>)}</select></label>}
          {recipient === 'ungrouped' && <p>Получателей без группы сейчас: {students.length}. Назначение получат только они.</p>}
        </div>
      </section>
      <section className="assignment-section">
        <h2><ClipboardList size={20}/> Параметры прохождения</h2>
        <div className="assignment-fields">
          {form.kind === 'topic' && <><label>Профиль<select value={form.mode} onChange={e => setForm(f => ({ ...f, mode: e.target.value, count: e.target.value === 'normative' ? 10 : 20 }))}>{Object.entries(modes).filter(([v]) => v !== 'memory').map(([v,l]) => <option key={v} value={v}>{l}</option>)}</select></label>
          <label>Тест на память<select value={form.includeMemory ? 'yes' : 'no'} onChange={e => update('includeMemory', e.target.value === 'yes')}><option value="yes">С памятью</option><option value="no">Без памяти</option></select></label>
          {form.mode !== 'full' && <label>Количество вопросов<input type="number" min="1" required value={form.count} onChange={e => update('count', e.target.value)}/></label>}</>}
          <label>Время, минут<input type="number" min="1" max="1440" required value={form.minutes} onChange={e => update('minutes', e.target.value)}/></label>
          <label>Число попыток<input type="number" min="1" max="100" required value={form.maxAttempts} onChange={e => update('maxAttempts', e.target.value)}/></label>
        </div>
      </section>
      <section className="assignment-section">
        <h2><CalendarDays size={20}/> Период доступа</h2>
        <p className="assignment-hint">Даты необязательны. Время указано по вашему часовому поясу.</p>
        <div className="assignment-fields">
          <label>Доступ с<input type="datetime-local" value={form.startsAt} onChange={e => update('startsAt', e.target.value)}/></label>
          <label>Доступ до<input type="datetime-local" min={form.startsAt || undefined} value={form.endsAt} onChange={e => update('endsAt', e.target.value)}/></label>
        </div>
      </section>
      <button className="primary-button assignment-submit">Назначить тест</button>
    </form>
    {message && <p className="assignment-message" role="status">{message}</p>}
    <section className="assignment-list">
      <h2><Users size={21}/> Назначенные тесты</h2>
      {!items.length && <p className="assignment-empty">Назначений пока нет.</p>}
      {items.map(a => <article className="assignment-item" key={a.id}><div><strong>{a.title}</strong><p>{a.groupName} · {assignmentMode(a.mode)} · {a.minutes} мин.</p></div><button className="secondary-button" onClick={() => inspect(a.id)}>Показать прогресс</button><button className="teacher-student-delete" onClick={() => removeAssignment(a)}>Удалить назначение</button></article>)}
    </section>
    {selected && <section className="assignment-list"><h2><Clock3 size={21}/> Прогресс группы</h2>{monitor.map(s => <article className="assignment-item" key={s.studentId}><div><strong>{s.name}</strong><p>{({active:'Проходит', finished:'Завершено', expired:'Время истекло', paused:'Приостановлено'})[s.status] || 'Не начал'} · {s.answered} / {s.total}</p></div>
      {s.sessionId && selected && !memoryModes[items.find(a => a.id === selected)?.mode] && s.status === 'active' && <button className="secondary-button" onClick={() => pause(s.sessionId)}>Приостановить</button>}
      {s.sessionId && selected && !memoryModes[items.find(a => a.id === selected)?.mode] && ['expired','paused'].includes(s.status) && <button className="secondary-button" onClick={() => resume(s.sessionId)}>Разрешить продолжение</button>}</article>)}</section>}
    <section className="assignment-list"><h2><BarChart3 size={21}/> Аналитика</h2>
      <button className="secondary-button" onClick={() => api.analytics().then(setAnalytics).catch(e => setMessage(e.message))}>Аналитика вопросов</button>
      {analytics?.map((q,i) => <p key={i}>{q.question} · {q.correct}/{q.total} верно</p>)}
    </section>
  </main>;
}
export function StudentAssignments({ onStart }) {
  const [items,setItems] = useState([]), [message,setMessage] = useState('');
  const [loading,setLoading] = useState(false);
  async function refresh() {
    setLoading(true); setMessage('');
    try { setItems(await api.assignments()); }
    catch (e) { setMessage(e.message || 'Не удалось загрузить назначения.'); }
    finally { setLoading(false); }
  }
  useEffect(() => { refresh(); window.addEventListener('focus', refresh); return () => window.removeEventListener('focus', refresh); }, []);
  return <main className="teacher-page"><h1>Назначенные тесты</h1>
    <button className="secondary-button" disabled={loading} onClick={refresh}>{loading ? 'Загрузка…' : 'Обновить назначения'}</button>
    <p role="status">{message || (!loading && !items.length ? 'Пока нет назначенных тестов.' : '')}</p>{items.map(a => <article className="recall-board" key={a.id}>
    <strong>{a.title}</strong><p>{assignmentMode(a.mode)} · {a.minutes} мин.</p>{a.endsAt && <p>До {new Date(a.endsAt).toLocaleString('ru-RU')}</p>}
    <button className="primary-button" onClick={() => onStart(a)}>Начать или продолжить</button></article>)}</main>;
}

