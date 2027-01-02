import TeacherGuidePage from './TeacherGuidePage';
import { TeacherAssignments, StudentAssignments } from './AssignmentsPage';
import InvitationsPage from './InvitationsPage';
import GradeScalePage, { gradeFor } from './GradeScalePage';
import AccessHeadsPage from './AccessHeadsPage';
import DepartmentAnalytics from './DepartmentAnalytics';
import StudentGroupEditor from './StudentGroupEditor';
import AnswerVisibilityPage from './AnswerVisibilityPage';
import { memoryScore } from './memoryGrade';
import React, { useEffect, useLayoutEffect, useMemo, useRef, useState } from 'react';
import { createRoot } from 'react-dom/client';
import { ArrowLeft, ArrowRight, BookOpen, Eye, Check, CheckCircle2, ChevronRight, CircleHelp, ClipboardCheck, Clock3, Download, GraduationCap, History, Home, MoreHorizontal, Settings, Target, RotateCcw, Scale, Smartphone, Sparkles, Upload, Users, X } from 'lucide-react';
import { api, mapQuestion } from './api';
import { createMemoryChallenge, FacePortrait, formatCountdown } from './memory';
import AdminImportPage from './AdminImportPage';
import AdminTestsPage from './AdminTestsPage';
import AdminMemoryPage from './AdminMemoryPage';
import StructuredAnswer from './StructuredAnswer';
import { questionTypes, structuredTypes, hasAnswer, evaluateAnswer, describeAnswer, correctDescription } from './questionTypes';
import './styles.css';


const topicAppearance = {
  criminal: { icon: Scale, color: 'mint' },
  civil: { icon: BookOpen, color: 'lavender' },
  admin: { icon: CircleHelp, color: 'peach' },
};

const mobileDownloads = [
  { platform: 'Android', description: 'Установка приложения из APK', url: import.meta.env.VITE_ANDROID_DOWNLOAD_URL?.trim() || '/downloads/ProfPractica-0.1.4-1004-b7324c3.apk' },
  { platform: 'iOS', description: 'Приложение для iPhone', url: import.meta.env.VITE_IOS_DOWNLOAD_URL?.trim() },
];

const MEMORY_DISPLAY_SECONDS = 120;
const TEST_DURATION_SECONDS = 20 * 60;

function accountHome(role) {
  if (role === 'developer') return 'androidRelease';
  if (role === 'teacher') return 'accessHeads';
  return ['teacher','faculty_head','group_head'].includes(role) ? 'teacher' : 'home';
}

