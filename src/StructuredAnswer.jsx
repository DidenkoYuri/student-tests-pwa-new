import React, { useEffect, useMemo, useRef, useState } from 'react';
import { ArrowDown, ArrowUp, GripVertical } from 'lucide-react';

export default function StructuredAnswer({ question: q, selected, typed, setSelected, setTyped, disabled }) {
  const board = useRef(null);
  const drag = useRef(null);
  const [dragging, setDragging] = useState(null);
  const [target, setTarget] = useState(null);
  const [picked, setPicked] = useState(null);
  function assignDefinition(id, destination) {
    setSelected(old => {
      const next = q.options.map((_, i) => old[i] ?? -1);
      const previous = next.indexOf(id);
      if (previous >= 0 && previous !== destination) next[previous] = next[destination];
      next[destination] = id;
      return next;
    });
    setPicked(null);
  }
  function startDrag(event, id) {
    if (disabled || event.button !== 0) return;
    event.preventDefault();
    event.currentTarget.setPointerCapture(event.pointerId);
    drag.current = { id, pointerId: event.pointerId };
    setDragging(id);
  }
  function findTarget(event) {
    const element = document.elementFromPoint(event.clientX, event.clientY)?.closest('[data-structured-target]');
    return element && board.current?.contains(element) ? Number(element.dataset.structuredTarget) : null;
  }
  function moveDrag(event) {
    if (drag.current?.pointerId !== event.pointerId) return;
    setTarget(findTarget(event));
    const scrollable = board.current && (() => {
      let el = board.current.parentElement;
      while (el && el !== document.body) {
        if (el.scrollHeight > el.clientHeight && /(auto|scroll)/.test(getComputedStyle(el).overflowY)) return el;
        el = el.parentElement;
      }
      return null;
    })();
    const bounds = scrollable?.getBoundingClientRect() ?? { top: 0, bottom: window.innerHeight };
    const delta = event.clientY < bounds.top + 45 ? -14 : event.clientY > bounds.bottom - 45 ? 14 : 0;
    if (delta) (scrollable ? scrollable.scrollBy(0, delta) : window.scrollBy(0, delta));
  }
  function finishDrag(event, cancel = false) {
    if (drag.current?.pointerId !== event.pointerId) return;
    const id = drag.current.id;
    const destination = cancel ? null : findTarget(event);
    if (destination !== null && !disabled) {
      if (q.type === 'matching') {
        assignDefinition(id, destination);
      } else if (q.type === 'order') {
        setSelected(old => {
          const next = [...old];
          const from = next.indexOf(id);
          if (from < 0 || from === destination) return old;
          next.splice(from, 1);
          next.splice(destination, 0, id);
          return next;
        });
      }
    }
    drag.current = null;
    setDragging(null);
    setTarget(null);
  }
  function handle(id, label) {
    return <button type="button" className="structured-drag-handle" disabled={disabled} aria-label={label}
      onPointerDown={event => startDrag(event, id)} onPointerMove={moveDrag}
      onPointerUp={event => finishDrag(event)} onPointerCancel={event => finishDrag(event, true)}
      onLostPointerCapture={event => finishDrag(event, true)}><GripVertical size={18}/></button>;
  }
  const shuffled = useMemo(() => {
    const indices = q.options.map((_, i) => i);
    if (q.definitions || q.type === 'order') return indices;
    for (let i = indices.length - 1; i > 0; i--) {
      const j = Math.floor(Math.random() * (i + 1));
      [indices[i], indices[j]] = [indices[j], indices[i]];
    }
    return indices;
  }, [q]);
  useEffect(() => {
    if (q.type === 'order') setSelected(shuffled);
    if (q.type === 'matching' || q.type === 'gaps') setSelected(q.type === 'matching' ? q.options.map(() => -1) : Array.from({ length: q.gapCount || q.answerText.length }, () => ''));
  }, [q, shuffled]);
  if (q.type === 'essay') return <textarea className="structured-essay" rows={6} disabled={disabled} value={typed} onChange={e => setTyped(e.target.value)} placeholder="Напишите развёрнутый ответ"/>;
  if (q.type === 'number') return <div className="answer-input-wrap"><input inputMode="decimal" disabled={disabled} value={typed} onChange={e => setTyped(e.target.value)} placeholder="Введите число"/></div>;
  if (q.type === 'gaps') {
    const parts = q.q.split('___');
    return <div className="structured-answer">{parts.map((part, i) => <React.Fragment key={i}><span>{part}</span>{i < parts.length - 1 && <input disabled={disabled} aria-label={`Пропуск ${i + 1}`} value={selected[i] || ''} onChange={e => setSelected(old => Array.from({ length: parts.length - 1 }, (_, n) => n === i ? e.target.value : old[n] || ''))}/>}</React.Fragment>)}</div>;
  }
  if (q.type === 'matching') return <div className="matching-board" ref={board}>
    <p className="structured-drag-hint">Перетащите определение к термину, выберите его из списка или нажмите на определение и затем на термин.</p>
    <div className="matching-pairs">{q.options.map((pair, i) => <div key={i} data-structured-target={i}
      className={'matching-target' + (target === i ? ' drag-target' : '')}>
      {picked !== null && <button type="button" className="matching-assign" disabled={disabled} onClick={() => assignDefinition(picked, i)}>Назначить: {pair.split(' | ')[0]}</button>}
      <label><span>{pair.split(' | ')[0]}</span><select disabled={disabled} value={selected[i] ?? -1} onChange={e => setSelected(old => q.options.map((_, n) => n === i ? Number(e.target.value) : old[n] ?? -1))}>
        <option value={-1}>Выберите</option>{shuffled.map(j => <option key={j} value={j}>{q.definitions?.[j] ?? q.options[j].split(' | ')[1]}</option>)}
      </select></label>
    </div>)}</div>
    <div className="matching-definitions" aria-label="Определения для перетаскивания">{shuffled.map(id =>
      <div key={id} className={'matching-definition' + (dragging === id ? ' dragging' : '') + (picked === id ? ' drag-target' : '')}>
        {handle(id, 'Перетащить определение')}<button type="button" className="matching-pick" disabled={disabled} aria-pressed={picked === id} onClick={() => setPicked(picked === id ? null : id)}>{q.definitions?.[id] ?? q.options[id].split(' | ')[1]}</button>
      </div>)}</div>
  </div>;
  if (q.type === 'order') {
    function move(i, delta) {
      const next = [...selected];
      [next[i], next[i + delta]] = [next[i + delta], next[i]];
      setSelected(next);
    }
    return <div className="structured-list" ref={board}><p className="structured-drag-hint">Перетащите элементы или используйте стрелки.</p>{selected.map((id, i) => <div key={id} data-structured-target={i} className={(target === i ? 'drag-target ' : '') + (dragging === id ? 'dragging' : '')}>{handle(id, 'Перетащить элемент')}<span>{i + 1}. {q.options[id]}</span><button type="button" disabled={disabled || i === 0} onClick={() => move(i, -1)} aria-label="Выше"><ArrowUp size={16}/></button><button type="button" disabled={disabled || i === selected.length - 1} onClick={() => move(i, 1)} aria-label="Ниже"><ArrowDown size={16}/></button></div>)}</div>;
  }
  return null;
}
