const API_BASE = import.meta.env.VITE_API_BASE || '';

async function request(path, options) {
  const response = await fetch(`${API_BASE}/api${path}`, {
    credentials: 'include',
    headers: { 'Content-Type': 'application/json', ...options?.headers },
    ...options,
  });
  if (!response.ok) {
    const error = await response.json().catch(() => null);
    const failure = new Error(error?.message || `API ${response.status}`);
    failure.status = response.status;
    throw failure;
  }
  return response.status === 204 ? null : response.json();
}

export const api = {
  startSecureQuiz: (id, count) => request(`/secure-quiz/${encodeURIComponent(id)}/start`, { method: 'POST', body: JSON.stringify({ count }) }),
  finishSecureQuiz: (sessionId, answers) => request('/secure-quiz/finish', { method: 'POST', body: JSON.stringify({ sessionId, answers }) }),
  secureQuizReview: sessionId => request(`/secure-quiz/${encodeURIComponent(sessionId)}/review`),
  answerVisibility: () => request('/answer-visibility'),
  answerVisibilitySettings: () => request('/answer-visibility/settings'),
  saveAnswerVisibility: (allowed, clearOverrides = false) => request('/answer-visibility/settings', { method: 'PUT', body: JSON.stringify({ allowed, clearOverrides }) }),
  saveStudentAnswerVisibility: (id, allowed) => request(`/answer-visibility/students/${encodeURIComponent(id)}`, { method: 'PUT', body: JSON.stringify({ allowed }) }),
  gradeScale: () => request('/grade-scale'),
  saveGradeScale: scale => request('/grade-scale', { method: 'PUT', body: JSON.stringify(scale) }),
  deleteGroup: id => request('/teacher/invitations/' + id + '/group', { method: 'DELETE' }),
  groupCode: id => request('/teacher/invitations/' + id + '/code'),
  setGroupCode: (id, code) => request('/teacher/invitations/' + encodeURIComponent(id) + '/code', { method: 'PUT', body: JSON.stringify({ code }) }),
  groupStudents: id => request('/teacher/invitations/' + encodeURIComponent(id) + '/students'),
  renameGroup: (id, name) => request('/teacher/invitations/' + encodeURIComponent(id) + '/name', { method: 'PUT', body: JSON.stringify({ name }) }),
  availableStudents: () => request('/teacher/invitations/available-students'),
  addGroupStudent: (id, student) => request('/teacher/invitations/' + encodeURIComponent(id) + '/students/' + encodeURIComponent(student), { method: 'PUT' }),
  removeGroupStudent: (id, student) => request('/teacher/invitations/' + encodeURIComponent(id) + '/students/' + encodeURIComponent(student), { method: 'DELETE' }),
  invitations: () => request('/teacher/invitations'),
  issueInvitations: batch => request('/teacher/invitations', { method: 'POST', body: JSON.stringify(batch) }),
  revokeInvitation: id => request('/teacher/invitations/' + id, { method: 'DELETE' }),
  topics: () => request('/topics'),
  memory: () => request('/memory-items'),
  adminMemory: () => request('/admin/memory'),
  addMemoryPlate: value => request('/admin/memory/plates', { method: 'POST', body: JSON.stringify({ value }) }),
  addMemoryFace: file => {
    const body = new FormData();
    body.append('image', file);
    return fetch(`${API_BASE}/api/admin/memory/faces`, { method: 'POST', body }).then(async response => {
      if (!response.ok) throw new Error((await response.json().catch(() => null))?.message || `API ${response.status}`);
      return response.json();
    });
  },
  deleteMemoryItem: (kind, id) => request(`/admin/memory/${kind}/${encodeURIComponent(id)}`, { method: 'DELETE' }),
  me: () => request('/auth/me'),
  passwordPolicy: () => request('/auth/password-policy'),
  login: credentials => request('/auth/login', { method: 'POST', body: JSON.stringify(credentials) }),
  register: account => request('/auth/register', { method: 'POST', body: JSON.stringify(account) }),
  logout: () => request('/auth/logout', { method: 'POST' }),
  questions: (topicId, count) => request(`/topics/${encodeURIComponent(topicId)}/questions${count == null ? '' : `?count=${count}`}`),
  attempts: () => request('/attempts'),
  teacherAttempts: () => request('/teacher/attempts'),
  teacherReviewQueue: () => request('/teacher/review-queue'),
  deleteTeacherAttempt: id => request(`/teacher/attempts/${id}`, { method: 'DELETE' }),
  reviewAnswer: (id, index, isCorrect) => request(`/teacher/attempts/${id}/review`, { method: 'POST', body: JSON.stringify({ index, isCorrect }) }),
  teacherStudents: () => request('/teacher/students'),
  departmentAnalytics: days => request('/teacher/analytics?days=' + encodeURIComponent(days)),
  setStudentGroup: (id, groupId) => request('/teacher/students/' + encodeURIComponent(id) + '/group', { method: 'PUT', body: JSON.stringify({ groupId }) }),
  teacherStudentAttempts: studentId => request(`/teacher/students/${encodeURIComponent(studentId)}/attempts`),
  deleteTeacherStudent: studentId => request(`/teacher/students/${encodeURIComponent(studentId)}`, { method: 'DELETE' }),
  adminTopics: () => request('/admin/topics'),
  createTopic: topic => request('/admin/topics', { method: 'POST', body: JSON.stringify(topic) }),
  uploadQuestionImage: file => {
    const body = new FormData();
    body.append('image', file);
    return fetch(`${API_BASE}/api/admin/question-images`, { method: 'POST', body }).then(async response => {
      if (!response.ok) throw new Error((await response.json().catch(() => null))?.message || `API ${response.status}`);
      return response.json();
    });
  },
  updateTopic: (topicId, topic) => request(`/admin/topics/${encodeURIComponent(topicId)}`, { method: 'PUT', body: JSON.stringify(topic) }),
  archiveTopic: topicId => request(`/admin/topics/${encodeURIComponent(topicId)}`, { method: 'DELETE' }),
  deleteTopicPermanently: topicId => request(`/admin/topics/${encodeURIComponent(topicId)}/permanent`, { method: 'DELETE' }),
  restoreTopic: topicId => request(`/admin/topics/${encodeURIComponent(topicId)}/restore`, { method: 'POST' }),
  saveAttempt: attempt => request('/attempts', { method: 'POST', body: JSON.stringify(attempt) }),
  sendAttemptOnExit: attempt => fetch(`${API_BASE}/api/attempts`, {
    method: 'POST', headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify(attempt), keepalive: true
  }).catch(() => {}),
};