function App() {
  const [page, setPage] = useState('home');
  const [teacherMenuOpen, setTeacherMenuOpen] = useState(false);
  const menuTouchStart = React.useRef(null);
  const moreButtonRef = React.useRef(null);
  useEffect(() => {
    if (!teacherMenuOpen) return;
    const onKey = event => {
      if (event.key === 'Escape') { setTeacherMenuOpen(false); moreButtonRef.current?.focus(); }
    };
    window.addEventListener('keydown', onKey);
    return () => window.removeEventListener('keydown', onKey);
  }, [teacherMenuOpen]);
  useEffect(() => { setTeacherMenuOpen(false); }, [page]);

  const [user, setUser] = useState(null);
  const [authChecked, setAuthChecked] = useState(false);
  const [authMode, setAuthMode] = useState('login');
  const [inviteCode, setInviteCode] = useState('');
  const [authLogin, setAuthLogin] = useState('');
  const [authPassword, setAuthPassword] = useState('');
  const [passwordMinLength, setPasswordMinLength] = useState(4);
  const [authMessage, setAuthMessage] = useState('');
  const [authBusy, setAuthBusy] = useState(false);
  const [tab, setTab] = useState('tests');
  const [topic, setTopic] = useState({});
  const [count, setCount] = useState(10);
  const [feedbackMode, setFeedbackMode] = useState('each');
  const [history, setHistory] = useState([]);
  const [teacherAttempts, setTeacherAttempts] = useState([]);
  const [reviewQueue, setReviewQueue] = useState([]);
  const [reviewBusy, setReviewBusy] = useState('');
  const [reviewMessage, setReviewMessage] = useState('');

  const [teacherStudents, setTeacherStudents] = useState([]);
  const [teacherStudentMessage, setTeacherStudentMessage] = useState('');
  const [checkedStudents, setCheckedStudents] = useState([]);
  const [deletingStudents, setDeletingStudents] = useState(false);
  const [selectedTeacherStudent, setSelectedTeacherStudent] = useState(null);
  const [studentAttempts, setStudentAttempts] = useState([]);
  const [studentAttemptsBusy, setStudentAttemptsBusy] = useState(false);
  const [teacherSection, setTeacherSection] = useState('groups');
  const [teacherRefreshing, setTeacherRefreshing] = useState(false);
  const [teacherRefreshMessage, setTeacherRefreshMessage] = useState('');
  const [gradeScale, setGradeScale] = useState(null);
  const [answerVisibility, setAnswerVisibility] = useState(false);
  const [secureReview, setSecureReview] = useState([]);
  async function openSecureReview() {
    try {
      setSecureReview(await api.secureQuizReview(session.secureSessionId));
      setPage('review');
    } catch (error) { setDataMessage('Разбор недоступен: ' + error.message); }
  }
  useEffect(() => {
    let active = true;
    setAnswerVisibility(false);
    if (user?.role === 'student' && ['result', 'review'].includes(page)) {
      api.answerVisibility().then(value => { if (active) setAnswerVisibility(value.allowed); }).catch(() => {});
    }
    return () => { active = false; };
  }, [user?.id, page]);
  useEffect(() => {
    if (user) api.gradeScale().then(setGradeScale).catch(() => setGradeScale(null));
    else setGradeScale(null);
  }, [user]);
  const [topicList, setTopicList] = useState([]);
  const [apiOnline, setApiOnline] = useState(false);
  const [dataMessage, setDataMessage] = useState('');
  const [session, setSession] = useState(null);
  const [selectedAssignment, setSelectedAssignment] = useState(null);
  const [startingAssignment, setStartingAssignment] = useState(false);
  const [selected, setSelected] = useState([]);
  const [typed, setTyped] = useState('');
  const [checked, setChecked] = useState(false);
  const [answers, setAnswers] = useState([]);
  const [memoryChallenge, setMemoryChallenge] = useState(null);
  const [testMode, setTestMode] = useState('combined');
  const [memoryEnabledForStudent, setMemoryEnabledForStudent] = useState(false);
  const [memoryOnly, setMemoryOnly] = useState(false);
  const [memoryMode, setMemoryMode] = useState('memory');

  const [memorySeconds, setMemorySeconds] = useState(MEMORY_DISPLAY_SECONDS);
  const [testSeconds, setTestSeconds] = useState(TEST_DURATION_SECONDS);
  const [recallFaces, setRecallFaces] = useState([]);
  const [recallPlates, setRecallPlates] = useState([]);
  const [recallStep, setRecallStep] = useState('faces');
  const [recallSeconds, setRecallSeconds] = useState(null);
  const recallSubmitting = useRef(false);
  const [importFile, setImportFile] = useState(null);
  const [importStatus, setImportStatus] = useState('');
  const [importBusy, setImportBusy] = useState(false);
  const [memoryImportFile, setMemoryImportFile] = useState(null);
  const [memoryImportStatus, setMemoryImportStatus] = useState('');
  const [memoryImportBusy, setMemoryImportBusy] = useState(false);

  useEffect(() => { if ('serviceWorker' in navigator) navigator.serviceWorker.register('/sw.js').catch(() => {}); }, []);
  useEffect(() => {
    api.me().then(account => { setUser(account); setPage(accountHome(account.role)); }).catch(() => {}).finally(() => setAuthChecked(true));
  }, []);
  useEffect(() => { api.passwordPolicy().then(policy => setPasswordMinLength(policy.studentMinLength)).catch(() => {}); }, []);
  useEffect(() => {
    if (!user) { setTopicList([]); setApiOnline(false); setDataMessage(''); return; }
    let active = true;
    api.topics().then(remote => {
      if (!active) return;
      setTopicList(remote.map(item => ({ ...topicAppearance[item.id], ...item })));
      setApiOnline(true);
      setDataMessage('');
    }).catch(() => {
      if (!active) return;
      setApiOnline(false);
      setTopicList([]);
      setDataMessage('Не удалось загрузить темы с сервера.');
    });
    return () => { active = false; };
  }, [user]);
  useEffect(() => {
    if (!['history', 'profile'].includes(page) || user?.role !== 'student') return;
    api.attempts().then(remote => {
      setHistory(remote.map(item => ({ id: item.id, topic: item.topicId, count: item.totalQuestions, correct: item.correctAnswers, needsReview: parseAnswerDetails(item.answerDetails).some(a => a.needsReview), date: new Date(item.completedAt).toLocaleDateString('ru-RU', { day: 'numeric', month: 'short' }), mode: item.feedbackMode === 'each' ? 'После каждого вопроса' : 'В конце теста', faces: item.memoryFacesCorrect, plates: item.memoryPlatesCorrect })));
    }).catch(() => {});
  }, [page, user]);
  useEffect(() => {
    if (!['teacher','faculty_head','group_head'].includes(user?.role)) { setReviewQueue([]); return; }
    let active = true;
    const load = () => api.teacherReviewQueue().then(items => { if (active) setReviewQueue(items); }).catch(() => {});
    load();
    const timer = window.setInterval(load, 30000);
    window.addEventListener('focus', load);
    return () => { active = false; window.clearInterval(timer); window.removeEventListener('focus', load); };
  }, [user?.id, user?.role]);
  async function reviewQueuedAnswer(id, index, correct) {
    setReviewBusy(id + ':' + index);
    setReviewMessage('');
    try {
      await api.reviewAnswer(id, index, correct);
      setReviewQueue(current => current.map(item => item.id !== id ? item : {
        ...item, answerDetails: JSON.stringify(parseAnswerDetails(item.answerDetails).map((answer, i) =>
          i === index ? { ...answer, isCorrect: correct, needsReview: false } : answer))
      }).filter(item => parseAnswerDetails(item.answerDetails).some(answer => answer.needsReview)));
      setReviewMessage('Ответ проверен.');
      api.teacherAttempts().then(setTeacherAttempts).catch(() => {});
      if (selectedTeacherStudent) api.teacherStudentAttempts(selectedTeacherStudent.id).then(setStudentAttempts).catch(() => {});
    } catch (error) {
      setReviewMessage('Не удалось проверить ответ. ' + error.message);
    } finally { setReviewBusy(''); }
  }
  useEffect(() => {
    if (page !== 'teacher' || !['teacher','faculty_head','group_head'].includes(user?.role)) return;
    api.teacherAttempts().then(setTeacherAttempts).catch(error => setDataMessage(error.message));
    api.teacherStudents().then(setTeacherStudents).catch(error => setDataMessage(error.message));
  }, [page, user]);
  useEffect(() => {
    if (page !== 'memorize') return undefined;
    const timer = window.setInterval(() => {
      setMemorySeconds(remaining => {
        if (remaining <= 1) {
          window.clearInterval(timer);
          if (memoryOnly) setRecallStep(memoryMode === 'memory_plates' ? 'plates' : 'faces');
          setPage(memoryOnly ? 'recall' : 'quiz');
          return 0;
        }
        return remaining - 1;
      });
    }, 1000);
    return () => window.clearInterval(timer);
  }, [page, memoryOnly, memoryMode]);
  useEffect(() => {
    if (page !== 'recall') return undefined;
    const minutes = session?.memoryMinutes;
    if (!minutes) { setRecallSeconds(null); return undefined; }
    const deadline = Math.min(Date.now() + minutes * 60000, session?.deadline ? new Date(session.deadline).getTime() : Infinity);
    const tick = () => setRecallSeconds(Math.max(0, Math.ceil((deadline - Date.now()) / 1000)));
    tick();
    const timer = window.setInterval(tick, 1000);
    return () => { window.clearInterval(timer); setRecallSeconds(null); };
  }, [page, session?.memoryMinutes, session?.deadline]);
  useEffect(() => {
    if (page !== 'recall') { recallSubmitting.current = false; return; }
    if (!memoryChallenge || recallSubmitting.current) return;
    const complete = memoryOnly && memoryMode === 'memory_faces' ? recallFaces.length === 5
      : memoryOnly && memoryMode === 'memory_plates' ? recallPlates.length === 5
      : recallFaces.length === 5 && recallPlates.length === 5;
    if (recallSeconds === 0 || complete) {
      recallSubmitting.current = true;
      if (memoryOnly) saveMemoryOnly();
      else submitMemoryRecall();
    }
  }, [page, recallSeconds, recallFaces, recallPlates]);
  useEffect(() => {
    if (page !== 'quiz' || !session || session.result) return undefined;
    const deadline = session.deadline ? new Date(session.deadline).getTime() - (session.memoryMinutes || 0) * 60000 : Date.now() + TEST_DURATION_SECONDS * 1000;
    const updateRemaining = () => setTestSeconds(Math.max(0, Math.ceil((deadline - Date.now()) / 1000)));
    updateRemaining();
    const timer = window.setInterval(updateRemaining, 1000);
    return () => window.clearInterval(timer);
  }, [page, session?.result]);
  useEffect(() => {
    if (page !== 'quiz' || testSeconds !== 0 || !session) return;
    if (session.assignmentId) { setDataMessage('Время истекло. Попросите преподавателя разрешить продолжение.'); window.alert('Время истекло. Попросите преподавателя разрешить продолжение.'); setPage('home'); return; }
    const timedAnswers = [...answers];
    if (timedAnswers.length <= session.index && current) {
      const currentAnswer = ['text','number','essay'].includes(current.type) ? typed : selected;
      const present = hasAnswer(current, typed, selected);
      timedAnswers.push({ correct: false, selected: present ? currentAnswer : null, question: current });
    }
    while (timedAnswers.length < questions.length) {
      timedAnswers.push({ correct: false, selected: null, question: questions[timedAnswers.length] });
    }
    api.finishSecureQuiz(session.secureSessionId, timedAnswers.map(a => a.selected)).then(graded => {
      const evaluated = timedAnswers.map((a, i) => ({ ...a, correct: graded.answers[i].isCorrect, needsReview: graded.answers[i].needsReview,
        correctAnswer: graded.answers[i].correctAnswer, explanation: graded.answers[i].explanation }));
      const result = { correct: graded.correct, count: questions.length, answers: evaluated, timeExpired: true };
      if (memoryChallenge) { setSession(value => ({ ...value, result })); setPage('recall'); }
      else saveCompletedTest(result, null);
    }).catch(error => setDataMessage('Не удалось проверить тест: ' + error.message));
  }, [page, testSeconds]);
  const questions = useMemo(() => session?.questions ?? [], [session]);
  const current = questions[session?.index || 0];
  const currentTopic = topicList.find(item => item.id === session?.topicId) || topic;
  const TopicIcon = topic.icon || BookOpen;
  const answeredCorrectly = false;

  useEffect(() => {
    if (user?.role !== 'student') return;
    const prefix = 'pending-attempt:' + user.id + ':';
    async function retryPending() {
      const draftPrefix = 'active-attempt:' + user.id + ':';
      for (const key of Object.keys(localStorage).filter(key => key.startsWith(draftPrefix))) {
        try {
          const payload = localStorage.getItem(key);
          if (!payload) continue;
          const id = key.slice(draftPrefix.length);
          if (!localStorage.getItem(prefix + id)) localStorage.setItem(prefix + id, payload);
          localStorage.removeItem(key);
        } catch { /* Retry when storage is available. */ }
      }
      for (const key of Object.keys(localStorage).filter(key => key.startsWith(prefix))) {
        try {
          const saved = localStorage.getItem(key);
          if (!saved) continue;
          await api.saveAttempt(JSON.parse(saved));
          localStorage.removeItem(key);
        } catch { /* Keep the same payload for the next connection. */ }
      }
    }
    retryPending();
    window.addEventListener('online', retryPending);
    return () => window.removeEventListener('online', retryPending);
  }, [user?.id]);

  useLayoutEffect(() => {
    if (user?.role !== 'student' || !session || session.assignmentId || !['memorize','quiz','recall'].includes(page)) return;
    const activeKey = 'active-attempt:' + user.id + ':' + session.clientAttemptId;
    const pendingKey = 'pending-attempt:' + user.id + ':' + session.clientAttemptId;
    const completed = [...answers];
    if (page === 'quiz' && current && completed.length <= session.index && hasAnswer(current, typed, selected)) {
      const value = ['text','number','essay'].includes(current.type) ? typed : selected;
      completed.push({ question: current, selected: value, correct: false });
    }
    if (session.memoryRunId || (memoryOnly && !session.questions)) return;
    const sessionQuestions = session.questions ?? [];
    const details = sessionQuestions.map((question, index) => {
      const answer = completed[index];
      return {
        question: question.q,
        yourAnswer: answer ? describeAnswer(question, answer.selected) || 'Нет ответа' : 'Нет ответа',
        correctAnswer: '',
        isCorrect: answer?.correct ?? false,
        needsReview: question.type === 'essay' && Boolean(answer && typeof answer.selected === 'string' && answer.selected.trim())
      };
    });
    const payload = {
      includesMemory: Boolean(memoryChallenge), clientAttemptId: session.clientAttemptId, secureSessionId: session.secureSessionId, topicId: session.topicId,
      totalQuestions: sessionQuestions.length, correctAnswers: details.filter(a => a.isCorrect).length,
      feedbackMode: session.mode, memoryFacesCorrect: null, memoryPlatesCorrect: null, answers: details
    };
    if (page === 'recall' && memoryChallenge) {
      payload.memoryFacesCorrect = recallFaces.filter(id => memoryChallenge.targetFaces.includes(id)).length;
      payload.memoryPlatesCorrect = recallPlates.filter(id => memoryChallenge.targetPlates.includes(id)).length;
    }
    const serialized = JSON.stringify(payload);
    try { localStorage.setItem(activeKey, serialized); } catch { /* Storage may be unavailable. */ }
    function finishOnExit() {
      try {
        localStorage.setItem(pendingKey, serialized);
        localStorage.removeItem(activeKey);
      } catch { /* The keepalive request still attempts delivery. */ }
      api.sendAttemptOnExit(payload);
    }
    window.addEventListener('pagehide', finishOnExit);
    function restoreAfterExit(event) {
      if (event.persisted) window.location.reload();
    }
    window.addEventListener('pageshow', restoreAfterExit);
    return () => {
      window.removeEventListener('pagehide', finishOnExit);
      window.removeEventListener('pageshow', restoreAfterExit);
    };
  }, [user?.id, session, page, answers, current, typed, selected, memoryChallenge, recallFaces, recallPlates]);

  useEffect(() => {
    if (user?.role === 'student' && user.groupName && ['home','setup'].includes(page))
      api.memorySettings().then(value => setMemoryEnabledForStudent(value.enabled)).catch(() => setMemoryEnabledForStudent(false));
    else setMemoryEnabledForStudent(false);
  }, [user?.id, user?.groupName, page]);
  async function startMemoryOnly(mode = 'memory') {
    try {
      if (!(await api.memorySettings()).enabled) { setDataMessage('Тест «Память» отключён.'); return; }
      const pool = await api.memory();
      setMemoryChallenge(createMemoryChallenge(pool));
      setMemoryOnly(true);
      setMemoryMode(mode);
      setMemorySeconds(MEMORY_DISPLAY_SECONDS); setRecallFaces([]); setRecallPlates([]); setRecallStep(mode === 'memory_plates' ? 'plates' : 'faces');
      setSession({ clientAttemptId: crypto.randomUUID(), startedAt: new Date().toISOString(), mode: 'end' });
      setPage('memorize');
    } catch { setDataMessage('Не удалось начать тест «Память».'); }
  }
  async function saveMemoryOnly() {
    const facesCorrect = memoryMode === 'memory_plates' ? null : recallFaces.filter(id => memoryChallenge.targetFaces.includes(id)).length;
    const platesCorrect = memoryMode === 'memory_faces' ? null : recallPlates.filter(id => memoryChallenge.targetPlates.includes(id)).length;
    if (session.memoryRunId) {
      try {
        await api.finishMemoryAssignment(session.memoryRunId, facesCorrect, platesCorrect);
        setSession(s => ({ ...s, result: { memory: { facesCorrect, platesCorrect } } }));
        setPage('memoryResult');
      } catch (error) { recallSubmitting.current = false; window.alert(error.message); }
      return;
    }
    const payload = { startedAt: session.startedAt, clientAttemptId: session.clientAttemptId, attemptType: memoryMode === 'memory' ? 'memory' : memoryMode, topicId: null,
      totalQuestions: memoryMode === 'memory' ? 10 : 5, correctAnswers: (facesCorrect ?? 0) + (platesCorrect ?? 0), feedbackMode: 'end',
      memoryFacesCorrect: facesCorrect, memoryPlatesCorrect: platesCorrect, answers: [] };
    const key = 'pending-attempt:' + user.id + ':' + session.clientAttemptId;
    try { localStorage.setItem(key, JSON.stringify(payload)); } catch {}
    setSession(s => ({ ...s, result: { memory: { facesCorrect, platesCorrect } } }));
    setPage('memoryResult');
    try {
      const item = await api.saveAttempt(payload);
      localStorage.removeItem(key);
      setHistory(current => [{ id: item.id, topic: null, count: payload.totalQuestions, correct: payload.correctAnswers,
        faces: facesCorrect, plates: platesCorrect, date: new Date(item.completedAt).toLocaleDateString('ru-RU', {day:'numeric', month:'short'}),
        mode: 'Проверка памяти' }, ...current]);
    } catch { setDataMessage('Результат ожидает сохранения в историю.'); }
  }
  async function startTest() {
    if (!topic.id || !apiOnline) {
      setDataMessage('Сервер недоступен. Не удалось начать тест.');
      return;
    }
    let source, memoryEnabled;
    try {
      memoryEnabled = testMode === 'combined' && (await api.memorySettings()).enabled;
      const started = await api.startSecureQuiz(topic.id, count === 'all' ? null : Number(count));
      source = started.questions.map(mapQuestion);
      var secureSessionId = started.sessionId;
      if (!source.length) {
        setDataMessage('В теме пока нет вопросов.');
        return;
      }
    } catch (error) {
      setDataMessage(error.status === 401 ? 'Сессия истекла. Войдите в аккаунт заново.' :
        error.status === 403 ? 'Для прохождения теста нужен аккаунт обучающегося.' : 'Не удалось загрузить вопросы с сервера.');
      return;
    }
    setMemoryOnly(false);
    setDataMessage('');
    const shuffled = source;
    const amount = count === 'all' ? shuffled.length : Math.min(Number(count), shuffled.length);
    setSession({ clientAttemptId: secureSessionId, secureSessionId, topicId: topic.id, questions: shuffled.slice(0, amount), index: 0, mode: 'end' });
    const memoryPool = memoryEnabled ? await api.memory().catch(() => null) : null;
    setMemoryChallenge(memoryEnabled ? createMemoryChallenge(memoryPool) : null); setMemorySeconds(MEMORY_DISPLAY_SECONDS); setTestSeconds(TEST_DURATION_SECONDS); setRecallFaces([]); setRecallPlates([]); setRecallStep('faces');
    setSelected([]); setTyped(''); setChecked(false); setAnswers([]); setPage(memoryEnabled ? 'memorize' : 'quiz');
  }
  async function submitAuth(event) {
    event.preventDefault(); setAuthBusy(true); setAuthMessage('');
    try {
      const account = authMode === 'register'
        ? await api.register({ inviteCode: inviteCode.trim(), login: authLogin, password: authPassword })
        : await api.login({ login: authLogin, password: authPassword });
      let profile;
      try { profile = await api.me(); }
      catch { setAuthMessage('Не удалось подтвердить сессию. Проверьте, разрешены ли cookies для сайта, и повторите вход.'); return; }
      setUser(profile); setPage(accountHome(profile.role)); setAuthPassword(''); setInviteCode('');
    } catch (error) { setAuthMessage(error.status === 401 ? 'Логин или пароль неверны.' : error.status === 409 ? 'Такой логин уже занят.' : authMode === 'register' && !(error instanceof TypeError) ? error.message : 'Не удалось войти. Проверьте подключение к серверу и данные.'); }
    finally { setAuthBusy(false); }
  }
  async function deleteSelectedStudents() {
    const ids = [...checkedStudents];
    if (!ids.length || !window.confirm(`Удалить выбранные аккаунты (${ids.length}) и всю их историю? Это действие необратимо.`)) return;
    setDeletingStudents(true);
    setTeacherStudentMessage('');
    const results = await Promise.allSettled(ids.map(id => api.deleteTeacherStudent(id)));
    const deleted = ids.filter((id, index) => results[index].status === 'fulfilled');
    setTeacherStudents(current => current.filter(student => !deleted.includes(student.id)));
    setCheckedStudents(current => current.filter(id => !deleted.includes(id)));
    setTeacherStudentMessage(`Удалено студентов: ${deleted.length} из ${ids.length}.` +
      (deleted.length < ids.length ? ' Неудалённые аккаунты остались отмеченными.' : ''));
    api.teacherAttempts().then(setTeacherAttempts).catch(() => {});
    setDeletingStudents(false);
  }
  function toggleStudent(id) {
    setCheckedStudents(current => current.includes(id) ? current.filter(item => item !== id) : [...current, id]);
  }
  async function deleteStudent(student) {
    if (!window.confirm(`Удалить аккаунт обучающегося «${student.displayName}» и всю его историю попыток? Это действие необратимо.`)) return;
    setTeacherStudentMessage('');
    try {
      const result = await api.deleteTeacherStudent(student.id);
      setTeacherStudents(current => current.filter(item => item.id !== student.id));
      setCheckedStudents(current => current.filter(id => id !== student.id));
      setTeacherStudentMessage(`Аккаунт «${student.displayName}» и его история удалены. Удалено попыток: ${result.deletedAttempts}.`);
      api.teacherAttempts().then(setTeacherAttempts).catch(() => {});
    } catch (error) {
      setTeacherStudentMessage(error.message || 'Не удалось удалить аккаунт.');
    }
  }
  async function openTeacherStudent(student) {
    setSelectedTeacherStudent(student);
    setStudentAttempts([]);
    setTeacherStudentMessage('');
    setStudentAttemptsBusy(true);
    try { setStudentAttempts(await api.teacherStudentAttempts(student.id)); }
    catch (error) { setTeacherStudentMessage(error.message || 'Не удалось загрузить результаты обучающегося.'); }
    finally { setStudentAttemptsBusy(false); }
  }
  function closeTeacherStudent() {
    setSelectedTeacherStudent(null);
    setStudentAttempts([]);
    setTeacherStudentMessage('');
  }
  async function deleteTeacherAttempt(id) {
    await api.deleteTeacherAttempt(id);
    setTeacherAttempts(current => current.filter(item => item.id !== id));
    setStudentAttempts(current => current.filter(item => item.id !== id));
    api.teacherStudents().then(setTeacherStudents).catch(() => {});
  }
  async function refreshTeacher() {
    if (teacherRefreshing) return;
    setTeacherRefreshing(true);
    setTeacherRefreshMessage('');
    try {
      const [attempts, students, selectedAttempts] = await Promise.all([
        api.teacherAttempts(), api.teacherStudents(),
        selectedTeacherStudent ? api.teacherStudentAttempts(selectedTeacherStudent.id) : Promise.resolve(null),
      ]);
      setTeacherAttempts(attempts);
      setReviewQueue(await api.teacherReviewQueue());
      setTeacherStudents(students);
      if (selectedAttempts) setStudentAttempts(selectedAttempts);
      setTeacherRefreshMessage('Данные обновлены.');
    } catch (error) {
      setTeacherRefreshMessage(`Не удалось обновить данные. ${error.message}`);
    } finally { setTeacherRefreshing(false); }
  }
  async function logout() { await api.logout().catch(() => {}); setUser(null); setHistory([]); setTeacherAttempts([]); setPage('home'); }
  function showAssignment(assignment) {
    setSelectedAssignment(assignment);
    setPage('assignmentIntro');
  }
  async function startAssigned(assignment) {
    if (!assignment || startingAssignment) return;
    setStartingAssignment(true);
    setSelectedAssignment(assignment);
    try {
      const started = await api.startAssignment(assignment.id);
      setSelectedAssignment({ ...assignment, attemptsUsed: (assignment.attemptsUsed || 0) + (assignment.hasActiveAttempt ? 0 : 1), hasActiveAttempt: false });
      if (started.memory) {
        setMemoryChallenge(createMemoryChallenge(await api.memory()));
        setMemoryOnly(true);
        setMemoryMode(started.mode || 'memory');
        setMemorySeconds((assignment.previewMinutes || 2) * 60); setRecallFaces([]); setRecallPlates([]); setRecallStep('faces');
        setSession({ assignmentId: assignment.id, memoryRunId: started.runId, deadline: started.deadline, memoryMinutes: assignment.memoryMinutes || 2 });
        setPage('memorize');
        return;
      }
      setMemoryOnly(false);
      setMemoryMode('memory');
      const qs = started.questions.map(mapQuestion);
      const saved = (started.answers || []).slice(0, qs.length - 1).map((value, i) => ({ selected: value, correct: false, question: qs[i] }));
      setTopic(topicList.find(t => t.id === assignment.topicId) || { id: assignment.topicId, title: assignment.title });
      setSession({ clientAttemptId: started.sessionId, secureSessionId: started.sessionId, topicId: assignment.topicId,
        assignmentId: assignment.id, deadline: started.deadline, memoryMinutes: assignment.memoryMinutes || 2, questions: qs, index: Math.min(saved.length, qs.length - 1), mode: 'end' });
      setAnswers(saved); setSelected([]); setTyped(''); setChecked(false); setRecallFaces([]); setRecallPlates([]); setRecallStep('faces');
      const memoryEnabled = assignment.includeMemory !== false && (await api.memorySettings()).enabled;
      setMemoryChallenge(memoryEnabled ? createMemoryChallenge(await api.memory().catch(() => null)) : null);
      setMemorySeconds((assignment.previewMinutes || 2) * 60);
      setPage(saved.length || !memoryEnabled ? 'quiz' : 'memorize');
    } catch (e) { setDataMessage(e.message); window.alert(e.message); backToHome(); }
    finally { setStartingAssignment(false); }
  }
  async function submitAnswer() {
    if (checked || !hasAnswer(current, typed, selected)) return;
    const value = ['text','number','essay'].includes(current.type) ? typed : selected;
    const ok = false;
    const nextAnswers = [...answers, { correct: ok, selected: value, question: current }];
    setAnswers(nextAnswers);
    if (session.assignmentId) {
      try { await api.checkpoint(session.secureSessionId, nextAnswers.map(a => a.selected)); }
      catch (e) { setAnswers(answers); setDataMessage('Не удалось сохранить ответ: ' + e.message); window.alert('Не удалось сохранить ответ: ' + e.message); return; }
    }
    if (session.mode === 'each') { setChecked(true); }
    else goNext(nextAnswers);
  }
  async function goNext(answerList = answers) {
    if (session.index + 1 >= questions.length) {
      try {
        const graded = await api.finishSecureQuiz(session.secureSessionId, answerList.map(a => a.selected));
        answerList = answerList.map((a, i) => ({ ...a, correct: graded.answers[i].isCorrect, needsReview: graded.answers[i].needsReview,
          correctAnswer: graded.answers[i].correctAnswer, explanation: graded.answers[i].explanation }));
        setSession(s => ({ ...s, result: { correct: graded.correct, count: questions.length, answers: answerList } }));
      } catch (error) { setDataMessage('Не удалось проверить тест: ' + error.message); return; }
      setRecallFaces([]); setRecallPlates([]);
      if (memoryChallenge) setPage('recall');
      else saveCompletedTest({ correct: answerList.filter(a => a.correct).length, count: questions.length, answers: answerList }, null);
      return;
    }
    setSession(s => ({ ...s, index: s.index + 1 })); setSelected([]); setTyped(''); setChecked(false);
  }
  function toggleOption(index) {
    if (checked) return;
    if (current.type !== 'multi') { setSelected([index]); return; }
    setSelected(prev => prev.includes(index) ? prev.filter(i => i !== index) : [...prev, index]);
  }
  function toggleRecall(kind, id) {
    const setter = kind === 'face' ? setRecallFaces : setRecallPlates;
    if (kind === 'face' && (!memoryOnly || memoryMode === 'memory') && !recallFaces.includes(id) && recallFaces.length === 4) {
      setRecallFaces(current => current.includes(id) || current.length >= 5 ? current : [...current, id]);
      setRecallStep('plates');
      return;
    }
    setter(current => current.includes(id) ? current.filter(item => item !== id) : current.length < 5 ? [...current, id] : current);
  }
  function submitMemoryRecall() {
    const facesCorrect = recallFaces.filter(id => memoryChallenge.targetFaces.includes(id)).length;
    const platesCorrect = recallPlates.filter(id => memoryChallenge.targetPlates.includes(id)).length;
    setSession(s => ({ ...s, result: { ...s.result, memory: { facesCorrect, platesCorrect } } }));
    saveCompletedTest({ ...session.result, memory: { facesCorrect, platesCorrect } }, { facesCorrect, platesCorrect });
  }
  function saveCompletedTest(result, memory) {
    setSession(s => ({ ...s, result }));
    const answerDetails = result.answers.map(entry => ({
      question: entry.question.q,
      yourAnswer: describeAnswer(entry.question, entry.selected) || 'Нет ответа',
      correctAnswer: entry.correctAnswer ?? '',
      isCorrect: entry.correct,
      needsReview: entry.question.type === 'essay' && typeof entry.selected === 'string' && Boolean(entry.selected.trim()),
    }));
    const payload = { includesMemory: Boolean(memoryChallenge), clientAttemptId: session.clientAttemptId, secureSessionId: session.secureSessionId, topicId: session.topicId, totalQuestions: questions.length, correctAnswers: result.correct, feedbackMode: session.mode, memoryFacesCorrect: memory?.facesCorrect ?? null, memoryPlatesCorrect: memory?.platesCorrect ?? null, answers: answerDetails };
    const pendingKey = 'pending-attempt:' + user.id + ':' + session.clientAttemptId;
    const activeKey = 'active-attempt:' + user.id + ':' + session.clientAttemptId;
    try { localStorage.removeItem(activeKey); } catch { /* Storage may be unavailable. */ }
    try { localStorage.setItem(pendingKey, JSON.stringify(payload)); } catch { /* Storage may be full. */ }
    api.saveAttempt(payload).then(item => {
      localStorage.removeItem(pendingKey);
      setHistory(current => [{ id: item.id, topic: item.topicId, count: item.totalQuestions, correct: item.correctAnswers, needsReview: answerDetails.some(a => a.needsReview), date: new Date(item.completedAt).toLocaleDateString('ru-RU', { day: 'numeric', month: 'short' }), mode: item.feedbackMode === 'each' ? 'После каждого вопроса' : 'В конце теста', faces: memory?.facesCorrect ?? null, plates: memory?.platesCorrect ?? null }, ...current]);
    }).catch(() => setDataMessage('Не удалось сохранить результат в историю.'));
    setPage(memory ? 'memoryResult' : 'result');
  }
  function backToHome() { setSession(null); setPage(accountHome(user?.role)); setTab('tests'); }
  async function uploadPackage(event) {
    event.preventDefault();
    if (!importFile) { setImportStatus('Выберите ZIP-файл.'); return; }
    if (!window.confirm('Заменить все вопросы выбранной темы содержимым архива?')) return;
    setImportBusy(true); setImportStatus('Загружаю архив…');
    try {
      const excelFile = importFile.name.toLowerCase().endsWith('.xlsx');
      const response = await fetch('/api/admin/import', { method: 'POST', headers: { 'Content-Type': excelFile ? 'application/vnd.openxmlformats-officedocument.spreadsheetml.sheet' : 'application/zip' }, body: importFile });
      const payload = await response.json().catch(() => ({}));
      if (!response.ok) throw new Error(payload.message || `Ошибка сервера (${response.status})`);
      setImportStatus(`${payload.message}. Тема обновлена.`); setImportFile(null);
      const remote = await api.topics(); setTopicList(remote.map(item => ({ ...topicAppearance[item.id], ...item })));
    } catch (error) { setImportStatus(error.message || 'Не удалось загрузить архив.'); }
    finally { setImportBusy(false); }
  }
  async function uploadMemoryPackage(event) {
    event.preventDefault();
    if (!memoryImportFile) { setMemoryImportStatus('Выберите ZIP-файл.'); return; }
    if (!window.confirm('Заменить текущий общий набор лиц и номеров? Тесты по темам останутся без изменений.')) return;
    setMemoryImportBusy(true); setMemoryImportStatus('Загружаю набор памяти…');
    try {
      const response = await fetch('/api/admin/import-memory', { method: 'POST', headers: { 'Content-Type': 'application/zip' }, body: memoryImportFile });
      const payload = await response.json().catch(() => ({}));
      if (!response.ok) throw new Error(payload.message || `Ошибка сервера (${response.status})`);
      setMemoryImportStatus(`${payload.message}. Тесты не изменены.`);
      setMemoryImportFile(null);
    } catch (error) { setMemoryImportStatus(error.message || 'Не удалось загрузить набор памяти.'); }
    finally { setMemoryImportBusy(false); }
  }

  const testInProgress = ['quiz', 'memorize', 'recall'].includes(page) && (topicList.find(t => t.id === (session?.topicId || selectedAssignment?.topicId))?.blockScreenCopy !== false);
  const focusedTest = ['assignmentIntro', 'quiz', 'memorize', 'recall'].includes(page);
  const pendingReviewCount = reviewQueue.reduce((n, item) => n + parseAnswerDetails(item.answerDetails).filter(a => a.needsReview).length, 0);
  function openReviewQueue() {
    setPage('teacher'); setTeacherSection('attempts'); closeTeacherStudent();
  }
  useEffect(() => {
    if (page === 'teacher' && teacherSection === 'attempts' && pendingReviewCount) {
      document.getElementById('teacher-review-queue')?.scrollIntoView({ block: 'nearest', behavior: 'smooth' });
    }
  }, [page, teacherSection]);
  return <div className={`app-shell${testInProgress ? ' test-in-progress' : ''}${focusedTest ? ' focused-test' : ''}`} data-theme="light" data-text-size="large"
    onCopyCapture={testInProgress ? event => { if (!event.target.closest('input, textarea, [contenteditable="true"]')) event.preventDefault(); } : undefined}
    onContextMenuCapture={testInProgress ? event => { if (!event.target.closest('input, textarea, [contenteditable="true"]')) event.preventDefault(); } : undefined}>
    <div className="app-frame">
      <header className="topbar">
        {user && !['home','teacher','androidRelease'].includes(page) && <button className="icon-button back-button" onClick={['quiz','memorize','recall','memoryResult'].includes(page) ? backToHome : () => setPage(accountHome(user.role))} aria-label="Назад"><ArrowLeft size={21}/></button>}
        {focusedTest ? <span className="brand"><span className="brand-mark brand-image"><img src="/practica_brand.svg" alt=""/></span><span>практика</span></span> :
          <a className="brand" href="#home" onClick={e => { e.preventDefault(); backToHome(); }}><span className="brand-mark brand-image"><img src="/practica_brand.svg" alt=""/></span><span>практика</span></a>}
        {pendingReviewCount > 0 && ['teacher','faculty_head','group_head'].includes(user?.role) && <button type="button" className="global-review-alert" onClick={openReviewQueue}>
          <ClipboardCheck size={20} aria-hidden="true"/><span>Работы на проверке</span><strong>{pendingReviewCount}</strong><ChevronRight size={17} aria-hidden="true"/>
        </button>}
        {authChecked && <button className={`mobile-header-link ${!user ? 'guest-link' : ''}`} onClick={() => setPage('mobile')}><Smartphone size={17}/> <span>Приложение</span></button>}
        {user && <button className="profile-button" onClick={() => setPage('profile')} aria-label="Личный кабинет">{user.displayName.slice(0, 1).toLocaleUpperCase('ru')}</button>}
      </header>

      {!authChecked && <main className="auth-page"><span className="brand-mark brand-image"><img src="/practica_brand.svg" alt=""/></span><p>Проверяем вход…</p></main>}
      {authChecked && !user && page !== 'mobile' && <main className="auth-page"><span className="eyebrow muted">ПЛАТФОРМА ДЛЯ ТЕСТИРОВАНИЯ</span><h1>{authMode === 'login' ? 'Войти в аккаунт' : 'Создать аккаунт'}</h1><form className="auth-form" onSubmit={submitAuth}>{authMode === 'register' && <label>Код учебной группы (необязательно)<input value={inviteCode} onChange={e => setInviteCode(e.target.value)} placeholder="Код от преподавателя" autoCapitalize="characters" spellCheck={false}/></label>}<label>{authMode === 'register' ? 'Логин (имя в приложении)' : 'Логин'}<input type="text" autoComplete="username" value={authLogin} onChange={event => setAuthLogin(event.target.value)} required minLength={3} maxLength={80} placeholder="Введите ваше имя"/></label><label>Пароль<input type="password" autoComplete={authMode === 'login' ? 'current-password' : 'new-password'} value={authPassword} onChange={event => setAuthPassword(event.target.value)} required minLength={authMode === 'register' ? passwordMinLength : undefined} maxLength={128} placeholder={authMode === 'register' ? `Не короче ${passwordMinLength} символов` : 'Введите пароль'}/></label>{authMessage && <p className="auth-message" role="alert">{authMessage}</p>}<button className="primary-button" disabled={authBusy}>{authBusy ? 'Подождите…' : authMode === 'login' ? 'Войти' : 'Зарегистрироваться'} <ArrowRight size={18}/></button></form><button className="auth-switch" onClick={() => { setAuthMode(authMode === 'login' ? 'register' : 'login'); setAuthMessage(''); }}>{authMode === 'login' ? 'Новый обучающийся? Создать аккаунт' : 'Уже есть аккаунт? Войти'}</button><p className="auth-teacher-note">Преподаватели входят по выданным им учетным данным.</p></main>}

      {authChecked && user && <>
      <aside className="desktop-sidebar">
        <span className="desktop-sidebar-label">РАБОЧЕЕ ПРОСТРАНСТВО</span>
        {user.role === 'developer' ? <button className={`desktop-sidebar-link ${page === 'androidRelease' ? 'active' : ''}`} onClick={() => setPage('androidRelease')}><Upload size={19}/> Публикация APK</button> : ['teacher','faculty_head','group_head'].includes(user.role) ? <>
          {user.role === 'teacher' && <button className={`desktop-sidebar-link ${page === 'accessHeads' ? 'active' : ''}`} onClick={() => setPage('accessHeads')}><Settings size={19}/><span>Подразделения</span></button>}
          <button className={`desktop-sidebar-link ${page === 'departmentAnalytics' ? 'active' : ''}`} onClick={() => setPage('departmentAnalytics')}><Target size={19}/><span>Аналитика</span></button>
          <button className={`desktop-sidebar-link ${page === 'teacher' ? 'active' : ''}`} onClick={() => { setPage('teacher'); setTeacherSection('groups'); closeTeacherStudent(); }}><GraduationCap size={19}/><span>Обучающиеся</span></button>
          {user.role === 'teacher' && <button className={`desktop-sidebar-link ${['adminTests','admin','adminMemory','assignments'].includes(page) ? 'active' : ''}`} onClick={() => setPage('assignments')}><BookOpen size={19}/><span>Управление тестами</span></button>}
          {user.role !== 'teacher' && <button className={`desktop-sidebar-link ${page === 'assignments' ? 'active' : ''}`} onClick={() => setPage('assignments')}><CheckCircle2 size={19}/><span>Назначения тестов</span></button>}
          {user.role === 'teacher' && <button className={`desktop-sidebar-link ${['settings','gradeScale'].includes(page) ? 'active' : ''}`} onClick={() => setPage('settings')}><CheckCircle2 size={19}/><span>Настройки</span></button>}
          <button className={`desktop-sidebar-link ${page === 'profile' ? 'active' : ''}`} onClick={() => setPage('profile')} aria-current={page === 'profile' ? 'page' : undefined}><GraduationCap size={19}/><span>Профиль</span></button>
        </> : <>
          <button className={`desktop-sidebar-link ${['home','memorize','quiz','recall','memoryResult','result','review','setup'].includes(page) ? 'active' : ''}`} onClick={() => { setTab('tests'); setPage('home'); }}><Home size={19}/><span>Тесты</span></button>
          <button className={`desktop-sidebar-link ${page === 'history' ? 'active' : ''}`} onClick={() => { setTab('history'); setPage('history'); }}><History size={19}/><span>История</span></button>
          <button className={`desktop-sidebar-link ${page === 'profile' ? 'active' : ''}`} onClick={() => setPage('profile')}><GraduationCap size={19}/><span>Профиль</span></button>
        </>}
        <button className={`desktop-sidebar-link ${page === 'mobile' ? 'active' : ''}`} onClick={() => setPage('mobile')}><Smartphone size={19}/><span>Мобильное приложение</span></button>
        {user.role === 'teacher' && <button className={`desktop-sidebar-link ${page === 'guide' ? 'active' : ''}`} onClick={() => setPage('guide')}><CircleHelp size={19}/><span>Инструкция</span></button>}
        <button type="button" className="desktop-sidebar-account" onClick={() => setPage('profile')} aria-label="Открыть профиль" aria-current={page === 'profile' ? 'page' : undefined}><span>{user.displayName.slice(0, 1).toLocaleUpperCase('ru')}</span><div><strong>{user.displayName}</strong><small>{user.role === 'student' ? (user.groupName ? `Группа: ${user.groupName}` : 'Обучающийся · Без группы') : ({teacher: 'Ректор', faculty_head: 'Декан', group_head: 'Староста', developer: 'Разработчик'})[user.role]}</small></div></button>
      </aside>
      {page === 'mobile' && <MobileDownloads/>}
      {user.role === 'teacher' && ['adminTests','admin','adminMemory','assignments'].includes(page) && <div className="teacher-tests-content"><nav className="teacher-test-nav" aria-label="Разделы тестов">
        {[['assignments','Назначения тестов'],['adminTests','Редактирование тестов'],['admin','Загрузка тестов'],['adminMemory','Управление памятью']].map(([target, label]) => <button key={target} type="button" className={page === target ? 'active' : ''} aria-current={page === target ? 'page' : undefined} onClick={() => setPage(target)}>{label}</button>)}
      </nav>
      {page === 'admin' && <AdminImportPage file={importFile} status={importStatus} busy={importBusy} onFileChange={setImportFile} onSubmit={uploadPackage} memoryFile={memoryImportFile} memoryStatus={memoryImportStatus} memoryBusy={memoryImportBusy} onMemoryFileChange={setMemoryImportFile} onMemorySubmit={uploadMemoryPackage}/>}
      {page === 'adminMemory' && <AdminMemoryPage onBack={() => setPage('teacher')}/>}
      {page === 'adminTests' && <AdminTestsPage/>}
      {page === 'assignments' && <TeacherAssignments topics={topicList} isMainTeacher/>}
      </div>}
      {page === 'home' && <main className="home-page">
        <div className="profile-breadcrumb student-breadcrumb"><span>Тесты</span><span>Личный кабинет</span></div>
        {dataMessage && <div className="feedback-card try-again"><span>{dataMessage}</span></div>}
        {user.role === 'student' ? <StudentAssignments onStart={showAssignment} embedded/> : <>
        <div className="section-heading"><div><span className="eyebrow muted">ЛИЧНЫЙ КАБИНЕТ</span><h1>Тесты</h1></div></div>
        <div className="section-heading"><div><span className="eyebrow muted">ТВОЯ ПРОГРАММА</span><h2>Выбери тему</h2></div><span className="topic-count">{topicList.length} темы</span></div>
        {memoryEnabledForStudent && <div className="standalone-memory">{[['memory','Лица и номера'],['memory_faces','Только лица'],['memory_plates','Только номера']].map(([mode,label]) => <button key={mode} className="secondary-button" onClick={() => startMemoryOnly(mode)}><Sparkles size={18}/> Память · {label}</button>)}</div>}
        <div className="topic-list">{topicList.map(item => { const Icon = item.icon || BookOpen; const attempts = history.filter(h => h.topic === item.id).length; return <button className="topic-card" key={item.id} onClick={() => { setTopic(item); setPage('setup'); }}><span className={`topic-icon ${item.color || 'mint'}`}><Icon size={22} strokeWidth={1.8}/></span><span className="topic-copy"><strong>{item.title}</strong><small>{item.description}</small></span><span className="topic-meta"><small>{item.questionCount ?? 0} вопросов</small><ChevronRight size={20}/></span>{attempts > 0 && <span className="topic-progress" style={{ width: `${Math.min(90, 12 + attempts * 14)}%` }}/>}</button>; })}</div>
        {topicList.some(item => item.questionCount > 0) && <section className="continue-card"><span className="continue-icon"><Clock3 size={18}/></span><div><strong>Есть пять минут?</strong><p>Начни с короткого теста из 10 вопросов</p></div><button onClick={() => { const available = topicList.filter(item => item.questionCount > 0); setTopic(available[Math.floor(Math.random() * available.length)]); setCount(10); setPage('setup'); }} aria-label="Начать короткий тест"><ArrowRight size={20}/></button></section>}
        </>}
      </main>}

      {page === 'androidRelease' && user.role === 'developer' && <AndroidReleasePage onLogout={logout}/>}
      {page === 'invitations' && user.role === 'teacher' && <AccessHeadsPage onOpenStudent={student => { setPage('teacher'); setTeacherSection('students'); openTeacherStudent(student); }}/>}
      {page === 'assignments' && ['faculty_head','group_head'].includes(user.role) && <TeacherAssignments topics={topicList} isMainTeacher={false}/>}
      {page === 'accessHeads' && user.role === 'teacher' && <AccessHeadsPage onOpenStudent={student => { setPage('teacher'); setTeacherSection('students'); openTeacherStudent(student); }}/>}
      {page === 'departmentAnalytics' && ['teacher','faculty_head','group_head'].includes(user.role) && <main className="teacher-page"><h1>Аналитика</h1><DepartmentAnalytics/></main>}
      {page === 'guide' && user.role === 'teacher' && <TeacherGuidePage/>}
      {page === 'settings' && user.role === 'teacher' && <main className="teacher-page teacher-settings-page">
        <span className="eyebrow muted">КАБИНЕТ ПРЕПОДАВАТЕЛЯ</span>
        <h1>Настройки</h1>
        <p className="settings-intro">Настройте оценивание и доступ обучающихся к ответам.</p>
        <div className="settings-cards">
          {[
            ['gradeScale', Scale, 'Шкала оценок', 'Укажите процент правильных ответов для каждой оценки.'],
            ['answerVisibility', Eye, 'Просмотр правильных ответов', 'Выберите, кому разрешено смотреть ответы после теста.'],
          ].map(([target, Icon, title, description]) => <button key={target} type="button" className="settings-card" onClick={() => setPage(target)}>
            <span className="settings-card-icon"><Icon size={22} strokeWidth={1.8}/></span>
            <span className="settings-card-copy"><strong>{title}</strong><small>{description}</small></span>
            <ChevronRight className="settings-card-arrow" size={20} aria-hidden="true"/>
          </button>)}
        </div>
      </main>}
      {page === 'answerVisibility' && user.role === 'teacher' && <AnswerVisibilityPage onBack={() => setPage('settings')}/>}
      {page === 'gradeScale' && user.role === 'teacher' && <GradeScalePage onBack={() => setPage('settings')} onSaved={setGradeScale}/>}

      {page === 'teacher' && ['teacher','faculty_head','group_head'].includes(user.role) && <main className="teacher-page">
        <span className="eyebrow muted">КАБИНЕТ ПРЕПОДАВАТЕЛЯ</span>
        <h1>{teacherSection === 'attempts' ? 'Результаты обучающихся' : selectedTeacherStudent ? selectedTeacherStudent.displayName : 'Обучающиеся'}</h1>
        <p className="history-intro">{teacherSection === 'attempts' ? `Попыток в журнале: ${teacherAttempts.length}` : selectedTeacherStudent ? `Результаты обучающегося · ${studentAttempts.length} попыток` : `Зарегистрировано обучающихся: ${teacherStudents.length}`}</p>
        <div className="teacher-actions">
          <button className="secondary-button refresh-button" onClick={refreshTeacher} disabled={teacherRefreshing} aria-busy={teacherRefreshing}>
            <RotateCcw size={17} className={teacherRefreshing ? 'refresh-spin' : ''}/> {teacherRefreshing ? 'Обновление…' : 'Обновить'}
          </button>
        </div>
        <p className="refresh-status" role="status">{teacherRefreshMessage}</p>
        {(pendingReviewCount > 0 || reviewMessage) && <section id="teacher-review-queue" className="teacher-review-queue" aria-label="Работы на проверке">
          <h2><CircleHelp size={21}/> Работы на проверке <span>{reviewQueue.reduce((n, item) => n + parseAnswerDetails(item.answerDetails).filter(a => a.needsReview).length, 0)}</span></h2>
          <p>Проверьте развёрнутые ответы прямо здесь.</p>
          {reviewMessage && <p role="status">{reviewMessage}</p>}
          {reviewQueue.flatMap(item => parseAnswerDetails(item.answerDetails).map((answer, index) => answer.needsReview &&
            <article className="teacher-review-item" key={item.id + ':' + index}>
              <strong>{item.studentName} · {item.topicTitle}</strong>
              <small>{new Date(item.completedAt).toLocaleDateString('ru-RU', { month: 'long', year: 'numeric' })} · вопрос {index + 1}</small>
              <p>{answer.question}</p><div className="teacher-review-answer">{answer.yourAnswer || 'Нет ответа'}</div>
              <div className="teacher-review-actions">
                <button disabled={!!reviewBusy} onClick={() => reviewQueuedAnswer(item.id, index, true)}>Зачесть</button>
                <button disabled={!!reviewBusy} onClick={() => reviewQueuedAnswer(item.id, index, false)}>Не зачесть</button>
              </div>
            </article>
          ))}
        </section>}

        <div className="teacher-section-tabs" role="tablist" aria-label="Разделы кабинета преподавателя">
          <button className={teacherSection === 'groups' ? 'active' : ''} onClick={() => { setTeacherSection('groups'); closeTeacherStudent(); }} role="tab" aria-selected={teacherSection === 'groups'}>Обучающиеся по группам</button>
          <button className={teacherSection === 'students' ? 'active' : ''} onClick={() => { setTeacherSection('students'); closeTeacherStudent(); }} role="tab" aria-selected={teacherSection === 'students'}>Обучающиеся <span>{teacherStudents.length}</span></button>
          <button className={teacherSection === 'attempts' ? 'active' : ''} onClick={() => { setTeacherSection('attempts'); closeTeacherStudent(); }} role="tab" aria-selected={teacherSection === 'attempts'}>Результаты</button>
        </div>
        {teacherSection === 'groups' && <InvitationsPage performanceOnly ungroupedStudents={teacherStudents.filter(s => !s.groupId && !s.groupName)} onOpenStudent={student => { setTeacherSection('students'); openTeacherStudent(student); }}/>}
        {teacherSection === 'students' && teacherStudentMessage && <p className="admin-status" role="status">{teacherStudentMessage}</p>}
        {teacherSection === 'attempts' && <TeacherAttemptList onDelete={deleteTeacherAttempt} items={teacherAttempts} gradeScale={gradeScale} emptyTitle="Пока нет результатов" emptyText="Здесь появятся попытки обучающихся после прохождения тестов."/>}
        {teacherSection === 'students' && !selectedTeacherStudent && teacherStudents.length > 0 && <div className="teacher-bulk-actions">
          <label><input type="checkbox" checked={teacherStudents.every(s => checkedStudents.includes(s.id))} disabled={deletingStudents}
            onChange={e => setCheckedStudents(e.target.checked ? teacherStudents.map(s => s.id) : [])}/> Выбрать всех</label>
          <button className="teacher-student-delete" disabled={!checkedStudents.length || deletingStudents} onClick={deleteSelectedStudents}>
            {deletingStudents ? 'Удаление…' : `Удалить выбранных (${checkedStudents.length})`}
          </button>
        </div>}
        {teacherSection === 'students' && !selectedTeacherStudent && <div className="teacher-student-list">{teacherStudents.length === 0 ? <div className="empty-history"><strong>Пока нет зарегистрированных обучающихся</strong><p>Обучающиеся появятся здесь после создания аккаунта.</p></div> : teacherStudents.map(student => <article className="teacher-student-card" key={student.id}>
          <label className="student-select"><input type="checkbox" aria-label={`Выбрать ${student.displayName}`}
            checked={checkedStudents.includes(student.id)} disabled={deletingStudents}
            onChange={() => toggleStudent(student.id)}/></label>
          <button className="teacher-student-open" type="button" onClick={() => openTeacherStudent(student)}>
            <span className="teacher-student-avatar">{student.displayName.slice(0, 1).toLocaleUpperCase('ru')}</span>
            <span className="teacher-student-info"><strong>{student.displayName}</strong><span>{student.groupName ? `тест: ${student.groupName}` : 'Без группы'}</span><small>Регистрация: {new Date(student.registeredAt).toLocaleDateString('ru-RU', { day: 'numeric', month: 'long', year: 'numeric' })}</small></span>
            <span className="teacher-student-attempts"><strong>{student.attemptCount}</strong><span>попыток</span></span>
          </button>
          <button className="teacher-student-delete" type="button" onClick={() => deleteStudent(student)}>Удалить</button>
        </article>)}</div>}
        {teacherSection === 'students' && selectedTeacherStudent && <section className="teacher-student-history">
          <button className="secondary-button" type="button" onClick={closeTeacherStudent}><ArrowLeft size={16}/> Все обучающиеся</button>
          {user.role === 'teacher' && <StudentGroupEditor student={selectedTeacherStudent} onSaved={async (groupId, groupName) => {
            const updated = { ...selectedTeacherStudent, groupId, groupName };
            setSelectedTeacherStudent(updated);
            setTeacherStudents(items => items.map(item => item.id === updated.id ? updated : item));
          }}/>}
          {studentAttemptsBusy ? <p className="admin-status" role="status">Загружаю результаты…</p> : teacherStudentMessage ? null : <TeacherAttemptList onDelete={deleteTeacherAttempt} items={studentAttempts} gradeScale={gradeScale} emptyTitle="Пока нет попыток" emptyText="Результаты появятся здесь после прохождения тестов."/>}
        </section>}
      </main>}
      {page === 'profile' && <ProfilePage user={user} history={history} topics={topicList} gradeScale={gradeScale} onLogout={logout} onHistory={() => setPage('history')}/>}

      {page === 'assignmentIntro' && selectedAssignment && <main className="setup-page assignment-intro">
        <div className="page-kicker"><span>УСЛОВИЯ НАЗНАЧЕНИЯ</span></div>
        <h1>{selectedAssignment.title}</h1>
        <p className="setup-intro">Проверь условия перед началом теста.</p>
        <div className="result-message">
          {topicList.find(t => t.id === selectedAssignment.topicId)?.instruction && <section className="test-instruction"><strong>Инструкция к тесту</strong><p>{topicList.find(t => t.id === selectedAssignment.topicId).instruction}</p></section>}
          <p>Тип: {['memory','memory_faces','memory_plates'].includes(selectedAssignment.mode) ? 'Только память' : selectedAssignment.includeMemory || selectedAssignment.mode === 'extended' ? 'Общий тест и память' : 'Общий тест'}</p>
          {!['memory','memory_faces','memory_plates'].includes(selectedAssignment.mode) && <p>Вопросов: {selectedAssignment.count ?? 'Все'}</p>}
          <p>Время прохождения: {selectedAssignment.minutes} мин.</p>
          {(selectedAssignment.includeMemory || ['memory','memory_faces','memory_plates','extended'].includes(selectedAssignment.mode)) && <><p>Предварительный просмотр: {selectedAssignment.previewMinutes || 2} мин.</p><p>Проверка памяти: {selectedAssignment.memoryMinutes || 2} мин.</p></>}
          <p>Попытки: {selectedAssignment.maxAttempts === 0 ? 'Без ограничений' : `Осталось ${Math.max(0, selectedAssignment.maxAttempts - (selectedAssignment.attemptsUsed || 0))} из ${selectedAssignment.maxAttempts}`}</p>
          {selectedAssignment.endsAt && <p>Доступ до {new Date(selectedAssignment.endsAt).toLocaleString('ru-RU')}</p>}
          <p>Просмотр ответов зависит от разрешения преподавателя.</p>
        </div>
        <div className="result-actions"><button className="primary-button" disabled={startingAssignment} onClick={() => startAssigned(selectedAssignment)}>{startingAssignment ? 'Запуск…' : 'Начать'} <ArrowRight size={19}/></button><button className="secondary-button" onClick={backToHome}>Назад к тестам</button></div>
      </main>}
      {page === 'setup' && <main className="setup-page"><div className="page-kicker"><span className={`topic-icon small ${topic.color || 'mint'}`}><TopicIcon size={17}/></span><span>НАСТРОЙКА ТЕСТА</span></div><h1>Готовы проверить<br/>свои знания?</h1><p className="setup-intro">Настрой тест под себя — и поехали.</p>
        <div className="selected-topic"><span className={`topic-icon ${topic.color || 'mint'}`}><TopicIcon size={21}/></span><div><small>ВЫБРАННАЯ ТЕМА</small><strong>{topic.title}</strong></div><button className="text-button" onClick={() => setPage('home')}>Изменить</button></div>
        {memoryEnabledForStudent && <section className="setting-section"><div className="setting-title"><strong>Режим прохождения</strong></div>
          <div className="radio-list">{[['topic','Только общий тест'],['combined','Общий тест и память']].map(([value,label]) =>
            <button type="button" className={`radio-card ${testMode === value ? 'selected' : ''}`} key={value} onClick={() => setTestMode(value)}>
              <span className="radio-dot"/><span><strong>{label}</strong></span></button>)}</div></section>}
        <section className="setting-section"><div className="setting-title"><strong>Сколько вопросов?</strong><span>В теме {topic.questionCount ?? 0}</span></div><div className="segmented">{[10, 15, 20, 'all'].map(n => <button key={n} className={count === n ? 'active' : ''} onClick={() => setCount(n)}>{n === 'all' ? 'Все' : n}</button>)}</div>{count !== 'all' && Number(count) > (topic.questionCount ?? 0) && <p className="field-note">Для этой темы доступно {topic.questionCount ?? 0} вопросов</p>}</section>
        <section className="setting-section"><div className="setting-title"><strong>Когда показать ответы?</strong></div><p className="field-note">После завершения теста, если преподаватель разрешил просмотр.</p></section>
        <div className="setup-summary"><span>{count === 'all' ? (topic.questionCount ?? 0) : Math.min(Number(count), topic.questionCount ?? 0)} вопросов</span><i/><span>примерно {Math.max(3, Math.round(Math.min(Number(count) || topic.questionCount || 0, topic.questionCount ?? 0) * 0.6))} мин</span><i/><span>без оценок</span></div><p className="test-time-limit">На прохождение вопросов даётся 20 минут. {testMode === 'combined' && memoryEnabledForStudent ? 'Задание на память оценивается отдельно.' : ''}</p><button className="primary-button" onClick={startTest}>Начать тест <ArrowRight size={19}/></button>
      </main>}

      {page === 'memorize' && memoryChallenge && <main className="memory-page memory-preview-page">
        <div className="memory-heading"><div><span className="eyebrow muted">ТРЕНИРОВКА ПАМЯТИ</span><h1>{memoryOnly && memoryMode === 'memory_faces' ? 'Запомните лица' : memoryOnly && memoryMode === 'memory_plates' ? 'Запомните номера' : 'Запомните лица и номера'}</h1><p>{memoryOnly ? 'После показа выберите увиденные элементы.' : 'После теста нужно будет узнать их снова.'}</p></div>
          <div className="memory-heading-actions"><button className="primary-button" onClick={() => {
            setMemorySeconds(0);
            if (memoryOnly) {
              setRecallStep(memoryMode === 'memory_plates' ? 'plates' : 'faces');
              setPage('recall');
            } else setPage('quiz');
          }}>{memoryOnly ? 'Завершить просмотр' : 'Начать тест'} <ArrowRight size={19}/></button>
          <div className="memory-timer" role="timer"><Clock3 size={18}/>{formatCountdown(memorySeconds)}</div></div>
        </div>
        <section className="memory-panel">
          {(!memoryOnly || memoryMode !== 'memory_plates') && <><div className="memory-section-title"><h2>Лица</h2><span>5 человек</span></div><div className="memorize-faces">{memoryChallenge.targetFaces.map(id => { const face = memoryChallenge.faces.find(item => item.id === id); return <div className="memory-face-card" key={id}><FacePortrait face={face}/></div>; })}</div></>}
          {(!memoryOnly || memoryMode !== 'memory_faces') && <><div className="memory-section-title plates-title"><h2>Автомобильные номера</h2><span>5 номеров</span></div><div className="memorize-plates">{memoryChallenge.targetPlates.map(id => { const plate = memoryChallenge.plates.find(item => item.id === id); const [letters, region] = plate.value.split(' '); return <div className="plate-card" key={id}><span className="plate-mark">●</span><strong>{letters}</strong><span className="plate-region">{region}<small>RUS</small></span></div>; })}</div></>}
          <div className="memory-note">Показ завершится автоматически</div>
        </section>
      </main>}
{page === 'quiz' && current && <main className="quiz-page"><div className="quiz-top"><div><span className="eyebrow muted">{currentTopic.title.toUpperCase()}</span><strong>Вопрос <b>{session.index + 1}</b> <span>из {questions.length}</span></strong></div><div className="quiz-status"><span className="question-badge">{questionTypes[current.type] || 'Один ответ'}</span><span className={`quiz-countdown ${testSeconds <= 60 ? 'urgent' : ''}`}><Clock3 size={15}/>{formatCountdown(testSeconds)}</span></div></div><div className="progress-track"><span style={{ width: `${((session.index + 1) / questions.length) * 100}%` }}/></div>
        {(current.type === 'image' || current.imageUrl) && <QuestionIllustration key={current.q + (current.imageUrl || '')} src={current.imageUrl}/>}
        {current.type !== 'gaps' && <h1 className="question-title">{current.q}</h1>}{current.hint && <p className="question-hint">{current.hint}</p>}
        {structuredTypes.includes(current.type) ? <StructuredAnswer question={current} selected={selected} typed={typed} setSelected={setSelected} setTyped={setTyped} disabled={checked}/> : current.type === 'text' ? <div className="answer-input-wrap"><input value={typed} onChange={e => setTyped(e.target.value)} onKeyDown={e => e.key === 'Enter' && !checked && submitAnswer()} placeholder="Введите ответ" disabled={checked}/><small>Регистр букв не важен</small></div> : <div className="answer-options">{current.options.map((option, i) => { const chosen = selected.includes(i); const correct = current.answer.includes(i); const reveal = checked; return <button key={option} className={`answer-option ${chosen ? 'chosen' : ''} ${reveal && correct ? 'is-correct' : ''} ${reveal && chosen && !correct ? 'is-wrong' : ''}`} onClick={() => toggleOption(i)}><span className={`option-mark ${current.type === 'multi' ? 'checkbox' : ''}`}>{reveal && correct ? <Check size={16}/> : chosen ? <span/> : null}</span><span>{option}</span></button>; })}</div>}
        {checked && <div className={`feedback-card ${answeredCorrectly ? 'good' : 'try-again'}`}><span className="feedback-icon">{answeredCorrectly ? <CheckCircle2 size={19}/> : <CircleHelp size={19}/>}</span><div><strong>{current.type === 'essay' ? 'Ответ проверит преподаватель' : answeredCorrectly ? 'Верно! Отличная работа.' : 'Почти! Разберёмся.'}</strong><p>{current.explanation}</p></div></div>}
        <div className="quiz-bottom">{session.mode === 'each' && !checked && <><span className="quiet-note">Не торопись — ты справишься</span><button className="primary-button" onClick={submitAnswer} disabled={!hasAnswer(current, typed, selected)}>Подтвердить <ArrowRight size={19}/></button></>}{session.mode === 'each' && checked ? <button className="primary-button" onClick={() => goNext()}>{session.index + 1 === questions.length ? 'К результатам' : 'Дальше'} <ArrowRight size={19}/></button> : session.mode === 'end' ? <><div className="end-mode-note">Ответ можно будет посмотреть после теста</div><button className="primary-button" onClick={submitAnswer} disabled={!hasAnswer(current, typed, selected)}>{session.index + 1 === questions.length ? 'Завершить тест' : 'Подтвердить'} <ArrowRight size={19}/></button></> : null}</div>
      </main>}

      {page === 'recall' && memoryChallenge && <>{recallSeconds != null && <div className="recall-time" role="timer">Время проверки памяти · {formatCountdown(recallSeconds)}</div>}<MemoryRecall challenge={memoryChallenge} step={recallStep} memoryMode={memoryOnly ? memoryMode : 'memory'} faces={recallFaces} plates={recallPlates} onToggle={toggleRecall} onNext={() => setRecallStep('plates')} onBack={() => setRecallStep('faces')} onSubmit={memoryOnly ? saveMemoryOnly : submitMemoryRecall}/></>}
      {page === 'memoryResult' && session?.result?.memory && <main className="result-page memory-result-page">
        <div className="result-sparkle"><Sparkles size={23}/></div><span className="eyebrow muted">ТЕСТ · ПАМЯТЬ</span><h1>Результат запоминания</h1>
        <div className="memory-score-list">
          {session.result.memory.facesCorrect != null && <article className="memory-score-card"><div><strong>Лица</strong><span>Узнано правильно</span></div><b>{session.result.memory.facesCorrect}<small> / 5</small></b><div className="memory-score-track"><i style={{width: `${session.result.memory.facesCorrect * 20}%`}}/></div></article>}
          {session.result.memory.platesCorrect != null && <article className="memory-score-card"><div><strong>Автомобильные номера</strong><span>Вспомнено правильно</span></div><b>{session.result.memory.platesCorrect}<small> / 5</small></b><div className="memory-score-track"><i style={{width: `${session.result.memory.platesCorrect * 20}%`}}/></div></article>}
        </div><MemoryGrade memory={session.result.memory} scale={gradeScale}/><div className="result-actions">{!memoryOnly && <button className="primary-button" onClick={() => setPage('result')}>К результату теста <ArrowRight size={18}/></button>}
          {memoryOnly && session.assignmentId && (selectedAssignment?.maxAttempts > 0 && selectedAssignment.attemptsUsed >= selectedAssignment.maxAttempts
            ? <p role="status">Все попытки использованы.</p>
            : <button className="secondary-button" disabled={startingAssignment} onClick={() => startAssigned(selectedAssignment)}><RotateCcw size={17}/> Пройти ещё раз</button>)}
          <button className="secondary-button" onClick={backToHome}>На главную <Home size={17}/></button></div></main>}
      {page === 'result' && session?.result && <main className="result-page">
        <div className="result-sparkle"><Sparkles size={23}/></div>
        <span className="eyebrow muted">УЧЕБНЫЙ ТЕСТ ЗАВЕРШЁН</span><h1>Результат по теме</h1>
        <p className="result-subtitle">{currentTopic.title} · {session.result.count} вопросов</p>
        {session.result.timeExpired && <p className="test-time-expired">Время вышло — тест завершён автоматически.</p>}
        {session.result.answers.some(a => a.needsReview) ? <div className="result-message" role="status">
          <strong>На проверке у преподавателя</strong><p>Развёрнутые ответы требуют ручной проверки. Итоговый процент и оценка появятся в истории после проверки.</p>
        </div> : <>
          <div className="score-card"><div className="score-ring" style={{ '--score': `${session.result.correct / session.result.count * 100}%` }}><div><strong>{Math.round(session.result.correct / session.result.count * 100)}<small>%</small></strong><span>результат</span></div></div>
          <div className="score-breakdown"><strong>{session.result.correct} <small>верно</small></strong><span>из {session.result.count} вопросов</span><div className="score-dots">{session.result.answers.map((a, i) => <i key={i} className={a.correct ? 'correct' : 'incorrect'}/>)}</div></div></div>
          <div className="result-metric"><strong>Общий тест</strong><span>{Math.round(session.result.correct * 100 / session.result.count)}% {gradeScale ? ' · оценка ' + gradeFor(session.result.correct * 100 / session.result.count, gradeScale) : ''}</span></div>
          <MemoryGrade memory={session.result.memory} scale={gradeScale}/>
          <div className="result-message">{session.result.correct / session.result.count >= 0.8 ? <><strong>Ты отлично знаешь тему!</strong><p>Продолжай в том же духе или попробуй другую тему.</p></> : <><strong>Практика делает увереннее</strong><p>Повтори вопросы, которые вызвали трудности.</p></>}</div>
        </>}
        {session.result.answers.some(a => a.needsReview) && <MemoryGrade memory={session.result.memory} scale={gradeScale}/>}
        <div className="result-actions">{answerVisibility && <button className="primary-button" onClick={openSecureReview}>Разобрать ответы <ArrowRight size={18}/></button>}
          {session.assignmentId && selectedAssignment?.maxAttempts > 0 && selectedAssignment.attemptsUsed >= selectedAssignment.maxAttempts
            ? <p role="status">Все попытки использованы.</p>
            : <button className="secondary-button" disabled={startingAssignment} onClick={() => session.assignmentId ? startAssigned(selectedAssignment) : setPage('setup')}><RotateCcw size={17}/> Пройти ещё раз</button>}
          {session.assignmentId && <button className="secondary-button" onClick={backToHome}>К списку тестов</button>}
        </div>
      </main>}

      {page === 'review' && session?.result && <main className="review-page"><span className="eyebrow muted">РАЗБОР ОТВЕТОВ</span><h1>Что получилось</h1><div className="review-list">{session.result.answers.map((item, index) => <article className="review-card" key={index}><div className="review-heading"><span className={`review-status ${item.correct ? 'ok' : 'miss'}`}>{item.correct ? <Check size={14}/> : <X size={14}/>}</span><span>Вопрос {index + 1}</span><small>{item.correct ? 'Верно' : 'Повторить'}</small></div><strong>{item.question.q}</strong>{answerVisibility && <><p className="review-explanation">Правильный ответ: {secureReview[index]?.correctAnswer}</p><p className="review-explanation">{secureReview[index]?.explanation}</p></>}</article>)}</div><button className="primary-button" onClick={backToHome}>На главную <Home size={18}/></button></main>}

      {!['setup','memorize','quiz','recall','memoryResult','result','review'].includes(page) && <nav className="mobile-bottom-nav" aria-label="Основное меню">
        {(['teacher','faculty_head','group_head'].includes(user.role) ? [
          ['students','Обучающиеся',GraduationCap, page === 'teacher', () => { setPage('teacher'); setTeacherSection('groups'); closeTeacherStudent(); }],
          ...(user.role === 'teacher' ? [['tests','Управление тестами',BookOpen, ['adminTests','admin','adminMemory','assignments'].includes(page), () => setPage('assignments')]] : []),
          ['more','Ещё',MoreHorizontal, ['assignments','settings','gradeScale','answerVisibility','guide','mobile'].includes(page), () => setTeacherMenuOpen(true)],
        ] : user.role === 'developer' ? [
          ['apk','APK',Upload, page === 'androidRelease', () => setPage('androidRelease')],
        ] : [
          ['home','Главная',Home, page === 'home', () => { setTab('tests'); setPage('home'); }],
          ['history','История',History, page === 'history', () => { setTab('history'); setPage('history'); }],
          ['profile','Профиль',GraduationCap, page === 'profile', () => setPage('profile')],
        ]).map(([id, label, Icon, active, action]) => <button key={id} ref={id === 'more' ? moreButtonRef : undefined} type="button" aria-haspopup={id === 'more' ? 'dialog' : undefined} aria-expanded={id === 'more' ? teacherMenuOpen : undefined} className={active ? 'active' : ''} aria-current={active && id !== 'more' ? 'page' : undefined} onClick={action}><span className="mobile-nav-icon"><Icon size={20}/></span><span>{label}</span></button>)}
      </nav>}
      {['teacher','faculty_head','group_head'].includes(user.role) && teacherMenuOpen && <div className="teacher-menu-overlay" onClick={() => setTeacherMenuOpen(false)}>
        <section className="teacher-menu-sheet" role="dialog" aria-modal="true" aria-labelledby="teacher-menu-title"
          onClick={event => event.stopPropagation()}
          onTouchStart={event => { menuTouchStart.current = event.touches[0].clientY; }}
          onTouchEnd={event => { if (menuTouchStart.current !== null && event.changedTouches[0].clientY - menuTouchStart.current > 80) setTeacherMenuOpen(false); menuTouchStart.current = null; }}>
          <div className="teacher-menu-handle"/>
          <div className="teacher-menu-heading"><h2 id="teacher-menu-title">Ещё</h2><button type="button" autoFocus aria-label="Закрыть меню" onClick={() => { setTeacherMenuOpen(false); moreButtonRef.current?.focus(); }}><X size={20}/></button></div>
          <div className="teacher-menu-items">{[
            ['departmentAnalytics','Аналитика',Target],
            ...(user.role !== 'teacher' ? [['assignments','Назначения тестов',Target]] : []), ...(user.role === 'teacher' ? [
            ['accessHeads','Подразделения',Settings], ['settings','Настройки',Settings],
            ['guide','Инструкция',CircleHelp]] : []), ['mobile','Мобильное приложение',Smartphone],
          ].map(([target, label, Icon]) => <button key={target} type="button" className={page === target || (target === 'settings' && ['gradeScale','answerVisibility'].includes(page)) ? 'active' : ''}
            onClick={() => { setPage(target); setTeacherMenuOpen(false); }}><span><Icon size={20}/></span>{label}<ChevronRight size={17}/></button>)}</div>
        </section>
      </div>}
      {page === 'history' && <HistoryPage history={history} topics={topicList} gradeScale={gradeScale} onStart={() => { setTab('tests'); setPage('home'); }}/>}
      </>}
      {authChecked && !user && page === 'mobile' && <MobileDownloads/>}
    </div>
  </div>;
}

