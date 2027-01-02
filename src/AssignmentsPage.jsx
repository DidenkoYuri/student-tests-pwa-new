import React, { useEffect, useState } from 'react';
import { api } from './api';
import { ArrowRight, BarChart3, BookOpen, CalendarDays, ClipboardList, Clock3, RefreshCw, Users } from 'lucide-react';

const modes = { memory: 'Память', normative: 'Нормативный', full: 'Полный', extended: 'Расширенный' };
const memoryModes = { memory: 'Лица и номера', memory_faces: 'Только лица', memory_plates: 'Только номера' };
const assignmentMode = mode => memoryModes[mode] ? 'Память · ' + memoryModes[mode] : 'Тематический тест';
const assignmentBadge = item => memoryModes[item.mode] ? 'Память' : item.includeMemory || item.mode === 'extended' ? 'Память и общий тест' : 'Общий тест';
const limitLabel = count => count === 0 ? 'Без ограничений' : `${count} попыток`;
export function TeacherAssignments({ topics, isMainTeacher, fixedTopicId }) {
  const [students, setStudents] = useState([]);
  const [recipient, setRecipient] = useState('');
  const [testChoice, setTestChoice] = useState('one');
  const [topicIds, setTopicIds] = useState([]);
  const [excludedTopicIds, setExcludedTopicIds] = useState([]);
  const [saving, setSaving] = useState(false);
  const [memoryEnabled, setMemoryEnabled] = useState(false);
  const [deleteIds, setDeleteIds] = useState([]);
  const [deleting, setDeleting] = useState(false);
  const [groups, setGroups] = useState([]), [items, setItems] = useState([]), [selected, setSelected] = useState(null);
  const [monitor, setMonitor] = useState([]), [analytics, setAnalytics] = useState(null), [message, setMessage] = useState('');
  const groupedItems = Object.values(items.reduce((groups, item) => {
    const key = JSON.stringify([item.topicId, item.mode, item.count, item.minutes, item.maxAttempts, item.includeMemory, item.memoryMinutes, item.previewMinutes, item.startsAt, item.endsAt]);
    (groups[key] ||= { key, items: [] }).items.push(item);
    return groups;
  }, {}));
  const [form, setForm] = useState({ kind: 'topic', memoryMode: 'memory', includeMemory: false, topicId: fixedTopicId || '', groupId: '', mode: 'normative', count: 10, minutes: 20, memoryMinutes: 2, previewMinutes: 2, maxAttempts: 1, startsAt: '', endsAt: '' });
  const update = (key, value) => setForm(f => ({ ...f, [key]: value }));
  async function load() {
    try { const [g, a, s] = await Promise.all([api.invitations(), api.teacherAssignments(), api.teacherStudents().catch(() => [])]); setGroups(g); setItems(fixedTopicId ? a.filter(x => x.topicId === fixedTopicId) : a); setStudents(s.filter(x => !x.groupId)); }
    catch (e) { setMessage(e.message); }
  }
  useEffect(() => {
    load();
    const refreshMemory = () => api.memorySettings().then(settings => {
      setMemoryEnabled(settings.enabled);
      if (!settings.enabled) setForm(f => ({ ...f, kind: 'topic', includeMemory: false }));
    }).catch(() => { setMemoryEnabled(false); setForm(f => ({ ...f, kind: 'topic', includeMemory: false })); });
    refreshMemory();
    window.addEventListener('focus', refreshMemory);
    return () => window.removeEventListener('focus', refreshMemory);
  }, []);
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
    if (saving) return;
    if (!memoryEnabled && (form.kind === 'memory' || form.includeMemory)) { setMessage('Тест «Память» выключен.'); return; }
    const ids = form.kind === 'memory' ? ['__memory__'] : testChoice === 'all' ? topics.map(t => t.id) : testChoice === 'except' ? topics.filter(t => !excludedTopicIds.includes(t.id)).map(t => t.id) : testChoice === 'multiple' ? topicIds : [form.topicId];
    const targets = recipient === 'grouped' ? groups.map(g => ({ groupId: g.id })) : recipient === 'all' ? [...groups.map(g => ({ groupId: g.id })), ...(isMainTeacher && students.length ? [{ allUngrouped: true }] : [])] : recipient === 'ungrouped' ? [{ allUngrouped: true }] : recipient === 'student' ? [{ studentId: form.studentId }] : [{ groupId: form.groupId }];
    if (!recipient || (recipient === 'group' && !form.groupId) || (recipient === 'student' && !form.studentId) || !ids.length || ids.some(id => !id) || !targets.length) { setMessage('Выберите получателей и тесты.'); return; }
    setSaving(true);
    let completed = 0;
    try {
      for (const target of targets) for (const topicId of ids) {
      await api.createAssignment({ ...form, groupId: null, studentId: null, allUngrouped: false, ...target, topicId, mode: form.kind === 'memory' ? form.memoryMode : form.mode, count: form.kind === 'memory' || form.mode === 'full' ? null : Number(form.count), minutes: Number(form.minutes),
        memoryMinutes: Number(form.memoryMinutes), previewMinutes: Number(form.previewMinutes), maxAttempts: Number(form.maxAttempts), startsAt: form.startsAt ? new Date(form.startsAt).toISOString() : null,
        endsAt: form.endsAt ? new Date(form.endsAt).toISOString() : null });
      completed++;
      }
      setMessage('Назначения сохранены.'); await load();
    } catch (e) { setMessage(`Сохранено назначений: ${completed}. ${e.message} Проверьте список перед повтором.`); await load(); }
    finally { setSaving(false); }
  }
  async function pause(id) {
    try { await api.pauseAssignment(id); await inspect(selected); setMessage('Попытка приостановлена.'); }
    catch (e) { setMessage(e.message); }
  }
  async function resume(id) {
    try { await api.resumeAssignment(id); await inspect(selected); setMessage('Продолжение разрешено.'); }
    catch (e) { setMessage(e.message); }
  }
  async function removeAssignments(ids) {
    if (!ids.length || deleting || !window.confirm(`Удалить назначения (${ids.length})? История завершённых тестов сохранится.`)) return;
    setDeleting(true);
    const results = await Promise.allSettled(ids.map(id => api.deleteAssignment(id)));
    const removed = ids.filter((id, index) => results[index].status === 'fulfilled');
    if (removed.includes(selected)) { setSelected(null); setMonitor([]); }
    setItems(current => current.filter(a => !removed.includes(a.id)));
    setDeleteIds(current => current.filter(id => !removed.includes(id)));
    setMessage(`Удалено назначений: ${removed.length} из ${ids.length}.` + (removed.length < ids.length ? ' Часть назначений удалить не удалось. Повторите попытку.' : ''));
    setDeleting(false);
  }
  const Container = fixedTopicId ? 'section' : 'main';
  return <Container className={fixedTopicId ? 'assignments-page editor-assignment-section' : 'teacher-page assignments-page'}>
    <span className="eyebrow muted">КАБИНЕТ ПРЕПОДАВАТЕЛЯ</span>
    {fixedTopicId ? <h2>Назначения этого теста</h2> : <h1>Назначения тестов</h1>}
    <p className="assignments-intro">Выберите получателей, тесты и параметры прохождения.</p>
    {fixedTopicId && <section className="test-assignment-summary assigned">
      <strong>{items.length ? `Уже назначено · ${items.length}` : 'Назначений пока нет'}</strong>
      {!!items.length && <span>{[...new Set(items.map(a => a.groupName).filter(Boolean))].join(', ')}</span>}
    </section>}
    <form className="assignment-form" onSubmit={save}>
      <section className="assignment-section">
        <h2><Users size={20}/> 1. Получатели</h2>
        <div className="assignment-fields">
          <label>Кому назначить<select required value={recipient} onChange={e => setRecipient(e.target.value)}><option value="">Выберите получателей</option><option value="all">Для всех доступных получателей</option><option value="grouped">Для всех прикрепленных к группам студентов</option><option value="group">Группа</option>{isMainTeacher && <><option value="ungrouped">Все студенты без группы</option><option value="student">Студент без группы</option></>}</select></label>
          {recipient === 'group' && <label>Группа<select required value={form.groupId} onChange={e => update('groupId', e.target.value)}><option value="">Выберите группу</option>{groups.map(g => <option key={g.id} value={g.id}>{g.groupName}</option>)}</select></label>}
          {recipient === 'student' && <label>Студент<select required value={form.studentId || ''} onChange={e => update('studentId', e.target.value)}><option value="">Выберите студента</option>{students.map(s => <option key={s.id} value={s.id}>{s.displayName} · {s.login}</option>)}</select></label>}
          {recipient === 'ungrouped' && <p>Студентов без группы: {students.length}</p>}
        </div>
      </section>
      {!fixedTopicId && <section className="assignment-section">
        <h2><BookOpen size={20}/> 2. Тесты</h2>
        <div className="assignment-fields">
          <label>Вид теста<select value={form.kind === 'memory' ? 'memory' : form.includeMemory && memoryEnabled ? 'topic-memory' : 'topic'} onChange={e => setForm(f => ({ ...f, kind: e.target.value === 'memory' ? 'memory' : 'topic', includeMemory: e.target.value === 'topic-memory' }))}>{memoryEnabled && <option value="topic-memory">Тематические тесты с памятью</option>}<option value="topic">Тематические тесты без памяти</option>{memoryEnabled && !fixedTopicId && <option value="memory">Тест на память отдельно</option>}</select></label>
          {form.kind === 'memory' && <label>Режим памяти<select value={form.memoryMode} onChange={e => update('memoryMode', e.target.value)}>{Object.entries(memoryModes).map(([v,l]) => <option key={v} value={v}>{l}</option>)}</select></label>}
          {form.kind === 'topic' && <label>Выбор тестов<select value={testChoice} onChange={e => setTestChoice(e.target.value)}><option value="one">Один тест</option><option value="multiple">Несколько тестов</option><option value="all">Все тесты</option><option value="except">Выбрать все, кроме</option></select></label>}
          {form.kind === 'topic' && testChoice === 'one' && <label>Тест<select required value={form.topicId} onChange={e => update('topicId', e.target.value)}><option value="">Выберите тест</option>{topics.map(t => <option key={t.id} value={t.id}>{t.title}</option>)}</select></label>}
          {form.kind === 'topic' && testChoice === 'multiple' && <div className="assignment-topic-choices">{topics.map(t => <label key={t.id}><input type="checkbox" checked={topicIds.includes(t.id)} onChange={e => { const checked = e.target.checked; setTopicIds(ids => checked ? [...ids, t.id] : ids.filter(id => id !== t.id)); }}/> {t.title}</label>)}</div>}
          {form.kind === 'topic' && testChoice === 'except' && <div><p className="assignment-hint">Отметьте тесты, которые нужно исключить.</p><div className="assignment-topic-choices">{topics.map(t => <label key={t.id}><input type="checkbox" checked={excludedTopicIds.includes(t.id)} onChange={e => { const checked = e.target.checked; setExcludedTopicIds(ids => checked ? [...ids, t.id] : ids.filter(id => id !== t.id)); }}/> {t.title}</label>)}</div></div>}
        </div>
      </section>}
      <section className="assignment-section">
        <h2><ClipboardList size={20}/> 3. Параметры прохождения</h2>
        <div className="assignment-fields">
          {form.kind === 'topic' && <><label>Количество вопросов<input type="number" min="1" required={form.mode !== 'full'} disabled={form.mode === 'full'} value={form.count} onChange={e => update('count', e.target.value)}/></label>
          <label className="assignment-all-questions"><input type="checkbox" checked={form.mode === 'full'} onChange={e => update('mode', e.target.checked ? 'full' : 'normative')}/> Все вопросы теста</label></>}
          <label>{form.kind === 'memory' ? 'Время на прохождение теста на память, минут' : 'Время на прохождение основного теста, минут'}<input type="number" min="1" max="1440" required value={form.minutes} onChange={e => update('minutes', e.target.value)}/></label>
          {(form.kind === 'memory' || form.includeMemory) && <label>Время предварительного просмотра, минут<input type="number" min="1" max="1440" required value={form.previewMinutes} onChange={e => update('previewMinutes', e.target.value)}/></label>}
          {form.kind === 'topic' && form.includeMemory && <label>Время проверки памяти после теста, минут<input type="number" min="1" max="1440" required value={form.memoryMinutes} onChange={e => update('memoryMinutes', e.target.value)}/></label>}
          <label>Число попыток (0 — без ограничений)<input type="number" min="0" max="100" required value={form.maxAttempts} onChange={e => update('maxAttempts', e.target.value)}/></label>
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
      <p className="assignment-hint">Получатели — {recipient === 'grouped' ? 'студенты доступных групп' : recipient === 'all' ? 'все доступные' : recipient === 'ungrouped' ? 'студенты без группы' : recipient === 'group' ? groups.find(g => g.id === form.groupId)?.groupName || 'выберите группу' : recipient === 'student' ? students.find(s => s.id === form.studentId)?.displayName || 'выберите студента' : 'не выбраны'} · {form.kind === 'memory' ? 'Память' : testChoice === 'all' ? 'Все тесты' : testChoice === 'except' ? `Выбрано тестов: ${topics.filter(t => !excludedTopicIds.includes(t.id)).length}` : testChoice === 'multiple' ? `Выбрано тестов: ${topicIds.length}` : topics.find(t => t.id === form.topicId)?.title || 'Выберите тест'}</p>
      <button className="primary-button assignment-submit" disabled={saving}>{saving ? 'Сохранение…' : 'Сохранить назначения'}</button>
    </form>
    {message && <p className="assignment-message" role="status">{message}</p>}
    <section className="assignment-list">
      <h2><Users size={21}/> Назначенные тесты</h2>
      {!items.length && <p className="assignment-empty">Назначений пока нет.</p>}
      {!!items.length && <div className="assignment-delete-tools">
        <label><input type="checkbox" checked={items.every(a => deleteIds.includes(a.id))} disabled={deleting} onChange={e => setDeleteIds(e.target.checked ? items.map(a => a.id) : [])}/> Удалить все назначения</label>
        <button className="teacher-student-delete" disabled={!deleteIds.length || deleting} onClick={() => removeAssignments(deleteIds)}>{deleting ? 'Удаляю…' : `Удалить выбранные (${deleteIds.length})`}</button>
      </div>}
      {groupedItems.map(group => { const a = group.items[0]; const ids = group.items.map(x => x.id); return <details className="assignment-group-card" key={group.key}>
        <summary><span><span className={`assignment-memory-badge ${assignmentBadge(a) === 'Общий тест' ? 'assignment-topic-badge' : ''}`}>{assignmentBadge(a)}</span><strong>{a.title}</strong><small>{group.items.length} назначений · {assignmentMode(a.mode)} · {a.minutes} мин. · {limitLabel(a.maxAttempts)}</small></span><span className="assignment-expand">Получатели и прогресс</span></summary>
        <form className="assignment-limit-editor" onSubmit={async e => {
          e.preventDefault(); const value = Number(new FormData(e.currentTarget).get('limit'));
          setSaving(true); let saved = 0;
          try { for (const id of ids) { await api.updateAssignmentLimit(id, value); saved++; } setMessage('Число попыток сохранено.'); await load(); }
          catch (error) { setMessage(`Обновлено: ${saved}. ${error.message}`); await load(); }
          finally { setSaving(false); }
        }}><label>Число попыток (0 — без ограничений)<input name="limit" type="number" min="0" max="100" required defaultValue={a.maxAttempts} key={a.maxAttempts}/></label><button className="secondary-button" disabled={saving}>Сохранить</button></form>
        <label className="assignment-group-select"><input type="checkbox" checked={ids.every(id => deleteIds.includes(id))} disabled={deleting} onChange={e => { const checked = e.target.checked; setDeleteIds(current => checked ? [...new Set([...current, ...ids])] : current.filter(id => !ids.includes(id))); }}/> Выбрать все назначения этого теста</label>
        {group.items.map(item => <article className="assignment-item" key={item.id}><label className="assignment-delete-check"><input type="checkbox" aria-label={`Выбрать для удаления: ${item.title}, ${item.groupName}`} disabled={deleting} checked={deleteIds.includes(item.id)} onChange={e => { const checked = e.target.checked; setDeleteIds(ids => checked ? [...ids, item.id] : ids.filter(id => id !== item.id)); }}/><span><strong>{item.groupName}</strong></span></label><button className="secondary-button" onClick={() => inspect(item.id)}>Показать прогресс</button></article>)}
      </details>; })}
    </section>
    {selected && <section className="assignment-list"><h2><Clock3 size={21}/> Прогресс группы</h2>{monitor.map(s => <article className="assignment-item" key={s.studentId}><div><strong>{s.name}</strong><p>{({active:'Проходит', finished:'Завершено', expired:'Время истекло', paused:'Приостановлено'})[s.status] || 'Не начал'} · {s.answered} / {s.total}</p></div>
      {s.sessionId && selected && !memoryModes[items.find(a => a.id === selected)?.mode] && s.status === 'active' && <button className="secondary-button" onClick={() => pause(s.sessionId)}>Приостановить</button>}
      {s.sessionId && selected && !memoryModes[items.find(a => a.id === selected)?.mode] && ['expired','paused'].includes(s.status) && <button className="secondary-button" onClick={() => resume(s.sessionId)}>Разрешить продолжение</button>}</article>)}</section>}
    <section className="assignment-list"><h2><BarChart3 size={21}/> Аналитика</h2>
      <button className="secondary-button" onClick={() => api.analytics().then(setAnalytics).catch(e => setMessage(e.message))}>Аналитика вопросов</button>
      {analytics?.map((q,i) => <p key={i}>{q.question} · {q.correct}/{q.total} верно</p>)}
    </section>
  </Container>;
}
export function StudentAssignments({ onStart, embedded = false }) {
  const [items,setItems] = useState([]), [message,setMessage] = useState('');
  const [loading,setLoading] = useState(false);
  async function refresh() {
    setLoading(true); setMessage('');
    try { setItems(await api.assignments()); }
    catch (e) { setMessage(e.message || 'Не удалось загрузить назначения.'); }
    finally { setLoading(false); }
  }
  useEffect(() => { refresh(); window.addEventListener('focus', refresh); return () => window.removeEventListener('focus', refresh); }, []);
  const memoryCount = items.filter(a => a.includeMemory || ['memory','memory_faces','memory_plates','extended'].includes(a.mode)).length;
  const nextDeadline = items.map(a => a.endsAt ? new Date(a.endsAt).getTime() : NaN)
    .filter(time => Number.isFinite(time) && time > Date.now()).sort((a, b) => a - b)[0];
  const content = <>{embedded && <section className="student-assignment-summary" aria-label="Сводка назначений">
    <div className="student-summary-title"><span className="eyebrow muted">ЛИЧНЫЙ КАБИНЕТ</span><h1>Назначенные тесты</h1><p>Ваши текущие назначения и сроки доступа</p></div>
    <div className="student-summary-stats" aria-live="polite">
      <div><strong>{loading ? '…' : message ? '—' : items.length}</strong><span>Назначений</span></div>
      <div><strong>{loading ? '…' : message ? '—' : memoryCount}</strong><span>С проверкой памяти</span></div>
      <div className="student-summary-deadline"><strong>{loading ? '…' : message ? '—' : nextDeadline ? new Date(nextDeadline).toLocaleDateString('ru-RU', { day: 'numeric', month: 'short' }) : '—'}</strong><span>Ближайший срок</span></div>
    </div>
  </section>}<div className="student-assignment-toolbar"><div className="section-heading"><div><span className="eyebrow muted">ТВОЯ ПРОГРАММА</span><h2>Список тестов</h2></div></div>
    <button className="secondary-button assignment-refresh" disabled={loading} onClick={refresh}>
      <RefreshCw size={19} aria-hidden="true" className={loading ? 'assignment-refresh-spin' : ''}/>
      {loading ? 'Загрузка…' : 'Обновить назначения'}
    </button></div>
    {(message || (!loading && !items.length)) && <p className="student-assignment-status" role="status">{message || 'Пока нет назначенных тестов.'}</p>}
    <div className="student-assignment-list">{items.map(a => <article className="student-assignment-card" key={a.id}>
      <div className="student-assignment-icon" aria-hidden="true">{memoryModes[a.mode] ? <ClipboardList size={22}/> : <BookOpen size={22}/>}</div>
      <div className="student-assignment-info"><span className="student-assignment-type">{assignmentBadge(a)}</span><h3>{a.title}</h3>
        <div className="student-assignment-meta"><span><Clock3 size={15}/> {a.minutes} мин.</span>{a.endsAt && <span><CalendarDays size={15}/> До {new Date(a.endsAt).toLocaleString('ru-RU')}</span>}{memoryModes[a.mode] && <span>{memoryModes[a.mode]}</span>}</div>
      </div>
      <button className="primary-button assignment-start-button" onClick={() => onStart(a)} aria-label={`Начать: ${a.title}`}>Начать <ArrowRight size={17}/></button>
    </article>)}</div></>;
  return embedded ? content : <main className="teacher-page">{content}</main>;
}

