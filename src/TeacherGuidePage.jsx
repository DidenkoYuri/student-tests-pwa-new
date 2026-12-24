import React from 'react';
import { BookOpen, Download, List } from 'lucide-react';
import guide from './content/teacher-guide.md?raw';
import guideUrl from './content/teacher-guide.md?url';

const sections = guide.split(/^## /m).slice(1).map((part, index) => {
  const [title, ...lines] = part.trim().split('\n');
  return { title: title.trim(), id: 'guide-section-' + (index + 1), paragraphs: lines.join('\n').trim().split(/\n\s*\n/) };
});

export default function TeacherGuidePage() {
  return <main className="teacher-guide-page">
    <div className="teacher-guide-header">
      <div><span className="eyebrow muted">КАБИНЕТ ПРЕПОДАВАТЕЛЯ</span><h1>Инструкция по работе с приложением</h1><p>Руководство по разделам кабинета и загрузке вопросов.</p></div>
      <a className="secondary-button guide-download" href={guideUrl} download="teacher-guide.md"><Download size={18}/> Скачать инструкцию</a>
    </div>
    <nav className="guide-toc" aria-label="Оглавление"><h2><List size={20}/> Оглавление</h2>
      {sections.map(section => <a key={section.id} href={'#' + section.id}>{section.title}</a>)}
    </nav>
    <div className="guide-sections">{sections.map(section => <section key={section.id} id={section.id} className="guide-section">
      <h2><BookOpen size={20}/> {section.title}</h2>
      {section.paragraphs.map((paragraph, index) => <p key={index}>{paragraph}</p>)}
    </section>)}</div>
  </main>;
}