function MemoryRecall({ challenge, step, memoryMode = 'memory', faces, plates, onToggle }) {
  const isFaces = step === 'faces';
  const selected = isFaces ? faces : plates;
  return <main className="memory-recall-layout">
    <div className="profile-breadcrumb"><span>Главная　/　Память</span><span>Личный кабинет</span></div>
    <div className="recall-title"><h1>{isFaces ? 'Какие лица вы видели?' : 'Какие номера вы видели?'}</h1><span>Выбрано {selected.length} из 5</span></div>
    <section className="recall-board" aria-label={isFaces ? 'Выбор лиц' : 'Выбор номеров'}>
      <div className={`recall-grid ${isFaces ? 'recall-grid-faces' : 'recall-grid-plates'}`}>
        {isFaces ? challenge.faces.map(face => <button key={face.id} type="button" className={`recall-tile ${faces.includes(face.id) ? 'selected' : ''}`} aria-label={`Лицо ${challenge.faces.indexOf(face) + 1}`} aria-pressed={faces.includes(face.id)} onClick={() => onToggle('face', face.id)}><FacePortrait face={face}/>{faces.includes(face.id) && <span className="recall-selected-mark" aria-hidden="true"><Check size={18}/></span>}</button>) : challenge.plates.map(plate => {
          const [letters, region] = plate.value.split(' ');
          return <button key={plate.id} type="button" className={`recall-tile ${plates.includes(plate.id) ? 'selected' : ''}`} aria-pressed={plates.includes(plate.id)} onClick={() => onToggle('plate', plate.id)}><span className="plate-card"><span className="plate-mark">●</span><strong>{letters}</strong><span className="plate-region">{region}<small>RUS</small></span></span>{plates.includes(plate.id) && <span className="recall-selected-mark" aria-hidden="true"><Check size={18}/></span>}</button>;
        })}
      </div>
    </section>
    <div className="recall-actions">
    </div>
  </main>;
}

