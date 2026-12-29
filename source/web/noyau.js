'use strict';
// Tarkov Sentinel : affichage. Cette page ne fait que montrer ce que le programme a lu
// dans les journaux du jeu et dans les captures d'écran que le jeu a enregistrées.
//
// noyau.js : les petits outils (fabriquer un élément, parler au programme), l'état de la page et la géométrie
// (passer des coordonnées du jeu à celles de la carte, étages, distances).

const $ = (sel, r = document) => r.querySelector(sel);
const NS = 'http://www.w3.org/2000/svg';
const LOCAL = ['localhost', '127.0.0.1', '[::1]'].includes(location.hostname);
const COULEURS = ['#ffb000', '#5cb8ff', '#ff6ec7', '#7ee081', '#c08bff', '#ff8a5c', '#4dd0e1', '#f4e04d', '#ff5d5d', '#b0bec5'];

const propres = enfants => enfants.flat(4).filter(c => c != null && c !== false);
// Les textes passent par ici avant d'être affichés : leurs petits signes (🚪, 🔑, ✓…) deviennent les icônes dessinées d'icones.js.
function habiller(enfants) {
  const l = [];
  for (const c of propres(enfants)) {
    const r = typeof c === 'string' ? avecIcones(c) : c;
    if (Array.isArray(r)) l.push(...r); else l.push(r);
  }
  return l;
}
function h(tag, props, ...enfants) {
  const e = document.createElement(tag);
  if (props) for (const k in props) {
    const v = props[k];
    if (v == null || v === false) continue;
    if (k === 'class') e.className = v;
    else if (k.startsWith('on')) e.addEventListener(k.slice(2), v);
    else if (k === 'style') e.style.cssText = v;
    else e.setAttribute(k, v === true ? '' : v);
  }
  e.append(...(tag === 'option' ? propres(enfants) : habiller(enfants)));   // une ligne de liste déroulante ne peut contenir que du texte
  return e;
}
// Remplace le contenu d'un élément (les listes et les "rien" sont acceptés).
const remplir = (parent, ...enfants) => { parent.replaceChildren(...habiller(enfants)); return parent; };
function s(tag, attrs, ...enfants) {
  const e = document.createElementNS(NS, tag);
  if (attrs) for (const k in attrs) if (attrs[k] != null) e.setAttribute(k, attrs[k]);
  for (const c of enfants.flat(3)) if (c != null && c !== false) e.append(c);
  return e;
}
const memo = (cle, def) => { try { const v = JSON.parse(localStorage.getItem('bt_' + cle)); return v == null ? def : v; } catch { return def; } };
const noter = (cle, v) => { try { localStorage.setItem('bt_' + cle, JSON.stringify(v)); } catch { /* rien */ } };
// ---------- Envoyer un ordre au programme ----------
// Le même ordre demandé deux fois pendant que le premier est en route ne part qu'une fois (les deux reçoivent la réponse).
// Le bouton touché tourne si la réponse tarde ; si le programme ne répond pas, on le dit au lieu de ne rien faire.
const enRoute = new Map();
let boutonTouche = null, heureTouche = 0;
function poster(url, corps) {
  const texte = JSON.stringify(corps || {}), cle = url + '|' + texte;
  let p = enRoute.get(cle);
  if (!p) {
    const b = boutonTouche && performance.now() - heureTouche < 400 ? boutonTouche : null;
    const tarde = b ? setTimeout(() => { if (b.isConnected) b.classList.add('occupe'); }, 180) : 0;
    const fini = () => { enRoute.delete(cle); clearTimeout(tarde); if (b) b.classList.remove('occupe'); };
    p = fetch(url, { method: 'POST', headers: { 'Content-Type': 'application/json' }, body: texte }).then(r => {
      fini();
      if (r.status >= 500) message('Le programme n\'a pas pu le faire (erreur ' + r.status + '). Réessaie.', 6000, 'erreur');
      return r;
    }, err => {
      fini();
      if (url !== 'api/quitter') message('Pas de réponse du programme : ce que tu viens de toucher n\'a pas été pris en compte.', 6000, 'erreur');
      throw err;
    });
    enRoute.set(cle, p);
  }
  return p.then(r => r.clone());
}
// Double clic involontaire (souris qui rebondit, doigt qui tape deux fois) : le deuxième appui au même endroit, dans le
// tiers de seconde, ne compte pas. Sinon il annulait le premier (un calque coché puis décoché, une fenêtre ouverte puis
// refermée). Les boutons faits pour être touchés plusieurs fois de suite restent libres : zoom, compteurs, photos.
const REPETABLE = '.cpt, .tue, #btnPlus, #btnMoins, #dlgPhoto, input, select, a';
let dernierClic = { t: -1e9, x: 0, y: 0 };
document.addEventListener('click', e => {
  if (!e.isTrusted) return;
  const c = e.target.closest ? e.target : e.target.parentElement;
  if (!c) return;
  const t = e.timeStamp, meme = Math.abs(e.clientX - dernierClic.x) < 14 && Math.abs(e.clientY - dernierClic.y) < 14;
  if (meme && t - dernierClic.t < 330 && !c.closest(REPETABLE)) { e.stopPropagation(); e.preventDefault(); return; }
  dernierClic = { t, x: e.clientX, y: e.clientY };
  const b = c.closest('button');
  if (b) { boutonTouche = b; heureTouche = performance.now(); }
}, true);
const etq = (texte, classe) => h('span', { class: 'etq' + (classe ? ' ' + classe : '') }, texte);

