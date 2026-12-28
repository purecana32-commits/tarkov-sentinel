'use strict';
// marques.js : tout ce qui se pose sur la carte (sorties, quêtes, clés, dangers, butin, toi)
// et la bulle qui s'ouvre quand on touche une marque.

// ---------- Marques sur la carte ----------
function marque(x, z, classe, ...enfants) {
  const [u, v] = versCarte(x, z), k = W ? vue.w / W : 1;
  const g = s('g', { class: 'm ' + classe, transform: 'translate(' + u + ' ' + v + ') scale(' + k * GROS + ')' }, ...enfants);
  g.dataset.u = u; g.dataset.v = v;
  return g;
}
// Étiquette bien lisible : texte blanc sur fond sombre, avec un bord de couleur.
const toile = document.createElement('canvas').getContext('2d'), largeurs = new Map();
function largeurTexte(t, police) {
  police = police || '700 13px';
  const cle = police + '|' + t;
  if (!largeurs.has(cle)) { toile.font = police + ' "Segoe UI", system-ui, sans-serif'; largeurs.set(cle, toile.measureText(t).width); }
  return largeurs.get(cle);
}

// Quand deux noms se marchent dessus, on garde le plus important :
// toi, puis les sorties, les quêtes, les transits, et enfin les noms de lieux.
const RANG = { joueur: 0, sortie: 1, quete: 2, transit: 3, cle: 4, repere: 5 };
const ICONE = { joueur: [-18, -18, 18, 18], sortie: [-15, -15, 15, 15], quete: [-11, -30, 11, 2], transit: [-13, -13, 13, 13], cle: [-9, -9, 9, 9] };
function desencombrer() {
  if (!W || !C) return;
  const k = vue.w / W, e = GROS, pris = [], vueLoin = marques.classList.contains('loinVue');
  const libre = r => !pris.some(b => r[0] < b[2] && r[2] > b[0] && r[1] < b[3] && r[3] > b[1]);
  const liste = [];
  for (const m of marques.querySelectorAll('.m')) {
    const type = Object.keys(RANG).find(t => m.classList.contains(t));
    if (type) liste.push({ m, type, x: m.dataset.u / k, y: m.dataset.v / k, loin: m.classList.contains('loin') ? 1 : 0 });
  }
  liste.sort((a, b) => RANG[a.type] - RANG[b.type] || a.loin - b.loin);
  for (const o of liste) { const i = ICONE[o.type]; if (i) pris.push([o.x + i[0] * e, o.y + i[1] * e, o.x + i[2] * e, o.y + i[3] * e]); }
  const boite = (o, demi, haut, bas) => [o.x - demi * e, o.y + haut * e, o.x + demi * e, o.y + bas * e];
  for (const o of liste) {
    if (o.type === 'joueur') { pris.push(boite(o, 16, 19, 34)); continue; }
    if (o.type === 'sortie') {
      const et = o.m.querySelector('.etiq'); if (!et) continue;
      // Téléphone : pas de nom de sortie (sauf celle où tu vas), à moins de zoomer de près. On touche le rond pour lire le nom.
      if (PETIT.matches && (vueLoin || k > 0.7) && !o.m.querySelector('.viser')) { et.classList.add('cache'); continue; }
      const demi = (+et.dataset.l || largeurTexte(et.textContent) + 16) / 2;
      let place = null;
      for (const dy of [0, -57]) { const r = boite(o, demi, 18.5 + dy, 38.5 + dy); if (libre(r)) { place = [dy, r]; break; } }
      et.classList.toggle('cache', !place);
      if (place) { et.setAttribute('transform', 'translate(0 ' + place[0] + ')'); pris.push(place[1]); }
      continue;
    }
    if (o.type === 'repere') {
      if (vueLoin) continue;
      const t = o.m.querySelector('text');
      const r = boite(o, (largeurTexte(t.textContent, '600 12.5px') + t.textContent.length * 0.2) / 2 + 2, -8, 8);
      const ok = libre(r);
      o.m.classList.toggle('cache', !ok);
      if (ok) pris.push(r);
      continue;
    }
    const nom = o.m.querySelector('text.nom');
    if (!nom || vueLoin) continue;
    if (o.type === 'transit' && PETIT.matches && k > 0.7) { nom.classList.add('cache'); continue; }
    const y = +nom.getAttribute('y'), r = boite(o, largeurTexte(nom.textContent) / 2 + 2, y - 11, y + 4), ok = libre(r);
    nom.classList.toggle('cache', !ok);
    if (ok) pris.push(r);
  }
}
function etiquette(texte, y, couleur, icone) {
  const place = icone ? 17 : 0, l = largeurTexte(texte) + 16 + place;
  const g = s('g', { class: 'nom etiq' },
    s('rect', { x: -l / 2, y: y - 14.5, width: l, height: 20, rx: 6, fill: '#0b0e11', 'fill-opacity': 0.9, stroke: couleur, 'stroke-width': 1.6 }),
    icone ? icCarte(icone, 13, '#ffdca6', -l / 2 + 14, y - 4.5) : null,
    s('text', { 'text-anchor': 'middle', x: place / 2, y }, texte));
  g.dataset.l = l;   // la largeur de l'etiquette, pour ranger les noms qui se marchent dessus
  return g;
}
function niveau(g, x, y, z) {
  if (C.etages.length < 2) return;
  const e = etageDe(x, y, z);
  if (e === etage) return;
  g.classList.add('loin');
  g.append(s('text', { class: 'niv', x: 13, y: -9 }, rangEtage(e) > rangEtage(etage) ? '▲' : '▼'));
}
const polygone = (pts, couleur) => s('polygon', { class: 'zone', points: pts.map(p => versCarte(p[0], p[1]).join(',')).join(' '), fill: couleur, stroke: couleur });
const court = (t, n) => t.length > n ? t.slice(0, n - 1).trimEnd() + '…' : t;

