import React, { useEffect, useState } from 'react';
import { Plus, RotateCcw, Save, Trash2 } from 'lucide-react';
import { api } from './api';
import { questionTypes, splitLines } from './questionTypes';

const answerLabels = ['A', 'B', 'C', 'D', 'E'];

function toQuestionDraft(question) {
  return {
    type: question.type,
    text: question.text,
    hint: question.hint || '',
    optionsText: (question.options || []).join('\n'),
    correctText: (question.correctAnswers || []).map(index => answerLabels[index]).filter(Boolean).join('; '),
    acceptedText: (question.acceptedTextAnswers || []).join('\n'),
    explanation: question.explanation || '',
    imageUrl: question.imageUrl || '',
  };
}

function toQuestionPayload(question) {
  let options = splitLines(question.optionsText);
  const correctAnswers = question.correctText.split(/[;,|\s]+/).map(value => value.trim().toUpperCase())
    .filter(Boolean).map(value => answerLabels.indexOf(value));
  let acceptedTextAnswers = question.acceptedText.split(/[;|\r\n]+/).map(value => value.trim()).filter(Boolean);
  let answers = correctAnswers;
  if (['matching', 'order'].includes(question.type)) answers = options.map((_, i) => i);
  if (question.type === 'boolean') { options = ['Да', 'Нет']; answers = [question.correctText === 'B' ? 1 : 0]; }
  if (question.type === 'essay') { options = []; answers = []; acceptedTextAnswers = []; }
  if (['gaps', 'number'].includes(question.type)) { options = []; answers = []; }
  return {
    type: question.type,
    text: question.text,
    hint: question.hint,
    options: question.type === 'text' ? [] : options,
    correctAnswers: question.type === 'text' ? [] : answers,
    acceptedTextAnswers: ['text', 'gaps', 'number'].includes(question.type) ? acceptedTextAnswers : [],
    explanation: question.explanation,
    imageUrl: question.imageUrl.trim() || null,
  };
}

function newQuestion() {
  return toQuestionDraft({ type: 'single', text: '', hint: '', options: ['', ''], correctAnswers: [0], acceptedTextAnswers: [], explanation: '', imageUrl: null });
}

