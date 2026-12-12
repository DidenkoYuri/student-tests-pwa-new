import React, { useState } from 'react';
import { ArrowRight, Upload } from 'lucide-react';

export default function AdminImportPage({
  file, status, busy, onFileChange, onSubmit,
  memoryFile, memoryStatus, memoryBusy, onMemoryFileChange, onMemorySubmit,
}) {
  const [mode, setMode] = useState('tests');

  return <main className="admin-page">
    <span className="eyebrow muted">КАБИНЕТ ПРЕПОДАВАТЕЛЯ</span>
    <h1>Загрузка данных</h1>
    <p className="admin-intro">Загружайте тесты и набор для задания на память независимо друг от друга.</p>
    <div className="admin-import-tabs" role="tablist" aria-label="Что загрузить">
      <button type="button" role="tab" aria-selected={mode === 'tests'} className={mode === 'tests' ? 'active' : ''} onClick={() => setMode('tests')}>Тест по теме</button>
      <button type="button" role="tab" aria-selected={mode === 'memory'} className={mode === 'memory' ? 'active' : ''} onClick={() => setMode('memory')}>Лица и номера</button>
    </div>

    {mode === 'tests' ? <>
      <a className="template-download" href="/excel-template.xlsx" download>Скачать Excel-шаблон теста <ArrowRight size={16}/></a>
      <form className="admin-form" onSubmit={onSubmit}>
        <label className="admin-upload"><Upload size={22}/><strong>{file?.name || 'Выберите Excel или ZIP-архив'}</strong><span>Excel .xlsx — до 10 МБ. Для изображений: ZIP с tests.xlsx и папкой images/ — до 20 МБ.</span><input type="file" accept=".xlsx,application/vnd.openxmlformats-officedocument.spreadsheetml.sheet,.zip,application/zip" onChange={event => onFileChange(event.target.files?.[0] || null)}/></label>
        <div className="admin-warning"><strong>Замена содержимого</strong><span>Импорт заменит все вопросы этой темы. История попыток студентов останется.</span></div>
        {status && <p className="admin-status" role="status">{status}</p>}
        <button className="primary-button" disabled={busy || !file}>{busy ? 'Проверка и загрузка…' : 'Проверить и загрузить тест'} <ArrowRight size={18}/></button>
      </form>
      <section className="admin-format">
        <h2>Формат теста</h2>
        <p><b>Вопросы:</b> одна строка — один вопрос. Заполните тему, тип, текст, варианты A–E и буквы правильных вариантов через точку с запятой, например <code>A; C</code>. Для текстовых вопросов укажите допустимые ответы через <code>;</code>. Для иллюстрации напишите имя файла в колонке «Изображение».</p>
        <p>Типы: <code>один</code>, <code>несколько</code>, <code>текст</code>, <code>изображение</code>. Для каждой темы используйте отдельную книгу.</p>
        <p>Картинки к вопросам положите в папку <code>images/</code> рядом с <code>tests.xlsx</code> и упакуйте их вместе в ZIP.</p>
      </section>
    </> : <>
      <a className="template-download" href="/excel-template.xlsx" download>Скачать Excel-шаблон <ArrowRight size={16}/></a>
      <form className="admin-form" onSubmit={onMemorySubmit}>
        <label className="admin-upload"><Upload size={22}/><strong>{memoryFile?.name || 'Выберите ZIP с таблицей и изображениями'}</strong><span>В архиве должны быть Excel-книга и папка images/. Максимальный размер — 20 МБ.</span><input type="file" accept=".zip,application/zip" onChange={event => onMemoryFileChange(event.target.files?.[0] || null)}/></label>
        <div className="admin-memory-guide">
          <strong>Что добавить в архив</strong>
          <span>На листе «Память» укажите не менее 20 лиц и 20 номеров. Для лица заполните тип, уникальный ID и имя файла; для номера — тип, уникальный ID и значение номера.</span>
          <span>Фотографии PNG, JPG, WEBP или GIF положите непосредственно в папку <code>images/</code>. В ZIP рядом должны лежать Excel-книга и эта папка. В этом режиме приложение читает только лист «Память», остальные листы игнорируются.</span>
        </div>
        <div className="admin-warning"><strong>Набор памяти будет заменен</strong><span>Тесты по темам и их вопросы не изменятся.</span></div>
        {memoryStatus && <p className="admin-status" role="status">{memoryStatus}</p>}
        <button className="primary-button" disabled={memoryBusy || !memoryFile}>{memoryBusy ? 'Проверка и загрузка…' : 'Загрузить лица и номера'} <ArrowRight size={18}/></button>
      </form>
      <section className="admin-format">
        <h2>Колонки листа «Память»</h2>
        <p><code>Тип</code>, <code>Идентификатор</code>, <code>Файл</code>, <code>Номер</code>. Для фотографий в поле «Файл» укажите, например, <code>face-01.jpg</code>; для номера в поле «Номер» — <code>А123ВС 77</code>.</p>
      </section>
    </>}
  </main>;
}
