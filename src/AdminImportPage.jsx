import React from 'react';
import { ArrowRight, Upload } from 'lucide-react';

export default function AdminImportPage({ file, status, busy, onFileChange, onSubmit }) {
  return <main className="admin-page">
    <span className="eyebrow muted">КАБИНЕТ ПРЕПОДАВАТЕЛЯ</span>
    <h1>Загрузка тестов</h1>
    <p className="admin-intro">Заполните Excel-шаблон. JSON создавать и редактировать не нужно.</p>
    <a className="template-download" href="/excel-template.xlsx" download>Скачать Excel-шаблон <ArrowRight size={16}/></a>
    <form className="admin-form" onSubmit={onSubmit}>
      <label className="admin-upload"><Upload size={22}/><strong>{file?.name || 'Выберите Excel или ZIP-архив'}</strong><span>Excel .xlsx — до 10 МБ. Для изображений: ZIP с tests.xlsx и папкой images/ — до 20 МБ.</span><input type="file" accept=".xlsx,application/vnd.openxmlformats-officedocument.spreadsheetml.sheet,.zip,application/zip" onChange={event => onFileChange(event.target.files?.[0] || null)}/></label>
      <div className="admin-warning"><strong>Замена содержимого</strong><span>Импорт заменит все вопросы этой темы. История попыток студентов останется.</span></div>
      {status && <p className="admin-status" role="status">{status}</p>}
      <button className="primary-button" disabled={busy || !file}>{busy ? 'Проверка и загрузка…' : 'Проверить и загрузить'} <ArrowRight size={18}/></button>
    </form>
    <section className="admin-format">
      <h2>Как заполнить книгу</h2>
      <p><b>Вопросы:</b> одна строка — один вопрос. Заполните тему, тип, текст, варианты A–E и буквы правильных вариантов через точку с запятой, например <code>A; C</code>. Для текстовых вопросов укажите допустимые ответы через <code>;</code>. Для иллюстрации напишите имя файла в колонке «Изображение».</p>
      <p>Типы: <code>один</code>, <code>несколько</code>, <code>текст</code>, <code>изображение</code>. Для каждой темы используйте отдельную книгу.</p>
      <p><b>Память:</b> необязательный лист. Укажите минимум 20 строк типа <code>лицо</code> с файлом изображения и 20 строк типа <code>номер</code> со значением номера.</p>
      <p>Для вопросов и лиц положите файлы PNG, JPG, WEBP или GIF в <code>images/</code>, рядом с <code>tests.xlsx</code> в ZIP. Если изображения не нужны, упакуйте только Excel-книгу.</p>
    </section>
  </main>;
}