// Les étapes du trajet conseillé (seulement pendant un raid).
const etapesTrajet = () => enRaid() && ETAT.trajet ? ETAT.trajet.etapes : [];
function sortiesCamp() { return C ? C.sorties.filter(x => camp === 'scav' ? x.f !== 'pmc' : x.f !== 'scav') : []; }
// Ta liste de sorties de ce raid : celle que le jeu affiche (touche O deux fois), lue sur ta capture ou cochée à la main.
// null = pas connue (ou tu regardes une autre carte que celle de ton raid).
function listeSorties() { const l = ETAT && ETAT.sorties; return l && l.ids.length && enRaid() && memeCarte(ETAT.raid.carte) ? l : null; }
// La sortie de secours calculée par le programme pour la sortie « id » : l'autre sortie utilisable la plus proche d'elle
// (null s'il n'y en a pas, ou si le secours concerne une autre sortie).
function secoursDe(id) { const x = ETAT && ETAT.secours; return x && enRaid() && x.de === id ? x : null; }
// Le texte de la condition d'une sortie. « si elle est dans ta liste » ne se dit plus quand on sait qu'elle y est.
function conditionSortie(d, dans) { return dans ? String(d.c || '').replace(/,?\s*si elle est dans ta liste\.?\s*$/i, '') : d.c; }
function quetesActives() {
  return Object.keys(ETAT.quetes).filter(id => ETAT.quetes[id] === 'active' && BASE.quetes[id]).map(id => BASE.quetes[id])
    .sort((a, b) => (a.ordre == null ? 1e6 : a.ordre) - (b.ordre == null ? 1e6 : b.ordre));
}
const objSurCarte = o => !!C && ((o.cartes || []).some(memeCarte) || (o.pts || []).some(p => memeCarte(p.c)));
const queteSurCarte = q => !!C && (q.cartes.some(memeCarte) || q.objectifs.some(objSurCarte));
function couleursQuetes() { const m = new Map(); quetesActives().filter(queteSurCarte).forEach((q, i) => m.set(q.id, COULEURS[i % COULEURS.length])); return m; }
function pointsObjectif(o) {
  const vus = new Set(), l = [];
  for (const pt of o.pts || []) {
    if (!memeCarte(pt.c)) continue;
    const cle = Math.round(pt.x) + '|' + Math.round(pt.z);
    if (vus.has(cle)) continue;
    vus.add(cle); l.push(pt);
  }
  return l;
}

