'use strict';
// raid.js : ce qui sert pendant le raid. Le guide « où suis-je », la barre du haut (chrono, mode) et l'onglet Sorties.

// ---------- Guide « où suis-je » ----------
function ageTexte(t) {
  const sec = Math.max(0, Math.round((Date.now() + decalage - t) / 1000));
  return sec < 60 ? 'il y a ' + sec + ' s' : 'il y a ' + Math.floor(sec / 60) + ' min';
}
const fleche = (angle, couleur) => s('svg', { viewBox: '-20 -20 40 40', style: 'transform:rotate(' + angle + 'deg)' },
  s('path', { d: 'M0,-17 L12,10 L0,3 L-12,10 Z', fill: couleur || '#3ddc84', stroke: '#fff', 'stroke-width': 1.5, 'stroke-linejoin': 'round' }));

function sortieProche() {
  const p = posJoueur();
  if (!p) return null;
  const l = sortiesCamp(), ls = listeSorties(), proche = c => c.slice().sort((a, b) => dist(p, a) - dist(p, b))[0] || null;
  // Ta liste de ce raid est connue : seulement tes sorties, d'abord celles sans condition et sans « ??? » (comme le guide).
  const dans = ls ? l.filter(x => ls.ids.includes(x.id)) : [];
  if (dans.length) {
    let c = dans.filter(x => !x.s && !ls.doute.includes(x.id));
    if (!c.length) c = dans.filter(x => !x.s);
    return proche(c.length ? c : dans);
  }
  let choix = l.filter(x => x.simple);
  if (!choix.length) choix = l.filter(x => !x.s);
  if (!choix.length) choix = l;
  return proche(choix);
}

// Touche de capture réglée dans le jeu (le programme la lit dans les réglages du jeu ; il ne la règle lui-même que si
// l'option est activée, jeu fermé).
function toucheCapture() { const t = ETAT.touche; return t && t.nom ? t.nom : 'Impr. écran'; }
function toucheMalReglee() { const t = ETAT.touche; return !!(t && t.defaut); }
function aideTouche() {
  return h('div', { class: 'alerte' },
    ETAT.reglages.reglerCapture ? h('div', null, '🛠️ Je peux le faire pour toi : ferme le jeu, je mets F10 tout seul dans la minute, puis relance-le. Sinon, à la main :') : null,
    h('div', null, ETAT.mode === 'SPT'
      ? '⚠️ SPT a ses propres réglages : la touche de capture mise dans le jeu officiel n\'y est pas. Fais le réglage dans SPT :'
      : '⚠️ Le jeu ignore sa touche de capture d\'origine. Refais le réglage dans le jeu :'),
    h('div', null, '1. Échap → Paramètres → Commandes'),
    h('div', null, '2. Ligne « Capture d\'écran » : clique la 1re case'),
    h('div', null, '3. Appuie sur F10, puis Sauvegarder'));
}