export function mapQuestion(dto) {
  return {
    type: dto.type,
    q: dto.text,
    hint: dto.hint,
    options: dto.options ?? [],
    answer: dto.correctAnswers ?? [],
    answerText: dto.acceptedTextAnswers ?? [],
    definitions: dto.definitions ?? null,
    gapCount: dto.gapCount ?? 0,
    explanation: dto.explanation,
    imageUrl: dto.imageUrl?.startsWith('/uploads/') ? `${API_BASE}/api${dto.imageUrl}` : dto.imageUrl,
  };
}

Object.assign(api, {
  assignments: () => request('/assignments'),
  teacherAssignments: () => request('/teacher/assignments'),
  createAssignment: value => request('/teacher/assignments', { method: 'POST', body: JSON.stringify(value) }),
  deleteAssignment: id => request('/teacher/assignments/' + encodeURIComponent(id), { method: 'DELETE' }),
  updateAssignmentLimit: (id, maxAttempts) => request('/teacher/assignments/' + encodeURIComponent(id) + '/attempt-limit', { method: 'PUT', body: JSON.stringify({ maxAttempts }) }),
  updateAssignmentCount: (id, count) => request('/teacher/assignments/' + encodeURIComponent(id) + '/question-count', { method: 'PUT', body: JSON.stringify({ count }) }),
  finishMemoryAssignment: (id, facesCorrect, platesCorrect) => request('/assignments/memory/' + id + '/finish', { method: 'POST', body: JSON.stringify({ facesCorrect, platesCorrect }) }),
  startAssignment: id => request('/assignments/' + id + '/start', { method: 'POST' }),
  checkpoint: (id, answers) => request('/assignments/sessions/' + id + '/checkpoint', { method: 'PUT', body: JSON.stringify({ answers }) }),
  monitor: id => request('/teacher/assignments/' + id + '/monitor'),
  resumeAssignment: id => request('/teacher/assignments/sessions/' + id + '/resume', { method: 'POST' }),
  analytics: () => request('/teacher/assignments/analytics'),
});

api.pauseAssignment = id => request('/teacher/assignments/sessions/' + id + '/pause', { method: 'POST' });

api.memorySettings = () => request('/memory-settings');
api.saveMemorySettings = enabled => request('/admin/memory/settings', { method: 'PUT', body: JSON.stringify({ enabled }) });
api.heads = () => request('/teacher/heads');
api.createHead = value => request('/teacher/heads', { method: 'POST', body: JSON.stringify(value) });
api.deleteHead = id => request('/teacher/heads/' + encodeURIComponent(id), { method: 'DELETE' });
api.headGroups = (id, groupIds) => request('/teacher/heads/' + id + '/groups', { method: 'PUT', body: JSON.stringify({ groupIds }) });
api.faculties = () => request('/teacher/faculties');
api.saveFaculty = (id, value) => request('/teacher/faculties' + (id ? '/' + id : ''), { method: id ? 'PUT' : 'POST', body: JSON.stringify(value) });
api.deleteFaculty = id => request('/teacher/faculties/' + id, { method: 'DELETE' });