function QuestionIllustration({ src }) {
  const [failed, setFailed] = useState(false);
  return <div className="question-illustration">
    {src && !failed ? <img src={src} alt="Иллюстрация к вопросу" onError={() => setFailed(true)}/> :
      <p role="status">Изображение недоступно. Сообщите преподавателю.</p>}
  </div>;
}

function MemoryGrade({ memory, scale }) {
  if (!memory) return null;
  const { correct, total } = memoryScore(memory.facesCorrect, memory.platesCorrect, true, 0);
  if (!total) return null;
  const percent = correct * 100 / total;
  return <div className="result-metric">
    <strong>Память</strong><span>{Math.round(percent)}%{scale ? ` · оценка ${gradeFor(percent, scale)}` : ''}</span>
    {memory.facesCorrect != null && <small>Лица · {memory.facesCorrect} / 5</small>}
    {memory.platesCorrect != null && <small>Автомобильные номера · {memory.platesCorrect} / 5</small>}
  </div>;
}

function HistoryPage({ history, topics, gradeScale, onStart }) {
  const rows = history.flatMap(entry => {
    const topic = topics.find(item => item.id === entry.topic);
    const rows = entry.topic ? [{ ...entry, key: `${entry.id}-topic`, title: topic?.title || entry.topic }] : [];
    if (entry.faces != null || entry.plates != null) {
      const faceTotal = entry.faces == null ? 0 : 5;
      const plateTotal = entry.plates == null ? 0 : 5;
      rows.push({
        ...entry, key: `${entry.id}-memory`, title: 'Память',
        mode: 'Проверка памяти', count: faceTotal + plateTotal,
        correct: (entry.faces ?? 0) + (entry.plates ?? 0), needsReview: false,
        detail: [
          entry.faces != null ? `Лица ${entry.faces}/${faceTotal}` : null,
          entry.plates != null ? `Номера ${entry.plates}/5` : null
        ].filter(Boolean).join(' · ')
      });
    }
    return rows;
  });
  return <main className="history-page history-layout">
    <div className="profile-breadcrumb"><span>История</span><span>Личный кабинет</span></div>
    <h1>История</h1>
    {rows.length ? <div className="history-table-wrap"><table className="history-table">
      <thead><tr><th>Дата</th><th>Тема</th><th>Режим</th><th>Результат</th><th>Оценка</th></tr></thead>
      <tbody>{rows.map(entry => {
        const percent = entry.count ? Math.round(entry.correct / entry.count * 100) : 0;
        const grade = entry.count > 0 && !entry.needsReview ? gradeFor(entry.correct * 100 / entry.count, gradeScale) : null;
        return <tr key={entry.key}><td>{entry.date}</td><td><strong>{entry.title}</strong>{entry.detail && <small className="history-memory-detail">{entry.detail}</small>}</td><td>{entry.mode}</td><td><strong className="history-percent">{percent}%</strong></td><td>{entry.needsReview ? 'На проверке' : grade ?? '—'}</td></tr>;
      })}</tbody>
    </table></div> : <div className="empty-history"><span><History size={25}/></span><strong>История пока пуста</strong><p>Завершите первый тест, и результат появится здесь.</p><button className="text-button" onClick={onStart}>Выбрать тему <ArrowRight size={16}/></button></div>}
    {history.length > 0 && <button className="history-cta" onClick={onStart}>Пройти новый тест <ArrowRight size={17}/></button>}
  </main>;
}