// Briefing : ce qu'il faut savoir pendant que le raid charge.
function blocBriefing() {
  const b = ETAT.briefing;
  if (!b) return null;
  const l = [], nq = b.quetes.length;
  // Les quêtes d'ici, dans l'ordre conseillé, chacune avec son numéro (le même que dans l'onglet Quêtes).
  if (nq) l.push(h('div', null, '📋 ', h('b', null, nq + ' quête' + (nq > 1 ? 's' : '') + ' ici : '),
    b.quetes.map((q, i) => [i ? ', ' : null, q.no ? h('span', { class: 'numQ mini' }, String(q.no)) : null, (q.no ? ' ' : '') + q.nom])));
  else l.push(h('div', { class: 'orange' }, '⚠️ Aucune de tes quêtes n\'est sur cette carte.' + (b.conseille ? ' Le raid conseillé était ' + b.conseille + '.' : '')));
  // Les clés : si tu ne l'as pas, la porte reste fermée. Je ne vois pas ton inventaire, donc je demande.
  for (const c of b.cles || []) {
    if (c.statut === 1) continue;
    if (c.statut < 0) l.push(h('div', { class: 'orange' }, '🔑 Tu n\'as pas : ' + c.nom + ' (' + c.quete + '). ' + (c.ici ? 'Elle peut apparaître ici : je te montre où.' : 'Je ne t\'emmène pas devant cette porte.')));
    else l.push(h('div', { class: 'cleBrief' }, h('b', null, '🔑 Clé obligatoire : ' + c.nom), h('span', null, ' pour ' + c.quete + '. Tu l\'as ?'), boutonsCle([c.id])));
  }
  for (const n of b.chercher || []) l.push(h('div', { class: 'cleBrief' }, '🔑 À chercher ici : ' + n + '. Elle peut apparaître sur cette carte : je te montre où.'));
  if (b.sac.length) l.push(h('div', null, '🎒 ', h('b', null, 'À emporter : '), b.sac.join(', ')));
  if (b.boss.length) l.push(h('div', null, '💀 ', h('b', null, 'Boss possible : '), b.boss.join(', ')));
  if (b.mines) l.push(h('div', null, '⚠️ ' + b.mines + ' zone' + (b.mines > 1 ? 's minées' : ' minée') + ', en rouge sur la carte : n\'y entre pas.'));
  if (ETAT.reglages.farm) l.push(h('div', null, '💰 Mode farm : je te fais aussi passer par le butin.'));
  return h('div', { class: 'brief' }, h('b', { class: 'bt' }, '📣 ' + b.carte + (b.duree && ETAT.mode !== 'SPT' ? ' · ' + b.duree + ' min' : '')), l);
}
// Guide replié (téléphone) : le briefing tient en une ligne. Le détail se lit en dépliant le guide.
function resumeBriefing() {
  const b = ETAT.briefing;
  if (!b) return null;
  const nq = b.quetes.length, nc = (b.cles || []).filter(c => c.statut !== 1).length + (b.chercher || []).length, l = [];
  l.push(nq ? '📋 ' + nq + ' quête' + (nq > 1 ? 's' : '') : '⚠️ aucune quête ici');
  if (nc) l.push('🔑 ' + nc + ' clé' + (nc > 1 ? 's' : ''));
  if (b.boss.length) l.push('💀 ' + b.boss.length + ' boss');
  if (b.mines) l.push('⚠️ ' + b.mines + ' mine' + (b.mines > 1 ? 's' : ''));
  return h('div', { class: 'resume' + (nq && !nc ? '' : ' orange') }, h('b', null, b.carte), ' · ' + l.join(' · '));
}
// Sur téléphone, le guide est replié tant qu'on ne le touche pas : il garde l'essentiel (où je suis, où aller, les alertes)
// et laisse la place à la carte. Toucher le guide le déplie, la petite flèche le replie. Le téléphone retient le choix.
let guidePlie = memo('guidePlie', true) !== false;
function plierGuide(v) { guidePlie = !!v; noter('guidePlie', guidePlie); majGuide(); }
$('#guide').addEventListener('click', e => {
  if ($('#guide').classList.contains('plie') && !e.target.closest('button,a,input,.conseilCible')) plierGuide(false);
});
// En raid : un gros bouton « +1 » pour les objectifs « tue … » (le programme ne peut pas compter les tués tout seul).
function rangeeTues() {
  if (!enRaid() || ETAT.mode === 'SPT') return null;
  const l = [];
  for (const q of quetesActives()) for (const o of q.objectifs) {
    const partout = !(o.cartes || []).length && !(o.pts || []).length;
    if (o.type !== 'shoot' || !o.n || ETAT.coches.includes(o.id) || !(objSurCarte(o) || partout)) continue;
    const n = Math.min(o.n, (ETAT.compteurs || {})[o.id] || 0);
    l.push(h('button', { class: 'bouton tue', title: q.nom + ' : ' + o.t, onclick: () => poster('api/compteur', { id: o.id, n: Math.min(o.n, ((ETAT.compteurs || {})[o.id] || 0) + 1) }) }, '🎯 +1 · ' + court(q.nom, 18) + ' ' + n + '/' + o.n));
  }
  return l.length ? h('div', { class: 'rangee tues' }, l.slice(0, 3)) : null;
}