// Les marques se dessinent sur deux épaisseurs : « fond » (zones, traits, noms de lieux, dangers), puis « haut »
// (ce qu'on touche du doigt : sorties, quêtes, clés, toi). Chaque sorte de marque a sa fonction.
function majMarques() {
  marques.replaceChildren();
  if (!C || !ETAT) return;
  const cible = ETAT.cible;
  const d = { fond: [], haut: [], estChoisi: (type, id) => cible && cible.type === type && cible.id === id };
  if (filtres.reperes) marquerReperes(d);
  if (filtres.dangers) marquerDangers(d);
  if (filtres.scavs) marquerScavs(d);
  if (filtres.butin || ETAT.reglages.farm) marquerButin(d);
  if (filtres.boss) marquerBoss(d);
  if (filtres.cles) marquerSerrures(d);
  marquerClesDeQuete(d);
  if (filtres.transits) marquerTransits(d);
  if (filtres.sorties) marquerSorties(d);
  if (filtres.quetes) marquerQuetes(d);
  const p = posJoueur();
  if (p) marquerTrajetEtJoueur(d, p, cible);
  if (cible && !['sortie', 'quete', 'butin', 'cle'].includes(cible.type)) d.haut.push(marque(cible.x, cible.z, 'cible', s('circle', { class: 'viser', r: 16 })));
  marques.append(...d.fond, ...d.haut);
  desencombrer();
}
// Une marque qu'on peut toucher : la bulle s'ouvre avec ce qu'elle désigne.
const touchable = (g, quoi) => { g.addEventListener('click', () => selectionner(quoi)); return g; };

// Noms de lieux.
function marquerReperes(d) {
  for (const r of C.reperes) {
    const g = marque(r.x, r.z, 'repere', s('text', { 'text-anchor': 'middle', y: 4 }, r.t));
    if (r.y != null && C.etages.length > 1 && etageDe(r.x, r.y, r.z) !== etage) g.classList.add('loin');
    d.fond.push(g);
  }
}

// Dangers : zones minées (rouge) et tireurs d'élite possibles (orange).
function marquerDangers(d) {
  for (const x of C.dangers || []) {
    const mine = x.t !== 'sniper';
    if (x.o) { const z = polygone(x.o, mine ? '#ff3b30' : '#ffb020'); z.classList.add(mine ? 'mines' : 'tireur'); d.fond.push(z); }
    const g = marque(x.x, x.z, 'danger',
      mine ? s('path', { d: 'M0,-10 L10,8 L-10,8 Z', fill: '#ff3b30', stroke: '#fff', 'stroke-width': 1.6, 'stroke-linejoin': 'round' })
        : s('circle', { r: 8, fill: '#3a2a08', stroke: '#ffb020', 'stroke-width': 1.8 }),
      mine ? s('path', { d: 'M0,-4 V2.4 M0,5 V5.4', fill: 'none', stroke: '#fff', 'stroke-width': 2, 'stroke-linecap': 'round' })
        : s('path', { d: 'M-5,0 H5 M0,-5 V5', fill: 'none', stroke: '#ffb020', 'stroke-width': 1.6 }));
    d.fond.push(touchable(g, { type: 'danger', d: x }));
  }
}

