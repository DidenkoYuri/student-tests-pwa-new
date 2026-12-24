export function memoryScore(faces, plates, topicId, questionCount) {
  const faceTotal = faces == null ? 0 : topicId ? 5 : questionCount;
  const plateTotal = plates == null ? 0 : 5;
  return { correct: (faces ?? 0) + (plates ?? 0), total: faceTotal + plateTotal, faceTotal };
}