function majGuide() {
  const g = $('#guide'), r = ETAT.raid, p = posJoueur(), e = [];
  ageEl = null;
  if (!C) { g.hidden = true; return; }
  g.hidden = false;
  const tc = toucheCapture(), mal = toucheMalReglee();
  // mini : hors raid, sur téléphone, une simple pastille. plie : sur téléphone, l'essentiel seulement.
  const mini = !p && !r.chargement && !enRaid() && !mal && !ETAT.diag.inconnu, plie = PETIT.matches && guidePlie && !mini;
  const brief = () => plie ? resumeBriefing() : blocBriefing();
  if (r.chargement) {
    e.push(h('div', { class: 'ou' }, '⏳ Chargement du raid…'), brief(), mal ? aideTouche() : h('div', { class: 'age' }, 'Dès que tu es en jeu, appuie sur ' + tc + ' : je te place sur la carte.'));
  } else if (!p) {
    if (enRaid() && memeCarte(r.carte)) e.push(h('div', { class: 'ou' }, 'Où es-tu ?'),
      mal ? aideTouche() : h('div', { class: 'alerte' }, '📸 Appuie sur ' + tc + ' dans le jeu.'),
      !mal && tc === 'Impr. écran' ? h('div', { class: 'age' }, 'C\'est la touche juste à droite de F12. Pas F12 : F12, c\'est la photo de Steam.') : null,
      !mal && !ETAT.diag.nb ? h('div', { class: 'age' }, 'Si ' + tc + ' ne fait rien : ferme le jeu et relance-le. Il lit ce réglage au démarrage.') : null,
      h('div', { class: 'age' }, 'Je ne peux pas te voir tout seul : c\'est ta capture qui me donne ta position.'),
      C.emprunt ? h('div', { class: 'age' }, 'Tutoriel : je montre les sorties de ' + C.emprunt + ' normal. Suis d\'abord les consignes du jeu.') : null,
      brief(), rangeeTues());
    else e.push(h('div', { class: 'ou' }, enRaid() ? 'Tu regardes une autre carte' : 'Hors raid'),
      h('div', { class: 'age' }, enRaid() ? 'Ton raid est sur : ' + nomCarte(r.carte) + '.' : 'Lance un raid : la carte s\'ouvre toute seule. En jeu, appuie sur ' + tc + ' pour te placer.'),
      !enRaid() && mal ? aideTouche() : null,
      !enRaid() && !mal && !ETAT.diag.nb && tc !== 'Impr. écran' ? h('div', { class: 'age' }, 'Si ' + tc + ' ne fait rien en raid : ferme le jeu et relance-le. Il lit ce réglage au démarrage.') : null,
      enRaid() ? h('div', { class: 'rangee garde' }, h('button', { class: 'bouton fort', onclick: () => choisirCarte(r.carte) }, 'Revenir à mon raid')) : null);
    if (ETAT.diag.inconnu) e.push(h('div', { class: 'age' }, 'J\'ai vu une capture, mais je ne comprends pas son nom : ' + ETAT.diag.inconnu));
  } else {
    const rp = repereProche(p), et = etageDe(p.x, p.y, p.z);
    ageEl = h('span', null, ageTexte(p.t));
    e.push(h('div', { class: 'ou' }, '📍 ' + (rp ? 'Près de : ' + rp.t : 'Je t\'ai trouvé')),
      h('div', { class: 'age garde' }, h('span', { class: 'long' }, 'Dernière capture '), ageEl, et ? ' · ' + C.etages[et].nom : ''));
    // Alerte du moment : zone minée, ou il est temps de partir.
    const al = ETAT.alerte;
    if (al && enRaid() && Date.now() + decalage - al.t < 150000) e.push(h('div', { class: 'alerte rouge' }, al.texte));
    const c = ETAT.cible;
    if (c) {
      // Objectif avec une zone connue : c'est elle qui compte (dans = tu es dedans, bord = mètres jusqu'à son bord).
      const dPoint = dist(p, c), d = c.bord != null ? Math.min(dPoint, c.bord) : dPoint, rel = relatif(p, c), ac = angleCarte(p, c);
      // Sans zone connue : arrivé à moins de 12 m du point. Avec une zone : dedans, ou à moins de 5 m de son bord.
      const arrive = !!c.dans || d < (c.bord != null ? 5 : 12);
      const autreEtage = c.dans ? !!c.vz : (c.y != null && Math.abs(c.y - p.y) > 2.5), plusHaut = c.dans ? c.vz > 0 : c.y > p.y;
      let texte;
      if (arrive && autreEtage) texte = plusHaut ? '⬆️ Juste au-dessus : monte' : '⬇️ Juste en dessous : descends';
      else if (arrive) texte = c.dans && dPoint >= 12 ? '✅ Tu es dans la zone' : '✅ Tu y es !';
      else {
        texte = metres(d) + ' m · ' + (rel != null ? direction(rel) : directionCarte(ac));
        if (autreEtage && d < 60) texte += plusHaut ? ' · plus haut' : ' · plus bas';
      }
      const sp = sortieProche(), passes = (ETAT.passes || []).length;
      e.push(h('div', { class: 'cible' },
        h('div', { class: 'fleche', title: rel != null ? 'La flèche montre où aller par rapport à ton regard' : 'La flèche montre la direction sur la carte' }, fleche(rel != null ? rel : ac)),
        h('div', { class: 'txt' }, h('b', null, (c.type === 'quete' ? '📌 ' : c.type === 'sortie' ? '🚪 ' : c.type === 'butin' ? '💰 ' : c.type === 'cle' ? '🔑 Chercher : ' : '') + c.nom), h('span', null, texte)),
        c.auto ? h('button', { class: 'x', title: 'Arrêter le guide automatique', onclick: () => poster('api/reglages', { guide: false }) }, '×')
          : h('button', { class: 'x', title: ETAT.reglages.guide ? 'Revenir au guide automatique' : 'Ne plus me guider', onclick: () => poster('api/cible', {}) }, '×')));
      if (c.obj) e.push(h('div', { class: 'quoi' }, c.obj));
      // Tu vas vers une sortie : est-elle dans ta liste de ce raid ?
      const ls = listeSorties();
      if (c.type === 'sortie' && ls && !ls.ids.includes(c.id)) e.push(h('div', { class: 'alerte' }, '⚠️ Cette sortie n\'est pas dans ta liste de ce raid.'));
      else if (c.type === 'sortie' && ls && ls.doute.includes(c.id)) e.push(h('div', { class: 'quoi' }, '❓ Le jeu la marque « ??? » : elle n\'est pas sûre d\'être ouverte.'));
      // La sortie de secours : où aller si celle-ci est fermée ou gardée.
      const sec = c.type === 'sortie' ? secoursDe(c.id) : null;
      if (sec) e.push(h('div', { class: 'ensuite secours' }, '🛟 Si elle est fermée ou gardée : ', h('b', null, court(sec.nom, 30)), ' (à ' + metres(sec.d) + ' m d\'elle)'));
      // L'objectif est derrière une porte à clé : on le dit en gros, et on demande si tu l'as.
      const oc = c.type === 'quete' ? objParId(c.id) : null;
      if (oc) (oc.clesId || []).forEach((ids, i) => {
        const st = statutGroupe(ids);
        if (st === 1) return;
        e.push(h('div', { class: 'alerte cleG' }, h('div', null, '🔑 ' + (st < 0 ? 'Tu as dit ne pas avoir : ' : 'Il faut : '), h('b', null, (oc.cles || [])[i] || 'une clé')),
          h('div', { class: 'rangee' }, boutonsCle(ids), h('button', { class: 'bouton petit', onclick: () => ouvrirCle(ids) }, 'Où ?'))));
      });
      // La suite du trajet conseillé, après cette cible.
      const tj = etapesTrajet(), rg = tj.findIndex(x => x.type === c.type && x.id === c.id);
      const suiv = rg >= 0 ? tj.slice(rg + 1, rg + 3) : [];
      if (suiv.length) e.push(h('div', { class: 'ensuite' }, 'Ensuite : ' + suiv.map(x => (x.type === 'sortie' ? '🚪 ' : x.type === 'butin' ? '💰 ' : x.type === 'cle' ? '🔑 ' : '') + court(x.nom, 22) + ' (' + metres(x.d) + ' m)').join(' → ')));
      // Le guide automatique t'emmène d'abord aux objectifs de quête, du plus proche au plus loin, puis à la sortie.
      e.push(h('div', { class: 'rangee' },
        c.type === 'quete' ? h('button', { class: 'bouton vert', title: 'C\'est fait : au suivant', onclick: () => poster('api/cocher', { id: c.id, fait: true }) }, '✓ Fait') : null,
        c.auto && c.type === 'quete' ? h('button', { class: 'bouton', title: 'Laisser cet endroit pour ce raid', onclick: () => poster('api/passer', { id: c.id }) }, '⏭ Passer') : null,
        c.type === 'butin' ? h('button', { class: 'bouton vert', title: 'C\'est fouillé : au suivant', onclick: () => poster('api/passer', { id: c.id }) }, '✓ Fouillé') : null,
        c.type === 'cle' ? h('button', { class: 'bouton vert', title: 'Tu as trouvé la clé : je t\'emmène à la porte', onclick: () => poster('api/cle', { id: (c.id || '').split('|')[1], a: true }) }, '🔑 Je l\'ai trouvée') : null,
        c.type === 'cle' ? h('button', { class: 'bouton', title: 'Elle n\'est pas là : au suivant', onclick: () => poster('api/passer', { id: c.id }) }, '✗ Pas là') : null,
        c.type !== 'sortie' && sp ? h('button', { class: 'bouton', title: 'Aller à la sortie la plus proche', onclick: () => allerVers('sortie', sp.id, sp.nom, sp) }, '🚪 Sortir') : null,
        c.type === 'sortie' && c.auto && passes ? h('button', { class: 'bouton', onclick: () => poster('api/passer', { oublier: true }) }, '↩ Objectifs passés (' + passes + ')') : null,
        sec ? h('button', { class: 'bouton', title: 'Aller à la sortie de secours : ' + sec.nom, onclick: () => allerVers('sortie', sec.id, sec.nom, sec) }, '🛟 Secours') : null,
        c.type === 'sortie' ? h('button', { class: 'bouton', onclick: () => montrerOnglet('sorties', true) }, 'Autre sortie') : null,
        c.auto ? h('span', { class: 'etq auto' }, '🧭 guide auto') : null));
    } else {
      const sp = sortieProche(), t0 = enRaid() && ETAT.trajet ? ETAT.trajet.etapes[0] : null;
      // Pas de cible : je dis quand même ce qui est le plus logique d'après le trajet conseillé.
      if (t0 && t0.type === 'quete') e.push(h('div', { class: 'cible conseilCible', onclick: () => allerVers(t0.type, t0.id, t0.nom, t0, t0.obj) },
        h('div', { class: 'txt' }, h('b', null, '🧠 Le plus logique : ' + t0.nom), h('span', null, metres(dist(p, t0)) + ' m · touche ici pour y aller'))));
      e.push(h('div', { class: 'rangee' },
        !ETAT.reglages.guide && enRaid() ? h('button', { class: 'bouton fort', title: 'Je choisis tout seul où aller', onclick: () => poster('api/reglages', { guide: true }) }, '🧭 Guide-moi') : null,
        sp ? h('button', { class: 'bouton vert', title: 'Aller à la sortie la plus proche', onclick: () => allerVers('sortie', sp.id, sp.nom, sp) }, PETIT.matches ? '🚪 Sortir' : '🚪 Sortie la plus proche') : null,
        h('button', { class: 'bouton', onclick: () => montrerOnglet('sorties', true) }, PETIT.matches ? 'Sorties' : 'Choisir une sortie')));
    }
    e.push(rangeeTues());
    // Ta liste de sorties n'est pas encore connue : le rappel du geste (sur téléphone, seulement quand tu cherches une sortie).
    if (enRaid() && memeCarte(r.carte) && !C.emprunt && !listeSorties() && sortiesCamp().length && (!PETIT.matches || !c || c.type === 'sortie'))
      e.push(h('div', { class: 'age rappelListe' }, '🚪 Tes sorties de ce raid : appuie 2 fois sur O, puis sur ' + tc + '.'));
    alerteAge = captureTropVieille(p);
    if (alerteAge) e.push(h('div', { class: 'alerte' }, '📸 Refais une capture (' + tc + ') pour mettre ta position à jour.'));
  }
  // Sur téléphone, en raid : la flèche qui replie le guide ou le déplie.
  if (PETIT.matches && !mini) e.unshift(h('button', {
    class: 'plier', title: plie ? 'Tout afficher' : 'Réduire', 'aria-label': plie ? 'Tout afficher' : 'Réduire le guide', 'aria-expanded': plie ? 'false' : 'true',
    onclick: ev => { ev.stopPropagation(); plierGuide(!plie); }
  }));
  // Hors raid, sur téléphone : une simple pastille, pour laisser la place à la carte.
  g.className = mini ? 'mini' : plie ? 'plie' : '';
  remplir(g, e);
}