// Zones où les scavs apparaissent.
function marquerScavs(d) {
  for (const z of C.scavs || []) {
    const g = marque(z.x, z.z, 'scavz', s('circle', { r: 11, fill: '#10283a', stroke: '#5cb8ff', 'stroke-width': 1.8 }), icCarte('users', 14, '#bfe3ff'));
    niveau(g, z.x, z.y, z.z);
    d.fond.push(touchable(g, { type: 'scavs', d: z }));
  }
}

// Butin : coffres, caisses, ordinateurs, caches (calque, ou mode farm).
// Mode farm seul : seulement les étapes de ton trajet et les gros endroits (coffres-forts…). Le calque « Butin » montre tout.
function marquerButin(d) {
  const vus = new Set(ETAT.passes || []), route = new Set(etapesTrajet().filter(x => x.type === 'butin').map(x => x.id));
  for (const b of C.butin || []) {
    const soin = b.k === 'soins', choisi = d.estChoisi('butin', b.id);
    if (!filtres.butin && !(route.has(b.id) || choisi || (b.s >= 8 && !soin))) continue;
    const g = marque(b.x, b.z, 'butin' + (vus.has(b.id) ? ' fait' : ''),
      choisi ? s('circle', { class: 'viser', r: 17 }) : null,
      s('rect', { x: -8, y: -8, width: 16, height: 16, rx: 4, fill: soin ? '#12351f' : '#3a2f08', stroke: soin ? '#5fe08f' : '#ffd24a', 'stroke-width': b.s >= 8 ? 2.6 : 1.3 }),
      icCarte(nomIcone(ICONES_BUTIN[b.k]), 11.5, soin ? '#a5f3c1' : '#ffe08a'));
    niveau(g, b.x, b.y, b.z);
    d.fond.push(touchable(g, { type: 'butin', d: b }));
  }
}

// Boss : les endroits où il peut être.
function marquerBoss(d) {
  for (const b of C.boss || []) for (const pt of b.pts) {
    const g = marque(pt.x, pt.z, 'boss', s('circle', { r: 11, fill: '#2b0f14', stroke: '#ff5d73', 'stroke-width': 2 }), icCarte('skull', 15, '#ffc2cb'));
    niveau(g, pt.x, pt.y, pt.z);
    d.fond.push(touchable(g, { type: 'boss', d: b }));
  }
}

// Portes fermées à clé (calque « Clés »).
function marquerSerrures(d) {
  for (const l of C.serrures) {
    const g = marque(l.x, l.z, 'cle',
      s('circle', { r: 8, fill: '#2a2410', stroke: '#e0b93a', 'stroke-width': 1.6 }),
      s('path', { d: 'M-4.5,0 a2,2 0 1,0 0.01,0 M-2.5,0 H5 M3,0 V2.6 M5,0 V2', fill: 'none', stroke: '#ffd95e', 'stroke-width': 1.5, 'stroke-linecap': 'round' }));
    niveau(g, l.x, l.y, l.z);
    d.haut.push(touchable(g, { type: 'cle', d: l }));
  }
}

// Clés de quête que tu n'as pas dit avoir : les endroits où elles peuvent apparaître sur cette carte.
function marquerClesDeQuete(d) {
  const vus = new Set(ETAT.passes || []), poses = new Set();
  for (const id of clesAMontrer()) for (const pt of BASE.cles[id].sol) {
    if (!memeCarte(pt.c)) continue;
    const ou = id + '|' + Math.round(pt.x) + '|' + Math.round(pt.z);
    if (poses.has(ou)) continue;
    poses.add(ou);
    const choisi = d.estChoisi('cle', pt.id), rond = { r: 11, fill: '#3a2f08', stroke: '#ffd24a', 'stroke-width': pt.n <= 2 ? 2.8 : 1.6 };
    if (pt.n > 2) rond['stroke-dasharray'] = '3 3';   // en pointillé : la clé n'y est que rarement
    const g = marque(pt.x, pt.z, 'cleSol' + (vus.has(pt.id) ? ' fait' : ''), choisi ? s('circle', { class: 'viser', r: 18 }) : null, s('circle', rond), icCarte('key', 14, '#ffe08a'));
    niveau(g, pt.x, pt.y, pt.z);
    d.haut.push(touchable(g, { type: 'cleSol', d: pt, k: id }));
  }
}