export default function AdminTestsPage() {
  const [topics, setTopics] = useState(null);
  const [draft, setDraft] = useState(null);
  const [busy, setBusy] = useState(false);
  const [status, setStatus] = useState('');
  const [loadError, setLoadError] = useState('');
  const [imageBusy, setImageBusy] = useState(false);
  const [limits, setLimits] = useState([]);
  const [limitStatus, setLimitStatus] = useState('');
  const [limitBusy, setLimitBusy] = useState(false);
  const [groups, setGroups] = useState([]);
  const [groupId, setGroupId] = useState('');
  const [questionCount, setQuestionCount] = useState('10');
  const [allQuestions, setAllQuestions] = useState(false);
  const [savedId, setSavedId] = useState('');

  useEffect(() => {
    let cancelled = false;
    setLimits([]);
    setLimitStatus('');
    setSavedId(''); setGroupId(''); setAllQuestions(false); setQuestionCount('10');
    if (draft?.id) api.invitations().then(values => { if (!cancelled) setGroups(values); }).catch(error => { if (!cancelled) setLimitStatus(error.message); });
    if (draft?.id) api.teacherAssignments().then(items => {
      if (!cancelled) setLimits(items.filter(item => item.topicId === draft.id));
    }).catch(error => { if (!cancelled) setLimitStatus(error.message); });
    return () => { cancelled = true; };
  }, [draft?.id]);

  async function saveLimit(id, value) {
    setLimitBusy(true); setLimitStatus(''); setSavedId('');
    try {
      await api.updateAssignmentLimit(id, Number(value));
      setSavedId(id); setLimitStatus('Число попыток сохранено.');
    } catch (error) { setLimitStatus(error.message); }
    finally { setLimitBusy(false); }
  }

  async function saveCount(item) {
    setLimitBusy(true); setLimitStatus(''); setSavedId('');
    try {
      await api.updateAssignmentCount(item.id, item.count === null ? null : Number(item.count));
      setSavedId('count-' + item.id); setLimitStatus('Количество вопросов сохранено.');
    } catch (error) { setLimitStatus(error.message); }
    finally { setLimitBusy(false); }
  }

  async function assignGroup() {
    setLimitBusy(true); setLimitStatus(''); setSavedId('');
    try {
      await api.createAssignment({ topicId: draft.id, groupId, mode: allQuestions ? 'full' : 'normative',
        count: allQuestions ? null : Number(questionCount), minutes: 20, maxAttempts: 1,
        includeMemory: false, memoryMinutes: 2, previewMinutes: 2 });
      setLimits((await api.teacherAssignments()).filter(item => item.topicId === draft.id));
      setSavedId('group'); setLimitStatus('Группа назначена.');
    } catch (error) { setLimitStatus(error.message); }
    finally { setLimitBusy(false); }
  }

  async function refreshTopics() {
    setLoadError('');
    try {
      setTopics(await api.adminTopics());
    } catch (error) {
      setTopics(null);
      setLoadError(error.message || 'Не удалось загрузить список тестов.');
    }
  }

  useEffect(() => { refreshTopics(); }, []);

  function edit(topic) {
    setStatus('');
    setDraft({
      id: topic.id,
      title: topic.title,
      description: topic.description || '',
      sortOrder: topic.sortOrder,
      questions: topic.questions.map(toQuestionDraft),
    });
  }

  function create() {
    setStatus('');
    setDraft({ id: null, title: '', description: '', sortOrder: (topics || []).length + 1, questions: [newQuestion()] });
  }

  function updateQuestion(index, changes) {
    setDraft(current => ({ ...current, questions: current.questions.map((question, i) => i === index ? { ...question, ...changes } : question) }));
  }

  async function uploadImage(index, file) {
    if (!file) return;
    setImageBusy(true); setStatus('');
    try {
      if (file.size > 5_000_000) throw new Error('Изображение должно быть не больше 5 МБ.');
      const result = await api.uploadQuestionImage(file);
      updateQuestion(index, { imageUrl: result.imageUrl });
    } catch (error) { setStatus(error.message || 'Не удалось загрузить изображение.'); }
    finally { setImageBusy(false); }
  }

  async function save(event) {
    event.preventDefault();
    if (!draft) return;
    setBusy(true);
    setStatus('');
    try {
      const payload = {
        title: draft.title,
        description: draft.description,
        sortOrder: Number(draft.sortOrder) || 0,
        questions: draft.questions.map(toQuestionPayload),
      };
      if (draft.id) await api.updateTopic(draft.id, payload);
      else await api.createTopic(payload);
      await refreshTopics();
      setDraft(null);
      setStatus(draft.id ? 'Изменения сохранены.' : 'Новый тест создан.');
    } catch (error) {
      setStatus(error.message || 'Не удалось сохранить тест.');
    } finally {
      setBusy(false);
    }
  }

  async function archive(topic) {
    if (!window.confirm(`Скрыть тест «${topic.title}» у студентов? История попыток останется доступна преподавателю.`)) return;
    setBusy(true);
    setStatus('');
    try {
      await api.archiveTopic(topic.id);
      await refreshTopics();
      setStatus(`Тест «${topic.title}» скрыт. Его можно восстановить из списка.`);
    } catch (error) {
      setStatus(error.message || 'Не удалось удалить тест.');
    } finally {
      setBusy(false);
    }
  }

  async function restore(topic) {
    setBusy(true);
    setStatus('');
    try {
      await api.restoreTopic(topic.id);
      await refreshTopics();
      setStatus(`Тест «${topic.title}» снова доступен студентам.`);
    } catch (error) {
      setStatus(error.message || 'Не удалось восстановить тест.');
    } finally {
      setBusy(false);
    }
  }

  async function deletePermanently(topic) {
    if (!window.confirm(`Удалить тест «${topic.title}» навсегда? Все вопросы и результаты студентов по этому тесту будут безвозвратно удалены.`)) return;
    setBusy(true);
    setStatus('');
    try {
      await api.deleteTopicPermanently(topic.id);
      await refreshTopics();
      setStatus(`Тест «${topic.title}» и связанные попытки удалены навсегда.`);
    } catch (error) {
      setStatus(error.message || 'Не удалось удалить тест.');
    } finally {
      setBusy(false);
    }
  }

  return <main className="admin-page admin-tests-page">
    <span className="eyebrow muted">КАБИНЕТ ПРЕПОДАВАТЕЛЯ</span>
    <h1>Управление тестами</h1>
    <p className="admin-intro">Редактируйте, скрывайте или удаляйте тесты.</p>
    <div className="admin-tests-actions">
      <button className="secondary-button" type="button" onClick={create} disabled={busy}><Plus size={16}/> Создать тест</button>
    </div>
    {status && <p className="admin-status" role="status">{status}</p>}
    {loadError && <div className="empty-history admin-load-error"><strong>Не удалось загрузить список тестов</strong><p>{loadError}. Проверьте, что запущен обновлённый API, затем повторите загрузку.</p><button className="text-button" type="button" onClick={refreshTopics}>Повторить</button></div>}
    {draft ? <form className="admin-test-editor" onSubmit={save}>
      <div className="admin-editor-heading"><div><h2>{draft.id ? 'Редактирование теста' : 'Создание теста'}</h2></div><button className="text-button" type="button" onClick={() => setDraft(null)}>Отмена</button></div>
      <label className="admin-label">Название теста<input value={draft.title} maxLength={120} required onChange={event => setDraft({ ...draft, title: event.target.value })}/></label>
      <label className="admin-label">Описание<textarea rows="2" maxLength={500} value={draft.description} onChange={event => setDraft({ ...draft, description: event.target.value })}/></label>
      <label className="admin-label">Порядок показа<small>Меньшее число поднимает тест выше в списке студента.</small><input type="number" min="0" step="1" value={draft.sortOrder} onChange={event => setDraft({ ...draft, sortOrder: event.target.value })}/></label>
      {draft.id && <section className="admin-editor-questions editor-assignments"><h3>Назначения теста</h3>
        <p>0 — без ограничений. Изменения сохраняются отдельно для каждого назначения.</p>
        {limits.map(item => <div className="editor-assignment-card" key={item.id}>
          <strong className="editor-assignment-name">{item.groupName || 'Получатель'}</strong>
          <div className="editor-assignment-controls">
          <label>{item.groupName || 'Получатель'}<input type="number" min="0" max="100" step="1" value={item.maxAttempts} onChange={event => setLimits(values => values.map(v => v.id === item.id ? { ...v, maxAttempts: event.target.value } : v))}/></label>
          <button type="button" className={`secondary-button ${savedId === item.id ? 'save-confirmed' : ''}`} disabled={limitBusy || item.maxAttempts === '' || !Number.isInteger(Number(item.maxAttempts)) || Number(item.maxAttempts) < 0 || Number(item.maxAttempts) > 100} onClick={() => saveLimit(item.id, item.maxAttempts)}>{limitBusy ? 'Сохранение…' : savedId === item.id ? '✓ Сохранено' : 'Сохранить попытки'}</button>
          {['normative','full'].includes(item.mode) && <>
            <label>Количество вопросов<input type="number" min="1" value={item.count ?? ''} disabled={item.count === null} onChange={event => setLimits(values => values.map(v => v.id === item.id ? { ...v, count: event.target.value } : v))}/></label>
            <label><input type="checkbox" checked={item.count === null} onChange={event => setLimits(values => values.map(v => v.id === item.id ? { ...v, count: event.target.checked ? null : 10 } : v))}/> Все вопросы</label>
            <button type="button" className="secondary-button" disabled={limitBusy || (item.count !== null && (!Number.isInteger(Number(item.count)) || Number(item.count) < 1))} onClick={() => saveCount(item)}>{savedId === 'count-' + item.id ? '✓ Сохранено' : 'Сохранить вопросы'}</button>
          </>}
          </div>
        </div>)}
        <div className="editor-group-panel"><h3>Назначить группе</h3>
        <label>Группа<select value={groupId} onChange={event => { setGroupId(event.target.value); setSavedId(''); }}><option value="">Выберите группу</option>{groups.map(g => <option key={g.id} value={g.id}>{g.groupName}</option>)}</select></label>
        <label>Количество вопросов<input type="number" min="1" value={questionCount} disabled={allQuestions} onChange={event => setQuestionCount(event.target.value)}/></label>
        <label><input type="checkbox" checked={allQuestions} onChange={event => setAllQuestions(event.target.checked)}/> Все вопросы</label>
        <button type="button" className="secondary-button" disabled={limitBusy || savedId === 'group' || !groupId || (!allQuestions && (!Number.isInteger(Number(questionCount)) || Number(questionCount) < 1))} onClick={assignGroup}>{savedId === 'group' ? '✓ Назначено' : 'Назначить группу'}</button>
        <small>20 минут, 1 попытка, без памяти.</small></div>
        {limitStatus && <p role="status">{limitStatus}</p>}
      </section>}
      <div className="admin-editor-questions"><h3>Вопросы ({draft.questions.length})</h3>
        {draft.questions.map((question, index) => <fieldset className="admin-question-editor" key={index} disabled={imageBusy}>
          <div className="admin-question-heading"><strong>Вопрос {index + 1}</strong><button className="icon-button" type="button" aria-label={`Удалить вопрос ${index + 1}`} onClick={() => setDraft({ ...draft, questions: draft.questions.filter((_, i) => i !== index) })}><Trash2 size={17}/></button></div>
          <label className="admin-label">Тип<select value={question.type} onChange={event => updateQuestion(index, { type: event.target.value })}>{Object.entries(questionTypes).map(([key, title]) => <option key={key} value={key}>{title}</option>)}</select></label>
          <label className="admin-label">Текст вопроса<textarea rows="3" required maxLength={2000} value={question.text} onChange={event => updateQuestion(index, { text: event.target.value })}/></label>
          <label className="admin-label">Подсказка<input value={question.hint} onChange={event => updateQuestion(index, { hint: event.target.value })}/></label>
          {question.type === 'essay' ? <p className="admin-intro">Ответ проверит преподаватель после прохождения теста.</p> :
           ['text','gaps','number'].includes(question.type) ? <label className="admin-label">{question.type === 'gaps' ? 'Ответы по порядку' : question.type === 'number' ? 'Число и погрешность' : 'Допустимые ответы'} <small>{question.type === 'gaps' ? 'Каждый пропуск обозначьте ___ в тексте. Ответы вводите по одному на строку.' : question.type === 'number' ? 'Первая строка — число, вторая — допустимая погрешность (например 0).' : 'Разделяйте ответы точкой с запятой или новой строкой'}</small><textarea rows="2" value={question.acceptedText} onChange={event => updateQuestion(index, { acceptedText: event.target.value })}/></label> :
           question.type === 'boolean' ? <label className="admin-label">Правильный ответ<select value={question.correctText === 'B' ? 'B' : 'A'} onChange={event => updateQuestion(index, { correctText: event.target.value })}><option value="A">Да</option><option value="B">Нет</option></select></label> :
           ['matching','order'].includes(question.type) ? <label className="admin-label">{question.type === 'matching' ? 'Пары' : 'Правильная последовательность'}<small>{question.type === 'matching' ? 'Одна пара на строку. Разделитель |, / или \\.' : 'Один элемент на строку в правильном порядке'}</small><textarea rows="5" value={question.optionsText} onChange={event => updateQuestion(index, { optionsText: event.target.value })}/></label> : <>
            <label className="admin-label">Варианты ответа <small>Каждый вариант — с новой строки, не более пяти</small><textarea rows="4" value={question.optionsText} onChange={event => updateQuestion(index, { optionsText: event.target.value })}/></label>
            <label className="admin-label">Правильные варианты <small>Укажите буквы A–E; несколько букв разделите точкой с запятой</small><input value={question.correctText} placeholder="Например: A; C" onChange={event => updateQuestion(index, { correctText: event.target.value })}/></label>
          </>}
          <label className="admin-label">Пояснение<textarea rows="2" value={question.explanation} onChange={event => updateQuestion(index, { explanation: event.target.value })}/></label>
          {question.type === 'image' && <div className="admin-question-image">
            <label className="admin-label">{question.imageUrl ? 'Заменить изображение' : 'Загрузить изображение'}<input type="file" accept=".jpg,.jpeg,.png,.webp,.gif" disabled={imageBusy} onChange={event => { const file = event.target.files?.[0]; event.target.value = ''; uploadImage(index, file); }}/><small>JPG, PNG, WEBP или GIF до 5 МБ.</small></label>
            {question.imageUrl && <><img src={question.imageUrl} alt="Предпросмотр вопроса"/><button className="text-button" type="button" onClick={() => updateQuestion(index, { imageUrl: '' })}><Trash2 size={16}/> Убрать изображение</button></>}
          </div>}
        </fieldset>)}
        <button className="secondary-button admin-add-question" type="button" disabled={imageBusy} onClick={() => setDraft({ ...draft, questions: [...draft.questions, newQuestion()] })}><Plus size={17}/> Добавить вопрос</button>
      </div>
      <div className="admin-warning"><strong>Сохранение теста</strong><span>{draft.id ? 'Список вопросов теста будет заменён. История попыток студентов сохранится.' : 'После сохранения тест станет доступен студентам.'}</span></div>
      <button className="primary-button admin-save-button" type="submit" disabled={busy || imageBusy || draft.questions.length === 0}>{busy ? 'Сохранение…' : 'Сохранить тест'} <Save size={17}/></button>
    </form> : <div className="admin-test-list">{topics === null ? null : topics.length === 0 ? <div className="empty-history"><strong>Тестов пока нет</strong><p>Загрузите Excel-книгу, чтобы создать первый тест.</p></div> : topics.map(topic => <article className={`admin-test-card ${topic.isActive ? '' : 'archived'}`} key={topic.id}>
      <div className="admin-test-card-copy"><strong>{topic.title}</strong><span>Вопросов: {topic.questions.length}</span>{!topic.isActive && <small>Скрыт у студентов</small>}</div>
      <div className="admin-test-card-actions">{topic.isActive ? <><button className="text-button" type="button" onClick={() => edit(topic)}>Редактировать</button><button className="text-button" type="button" disabled={busy} onClick={() => archive(topic)}>Скрыть</button></> : <button className="text-button" type="button" disabled={busy} onClick={() => restore(topic)}><RotateCcw size={15}/> Восстановить</button>}
        <button className="icon-button admin-delete-button" type="button" aria-label={`Удалить навсегда ${topic.title}`} title="Удалить навсегда" disabled={busy} onClick={() => deletePermanently(topic)}><Trash2 size={17}/></button>
      </div>
    </article>)}</div>}
  </main>;
}