function ProfilePage({ user, history, topics, gradeScale, onLogout, onHistory }) {
  const scored = history.filter(item => item.topic && item.count > 0);
  const memory = history.filter(item => item.faces != null || item.plates != null);
  const average = (items, score) => items.length ? items.reduce((sum, item) => sum + score(item), 0) / items.length * 100 : null;
  const withGrade = percent => percent === null ? '—' : `${Math.round(percent)}%${gradeScale ? ` · оценка ${gradeFor(percent, gradeScale)}` : ''}`;
  const initials = user.displayName.trim().split(/\s+/).slice(0, 2).map(part => part[0]).join('').toLocaleUpperCase('ru');
  return <main className="profile-page profile-layout">
    <div className="profile-breadcrumb"><span>Профиль</span><span>Личный кабинет</span></div>
    <h1>Профиль</h1>
    <div className="profile-grid">
      <section className="profile-panel">
        <div className="profile-identity"><span className="profile-initials">{initials}</span><div><h2>{user.displayName}</h2><p>{{teacher: 'Ректор', faculty_head: 'Декан', group_head: 'Староста', developer: 'Разработчик', student: 'Обучающийся'}[user.role] || user.role}</p></div></div>
        {user.role === 'student' && <>
          <div className="profile-row"><span>Учебная группа</span><strong>{user.groupName || 'Без группы'}</strong></div>
          <h3>Средние результаты</h3>
          <div className="profile-row"><span>Память</span><strong>{withGrade(average(memory, item => ((item.faces ?? 0) + (item.plates ?? 0)) / (item.topic ? 10 : item.count)))}</strong></div>
          <div className="profile-row"><span>Тесты по темам</span><strong>{withGrade(average(scored, item => item.correct / item.count))}</strong></div>
          <button className="profile-settings-button" onClick={onHistory}>История тестов <ArrowRight size={16}/></button>
        </>}
        <footer className="profile-account-footer"><button className="profile-settings-button" onClick={onLogout}>Выйти из аккаунта</button></footer>
      </section>
    </div>
  </main>;
}