// Une erreur d'affichage est signalée au programme, qui la garde dans son journal (5 par page au plus).
let erreursSignalees = 0;
function signaler(texte) {
  if (erreursSignalees++ >= 5) return;
  try { fetch('api/erreur-page', { method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify({ texte: String(texte).slice(0, 400) }) }).catch(() => { }); } catch { /* rien */ }
}
window.addEventListener('error', e => signaler((e.message || 'erreur') + ' (' + String(e.filename || '').split('/').pop() + ':' + (e.lineno || 0) + ')'));
window.addEventListener('unhandledrejection', e => {
  const r = e.reason, t = String(r && r.message || r);
  if (!/Failed to fetch|NetworkError|Load failed/i.test(t)) signaler('promesse : ' + t);   // programme arrêté : ce n'est pas une erreur de la page
});

// ---------- État ----------
let BASE = null, ETAT = null, C = null, carteId = null;
let decalage = 0;
let etage = 0, etageAuto = true;
let vue = { x: 0, y: 0, w: 100, h: 100 }, W = 0, H = 0, kPrec = 0;
const filtres = Object.assign({ sorties: true, quetes: true, reperes: true, transits: true, cles: false, dangers: true, boss: true, scavs: false, butin: false }, memo('filtres', {}));
const nomMode = m => m === 'Pve' ? 'PvE' : m === 'Regular' ? 'PvP' : m === 'PvpSeason' ? 'PvP saison' : (m || '?');
const estPvp = () => !!ETAT && (ETAT.mode === 'Regular' || ETAT.mode === 'PvpSeason');
const ICONES_BUTIN = { coffre: '💰', caisse: '💵', pc: '🖥️', cache: '🛢️', boite: '📦', soins: '💊' };
let alerteVue = 0, heureEl = null, farmVu = false;
let camp = 'pmc';                  // PMC ou scav : réglage gardé par le programme, le même sur le PC et le téléphone
const PETIT = window.matchMedia('(max-width:860px)');   // écran de téléphone
let selection = null;
let suivreJoueur = true;
let dernierePos = 0, dernierRaid = '';
let svgFond = null, svgCharge = null, jeton = 0;
let BUILD = null;                  // change quand le programme a été mis à jour : la page se recharge
let GROS = memo('gros', 1.3);      // taille des marques sur la carte
let sigQuetes = '', sigSorties = '', ageEl = null, alerteAge = false;
let lectureVue = 0;                // dernière lecture de la liste des quêtes déjà annoncée
const heureCourte = t => new Date(t).toLocaleTimeString('fr-FR', { hour: '2-digit', minute: '2-digit' });
const zone = $('#zoneCarte'), marques = $('#marques');
const ombre = $('#fond').attachShadow({ mode: 'open' });

