'use strict';
// icones.js : en premier. Le jeu d'icônes du logiciel (dessiné pour lui : traits fins, une seule couleur, celle du texte).
//
// Le reste du code continue d'écrire ses textes avec un petit signe devant (« 🚪 Sortir ») : c'est lisible dans le code.
// À l'affichage, chaque signe connu est remplacé par l'icône dessinée ici. Un signe inconnu reste tel quel.

const DESSINS = {
  key: '<circle cx="8" cy="15.5" r="4.5"/><path d="M11.2 12.3 20 3.5M16.5 7l3 3M13.8 9.7l2 2"/>',
  alert: '<path d="M12 3.5 21.5 20h-19z"/><path d="M12 10v4.5M12 17.4v.1"/>',
  check: '<path d="M4.5 12.5 10 18 19.5 6.5"/>',
  'check-circle': '<circle cx="12" cy="12" r="9"/><path d="M8 12.3l3 3 5-6"/>',
  'check-square': '<rect x="4" y="4" width="16" height="16" rx="2.5"/><path d="M8 12.3l3 3 5-6"/>',
  square: '<rect x="4" y="4" width="16" height="16" rx="2.5"/>',
  x: '<path d="M6 6l12 12M18 6 6 18"/>',
  'x-circle': '<circle cx="12" cy="12" r="9"/><path d="M9 9l6 6M15 9l-6 6"/>',
  door: '<path d="M10 3.5H5.5v17H10"/><path d="M10 12h10.5M16.5 7.5 21 12l-4.5 4.5"/>',
  coin: '<circle cx="12" cy="12" r="8.5"/><path d="M15 9.5c-.5-1-1.6-1.6-3-1.6-1.7 0-3 .9-3 2.1 0 2.8 6 1.2 6 4 0 1.200-1.300 2.100-3 2.100-1.400 0-2.500-.600-3-1.600M12 6v1.900M12 16.100V18"/>',
  cash: '<rect x="2.5" y="6.5" width="19" height="11" rx="1.5"/><circle cx="12" cy="12" r="2.5"/><path d="M6 12h.1M18 12h.1"/>',
  skull: '<path d="M12 3.5c-4.700 0-8 3.200-8 7.300 0 2.500 1.200 4.300 3 5.400v3.300h10v-3.300c1.800-1.100 3-2.900 3-5.400 0-4.100-3.300-7.300-8-7.300z"/><circle cx="9" cy="11.500" r="1.400"/><circle cx="15" cy="11.500" r="1.400"/><path d="M10.500 19.500v-2M13.500 19.500v-2"/>',
  'arrow-right': '<path d="M4 12h15.5M13.5 6l6 6-6 6"/>',
  'arrow-up': '<path d="M12 19.500V4.500M6 10.500l6-6 6 6"/>',
  'arrow-down': '<path d="M12 4.500v15M6 13.500l6 6 6-6"/>',
  'arrows-lr': '<path d="M4 8h15M15.500 4.500 19 8l-3.500 3.500M20 16H5M8.500 12.500 5 16l3.500 3.500"/>',
  star: '<path d="M12 3.300l2.600 5.500 6 .800-4.400 4.200 1.100 6-5.300-2.900-5.300 2.900 1.100-6-4.400-4.200 6-.800z"/>',
  camera: '<path d="M3.500 8.500h3.700l1.600-2.500h6.400l1.600 2.500h3.700v10.500h-17z"/><circle cx="12" cy="13.300" r="3.300"/>',
  backpack: '<path d="M6 10a6 6 0 0 1 12 0v10.500H6z"/><path d="M9.500 4.500v-1h5v1M9 13.500h6V17H9z"/>',
  box: '<path d="M3.500 7.500 12 3.500l8.500 4v9L12 20.500l-8.500-4z"/><path d="M3.500 7.500 12 11.500l8.500-4M12 11.500v9"/>',
  lifebuoy: '<circle cx="12" cy="12" r="9"/><circle cx="12" cy="12" r="3.500"/><path d="M5.600 5.600l3.900 3.900M14.500 14.500l3.900 3.900M18.400 5.600l-3.900 3.900M9.500 14.500l-3.900 3.900"/>',
  compass: '<circle cx="12" cy="12" r="9"/><path d="M15.800 8.200l-2 5.600-5.600 2 2-5.600z"/>',
  lock: '<rect x="5" y="10.500" width="14" height="10" rx="1.500"/><path d="M8 10.500v-3a4 4 0 0 1 8 0v3M12 14.500v2"/>',
  clipboard: '<rect x="5" y="4.500" width="14" height="16" rx="1.500"/><path d="M9 4.500V3h6v1.500M8.500 10h7M8.500 13.500h7M8.500 17h4"/>',
  gift: '<rect x="3.500" y="8" width="17" height="4" rx="1"/><path d="M5 12v8.500h14V12M12 8v12.500M12 8C10 8 7.500 7 7.500 5.300c0-1.100.9-1.800 1.900-1.800C11 3.500 12 5.500 12 8zm0 0c2 0 4.500-1 4.500-2.700 0-1.100-.9-1.800-1.900-1.800C13 3.500 12 5.500 12 8z"/>',
  pin: '<path d="M12 21.500s7-6.300 7-11.500a7 7 0 0 0-14 0c0 5.200 7 11.500 7 11.500z"/><circle cx="12" cy="10" r="2.500"/>',
  map: '<path d="M3.500 6.500 9 4l6 2.500L20.500 4v13.500L15 20l-6-2.500L3.500 20z"/><path d="M9 4v13.500M15 6.500V20"/>',
  users: '<circle cx="9" cy="8.500" r="3.300"/><path d="M2.500 19.500c.4-3.300 3.100-5.500 6.500-5.500s6.100 2.200 6.500 5.500M15.500 5.500a3.300 3.300 0 0 1 0 6M17.500 14.300c2.200.600 3.700 2.500 4 5.200"/>',
  bullet: '<path d="M9 21V10.500c0-3 1.300-5.500 3-7.500 1.700 2 3 4.500 3 7.500V21z"/><path d="M9 17h6M9 12h6"/>',
  play: '<path d="M7.500 4.500v15l12-7.500z"/>',
  bulb: '<path d="M9 17.500h6M10 20.500h4M8.500 14.500C7 13.300 6 11.600 6 9.500a6 6 0 0 1 12 0c0 2.100-1 3.800-2.500 5z"/>',
  store: '<path d="M4 9.500 5.500 4h13L20 9.500M4 9.500a2.700 2.700 0 0 0 5.300 0 2.700 2.700 0 0 0 5.400 0 2.700 2.700 0 0 0 5.300 0M5.500 12v8.500h13V12M10 20.500v-5h4v5"/>',
  help: '<circle cx="12" cy="12" r="9"/><path d="M9.300 9.300a2.800 2.800 0 1 1 4.200 2.400c-.9.600-1.500 1.100-1.500 2.300M12 17.300v.1"/>',
  refresh: '<path d="M20 12a8 8 0 0 1-14.300 4.900M4 12a8 8 0 0 1 14.300-4.900M18.500 3v4.500H14M5.500 21v-4.500H10"/>',
  home: '<path d="M3.500 11.500 12 4l8.500 7.500M5.500 10v10.500h13V10M10 20.500v-6h4v6"/>',
  book: '<path d="M5 4.500h11.500A2.500 2.500 0 0 1 19 7v13.500H7.500A2.500 2.500 0 0 1 5 18z"/><path d="M5 18a2.500 2.500 0 0 1 2.500-2.500H19M9 8.500h6"/>',
  notebook: '<rect x="5.500" y="3.500" width="13.500" height="17" rx="1.500"/><path d="M9 3.500v17M3.500 7.500h2M3.500 12h2M3.500 16.500h2M12 8h4M12 11.500h4"/>',
  target: '<circle cx="12" cy="12" r="9"/><circle cx="12" cy="12" r="5"/><circle cx="12" cy="12" r="1"/>',
  phone: '<rect x="7" y="2.500" width="10" height="19" rx="2"/><path d="M11 18h2"/>',
  skip: '<path d="M5 5v14l10-7zM19 5v14"/>',
  maximize: '<path d="M4 9V4h5M20 9V4h-5M4 15v5h5M20 15v5h-5"/>',
  frame: '<path d="M4 9V4h5M20 9V4h-5M4 15v5h5M20 15v5h-5"/><rect x="9" y="9" width="6" height="6" rx="1"/>',
  plus: '<path d="M12 5v14M5 12h14"/>',
  minus: '<path d="M5 12h14"/>',
  search: '<circle cx="10.500" cy="10.500" r="6.500"/><path d="M15.500 15.500l5 5"/>',
  chart: '<path d="M4 20.500h16.500M7.500 17v-6M12 17V6M16.500 17V8"/>',
  med: '<rect x="3.500" y="5" width="17" height="14" rx="2"/><path d="M12 8.500v7M8.500 12h7"/>',
  'chevron-down': '<path d="M6 9.500l6 6 6-6"/>',
  'chevron-up': '<path d="M6 14.500l6-6 6 6"/>',
  'chevron-left': '<path d="M14.500 6l-6 6 6 6"/>',
  'chevron-right': '<path d="M9.500 6l6 6-6 6"/>',
  hand: '<path d="M8 12.500v-7a1.500 1.500 0 0 1 3 0V11M11 10.500v-6a1.500 1.500 0 0 1 3 0v6M14 10.500V6a1.500 1.500 0 0 1 3 0v8.500c0 3.500-2.300 6-5.500 6-2.500 0-3.900-1.100-5.200-3.300L4 13.500a1.400 1.400 0 0 1 2.400-1.400L8 14.500"/>',
  satellite: '<path d="M9.500 9.500l5 5M8 11 3.500 6.500l3-3L11 8M13 16l4.500 4.500 3-3L16 13M14.500 6.500l3 3M6.500 14.500a3.500 3.500 0 0 0 3 3M4 15a6.500 6.500 0 0 0 5 5"/>',
  sun: '<circle cx="12" cy="12" r="4"/><path d="M12 2.500V5M12 19v2.500M2.500 12H5M19 12h2.500M5.300 5.300l1.800 1.800M16.900 16.900l1.800 1.800M18.700 5.300l-1.800 1.800M7.100 16.900l-1.800 1.800"/>',
  moon: '<path d="M20 14.500A8.500 8.500 0 1 1 9.500 4 7 7 0 0 0 20 14.500z"/>',
  monitor: '<rect x="3" y="4.500" width="18" height="12" rx="1.500"/><path d="M8.500 20.500h7M12 16.500v4"/>',
  barrel: '<ellipse cx="12" cy="6" rx="6.500" ry="2.500"/><path d="M5.500 6v12c0 1.400 2.900 2.500 6.500 2.500s6.500-1.100 6.500-2.500V6M5.500 12c0 1.400 2.900 2.500 6.500 2.500s6.500-1.100 6.500-2.500"/>',
  clock: '<circle cx="12" cy="12" r="9"/><path d="M12 7v5.300l3.500 2"/>',
  hourglass: '<path d="M6.500 3.500h11M6.500 20.500h11M7.500 3.500c0 4 4.500 5.500 4.500 8.500s-4.500 4.500-4.500 8.500M16.500 3.500c0 4-4.500 5.500-4.500 8.500s4.500 4.500 4.500 8.500"/>',
  tag: '<path d="M3.500 12.500v-8h8l9 9-8 8z"/><circle cx="8" cy="9" r="1.300"/>',
  undo: '<path d="M9 7 4.500 11.500 9 16M4.500 11.500H14a4.500 4.500 0 0 1 0 9h-3"/>',
  dice: '<rect x="4" y="4" width="16" height="16" rx="2.500"/><path d="M8.500 8.500v.1M15.500 8.500v.1M12 12v.1M8.500 15.500v.1M15.500 15.500v.1"/>',
  locate: '<circle cx="12" cy="12" r="6.500"/><circle cx="12" cy="12" r="1.500"/><path d="M12 2.500v3M12 18.500v3M2.500 12h3M18.500 12h3"/>',
  layers: '<path d="M12 3 21 8l-9 5-9-5zM3 12l9 5 9-5M3 16l9 5 9-5"/>',
  menu: '<path d="M4 6.500h16M4 12h16M4 17.500h16"/>',
  bot: '<rect x="4.500" y="8" width="15" height="11.500" rx="2"/><path d="M12 8V4.500M12 4.500h.1M9 13v1.500M15 13v1.500M2.500 12.500v3M21.500 12.500v3"/>',
  wrench: '<path d="M14.500 6.500a4.500 4.500 0 0 0-6 5.700L3.500 17.200l3.300 3.300 5-5a4.500 4.500 0 0 0 5.700-6l-3 3-2.500-.500-.500-2.500z"/>',
  megaphone: '<path d="M4 9.500v5h3.500L15 19V5L7.500 9.500zM18 9a4 4 0 0 1 0 6M8 14.500l1.500 5H12"/>',
  globe: '<circle cx="12" cy="12" r="9"/><path d="M3 12h18M12 3c2.500 2.500 3.800 5.500 3.800 9s-1.300 6.500-3.800 9c-2.500-2.500-3.800-5.500-3.800-9S9.500 5.500 12 3z"/>',
  gear: '<circle cx="12" cy="12" r="3.200"/><circle cx="12" cy="12" r="6.800"/><path d="M12 2.800v2.400M12 18.800v2.400M2.800 12h2.400M18.800 12h2.400M5.500 5.500l1.700 1.700M16.800 16.800l1.700 1.700M18.500 5.500l-1.700 1.700M7.200 16.800l-1.700 1.700"/>',
  dot: '<circle cx="12" cy="12" r="6" fill="currentColor" stroke="none"/>',
};

