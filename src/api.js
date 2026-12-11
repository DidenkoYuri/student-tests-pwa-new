const API_BASE = import.meta.env.VITE_API_BASE || '';

async function request(path, options) {
  const response = await fetch(`${API_BASE}/api${path}`, {
    headers: { 'Content-Type': 'application/json', ...options?.headers },
    ...options,
  });
  if (!response.ok) throw new Error(`API ${response.status}`);
  return response.status === 204 ? null : response.json();
}

export const api = {
  topics: () => request('/topics'),
  memory: () => request('/memory-items'),
  me: () => request('/auth/me'),
  passwordPolicy: () => request('/auth/password-policy'),
  login: credentials => request('/auth/login', { method: 'POST', body: JSON.stringify(credentials) }),
  register: account => request('/auth/register', { method: 'POST', body: JSON.stringify(account) }),
  logout: () => request('/auth/logout', { method: 'POST' }),
  questions: (topicId, count) => request(`/topics/${encodeURIComponent(topicId)}/questions?count=${count}`),
  attempts: () => request('/attempts'),
  teacherAttempts: () => request('/teacher/attempts'),
  teacherStudents: () => request('/teacher/students'),
  saveAttempt: attempt => request('/attempts', { method: 'POST', body: JSON.stringify(attempt) }),
};

export function mapQuestion(dto) {
  return {
    type: dto.type,
    q: dto.text,
    hint: dto.hint,
    options: dto.options ?? [],
    answer: dto.correctAnswers ?? [],
    answerText: dto.acceptedTextAnswers ?? [],
    explanation: dto.explanation,
    imageUrl: dto.imageUrl,
  };
}