function AndroidReleasePage({ onLogout }) {
  const [file, setFile] = useState(null);
  const [busy, setBusy] = useState(false);
  const [message, setMessage] = useState('');
  async function publish(event) {
    event.preventDefault();
    if (!file || busy) return;
    if (file.size > 24 * 1024 * 1024 || !file.name.toLowerCase().endsWith('.apk')) {
      setMessage('Выберите файл .apk размером до 24 МиБ.');
      return;
    }
    const form = event.currentTarget;
    setBusy(true);
    setMessage('');
    try {
      const response = await fetch('/api/admin/android-release', {
        method: 'POST', headers: { 'Content-Type': 'application/vnd.android.package-archive' }, body: file
      });
      if (!response.ok) {
        const error = await response.json().catch(() => null);
        throw new Error(error?.message || `Ошибка загрузки (${response.status})`);
      }
      setMessage(`Опубликован ${file.name}. Файл доступен в разделе «Мобильное приложение».`);
      setFile(null);
      form.reset();
    } catch (error) { setMessage(error.message); }
    finally { setBusy(false); }
  }
  return <main className="mobile-download-page">
    <div className="profile-breadcrumb student-breadcrumb"><span>Мобильное приложение</span><span>Личный кабинет</span></div><h1>Кабинет разработчика</h1><h2>Публикация APK</h2>
    <p>Новая сборка заменит текущую версию для скачивания.</p>
    <form className="auth-form" onSubmit={publish}>
      <label>Файл Android до 24 МБ<input type="file" accept=".apk" required disabled={busy}
        onChange={event => { setFile(event.target.files[0]); setMessage(''); }}/></label>
      <button className="primary-button" disabled={!file || busy}>{busy ? 'Загрузка…' : 'Опубликовать APK'}</button>
    </form><p role="status">{message}</p><button className="profile-settings-button" onClick={onLogout}>Выйти из аккаунта</button>
  </main>;
}