// Le signe écrit dans le code → l'icône dessinée (et, pour quelques-uns, une couleur qui a un sens).
const SIGNES = {
  '🔑': 'key or', '⚠': 'alert orange', '✓': 'check', '✔': 'check', '✅': 'check-circle vert', '☑': 'check-square', '☐': 'square',
  '🚪': 'door', '💰': 'coin', '💵': 'cash', '💀': 'skull', '➜': 'arrow-right', '👉': 'arrow-right', '⭐': 'star or', '📷': 'camera', '📸': 'camera',
  '✗': 'x', '✕': 'x', '❌': 'x-circle rouge', '🎒': 'backpack', '📦': 'box', '🛟': 'lifebuoy', '🧭': 'compass', '🔒': 'lock', '📋': 'clipboard',
  '🎁': 'gift', '📍': 'pin', '📌': 'pin', '🗺': 'map', '👥': 'users', '🔫': 'bullet', '▶': 'play', '🧠': 'bulb', '🤝': 'store', '❓': 'help', '❔': 'help',
  '⇄': 'arrows-lr', '↻': 'refresh', '🔄': 'refresh', '🏠': 'home', '📒': 'notebook', '📖': 'book', '🎯': 'target', '📱': 'phone', '⏭': 'skip',
  '⛶': 'maximize', '➕': 'plus', '＋': 'plus', '🔎': 'search', '📊': 'chart', '💊': 'med', '▾': 'chevron-down', '✋': 'hand', '🛰': 'satellite',
  '🔴': 'dot rouge', '🟢': 'dot vert', '🟠': 'dot orange', '☀': 'sun', '🌙': 'moon', '🖥': 'monitor', '🛢': 'barrel', '⏱': 'clock', '🕐': 'clock',
  '⏳': 'hourglass', '▣': 'frame', '🏷': 'tag', '↩': 'undo', '🎲': 'dice', '◎': 'locate', '☰': 'layers', '🤖': 'bot', '🛠': 'wrench', '📣': 'megaphone',
  '⬆': 'arrow-up', '⬇': 'arrow-down', '🌐': 'globe', '⚙': 'gear',
};
const RE_SIGNE = new RegExp('(' + Object.keys(SIGNES).sort((a, b) => b.length - a.length).map(k => k.replace(/[.*+?^${}()|[\]\\]/g, '\\$&')).join('|') + ')\\uFE0F?');
const RE_SIGNES = new RegExp(RE_SIGNE.source, 'g');
const NS_SVG = 'http://www.w3.org/2000/svg';

