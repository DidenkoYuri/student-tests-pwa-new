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
  questions: (topicId, count) => request(`/topics/${encodeURIComponent(topicId)}/questions?count=${count}`),
  attempts: () => request('/attempts'),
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