// Passages vers une autre carte.
function marquerTransits(d) {
  for (const t of C.transits) {
    const g = marque(t.x, t.z, 'transit',
      s('rect', { x: -9, y: -9, width: 18, height: 18, rx: 3, transform: 'rotate(45)', fill: '#6b3fb0', stroke: '#fff', 'stroke-width': 1.8 }),
      s('path', { d: 'M-5,-2 H4 M1,-5 L4,-2 L1,1 M5,3 H-4 M-1,0 L-4,3 L-1,6', fill: 'none', stroke: '#fff', 'stroke-width': 1.6, 'stroke-linecap': 'round', 'stroke-linejoin': 'round' }),
      s('text', { class: 'nom', 'text-anchor': 'middle', y: 27, fill: '#e2ccff' }, court(t.nom, 30)));
    niveau(g, t.x, t.y, t.z);
    d.haut.push(touchable(g, { type: 'transit', d: t }));
  }
}

// Sorties : vert = simple, bleu = à vérifier, orange = il faut quelque chose.
// Quand ta liste de ce raid est connue : tes sorties ont un anneau clair, les autres sont petites et pâles, sans nom.
function marquerSorties(d) {
  const ls = listeSorties(), sec = enRaid() && memeCarte(ETAT.raid.carte) ? ETAT.secours : null;
  for (const x of sortiesCamp()) {
    const choisi = d.estChoisi('sortie', x.id), secours = !!sec && sec.id === x.id;
    const dans = !ls || ls.ids.includes(x.id), doute = !!ls && ls.doute.includes(x.id);
    const couleur = x.s ? '#d9822b' : x.simple ? '#1f9d55' : '#3b82c4';
    if (x.o && dans) d.fond.push(polygone(x.o, couleur));
    const g = dans ? marque(x.x, x.z, 'sortie',
      choisi ? s('circle', { class: 'viser', r: ls ? 25 : 21 }) : null,
      ls ? s('circle', { class: 'maListe', r: 18.5 }) : null,
      s('circle', { r: 14, fill: couleur, stroke: '#fff', 'stroke-width': 2.4 }),
      s('path', { d: 'M-7,0 H6 M1.5,-5.2 L6.6,0 L1.5,5.2', fill: 'none', stroke: '#fff', 'stroke-width': 2.8, 'stroke-linecap': 'round', 'stroke-linejoin': 'round' }),
      etiquette((doute ? '? ' : ls ? '✓ ' : '') + court(x.nom, PETIT.matches ? 24 : 34), 33, couleur, secours ? 'lifebuoy' : null))
      : marque(x.x, x.z, 'sortie hors',
        choisi ? s('circle', { class: 'viser', r: 17 }) : null,
        s('circle', { r: 9, fill: '#3a4450', stroke: '#c5ced8', 'stroke-width': 1.8 }),
        s('path', { d: 'M-4,-4 L4,4 M4,-4 L-4,4', fill: 'none', stroke: '#c5ced8', 'stroke-width': 2.2, 'stroke-linecap': 'round' }),
        choisi ? etiquette('✗ ' + court(x.nom, PETIT.matches ? 22 : 32), 33, '#8a97a5') : null);
    niveau(g, x.x, x.y, x.z);
    d.haut.push(touchable(g, { type: 'sortie', d: x }));
  }
}