// Les dessins sont posés une seule fois dans la page ; chaque icône n'est ensuite qu'un renvoi vers son dessin.
document.body.insertAdjacentHTML('afterbegin', '<svg xmlns="' + NS_SVG + '" width="0" height="0" style="position:absolute" aria-hidden="true" id="dessins">'
  + Object.keys(DESSINS).map(n => '<symbol id="i-' + n + '" viewBox="0 0 24 24">' + DESSINS[n] + '</symbol>').join('') + '</svg>');

// Une icône, par son nom (« door », « key or »…).
function ic(nom, classe) {
  const [dessin, couleur] = nom.split(' ');
  const e = document.createElementNS(NS_SVG, 'svg'), u = document.createElementNS(NS_SVG, 'use');
  e.setAttribute('class', 'ic' + (couleur ? ' ' + couleur : '') + (classe ? ' ' + classe : ''));
  e.setAttribute('aria-hidden', 'true');
  u.setAttribute('href', '#i-' + dessin);
  e.append(u);
  return e;
}
// Un texte dont les signes connus deviennent des icônes : renvoie le texte tel quel s'il n'en a pas, sinon la liste des morceaux.
function avecIcones(texte) {
  if (texte.length === 1) { const seul = { '×': 'x', '‹': 'chevron-left', '›': 'chevron-right' }[texte]; if (seul) return ic(seul); }
  if (!RE_SIGNE.test(texte)) return texte;
  const l = []; let i = 0;
  RE_SIGNES.lastIndex = 0;
  for (let m; (m = RE_SIGNES.exec(texte));) {
    if (m.index > i) l.push(texte.slice(i, m.index));
    l.push(ic(SIGNES[m[1]]));
    i = m.index + m[0].length;
  }
  if (i < texte.length) l.push(texte.slice(i));
  return l;
}
// Le nom du dessin d'un signe (« 💰 » → « coin »), ou rien si le signe n'a pas de dessin.
const nomIcone = signe => { const n = SIGNES[String(signe || '').replace('\uFE0F', '')]; return n ? n.split(' ')[0] : null; };
// Une icône posée sur la carte (dans une marque) : même dessin, taille et couleur données, centrée en (x, y).
function icCarte(nom, taille, couleur, x, y) {
  const u = document.createElementNS(NS_SVG, 'use'), t = taille || 13;
  u.setAttribute('href', '#i-' + (nom || 'box')); u.setAttribute('class', 'icm');
  u.setAttribute('x', (x || 0) - t / 2); u.setAttribute('y', (y || 0) - t / 2); u.setAttribute('width', t); u.setAttribute('height', t);
  u.setAttribute('stroke', couleur || '#fff');
  return u;
}