// La dernière capture est-elle trop vieille (le temps entre deux bips, plus 15 secondes) ? Le guide demande alors d'en refaire une.
const captureTropVieille = p => enRaid() && (Date.now() + decalage - p.t) > ((ETAT.reglages.bipSecondes || 60) + 15) * 1000;

// ---------- Barre du haut ----------
function majChrono() {
  const c = $('#chrono'), r = ETAT && ETAT.raid;
  if (!r || !r.debut || r.fin || !r.duree) { c.textContent = '--:--'; c.className = ''; return; }
  const reste = Math.max(0, r.duree * 60 - (Date.now() + decalage - r.debut) / 1000);
  c.textContent = String(Math.floor(reste / 60)).padStart(2, '0') + ':' + String(Math.floor(reste % 60)).padStart(2, '0');
  c.className = reste < 300 ? 'rouge' : reste < 600 ? 'orange' : '';
}
function majBarre() {
  const r = ETAT.raid, st = $('#statut');
  if (r.chargement) { remplir(st, 'Chargement', h('span', { class: 'long' }, ' : ' + nomCarte(r.carte))); st.className = 'pastille charge'; }
  else if (enRaid()) { remplir(st, 'En raid', h('span', { class: 'long' }, ' : ' + nomCarte(r.carte))); st.className = 'pastille raid'; }
  else { st.textContent = 'Hors raid'; st.className = 'pastille'; }
  const bm = $('#mode'), main = !!ETAT.modeChoisi;
  const texteMode = (main ? '✋ ' : '') + (PETIT.matches && ETAT.mode === 'PvpSeason' ? 'Saison' : nomMode(ETAT.mode)) + (PETIT.matches ? '' : ' ▾');
  if (bm.dataset.t !== texteMode) { bm.dataset.t = texteMode; remplir(bm, texteMode); }
  bm.className = 'pastille mode m' + ETAT.mode + (main ? ' main' : '');
  bm.title = main ? 'Mode choisi à la main. Touche pour changer.' : 'Mode lu dans le jeu. Touche pour changer.';
  // Un point rouge sur les réglages quand le contrôle « Tout est prêt ? » a trouvé un vrai problème.
  const br = $('#btnReglages'), soucis = ETAT.diag.soucis || 0;
  br.classList.toggle('souci', soucis > 0);
  br.title = soucis > 0 ? 'Réglages : ' + soucis + (soucis > 1 ? ' problèmes à régler' : ' problème à régler') : 'Réglages';
  // Le numéro de version, toujours sous les yeux à côté du nom (le même que dans les réglages).
  const ve = $('#version'), tv = ETAT.diag.version ? 'v' + ETAT.diag.version : '';
  if (ve && ve.textContent !== tv) ve.textContent = tv;
  majChrono();
}
setInterval(() => {
  if (!ETAT) return;
  majChrono();
  const p = posJoueur();
  if (ageEl && p) ageEl.textContent = ageTexte(p.t);
  if (heureEl && heureEl.isConnected) { const t = texteHeures(); if (heureEl.dataset.t !== t) { heureEl.dataset.t = t; remplir(heureEl, t); } }
  if (p && captureTropVieille(p) !== alerteAge) majGuide();
}, 1000);

