import React, { useEffect, useState } from 'react';
import { ArrowLeft, Plus, Trash2 } from 'lucide-react';
import { api } from './api';

export default function AdminMemoryPage({ onBack }) {
  const [pool, setPool] = useState(null);
  const [enabled, setEnabled] = useState(null);
  const [image, setImage] = useState(null);
  const [plate, setPlate] = useState('');
  const [busy, setBusy] = useState(false);
  const [message, setMessage] = useState('');

  async function load() {
    try { const [data, settings] = await Promise.all([api.adminMemory(), api.memorySettings()]); setPool(data); setEnabled(settings.enabled); }
    catch (error) { setMessage(error.message); }
  }
  useEffect(() => { load(); }, []);
  async function run(action, success) {
    setBusy(true); setMessage('');
    try { await action(); await load(); setMessage(success); }
    catch (error) { setMessage(error.message); }
    finally { setBusy(false); }
  }
  function remove(kind, item) {
    if (window.confirm(kind === 'faces' ? 'Удалить эту фотографию из набора?' : `Удалить номер ${item.value}?`))
      run(() => api.deleteMemoryItem(kind, item.id), 'Элемент удалён.');
  }
  return <main className="admin-page admin-memory-page">
    <span className="eyebrow muted">КАБИНЕТ ПРЕПОДАВАТЕЛЯ</span>
    <h1>Управление памятью</h1>
    <section className="admin-memory-section">
      <h2>Тест «Память»</h2>
      <p>Настройка действует для всех студентов при следующем запуске теста.</p>
      <label className="memory-enable-control"><span>Включить тест «Память»</span><input type="checkbox" checked={enabled === true} disabled={busy || enabled === null}
        onChange={event => { const next = event.target.checked; run(() => api.saveMemorySettings(next), next ? 'Тест «Память» включён.' : 'Тест «Память» отключён.'); }}/></label>
    </section>
    <p className="admin-intro">Добавляйте фотографии и номера по одному. Для задания нужны минимум 20 лиц и 20 номеров.</p>
    <button className="secondary-button memory-back" onClick={onBack}><ArrowLeft size={16}/> В кабинет</button>
    {message && <p className="admin-status" role="status">{message}</p>}
    <section className="admin-memory-section"><h2>Лица · {pool?.faces.length ?? '—'}</h2>
      <form className="admin-memory-form" onSubmit={event => { event.preventDefault(); const form = event.currentTarget; if (image) run(async () => { await api.addMemoryFace(image); setImage(null); form.reset(); }, 'Фотография добавлена.'); }}>
        <input type="file" aria-label="Выбрать фотографию" accept=".jpg,.jpeg,.png,.webp,.gif" required onChange={event => setImage(event.target.files?.[0] || null)}/>
        <button className="profile-settings-button" disabled={busy || !image}><Plus size={16}/> Добавить фото</button>
      </form>
      <div className="admin-memory-faces">{pool?.faces.map(face => <article key={face.id}><img src={face.imageUrl} alt="Фото для теста"/><button type="button" disabled={busy} onClick={() => remove('faces', face)} aria-label="Удалить фотографию"><Trash2 size={16}/></button></article>)}</div>
    </section>
    <section className="admin-memory-section"><h2>Номера · {pool?.plates.length ?? '—'}</h2>
      <form className="admin-memory-form" onSubmit={event => { event.preventDefault(); run(async () => { await api.addMemoryPlate(plate); setPlate(''); }, 'Номер добавлен.'); }}>
        <input aria-label="Автомобильный номер" value={plate} required maxLength={10} placeholder="А123ВС 77" onChange={event => setPlate(event.target.value.toUpperCase())}/>
        <button className="profile-settings-button" disabled={busy || !plate.trim()}><Plus size={16}/> Добавить номер</button>
      </form>
      <div className="admin-memory-plates">{pool?.plates.map(item => <article key={item.id}><strong>{item.value}</strong><button type="button" disabled={busy} onClick={() => remove('plates', item)} aria-label={`Удалить ${item.value}`}><Trash2 size={16}/></button></article>)}</div>
    </section>
  </main>;
}