// ---------- Géométrie ----------
const versCarte = (x, z) => { const a = C.aff; return [a[0] * x + a[1] * z + a[2], a[3] * x + a[4] * z + a[5]]; };
const dist = (a, b) => Math.hypot(a.x - b.x, a.z - b.z);
const metres = d => d < 100 ? Math.max(5, Math.round(d / 5) * 5) : Math.round(d / 10) * 10;
const memeCarte = id => { const c = BASE.cartes[id]; return !!c && !!C && c.grp === C.grp; };
const nomCarte = id => (BASE.cartes[id] && BASE.cartes[id].nom) || BASE.sansCarte[id] || 'Carte inconnue';

function angleEcran(cap) {
  const t = cap * Math.PI / 180, fx = Math.sin(t), fz = Math.cos(t), a = C.aff;
  return Math.atan2(a[0] * fx + a[1] * fz, -(a[3] * fx + a[4] * fz)) * 180 / Math.PI;
}
function relatif(p, c) {
  if (p.cap == null) return null;
  const t = p.cap * Math.PI / 180, fx = Math.sin(t), fz = Math.cos(t), dx = c.x - p.x, dz = c.z - p.z;
  return Math.atan2(dx * fz - dz * fx, dx * fx + dz * fz) * 180 / Math.PI;
}
function direction(rel) {
  const a = Math.abs(rel), cote = rel > 0 ? 'droite' : 'gauche';
  if (a <= 22.5) return 'tout droit';
  if (a <= 67.5) return 'devant à ' + cote;
  if (a <= 112.5) return 'à ' + cote;
  if (a <= 157.5) return 'derrière à ' + cote;
  return 'derrière toi';
}
function angleCarte(p, c) {
  const [u0, v0] = versCarte(p.x, p.z), [u1, v1] = versCarte(c.x, c.z);
  return Math.atan2(u1 - u0, -(v1 - v0)) * 180 / Math.PI;
}
function directionCarte(angle) {
  const noms = ['vers le haut', 'en haut à droite', 'vers la droite', 'en bas à droite', 'vers le bas', 'en bas à gauche', 'vers la gauche', 'en haut à gauche'];
  return noms[((Math.round(angle / 45) % 8) + 8) % 8] + ' de la carte';
}
function etageDe(x, y, z) {
  if (!C || y == null) return 0;
  for (let i = 1; i < C.etages.length; i++) for (const zn of C.etages[i].z || []) {
    if (y < zn.h[0] || y >= zn.h[1]) continue;
    if (!zn.b.length) return i;
    for (const b of zn.b) if (x >= Math.min(b[0], b[2]) && x <= Math.max(b[0], b[2]) && z >= Math.min(b[1], b[3]) && z <= Math.max(b[1], b[3])) return i;
  }
  return 0;
}
const sousSol = i => i > 0 && (C.etages[i].z || []).some(zn => zn.h[0] <= -100);
// Le rang d'un étage : donné par le programme quand il le connaît (cartes sans plan dessiné, rangées par hauteur), sinon sa place dans la liste.
const rangEtage = i => C.etages[i] && C.etages[i].r != null ? C.etages[i].r : i === 0 ? 0 : sousSol(i) ? -1 : i;
function repereProche(p) {
  let m = null, dm = 220;
  for (const r of C.reperes) { const d = dist(p, r); if (d < dm) { dm = d; m = r; } }
  return m;
}
function posJoueur() {
  const p = ETAT && ETAT.pos, r = ETAT && ETAT.raid;
  if (!p || !C) return null;
  if (p.carte ? !memeCarte(p.carte) : false) return null;
  if (r.debut ? p.t < r.debut - 5000 : (Date.now() + decalage - p.t) > 7200000) return null;
  if (r.fin && p.t <= r.fin) return null;
  return p;
}
const enRaid = () => !!(ETAT && ETAT.raid.debut && !ETAT.raid.fin);
