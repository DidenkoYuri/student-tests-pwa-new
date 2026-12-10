import React from 'react';

const FACE_PROFILES = [
  ['#d39b78','#34231d','#263d52','short'],['#f0c6a5','#b55d34','#af7159','bun'],['#bd8061','#352d28','#4d5949','beard'],['#e1ad87','#1e1b1a','#14545b','long'],['#efc5a5','#98633f','#344d5c','curly'],
  ['#9a634a','#171514','#7b5367','short'],['#f1d0b1','#594431','#60745a','long'],['#c98e6a','#27201b','#334e70','beard'],['#e4b18e','#3d2923','#7c6a9c','bun'],['#aa7055','#211b18','#8b603c','curly'],
  ['#edc3a0','#9c6b42','#285c5c','short'],['#c18768','#4a3027','#544b77','long'],['#f2cdb0','#d3a76f','#485a72','curly'],['#89583f','#1a1715','#557468','beard'],['#d9a080','#36271f','#8a5368','bun'],
  ['#edc8a9','#5c4634','#536278','long'],['#b97d5c','#2d211b','#805946','short'],['#e8b99a','#a35e39','#3c6675','curly'],['#9b654c','#251c19','#69734e','beard'],['#f0c8aa','#403028','#754e77','bun'],
];

const pick = list => list[Math.floor(Math.random() * list.length)];
const shuffle = list => [...list].sort(() => Math.random() - 0.5);

export function createMemoryChallenge(pool) {
  const faces = pool?.faces?.length >= 20 ? shuffle(pool.faces).slice(0, 20) : FACE_PROFILES.map((profile, index) => ({
    id: `face-${index + 1}`,
    skin: profile[0], hair: profile[1], shirt: profile[2], style: profile[3], glasses: index % 6 === 4,
  }));
  const letters = ['А','В','Е','К','М','Н','О','Р','С','Т','У','Х'];
  const regions = ['50','52','54','66','72','77','78','86','97','99'];
  const plates = pool?.plates?.length >= 20 ? shuffle(pool.plates).slice(0, 20) : Array.from({ length: 20 }, (_, index) => ({
    id: `plate-${index + 1}`,
    value: `${pick(letters)}${Math.floor(100 + Math.random() * 900)}${pick(letters)}${pick(letters)} ${pick(regions)}`,
  }));
  return {
    faces: shuffle(faces), plates: shuffle(plates),
    targetFaces: shuffle(faces).slice(0, 5).map(item => item.id),
    targetPlates: shuffle(plates).slice(0, 5).map(item => item.id),
  };
}

export function FacePortrait({ face, className = '' }) {
  if (face.imageUrl) return <img className={`face-portrait ${className}`} src={face.imageUrl} alt="Портрет участника"/>;
  const hairShape = face.style === 'long'
    ? 'M25 67 Q15 18 60 17 Q106 18 95 71 L91 115 L29 115 Z'
    : face.style === 'bun'
      ? 'M28 66 Q19 21 59 19 Q99 20 92 69 L85 83 L36 83 Z M73 22 Q93 5 99 24 Q96 39 80 37 Z'
      : face.style === 'curly'
        ? 'M25 67 Q13 55 23 43 Q15 29 32 25 Q39 11 53 20 Q66 8 75 21 Q94 15 95 34 Q108 44 96 58 L91 72 L31 72 Z'
        : 'M25 68 Q17 22 58 18 Q99 20 94 67 L82 54 Q67 48 59 38 Q48 53 32 55 Z';
  return <svg className={`face-portrait ${className}`} viewBox="0 0 120 140" role="img" aria-label="Портрет участника">
    <defs><linearGradient id={`bg-${face.id}`} x2="0" y2="1"><stop stopColor="#e9e5e1"/><stop offset="1" stopColor="#d4d0cc"/></linearGradient></defs>
    <rect width="120" height="140" rx="12" fill={`url(#bg-${face.id})`}/>
    <path d="M8 140 Q13 103 43 99 L77 99 Q108 105 113 140Z" fill={face.shirt}/>
    <path d="M49 89 L71 89 L75 108 Q60 120 45 108Z" fill={face.skin}/>
    <path d={hairShape} fill={face.hair}/>
    <ellipse cx="34" cy="64" rx="7" ry="11" fill={face.skin}/><ellipse cx="86" cy="64" rx="7" ry="11" fill={face.skin}/>
    <path d="M35 44 Q59 31 84 44 L81 76 Q78 94 60 98 Q42 94 39 76Z" fill={face.skin}/>
    <path d="M43 58 Q50 54 55 58 M66 58 Q72 54 78 58" fill="none" stroke={face.hair} strokeWidth="2.5" strokeLinecap="round"/>
    <ellipse cx="50" cy="64" rx="2.4" ry="2.8" fill="#26333a"/><ellipse cx="71" cy="64" rx="2.4" ry="2.8" fill="#26333a"/>
    <path d="M60 66 L56 77 Q60 80 64 77" fill="none" stroke="#9b6552" strokeWidth="1.7" strokeLinecap="round"/>
    <path d="M51 85 Q60 91 70 84" fill="none" stroke="#8e5148" strokeWidth="2" strokeLinecap="round"/>
    {face.style === 'beard' && <path d="M41 78 Q42 101 60 103 Q78 100 80 78 Q72 87 60 86 Q49 87 41 78Z" fill={face.hair} opacity=".88"/>}
    {face.glasses && <g fill="none" stroke="#37434a" strokeWidth="2.2"><rect x="40" y="58" width="19" height="14" rx="5"/><rect x="62" y="58" width="19" height="14" rx="5"/><path d="M59 63h3M40 63l-4-2M81 63l4-2"/></g>}
  </svg>;
}

export function formatCountdown(totalSeconds) {
  const minutes = Math.floor(totalSeconds / 60).toString().padStart(2, '0');
  const seconds = (totalSeconds % 60).toString().padStart(2, '0');
  return `${minutes}:${seconds}`;
}