// Objectifs de tes quêtes en cours : une couleur par quête, le numéro de l'objectif dans l'épingle.
// Un objectif qui a plusieurs endroits : une grande épingle pour le premier, des petites pour les autres.
function marquerQuetes(d) {
  const couleurs = couleursQuetes();
  for (const q of quetesActives()) {
    const couleur = couleurs.get(q.id);
    if (!couleur) continue;
    q.objectifs.forEach((o, i) => {
      if (ETAT.coches.includes(o.id)) return;
      pointsObjectif(o).forEach((pt, n) => {
        if (pt.o) d.fond.push(polygone(pt.o, couleur));
        const petit = n > 0;
        const g = marque(pt.x, pt.z, 'quete',
          d.estChoisi('quete', o.id) && !petit ? s('circle', { class: 'viser', r: 19, cy: -14 }) : null,
          s('path', { d: petit ? 'M0,0 C-7,-9 -7,-19 0,-19 C7,-19 7,-9 0,0Z' : 'M0,0 C-11,-13 -11,-29 0,-29 C11,-29 11,-13 0,0Z', fill: couleur, stroke: '#14181d', 'stroke-width': 1.8 }),
          petit ? null : s('text', { class: 'num', 'text-anchor': 'middle', y: -12.5 }, String(i + 1)),
          petit ? null : s('text', { class: 'nom', 'text-anchor': 'middle', y: 15, fill: couleur }, court(q.nom, 26)));
        niveau(g, pt.x, pt.y, pt.z);
        d.haut.push(touchable(g, { type: 'quete', q, o, pt, n: i + 1 }));
      });
    });
  }
}

// Toi, le chemin déjà fait (pointillé orange), le trajet conseillé (pointillé vert, étapes numérotées) et le trait vers ta cible.
function marquerTrajetEtJoueur(d, p, cible) {
  const points = l => l.map(a => versCarte(a[0], a[1]).join(',')).join(' ');
  if (ETAT.trace && ETAT.trace.length > 1) d.fond.push(s('polyline', { class: 'ligne', points: points(ETAT.trace), stroke: '#ff9a2e', 'stroke-width': 2.5, 'stroke-opacity': 0.75, 'stroke-dasharray': '2 6', 'stroke-linecap': 'round' }));
  const tj = etapesTrajet();
  if (tj.length) {
    d.fond.push(s('polyline', { class: 'ligne', points: points([[p.x, p.z], ...tj.map(e => [e.x, e.z])]), stroke: '#9df0c1', 'stroke-width': 2, 'stroke-opacity': 0.75, 'stroke-dasharray': '3 6', 'stroke-linecap': 'round', 'stroke-linejoin': 'round' }));
    tj.forEach((e, i) => d.haut.push(marque(e.x, e.z, 'etapeTrajet',
      s('g', { transform: e.type === 'sortie' ? 'translate(17,-17)' : e.type === 'butin' || e.type === 'cle' ? 'translate(15,-15)' : 'translate(15,-31)' },
        s('circle', { r: 9.5, fill: '#0b0e11', stroke: '#9df0c1', 'stroke-width': 1.8 }), s('text', { 'text-anchor': 'middle', y: 4.2 }, String(i + 1))))));
  }
  if (cible) {
    const [u0, v0] = versCarte(p.x, p.z), [u1, v1] = versCarte(cible.x, cible.z);
    d.fond.push(s('line', { class: 'ligne', x1: u0, y1: v0, x2: u1, y2: v1, stroke: '#3ddc84', 'stroke-width': 3, 'stroke-dasharray': '9 7', 'stroke-linecap': 'round' }));
  }
  const g = marque(p.x, p.z, 'joueur', s('circle', { class: 'pouls', r: 10 }));
  if (p.cap != null) g.append(s('g', { transform: 'rotate(' + angleEcran(p.cap) + ')' },
    s('path', { d: 'M0,0 L-34,-58 A68,68 0 0,1 34,-58 Z', fill: '#ff9a2e', 'fill-opacity': 0.2 }),
    s('path', { d: 'M0,-17 L11,12 L0,6 L-11,12 Z', fill: '#ff9a2e', stroke: '#fff', 'stroke-width': 2.2, 'stroke-linejoin': 'round' })));
  else g.append(s('circle', { r: 9, fill: '#ff9a2e', stroke: '#fff', 'stroke-width': 2.2 }));
  g.append(s('text', { class: 'nom', 'text-anchor': 'middle', y: 30, fill: '#ffd3a0' }, 'TOI'));
  d.haut.push(g);
}