function MobileDownloads() {
  const [published, setPublished] = useState(false);
  useEffect(() => {
    fetch('/api/mobile/android/status', { cache: 'no-store' }).then(response => response.json())
      .then(data => setPublished(data.published === true)).catch(() => {});
  }, []);
  return <main className="mobile-download-page">
    <span className="eyebrow muted">ПРАКТИКА НА ТЕЛЕФОНЕ</span>
    <h1>Мобильное приложение</h1>
    <p>Выберите версию для своего телефона.</p>
    <div className="mobile-download-list">{mobileDownloads.map(({ platform, description, url }) => {
      const available = Boolean(url && (/^https:\/\//i.test(url) || /^\/downloads\//.test(url)));
      return <section className="mobile-download-card" key={platform}>
        <span className="mobile-download-icon"><Smartphone size={24}/></span>
        <div><h2>{platform}</h2><p>{description}</p></div>
        {available ? <a className="mobile-download-action" href={platform === 'Android' && published ? '/api/mobile/android/download' : url}><Download size={17}/> Скачать</a> : <span className="mobile-download-pending">Скоро</span>}
      </section>;
    })}</div>
  </main>;
}

function TeacherAttemptList({ items, gradeScale, emptyTitle, emptyText, onDelete }) {
  const [deleting, setDeleting] = useState(null);
  async function remove(item) {
    if (!window.confirm(`Удалить результат «${item.topicTitle}» обучающегося «${item.studentName}»? Действие необратимо.`)) return;
    setDeleting(item.id);
    try { await onDelete(item.id); setReviewMessage('Результат удалён.'); }
    catch (error) { setReviewMessage(error.message || 'Не удалось удалить результат.'); }
    finally { setDeleting(null); }
  }
  const [reviewMessage, setReviewMessage] = useState('');
  const [reviewed, setReviewed] = useState({});
  async function review(id, index, correct) {
    try {
      await api.reviewAnswer(id, index, correct);
      setReviewed(old => ({ ...old, [`${id}:${index}`]: correct }));
      setReviewMessage('Ответ проверен. Обновите список для пересчёта результата.');
    } catch (error) { setReviewMessage(error.message); }
  }
  if (!items.length) return <div className="empty-history"><strong>{emptyTitle}</strong><p>{emptyText}</p></div>;
  return <div className="teacher-attempt-list">{reviewMessage && <p role="status">{reviewMessage}</p>}{items.map(item => {
    const answers = parseAnswerDetails(item.answerDetails);
    return <article className="teacher-attempt-card" key={item.id}>
      <div className="teacher-attempt-head"><div><strong>{item.studentName}</strong><span>{item.studentLogin || 'Старая попытка без профиля'}</span></div><time dateTime={item.completedAt}>{new Date(item.completedAt).toLocaleDateString('ru-RU', { month: 'long', year: 'numeric' })}</time></div>
      <div className="teacher-attempt-score"><b>{item.correctAnswers + answers.filter((answer, index) => answer.needsReview && reviewed[`${item.id}:${index}`] === true).length}<small> / {item.totalQuestions}</small></b><span>{item.topicTitle}</span><strong>{item.totalQuestions ? Math.round((item.correctAnswers + answers.filter((answer, index) => answer.needsReview && reviewed[`${item.id}:${index}`] === true).length) / item.totalQuestions * 100) : 0}%</strong></div>
      {gradeScale && item.topicId && item.totalQuestions > 0 && !answers.some(answer => answer.needsReview) && <div className="teacher-memory-score">Оценка: {gradeFor(item.correctAnswers * 100 / item.totalQuestions, gradeScale)}</div>}
      {(item.memoryFacesCorrect != null || item.memoryPlatesCorrect != null) && (() => {
        const memory = memoryScore(item.memoryFacesCorrect, item.memoryPlatesCorrect, item.topicId, item.totalQuestions);
        const percent = memory.total ? memory.correct * 100 / memory.total : null;
        return <div className="teacher-memory-score">Память: {percent === null ? '—' : `${Math.round(percent)}%`}{gradeScale && percent !== null ? ` · оценка ${gradeFor(percent, gradeScale)}` : ''} · лица {item.memoryFacesCorrect ?? '—'}/{memory.faceTotal || '—'} · номера {item.memoryPlatesCorrect ?? '—'}/{item.memoryPlatesCorrect == null ? '—' : 5}</div>;
      })()}
      <button type="button" className="teacher-student-delete" disabled={deleting !== null} onClick={() => remove(item)}>{deleting === item.id ? 'Удаление…' : 'Удалить результат'}</button>
      {answers.length > 0 && <details className="teacher-answer-details"><summary>Разбор по вопросам</summary>{answers.map((answer, index) => <div className="teacher-answer-row" key={index}><strong>{index + 1}. {answer.question}</strong><span className={answer.isCorrect ? 'answer-good' : 'answer-bad'}>Ответ обучающегося: {answer.yourAnswer || 'Нет ответа'}</span>{answer.needsReview && reviewed[`${item.id}:${index}`] === undefined ? <div><button onClick={() => review(item.id, index, true)}>Зачесть</button> <button onClick={() => review(item.id, index, false)}>Не зачесть</button></div> : !answer.isCorrect && !answer.needsReview && <small>Правильно: {answer.correctAnswer}</small>}</div>)}</details>}
    </article>;
  })}</div>;
}

function normalize(value) { return String(value || '').trim().toLocaleLowerCase('ru').replace(/[.,!?;:]+$/g, '').replace(/ё/g, 'е'); }
function sameSet(a, b) { return a.length === b.length && a.every(item => b.includes(item)); }
function parseAnswerDetails(value) {
  try {
    const parsed = JSON.parse(value || '[]');
    if (!Array.isArray(parsed)) return [];
    return parsed.map(item => ({
      question: item.question ?? item.Question ?? '',
      yourAnswer: item.yourAnswer ?? item.YourAnswer ?? '',
      correctAnswer: item.correctAnswer ?? item.CorrectAnswer ?? '',
      isCorrect: item.isCorrect ?? item.IsCorrect ?? false,
      needsReview: item.needsReview ?? item.NeedsReview ?? false,
    }));
  } catch { return []; }
}

class AppErrorBoundary extends React.Component {
  state = { failed: false };
  static getDerivedStateFromError() { return { failed: true }; }
  componentDidCatch(error) { console.error('Ошибка отображения приложения', error); }
  render() {
    if (this.state.failed) return <main className="auth-page" role="alert">
      <h1>Не удалось открыть страницу</h1>
      <p>Попробуйте вернуться к списку тестов.</p>
      <button className="primary-button" onClick={() => window.location.reload()}>Вернуться к тестам</button>
    </main>;
    return this.props.children;
  }
}

createRoot(document.getElementById('root')).render(<React.StrictMode><AppErrorBoundary><App/></AppErrorBoundary></React.StrictMode>);
