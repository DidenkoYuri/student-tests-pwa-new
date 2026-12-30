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
        <label className="admin-upload"><Upload size={22}/><strong>{file?.name || 'Выберите Excel или ZIP-архив'}</strong><span>Excel .xlsx — до 10 МБ. Для изображений: ZIP с tests.xlsx и папкой images/ — до 100 МБ.</span><input type="file" accept=".xlsx,application/vnd.openxmlformats-officedocument.spreadsheetml.sheet,.zip,application/zip" onChange={event => onFileChange(event.target.files?.[0] || null)}/></label>
        <div className="admin-warning"><strong>Замена содержимого</strong><span>Импорт заменит все вопросы этой темы. История попыток студентов останется.</span></div>
        {status && <p className="admin-status" role="status">{status}</p>}
        <button className="primary-button" disabled={busy || !file}>{busy ? 'Проверка и загрузка…' : 'Проверить и загрузить тест'} <ArrowRight size={18}/></button>
      </form>
      <section className="admin-format">
        <h2>Инструкция по загрузке вопросов в программу</h2>
        <p>На листе «Вопросы» каждая строка содержит один вопрос. Укажите название теста в первой строке. Для остальных вопросов его можно не повторять. При загрузке книги с тем же названием вопросы теста заменятся.</p>
        <p>В колонке «Тип вопроса» доступны <code className="question-type-name">один</code>, <code className="question-type-name">несколько</code>, <code className="question-type-name">текст</code>, <code className="question-type-name">изображение</code>, <code className="question-type-name">да/нет</code>, <code className="question-type-name">соответствие</code>, <code className="question-type-name">порядок</code>, <code className="question-type-name">пропуски</code>, <code className="question-type-name">число</code> и <code className="question-type-name">развёрнутый ответ</code>.</p>
        <p>Для выбора ответа заполните варианты А–Д и укажите буквы в «Правильных вариантах», например <code>А; В</code>. Старые шаблоны с латинскими A–E тоже поддерживаются.</p>
        <p>Для типа <code className="question-type-name">текст</code> заполните «Название теста», «Тип вопроса», «Вопрос» и «Правильные варианты». В последней колонке напишите сам ответ, например <code>Прямой умысел</code>. Несколько допустимых написаний разделите точкой с запятой. Варианты А–Д оставьте пустыми.</p>
        <p>Для типа <code className="question-type-name">пропуски</code> заполните «Название теста», «Тип вопроса», «Вопрос» и «Правильные варианты». В вопросе обозначьте каждый пропуск тремя подчёркиваниями <code>___</code>. Например, «Вина выражается в форме ___ или ___». В «Правильные варианты» запишите <code>умысла; неосторожности</code> в порядке пропусков. Число ответов должно совпадать с числом пропусков. Варианты А–Д оставьте пустыми. Студент вводит слова в поля внутри предложения. Вопрос засчитывается, если все ответы верны, регистр не учитывается.</p>
        <p>Для типа <code className="question-type-name">число</code> заполните «Название теста», «Тип вопроса», «Вопрос» и «Правильные варианты». В последней колонке укажите число, например <code>42</code>. При необходимости после точки с запятой укажите допустимую погрешность, например <code>42; 0,5</code> — принимаются ответы от 41,5 до 42,5 включительно. Пример для дробного числа — <code>42,0; 0,01</code>. Без погрешности требуется точное совпадение. Варианты А–Д оставьте пустыми.</p>
        <p>Для типа <code className="question-type-name">да/нет</code> заполните «Название теста», «Тип вопроса», «Вопрос» (утверждение) и «Правильные варианты». Укажите <code>А</code> для «Да» или <code>Б</code> для «Нет». Варианты А–Д оставьте пустыми, ответы «Да» и «Нет» создаются автоматически.</p>
        <p>Для типа <code className="question-type-name">соответствие</code> заполните «Название теста», «Тип вопроса» и «Вопрос». В вариантах А–Д запишите минимум две пары в формате <code>Термин | Определение</code>. Можно использовать <code>|</code>, <code>/</code> или <code>{'\\'}</code>, с пробелами или без. Например <code>Неосторожность / Легкомыслие или небрежность</code>. «Правильные варианты» оставьте пустыми. Программа перемешает определения для студента.</p>
        <p>Для типа <code className="question-type-name">порядок</code> заполните «Название теста», «Тип вопроса» и «Вопрос». Варианты А–Д запишите сразу в правильной последовательности. Например, А — Возбуждение уголовного дела, Б — Предварительное расследование, В — Судебное разбирательство. Варианты Г и Д необязательны. «Правильные варианты» оставьте пустыми. Программа перемешает элементы для студента.</p>
        <p>Для типа <code className="question-type-name">развёрнутый ответ</code> заполните «Название теста», «Тип вопроса» и «Вопрос», например «Объясните различие между прямым и косвенным умыслом». Варианты А–Д, «Правильные варианты» и «Изображение» оставьте пустыми. Студент пишет ответ своими словами. Откройте «Результаты» → нужную попытку → «Разбор по вопросам». Под ответом студента нажмите «Зачесть» или «Не зачесть», затем «Обновить» для просмотра пересчитанного результата. Подсказку и пояснение можно добавить при редактировании вопроса.</p>
        <p>Для типа <code className="question-type-name">изображение</code> заполните «Название теста», «Тип вопроса», «Вопрос», минимум два варианта А–Д, «Правильные варианты» (одна буква, например <code>А</code>) и «Изображение» (например <code>scheme.png</code>).</p>
        <p>Положите файл в папку <code>images/</code> рядом с <code>tests.xlsx</code> и упакуйте их в ZIP. Имя файла должно точно совпадать с указанным в Excel. Порядок показа, подсказки и пояснения можно задать при редактировании теста в кабинете.</p>
      </section>
    </> : <>
      <a className="template-download" href="/excel-template.xlsx" download>Скачать Excel-шаблон <ArrowRight size={16}/></a>
      <form className="admin-form" onSubmit={onMemorySubmit}>
        <label className="admin-upload"><Upload size={22}/><strong>{memoryFile?.name || 'Выберите ZIP с таблицей и изображениями'}</strong><span>В архиве должны быть Excel-книга и папка images/. Максимальный размер — 100 МБ.</span><input type="file" accept=".zip,application/zip" onChange={event => onMemoryFileChange(event.target.files?.[0] || null)}/></label>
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