// ---------- Onglet Sorties ----------
function majSorties(force) {
  const p = posJoueur(), ls = listeSorties(), tc = toucheCapture();
  // « ici » : tu es en raid sur la carte affichée (c'est là qu'on peut cocher ses sorties).
  const ici = enRaid() && !!C && memeCarte(ETAT.raid.carte);
  // La sortie de secours du moment (celle qui sert si la sortie où tu vas est fermée ou gardée).
  const sec = ici ? ETAT.secours : null;
  const sig = JSON.stringify([carteId, camp, p && p.t, ETAT.cible && ETAT.cible.id, ici, ls && [ls.t, ls.ids, ls.doute], tc, sec && sec.id]);
  if (!force && sig === sigSorties) return;
  sigSorties = sig;
  const cont = $('#ongletSorties'), e = [];
  e.push(h('div', { class: 'choix' },
    h('button', { class: camp === 'pmc' ? 'actif' : '', onclick: () => changerCamp('pmc') }, 'Je joue PMC'),
    h('button', { class: camp === 'scav' ? 'actif' : '', onclick: () => changerCamp('scav') }, 'Je joue Scav')));
  if (!C) { remplir(cont, e); return; }
  const l = sortiesCamp().slice(), dansListe = x => !!ls && ls.ids.includes(x.id), nDans = l.filter(dansListe).length;
  if (C.emprunt) e.push(h('div', { class: 'aide' }, 'Tutoriel : le jeu ne donne pas la liste des sorties. Je montre celles de ' + C.emprunt + ' normal. Suis d\'abord les consignes du jeu.'));
  else if (ls) e.push(h('div', { class: 'aide maListe' },
    h('b', null, nDans ? '✅ Ta liste de ce raid : ' + nDans + ' sortie' + (nDans > 1 ? 's' : '') : '⚠️ Ta liste de ce raid'),
    h('div', null, (ls.main ? 'Cochée à la main à ' : 'Lue sur ta capture de ') + heureCourte(ls.t) + '. Je ne te propose plus que ces sorties-là.'),
    !ls.main ? h('div', { class: 'doux' }, 'Compare avec la liste du jeu : s\'il en manque une, coche sa case plus bas.') : null,
    !nDans ? h('div', { class: 'attention' }, 'Aucune sortie de ta liste n\'est une sortie ' + (camp === 'scav' ? 'Scav' : 'PMC') + '. Tu joues ' + (camp === 'scav' ? 'PMC' : 'Scav') + ' ? Change avec les boutons du haut.') : null,
    (ls.inconnues || []).length ? h('div', { class: 'attention' }, '⚠️ Je n\'ai pas reconnu : ' + ls.inconnues.map(t => '« ' + t + ' »').join(', ') + '. Coche la bonne sortie plus bas.') : null,
    h('div', { class: 'rangee' }, h('button', { class: 'bouton petit', title: 'Je repropose toutes les sorties de la carte', onclick: () => poster('api/sorties', { oublier: true }) }, 'Oublier cette liste'))));
  else if (ici) e.push(h('div', { class: 'aide maListe' },
    h('b', null, '📋 Tes sorties de ce raid'),
    h('div', null, '1. Dans le jeu, appuie 2 fois sur O : ta liste s\'affiche.'),
    h('div', null, '2. Pendant qu\'elle est à l\'écran, appuie sur ' + tc + '.'),
    h('div', null, 'Je lis la liste, et je ne te propose plus que ces sorties-là.'),
    h('div', { class: 'doux' }, 'Sinon, coche-les toi-même : la case à gauche de chaque sortie.')));
  else e.push(h('div', { class: 'aide' }, 'En raid : appuie 2 fois sur O, puis sur ' + tc + ' pendant que ta liste est à l\'écran. Je la lis, et je ne te propose plus que tes sorties de ce raid.'));
  e.push(h('div', { class: 'legende' },
    h('span', null, h('i', { style: 'background:#1f9d55' }), 'simple'),
    h('span', null, h('i', { style: 'background:#3b82c4' }), 'à vérifier'),
    h('span', null, h('i', { style: 'background:#d9822b' }), 'il faut quelque chose')));
  // D'abord celles de ta liste (si elle est connue). Puis : les simples, celles à vérifier, celles qui demandent quelque chose.
  const rang = x => (ls && !dansListe(x) ? 3 : 0) + (x.s ? 2 : x.simple ? 0 : 1);
  if (p) l.sort((a, b) => rang(a) - rang(b) || dist(p, a) - dist(p, b));
  else l.sort((a, b) => rang(a) - rang(b) || a.nom.localeCompare(b.nom, 'fr'));
  if (!l.length) e.push(h('p', { class: 'doux' }, 'Pas de sortie connue pour cette carte.'));
  let titreHors = false;
  for (const x of l) {
    const choisie = ETAT.cible && ETAT.cible.type === 'sortie' && ETAT.cible.id === x.id, dt = distanceTexte(x);
    const dans = dansListe(x), doute = dans && ls.doute.includes(x.id), hors = !!ls && !dans;
    if (hors && !titreHors && nDans) { titreHors = true; e.push(h('h2', null, 'Pas dans ta liste de ce raid')); }
    e.push(h('div', { class: 'sortie' + (x.s ? ' spec' : x.simple ? '' : ' voir') + (choisie ? ' choisie' : '') + (hors ? ' hors' : '') },
      ici && !C.emprunt ? h('button', {
        class: 'case' + (dans ? ' oui' : ''), title: dans ? 'Dans ta liste de ce raid. Touche pour la retirer.' : 'Touche si elle est dans ta liste du jeu.',
        'aria-label': (dans ? 'Retirer ' : 'Ajouter ') + x.nom, onclick: () => poster('api/sorties', { id: x.id, dans: !dans })
      }, dans ? '✓' : '') : null,
      h('div', { class: 'i', onclick: () => { montrerVue('carte'); suivreJoueur = false; requestAnimationFrame(() => { mesurer(); centrer(x.x, x.z, 320); }); selectionner({ type: 'sortie', d: x }); } },
        h('b', null, x.nom),
        sec && sec.id === x.id ? h('div', { class: 'c secours' }, '🛟 Sortie de secours : si celle où tu vas est fermée ou gardée.') : null,
        doute ? h('div', { class: 'c attention' }, '❓ Le jeu la marque « ??? » : pas sûre d\'être ouverte.') : null,
        h('div', { class: 'c' }, conditionSortie(x, dans)), dt ? h('div', { class: 'd' }, dt) : null),
      choisie ? h('button', { class: 'bouton petit', onclick: () => poster('api/cible', {}) }, '✕ Annuler')
        : h('button', { class: 'bouton' + (hors ? '' : ' vert'), onclick: () => allerVers('sortie', x.id, x.nom, x) }, '➜ Y aller')));
  }
  remplir(cont, e);
}
function changerCamp(c) { camp = c; poster('api/reglages', { camp: c }); majSorties(true); majMarques(); }