// ---------- Bulle (ce que tu as touché sur la carte) ----------
function selectionner(sel) { selection = sel; majBulle(); }
function allerVers(type, id, nom, pt, obj) {
  poster('api/cible', { type, id, nom, obj, x: pt.x, y: pt.y, z: pt.z });
}
function distanceTexte(pt) {
  const p = posJoueur();
  if (!p) return null;
  const d = dist(p, pt), rel = relatif(p, pt);
  return metres(d) + ' m · ' + (rel != null ? direction(rel) : directionCarte(angleCarte(p, pt)));
}
function majBulle() {
  const b = $('#bulle');
  if (!selection || !C) { b.hidden = true; return; }
  const sel = selection, x = h('button', { class: 'x', onclick: () => selectionner(null), 'aria-label': 'Fermer' }, '×');
  const corps = [];
  if (sel.type === 'sortie') {
    const d = sel.d, dt = distanceTexte(d), ls = listeSorties(), dans = !!ls && ls.ids.includes(d.id), ici = enRaid() && memeCarte(ETAT.raid.carte);
    corps.push(h('h4', null, '🚪 ' + d.nom),
      !ls ? null : !dans ? h('p', { class: 'attention' }, h('b', null, '✗ Pas dans ta liste de ce raid.'), ' Si le jeu la montre, ajoute-la.')
        : ls.doute.includes(d.id) ? h('p', { class: 'attention' }, h('b', null, '✓ Dans ta liste, mais le jeu la marque « ??? » : pas sûre d\'être ouverte.'))
          : h('p', { class: 'ok' }, h('b', null, '✓ Dans ta liste de ce raid.')),
      h('p', { class: d.s ? 'attention' : d.simple ? 'ok' : '' }, conditionSortie(d, dans)), dt ? h('p', { class: 'doux' }, dt) : null,
      h('div', { class: 'rangee' },
        h('button', { class: 'bouton' + (ls && !dans ? '' : ' vert'), onclick: () => { allerVers('sortie', d.id, d.nom, d); selectionner(null); } }, '➜ Y aller'),
        ici ? h('button', { class: 'bouton', onclick: () => poster('api/sorties', { id: d.id, dans: !dans }) }, dans ? 'Retirer de ma liste' : '＋ Dans ma liste') : null));
  } else if (sel.type === 'quete') {
    const o = sel.o, q = sel.q, dt = distanceTexte(sel.pt);
    corps.push(h('h4', null, '📌 ' + q.nom), h('p', null, h('b', null, 'Objectif ' + sel.n + ' : '), o.t, o.n ? ' ×' + o.n : ''),
      h('p', null, (o.cles || []).map((c, i) => etqCle(o, i)), o.apporter ? etq('🎒 À emporter : ' + o.apporter, 'cle') : null, o.fir ? etq('trouvé en raid') : null),
      dt ? h('p', { class: 'doux' }, dt) : null,
      h('div', { class: 'rangee' },
        h('button', { class: 'bouton vert', onclick: () => { allerVers('quete', o.id, q.nom, sel.pt, o.t); selectionner(null); } }, '➜ Y aller'),
        h('button', { class: 'bouton', onclick: () => ouvrirQuete(q) }, '📷 Photos'),
        h('button', { class: 'bouton', onclick: () => { poster('api/cocher', { id: o.id, fait: true }); selectionner(null); } }, '✓ Fait')));
  } else if (sel.type === 'transit') {
    corps.push(h('h4', null, '⇄ ' + sel.d.nom), h('p', { class: 'doux' }, 'Passage vers une autre carte, sans finir le raid.'),
      h('div', { class: 'rangee' }, h('button', { class: 'bouton vert', onclick: () => { allerVers('transit', 't' + sel.d.x + sel.d.z, sel.d.nom, sel.d); selectionner(null); } }, '➜ Y aller')));
  } else if (sel.type === 'cle') {
    corps.push(h('h4', null, '🔑 Porte fermée à clé'), h('p', null, sel.d.nom), sel.d.courant ? h('p', { class: 'attention' }, 'Il faut aussi le courant.') : null);
  } else if (sel.type === 'cleSol') {
    const k = BASE.cles[sel.k], d = sel.d, dt = distanceTexte(d), ou = (k.ou || []).find(o => o.grp === C.grp), tx = (ou && ou.textes) || [];
    const quoi = tx.length === 1 ? tx[0] : 'La clé peut être ici, pas à chaque raid. Regarde bien autour.';
    corps.push(h('h4', null, '🔑 ' + k.nom),
      h('p', null, d.n <= 2 ? 'Cette clé peut apparaître ici : c\'est un endroit réservé à elle.' : 'Cette clé peut apparaître ici, parmi ' + d.n + ' objets possibles : c\'est rare.'),
      tx.length === 1 ? h('p', null, tx[0]) : tx.length ? h('p', { class: 'doux' }, 'Sur cette carte : ' + tx.join(' / ')) : null,
      dt ? h('p', { class: 'doux' }, dt) : null,
      h('div', { class: 'rangee' },
        h('button', { class: 'bouton vert', onclick: () => { allerVers('cle', d.id, k.nom, d, quoi); selectionner(null); } }, '➜ Y aller'),
        h('button', { class: 'bouton', onclick: () => ouvrirCle([sel.k]) }, 'Où la trouver ?')));
  } else if (sel.type === 'danger') {
    if (sel.d.t === 'sniper') corps.push(h('h4', null, '🎯 Tireur d\'élite possible'), h('p', null, 'Un scav tireur d\'élite peut être posté dans cette zone. Ne reste pas à découvert.'));
    else if (sel.d.t === 'mines') corps.push(h('h4', null, '⚠️ Zone minée'), h('p', { class: 'attention' }, 'N\'entre pas dans la zone rouge : les mines tuent.'));
    else corps.push(h('h4', null, '⚠️ Piège'), h('p', { class: 'attention' }, 'Zone dangereuse : passe à côté, ne reste pas dedans.'));
  } else if (sel.type === 'boss') {
    corps.push(h('h4', null, '💀 ' + sel.d.nom), h('p', null, 'Peut être par ici : ' + sel.d.p + ' % de chance par raid.'),
      h('p', { class: 'doux' }, 'Chiffre des données du PvE.' + (estPvp() ? ' En PvP il peut être différent.' : '')));
  } else if (sel.type === 'scavs') {
    const dt = distanceTexte(sel.d);
    corps.push(h('h4', null, '👥 Zone de scavs'), h('p', null, sel.d.n + ' endroits où des scavs apparaissent par ici.'), dt ? h('p', { class: 'doux' }, dt) : null,
      h('div', { class: 'rangee' }, h('button', { class: 'bouton vert', onclick: () => { allerVers('point', 'scavs' + sel.d.x + sel.d.z, 'Zone de scavs', sel.d); selectionner(null); } }, '➜ Y aller')));
  } else if (sel.type === 'butin') {
    const d = sel.d, dt = distanceTexte(d), fait = (ETAT.passes || []).includes(d.id);
    corps.push(h('h4', null, (ICONES_BUTIN[d.k] || '📦') + ' ' + d.n), fait ? h('p', { class: 'ok' }, 'Déjà fouillé pendant ce raid.') : null, dt ? h('p', { class: 'doux' }, dt) : null,
      h('div', { class: 'rangee' }, h('button', { class: 'bouton vert', onclick: () => { allerVers('butin', d.id, d.n, d, 'Fouille ici, puis touche « Fouillé ».'); selectionner(null); } }, '➜ Y aller')));
  }
  remplir(b, x, corps);
  b.hidden = false;
}
