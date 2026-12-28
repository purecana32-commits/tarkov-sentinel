'use strict';
// quetes.js : l'onglet Quêtes. Objectifs et compteurs, clés de quête (où les trouver), le conseiller
// (quelle carte, quelle quête d'abord), le bilan des raids.

// ---------- Onglet Quêtes ----------
// Où tu en es sur un objectif qui se compte (3 sur 5). En SPT le chiffre vient du jeu ; sinon c'est toi qui le tiens.
function compteur(o, fait) {
  if (!o.n) return null;
  const lu = ETAT.mode === 'SPT', n = fait ? o.n : Math.min(o.n, (ETAT.compteurs || {})[o.id] || 0);
  const regler = v => ev => { ev.preventDefault(); ev.stopPropagation(); poster('api/compteur', { id: o.id, n: v }); };
  return h('span', { class: 'cpt' },
    lu ? null : h('button', { title: 'Un de moins', disabled: n <= 0, onclick: regler(n - 1) }, '−'),
    h('b', null, n + ' / ' + o.n),
    lu ? null : h('button', { title: 'Un de plus', disabled: n >= o.n, onclick: regler(n + 1) }, '+'));
}
function ligneObjectif(q, o) {
  const fait = ETAT.coches.includes(o.id), ici = objSurCarte(o), aPts = !!C && pointsObjectif(o).length > 0;
  const auto = (ETAT.auto || []).includes(o.id);   // validé par le jeu lui-même (profil SPT) : on ne peut pas le décocher
  const ailleurs = [...new Set((o.cartes || []).map(nomCarte))];
  return h('label', { class: 'obj' + (fait ? ' fait' : '') + (!ici && ailleurs.length ? ' ailleurs' : '') },
    h('input', { type: 'checkbox', checked: fait, disabled: auto, onchange: ev => poster('api/cocher', { id: o.id, fait: ev.target.checked }) }),
    h('span', { class: 't' }, o.t,
      o.opt ? etq('facultatif') : null, o.fir ? etq('trouvé en raid') : null, auto ? etq('✓ lu dans le jeu', 'auto') : null,
      (o.cles || []).map((c, i) => etqCle(o, i)), o.apporter ? etq('🎒 ' + o.apporter, 'cle') : null,
      !ici && ailleurs.length ? etq(court(ailleurs.join(', '), 40)) : null),
    compteur(o, fait),
    aPts && !fait ? h('button', { class: 'voir', title: 'Voir sur la carte', onclick: ev => { ev.preventDefault(); montrerObjectif(q, o); } }, '📍') : null);
}
// ---------- Clés de quête ----------
// Le programme ne voit pas ton inventaire : pour chaque clé, c'est toi qui dis « je l'ai » ou « je ne l'ai pas ».
let cleMontree = null, objIndex = null;
function objParId(id) {
  if (!objIndex) { objIndex = {}; for (const q of Object.values(BASE.quetes)) for (const o of q.objectifs) objIndex[o.id] = o; }
  return objIndex[id] || null;
}
const cleEue = id => (ETAT.cles || {})[id];
// Un groupe de clés (une seule suffit) : 1 = je l'ai, -1 = je ne l'ai pas, 0 = pas dit.
function statutGroupe(ids) {
  if (ids.some(k => cleEue(k) === true)) return 1;
  return ids.every(k => cleEue(k) === false) ? -1 : 0;
}
const clesDemandees = () => (ETAT.conseil || {}).cles || [];
// Les clés dont on montre les endroits sur la carte : celles que tes quêtes demandent et que tu n'as pas dit avoir, plus celle que tu regardes.
function clesAMontrer() {
  const l = new Set(), base = BASE.cles || {};
  for (const c of clesDemandees()) if (c.statut !== 1) for (const id of c.ids) if (base[id]) l.add(id);
  if (cleMontree && base[cleMontree]) l.add(cleMontree);
  const c = ETAT.cible;
  if (c && c.type === 'cle') { const id = (c.id || '').split('|')[1]; if (base[id]) l.add(id); }
  return l;
}
function textePartout(k) {
  const p = k.partout || [], l = [];
  if (p.includes('vestes')) l.push('vestes accrochées');
  if (p.includes('tiroirs')) l.push('tiroirs');
  if (p.includes('scavs')) l.push('poches et sacs des scavs');
  return l.join(', ');
}
const texteTroc = t => 'chez ' + t.marchand + ' (niveau ' + t.niveau + '), en échange de ' + t.contre.join(' + ');
// Le moyen le plus simple d'avoir cette clé, en une phrase.
function resumeCle(id) {
  const k = (BASE.cles || {})[id];
  if (!k) return 'je n\'ai pas d\'information';
  const ou = k.ou || [], t = (k.troc || []).slice().sort((a, b) => a.niveau - b.niveau)[0];
  if (t && t.niveau <= 2) return texteTroc(t);
  const sur = ou.find(o => (o.textes || []).some(x => /chaque raid/.test(x)));
  if (sur) return 'sur ' + sur.nom + ', elle y est à chaque raid';
  const pt = ou.find(o => o.pts && o.min <= 2);
  if (pt) return 'elle peut apparaître sur ' + pt.nom + ' (endroit précis, sur la carte)';
  if ((k.recompense || []).length) return 'récompense de la quête ' + k.recompense[0];
  if (t) return texteTroc(t);
  const pt2 = ou.find(o => o.pts || (o.textes || []).length);
  if (pt2) return 'elle peut apparaître sur ' + pt2.nom;
  if ((k.sur || []).length) return 'sur ' + k.sur.join(', ');
  if ((k.partout || []).length) return 'au hasard, dans les ' + textePartout(k);
  return 'je n\'ai pas d\'information';
}
// « Je l'ai » / « Je ne l'ai pas ». Toucher une deuxième fois le même bouton efface la réponse.
function boutonsCle(ids, apres) {
  const st = statutGroupe(ids);
  const dire = a => async ev => {
    if (ev) { ev.preventDefault(); ev.stopPropagation(); }
    for (const k of (a === true ? [ids[0]] : ids)) await poster('api/cle', a == null ? { id: k } : { id: k, a });
    if (apres) setTimeout(apres, 350);
  };
  return h('span', { class: 'cleChoix' },
    h('button', { class: 'bouton petit' + (st === 1 ? ' vert' : ''), onclick: dire(st === 1 ? null : true) }, st === 1 ? '✓ Je l\'ai' : 'Je l\'ai'),
    h('button', { class: 'bouton petit' + (st === -1 ? ' rouge' : ''), onclick: dire(st === -1 ? null : false) }, st === -1 ? '✗ Je ne l\'ai pas' : 'Je ne l\'ai pas'));
}
// L'étiquette d'une clé sur un objectif : on peut la toucher pour savoir où la trouver.
function etqCle(o, i) {
  const ids = (o.clesId || [])[i], nomC = (o.cles || [])[i];
  if (!ids || !ids.some(k => (BASE.cles || {})[k])) return etq('🔑 ' + nomC, 'cle');
  const st = statutGroupe(ids);
  return h('button', { class: 'etq cle lien' + (st === 1 ? ' eue' : st === -1 ? ' manque' : ''), title: 'Où trouver cette clé ?',
    onclick: ev => { ev.preventDefault(); ev.stopPropagation(); ouvrirCle(ids); } }, (st === 1 ? '🔑 ✓ ' : st === -1 ? '🔑 ✗ ' : '🔑 ') + nomC + (st === 1 ? '' : ' · où la trouver ?'));
}
async function montrerCle(id, carte) {
  cleMontree = id;
  if (carte && carte !== carteId) await choisirCarte(carte);
  const pts = BASE.cles[id].sol.filter(pt => memeCarte(pt.c)).sort((a, b) => a.n - b.n);
  montrerVue('carte');
  if (!pts.length) { majMarques(); return; }
  const uv = pts.map(pt => versCarte(pt.x, pt.z)), us = uv.map(a => a[0]), vs = uv.map(a => a[1]);
  const x0 = Math.min(...us), x1 = Math.max(...us), y0 = Math.min(...vs), y1 = Math.max(...vs), cote = Math.max(220, x1 - x0, y1 - y0);
  suivreJoueur = false; etageAuto = false; etage = etageDe(pts[0].x, pts[0].y, pts[0].z);
  appliquerEtage(); majEtages(); majMarques();
  requestAnimationFrame(() => { mesurer(); cadrer((x0 + x1) / 2 - cote / 2, (y0 + y1) / 2 - cote / 2, cote, cote, 0.2); });
  selectionner({ type: 'cleSol', d: pts[0], k: id });
}
function ouvrirCle(ids) {
  if (typeof ids === 'string') ids = [ids];
  ids = ids.filter(id => (BASE.cles || {})[id]);
  if (!ids.length) return;
  const corps = h('div', { class: 'dlgCorps cleDlg' });
  const ligne = (ic, titre, textes, bouton) => h('div', { class: 'ligneCle' }, h('span', { class: 'ic' }, ic), h('div', null, h('b', null, titre), textes), bouton || null);
  const dessiner = () => {
    if (!dlg.open && corps.isConnected === false && corps.childNodes.length) return;
    const blocs = [];
    for (const id of ids) {
      const k = BASE.cles[id], l = [];
      if (ids.length > 1) blocs.push(h('h3', null, '🔑 ' + k.nom));
      const pour = [...new Set(clesDemandees().filter(c => c.ids.includes(id)).map(c => c.queteNom + (c.carteNom ? ' (' + c.carteNom + ')' : '')))];
      if (pour.length) blocs.push(h('p', null, 'Il te la faut pour : ', h('b', null, pour.join(', ')), '.'));
      for (const t of (k.troc || []).slice().sort((a, b) => a.niveau - b.niveau))
        l.push(ligne('🤝', 'Chez ' + t.marchand + ' (niveau ' + t.niveau + ')', h('small', null, 'En échange de : ' + t.contre.join(' + ') + '.' + (t.apres ? ' Après la quête ' + t.apres + '.' : ''))));
      for (const r of k.recompense || []) l.push(ligne('🎁', 'Récompense de quête', h('small', null, 'Tu la reçois en finissant : ' + r + '.')));
      for (const o of k.ou || []) {
        const tx = o.textes || [];
        l.push(ligne('📍', 'Sur ' + o.nom, [
          tx.map(x => h('small', { class: 'pt' }, '• ' + x)),
          !tx.length && o.pts ? h('small', null, o.min <= 2 ? 'Un endroit réservé à cette clé.' : 'Parmi d\'autres objets : c\'est rare.') : null,
          o.pts ? h('small', null, o.pts + ' endroit' + (o.pts > 1 ? 's marqués' : ' marqué') + ' 🔑 sur la carte.') : null],
          o.c && o.pts ? h('button', { class: 'bouton petit', onclick: () => { dlg.close(); montrerCle(id, o.c); } }, 'Voir') : null));
      }
      if ((k.sur || []).length) l.push(ligne('💀', 'Sur un boss', h('small', null, 'Sur ' + k.sur.join(', ') + '.')));
      for (const a of k.autres || []) l.push(ligne('📦', 'Aussi', h('small', null, a)));
      if ((k.partout || []).length) l.push(ligne('🎲', 'Au hasard, sur toutes les cartes', h('small', null, 'Dans les ' + textePartout(k) + '. Fouille-les quand tu passes à côté.')));
      if (!l.length) l.push(h('p', { class: 'doux' }, 'Je n\'ai pas d\'information sur cette clé.'));
      blocs.push(l);
      const portes = [...new Set((k.portes || []).map(p => nomCarte(p.c)))];
      if (portes.length) blocs.push(h('p', { class: 'doux' }, 'Sa porte est sur : ' + portes.join(', ') + ' (calque « Portes à clé »).'));
      if (k.wiki) blocs.push(h('p', { class: 'doux' }, h('a', { href: k.wiki, target: '_blank', rel: 'noopener' }, 'Photos des endroits sur le wiki (en anglais)')));
    }
    blocs.push(h('div', { class: 'actions' }, boutonsCle(ids, dessiner)));
    blocs.push(h('p', { class: 'doux' }, 'Je ne vois pas ton inventaire : dis-moi si tu as la clé. Si tu ne l\'as pas, je ne t\'envoie pas devant la porte et, en raid, je t\'emmène là où elle peut apparaître.'));
    blocs.push(h('p', { class: 'doux' }, 'D\'après le wiki et les données des cartes. Une clé n\'apparaît pas à chaque raid, sauf si c\'est écrit. Dès le niveau 15, regarde aussi au marché aux puces.'));
    remplir(corps, blocs);
  };
  dessiner();
  ouvrir('🔑 ' + (ids.length === 1 ? BASE.cles[ids[0]].nom : 'Une de ces clés suffit'), null, corps);
}

// ---------- Le conseiller ----------
const prioQuete = id => ((ETAT.conseil || {}).priorites || {})[id] || null;
const parPriorite = (a, b) => ((prioQuete(a.id) || {}).rang || 999) - ((prioQuete(b.id) || {}).rang || 999);
// Le numéro d'une quête : sa place dans l'ordre conseillé (1 = à faire en premier). C'est le même partout dans le logiciel.
function numQ(id) {
  const p = prioQuete(id);
  return p && p.rang ? h('span', { class: 'numQ', title: 'Numéro ' + p.rang + ' dans l\'ordre conseillé' }, String(p.rang)) : null;
}
// Une quête dans le plan : son numéro et son nom. La toucher ouvre sa fiche.
function pastilleQ(id, suite) {
  const q = BASE.quetes[id];
  return h('button', { class: 'pastQ', onclick: () => q && ouvrirQuete(q) }, h('span', { class: 't' }, numQ(id), h('span', { class: 'n' }, q ? q.nom : '?')), suite || null);
}
function montrerAPrendre() {
  const d = $('#ongletQuetes details.prendre');
  if (d) { d.open = true; d.scrollIntoView({ block: 'start', behavior: 'smooth' }); }
}
// Pendant le raid : les objectifs dans l'ordre le plus court, puis la sortie.
function carteTrajet() {
  const t = ETAT.trajet;
  if (!t || !t.etapes.length || !posJoueur()) return null;
  const p = posJoueur(), c = ETAT.cible;
  // La sortie de secours : où aller si la sortie du trajet est fermée ou gardée.
  const fin = t.etapes[t.etapes.length - 1], sec = fin.type === 'sortie' ? secoursDe(fin.id) : null;
  return h('div', { class: 'conseil trajet' },
    h('div', { class: 'ctitre' }, h('b', null, '🧭 Trajet conseillé'), h('span', null, metres(t.total) + ' m en tout')),
    t.etapes.map((e, i) => {
      const vise = c && c.type === e.type && c.id === e.id;
      return h('div', { class: 'etape' + (vise ? ' visee' : ''), onclick: () => { allerVers(e.type, e.id, e.nom, e, e.obj); montrerVue('carte'); } },
        h('span', { class: 'no' }, e.type === 'sortie' ? '🚪' : String(i + 1)),
        h('span', { class: 't' }, h('b', null, e.type === 'sortie' ? 'Sortie : ' + e.nom : e.type === 'butin' ? '💰 ' + e.nom : e.type === 'cle' ? '🔑 Chercher : ' + e.nom : e.nom), e.obj ? h('small', null, court(e.obj, 90)) : null,
          e.autres ? h('small', null, e.autres + ' autre' + (e.autres > 1 ? 's endroits possibles' : ' endroit possible') + ' : si ce n\'est pas là, touche « Passer »') : null),
        h('span', { class: 'd' }, metres(i === 0 ? dist(p, e) : e.d) + ' m'));
    }),
    sec ? h('div', { class: 'etape secours', onclick: () => { allerVers('sortie', sec.id, sec.nom, sec); montrerVue('carte'); } },
      h('span', { class: 'no' }, '🛟'),
      h('span', { class: 't' }, h('b', null, 'Secours : ' + sec.nom), h('small', null, 'Si la sortie est fermée ou gardée.')),
      h('span', { class: 'd' }, '+ ' + metres(sec.d) + ' m')) : null,
    t.laisses.length ? h('div', { class: 'laisse' }, '⏱ Pas le temps pour : ' + t.laisses.join(' ; ') + '. Garde ça pour le prochain raid.') : null,
    h('div', { class: 'note' }, 'L\'ordre le plus court pour tout faire et finir à une sortie. Les distances sont en ligne droite. Touche une étape pour y aller.'),
    !ETAT.reglages.guide ? h('div', { class: 'actions' }, h('button', { class: 'bouton fort', onclick: () => poster('api/reglages', { guide: true }) }, '🧭 Suis ce trajet tout seul')) : null);
}
// Hors raid : quoi rendre, quelle carte lancer, quelle quête d'abord.
// L'heure dans le jeu : elle avance 7 fois plus vite que la vraie. Le jeu propose deux heures, à 12 h d'écart.
function texteHeures() {
  const ms = (Date.now() + decalage) * 7 + 3 * 3600e3;
  return [ms, ms + 43200e3].map(m => {
    const d = new Date(m % 86400e3), hh = d.getUTCHours();
    return String(hh).padStart(2, '0') + ':' + String(d.getUTCMinutes()).padStart(2, '0') + (hh >= 6 && hh < 21 ? ' ☀️ jour' : ' 🌙 nuit');
  }).join('  ·  ');
}
// Tes derniers raids. Le programme ne sait pas si tu es sorti vivant : il te le demande.
function carteBilan() {
  const b = ETAT.bilan;
  if (!b || enRaid() || ETAT.raid.chargement) return null;
  const d = b.dernier, e = [], rep = b.vivants + b.morts;
  const repondre = v => () => poster('api/bilan', { debut: d.debut, vivant: v });
  if (ETAT.maintenant - d.fin < 12 * 3600e3) {
    const km = d.metres >= 1000 ? (d.metres / 1000).toFixed(1).replace('.', ',') + ' km' : d.metres + ' m';
    e.push(h('div', { class: 'ligne' }, h('span', { class: 'ic' }, d.vivant == null ? '❔' : d.vivant ? '✅' : '💀'),
      h('div', null, h('b', null, 'Dernier raid : ' + d.carte + ' · ' + d.minutes + ' min'),
        h('small', null, d.captures + ' capture' + (d.captures > 1 ? 's' : '') + (d.metres > 50 ? ' · au moins ' + km + ' à pied' : '')),
        (d.faits || []).map(x => h('small', { class: 'pt' }, '✓ ' + court(x, 90))),
        d.vivant == null ? h('small', null, 'Je ne peux pas voir si tu es sorti vivant. Dis-le-moi :')
          : h('small', null, d.vivant ? 'Sorti vivant.' : 'Mort.' + (d.sortie ? ' La sortie que j\'avais comptée est retirée.' : '')))));
    e.push(h('div', { class: 'actions' },
      h('button', { class: 'bouton' + (d.vivant === true ? ' vert' : ''), onclick: repondre(true) }, '✅ Sorti vivant'),
      h('button', { class: 'bouton' + (d.vivant === false ? ' fort' : ''), onclick: repondre(false) }, '💀 Mort')));
  }
  e.push(h('details', null, h('summary', null, 'Mes raids en ' + nomMode(ETAT.mode) + ' (' + b.total + ')' + (rep ? ' · ' + b.vivants + ' sur ' + rep + ' sorti' + (b.vivants > 1 ? 's' : '') + ' vivant' : '')),
    b.liste.map(r => h('div', { class: 'raidL' }, h('span', null, r.vivant == null ? '❔' : r.vivant ? '✅' : '💀'),
      h('span', { class: 't' }, r.carte), h('span', { class: 'doux' }, new Date(r.debut).toLocaleDateString('fr-FR', { day: '2-digit', month: '2-digit' }) + ' ' + heureCourte(r.debut) + ' · ' + r.minutes + ' min')))));
  return h('div', { class: 'conseil bilan' }, h('div', { class: 'ctitre' }, h('b', null, '📊 Mes raids')), e);
}
function carteConseil() {
  const k = ETAT.conseil;
  if (!k || k.erreur) return null;
  const e = [], actives = quetesActives();
  // Le plan : les quêtes rangées par groupe, dans l'ordre de leurs numéros.
  const groupe = g => actives.filter(q => (prioQuete(q.id) || {}).groupe === g).sort(parPriorite);
  const rendre = groupe('rendre'), planque = groupe('planque'), enPassant = groupe('partout'), attente = groupe('attente'), bloquees = groupe('bloquee');
  const etape = (ic, titre, sous, pastilles, bouton, classe) => h('div', { class: 'ligne plan' + (classe ? ' ' + classe : '') }, h('span', { class: 'ic' }, ic),
    h('div', null, h('div', { class: 'tt' }, h('b', null, titre), bouton || null), sous ? h('small', null, sous) : null, pastilles && pastilles.length ? h('div', { class: 'pastilles' }, pastilles) : null));
  const chez = q => q.marchand ? h('i', null, '→ ' + q.marchand) : null;
  if (k.relire) e.push(h('div', { class: 'ligne alerteDouce' }, h('span', { class: 'ic' }, '📷'),
    h('div', null, h('b', null, 'Mets tes quêtes à jour'), h('small', null, 'Ton raid est fini. Dans le jeu : Personnage, puis Quêtes, puis ' + toucheCapture() + '. Je relis tes pourcentages tout seul.'),
      h('small', null, 'Pour un compteur exact (2/5 tués…) : clique sur la quête pour l\'ouvrir, puis ' + toucheCapture() + '.'))));
  if (rendre.length) e.push(etape('🎁', 'D\'abord : rends ' + (rendre.length > 1 ? 'ces ' + rendre.length + ' quêtes' : 'cette quête'), 'Tout est fait, il ne reste qu\'à voir le marchand.', rendre.map(q => pastilleQ(q.id, chez(q)))));
  if (planque.length) e.push(etape('🏠', 'Sans raid : remets les objets', 'Si tu as les objets, la quête se finit chez le marchand.', planque.map(q => pastilleQ(q.id, chez(q)))));
  const pm = k.prendreMarchands || [];
  if (pm.length) e.push(etape('🤝', 'Prends tes nouvelles quêtes (' + (k.prendreTotal || 0) + ')', 'Chez ' + pm.map(m => m.nom + (m.n > 1 ? ' (' + m.n + ')' : '')).join(', ') + '. Tu les feras dans les mêmes raids.', null,
    h('button', { class: 'bouton petit', onclick: montrerAPrendre }, 'Voir')));
  // Clés : celles que tes quêtes en cours demandent. Une ligne par clé.
  const parCle = new Map();
  for (const c of k.cles || []) {
    const cle = c.ids.join('+');
    if (!parCle.has(cle)) parCle.set(cle, { ids: c.ids, nom: c.nom, statut: c.statut, pour: new Set() });
    parCle.get(cle).pour.add(c.queteNom + (c.carteNom ? ' (' + c.carteNom + ')' : ''));
  }
  const lignesCles = [...parCle.values()], aDire = lignesCles.filter(c => c.statut !== 1).length;
  if (lignesCles.length) e.push(h('div', { class: 'ligne' + (aDire ? ' alerteDouce' : '') }, h('span', { class: 'ic' }, '🔑'),
    h('div', null, h('b', null, aDire ? 'Clés à avoir avant de partir' : 'Tes clés de quête'),
      lignesCles.map(c => h('div', { class: 'cleL' },
        h('small', { class: 'pt' }, h('strong', null, c.nom), ' — pour ' + [...c.pour].join(', ')),
        c.statut !== 1 ? h('small', null, 'Pour l\'avoir : ' + resumeCle(c.ids[0]) + '.') : null,
        h('div', { class: 'rangee' }, boutonsCle(c.ids), h('button', { class: 'bouton petit', onclick: () => ouvrirCle(c.ids) }, 'Où la trouver ?')))),
      aDire ? h('small', null, 'Je ne vois pas ton inventaire. Sans la clé, la porte reste fermée : dis-moi si tu l\'as, sinon je ne t\'y envoie pas.') : null)));
  const cleDe = id => (k.cles || []).some(c => c.quete === id && c.statut === 0);
  // Les raids, dans l'ordre : le premier est celui où tu avances le plus. Les trois premiers en détail, les autres en une ligne.
  const cartes = k.cartes || [], RAIDS = 3;
  cartes.slice(0, RAIDS).forEach((c, i) => {
    const nq = c.quetes.length;
    e.push(etape('🗺️', 'Raid ' + (c.no || i + 1) + ' : ' + c.nom,
      (i === 0 ? 'C\'est là que tu avances le plus : ' : '') + nq + ' quête' + (nq > 1 ? 's' : '') + ', ' + c.objectifs + ' objectif' + (c.objectifs > 1 ? 's' : ''),
      c.quetes.map(q => pastilleQ(q.id, [q.finit ? h('i', { class: 'fin' }, '✓ se finit ici') : null, cleDe(q.id) ? h('i', { class: 'cle' }, '🔑 clé') : null])),
      carteId !== c.id ? h('button', { class: 'bouton petit', onclick: () => choisirCarte(c.id) }, 'Ouvrir') : null, i === 0 ? 'premier' : ''));
  });
  if (cartes.length > RAIDS) e.push(etape('🗺️', 'Ensuite', cartes.slice(RAIDS).map(c => c.nom + ' (' + c.quetes.length + ')').join(', ')));
  if (enPassant.length) e.push(etape('🧭', 'En passant, sur la carte que tu veux', 'Elles avancent pendant tes autres raids.', enPassant.map(q => pastilleQ(q.id))));
  else if (k.partout && cartes.length) e.push(etape('🧭', 'En passant', k.partout + ' objectif' + (k.partout > 1 ? 's' : '') + ' de ces quêtes se ' + (k.partout > 1 ? 'font' : 'fait') + ' sur la carte que tu veux.'));
  if (attente.length) e.push(etape('⏳', 'Rien à faire en raid pour l\'instant', 'Il reste un niveau à atteindre, un marchand à monter ou une autre condition.', attente.map(q => pastilleQ(q.id))));
  if (bloquees.length) e.push(etape('🔒', 'Bloquées : il te manque une clé', 'Trouve la clé d\'abord : le bouton « Où la trouver ? » est juste au-dessus.',
    bloquees.map(q => pastilleQ(q.id, (prioQuete(q.id) || {}).cle ? h('i', { class: 'cle' }, '🔑 ' + prioQuete(q.id).cle) : null))));
  // Mode farm : les cartes où il y a le plus à fouiller, d'après le nombre de coffres, caisses, ordinateurs et caches.
  if (ETAT.reglages.farm) {
    const vus = new Set(), riches = BASE.ordreCartes.map(id => BASE.cartes[id]).filter(c => c && c.richesse && !vus.has(c.grp) && vus.add(c.grp)).sort((a, b) => b.richesse - a.richesse).slice(0, 3);
    e.push(h('div', { class: 'ligne' }, h('span', { class: 'ic' }, '💰'),
      h('div', null, h('b', null, 'Mode farm activé'), h('small', null, 'En raid, le guide passe aussi par les coffres, caisses, ordinateurs et caches, puis la sortie.'),
        riches.length ? h('small', null, 'Le plus de butin : ' + riches.map(c => c.nom).join(', ') + '.') : null,
        C && C.butinResume ? h('small', { class: 'pt' }, 'Sur ' + C.nom + ' : ' + C.butinResume + '.') : null,
        estPvp() ? h('small', null, 'En PvP, ces endroits attirent aussi les autres joueurs.') : null),
      h('button', { class: 'bouton petit', onclick: () => poster('api/reglages', { farm: false }) }, 'Couper')));
  }
  // Balles : la meilleure que tes marchands vendent pour ton arme (le détail est dans la fenêtre « Quelles balles acheter ? »).
  const kb = k.balles;
  if (kb) e.push(h('div', { class: 'ligne' }, h('span', { class: 'ic' }, '🔫'),
    h('div', null, h('b', null, kb.arme ? 'Balles pour ton ' + kb.arme + (kb.balle ? ' : ' + kb.balle : '') : 'Quelles balles acheter ?'),
      h('small', null, !kb.pret ? 'Les offres des marchands ne sont pas encore sur ce PC.'
        : !kb.arme ? 'Dis-moi ton arme : je te donne la meilleure balle que tes marchands vendent.'
          : kb.balle ? kb.offre.marchand + ' niveau ' + kb.offre.niv + ' · ' + prixBalle(kb.offre) + ' · ' + (kb.classe ? 'perce la classe ' + kb.classe : 'ne perce pas les gilets')
            : 'Rien à acheter chez tes marchands pour ce calibre (' + kb.calibre + ').')),
    h('button', { class: 'bouton petit', onclick: () => ouvrirBalles() }, 'Voir')));
  if (ETAT.mode !== 'SPT') {
    heureEl = h('small', null, texteHeures());
    e.push(h('div', { class: 'ligne' }, h('span', { class: 'ic' }, '🕐'),
      h('div', null, h('b', null, 'Heure dans le jeu'), heureEl, h('small', null, 'Le jeu te propose ces deux heures au lancement. Prends celle de jour : on y voit mieux. (Calculée d\'après l\'horloge du PC.)'))));
  }
  if (!e.length) return null;
  return h('div', { class: 'conseil' }, h('div', { class: 'ctitre' }, h('b', null, '🧠 Ton plan'), actives.length ? h('span', null, 'suis les numéros') : null), e);
}
// Les quêtes que tu peux aller prendre chez les marchands (d'après celles que tu as finies).
function blocAPrendre() {
  const k = ETAT.conseil;
  if (!k || k.erreur) return null;
  const l = k.prendre || [], tard = k.plusTard || [];
  if (!l.length && !tard.length) return null;
  const fiche = q => h('div', { class: 'aprendre', onclick: () => BASE.quetes[q.id] && ouvrirQuete(BASE.quetes[q.id]) },
    h('b', null, q.nom), h('small', null, q.marchand + (q.niveau ? ' · niveau ' + q.niveau : '') + (q.niveauMarchand ? ' · marchand niveau ' + q.niveauMarchand : '') + (q.pourquoi ? ' · ' + q.pourquoi : '')));
  const niveaux = [[0, 'je ne sais pas']]; for (let i = 1; i <= 79; i++) niveaux.push([i, String(i)]);
  return h('details', null, h('summary', null, 'Quêtes à aller prendre (' + (k.prendreTotal || l.length) + ')'),
    h('p', { class: 'doux', style: 'font-size:13.5px;margin:6px 0' }, 'D\'après les quêtes que tu as finies. Vérifie chez le marchand : je ne vois pas ton niveau ni celui des marchands. ',
      'Mon niveau : ', h('select', { onchange: ev => poster('api/reglages', { niveau: +ev.target.value }) }, niveaux.map(([v, t]) => h('option', { value: v, selected: v === (ETAT.reglages.niveau || 0) }, t))),
      !k.niveauRegle ? ' (je compte niveau ' + k.niveau + ' d\'après tes quêtes)' : ''),
    l.map(fiche),
    tard.length ? [h('p', { class: 'doux', style: 'font-size:13.5px;margin:10px 0 4px' }, 'Bientôt, quand tu auras le niveau :'), tard.map(fiche)] : null);
}

function carteQuete(q, couleur) {
  const prio = prioQuete(q.id);
  const raisons = prio ? (prio.raisons || []).filter(r => !r.startsWith('tout est fait')).map(r => r.startsWith('se finit sans raid') ? '🏠 ' + r : r.startsWith('il te manque la clé') ? '🔒 ' + r : r) : [];
  // Où elle se range dans le plan : le raid où la faire, ou « en passant ».
  const place = !prio ? null : prio.groupe === 'raid' ? '🗺️ Raid ' + prio.raid + ' : ' + prio.carte : prio.groupe === 'partout' ? '🧭 En passant, sur la carte que tu veux'
    : prio.groupe === 'attente' ? '⏳ Rien à faire en raid pour l\'instant' : null;
  // L'avancée ne compte que les objectifs obligatoires.
  const oblig = q.objectifs.filter(o => !o.opt), liste = oblig.length ? oblig : q.objectifs;
  const faits = liste.filter(o => ETAT.coches.includes(o.id)).length, tout = liste.length > 0 && faits === liste.length;
  // En SPT, c'est le jeu qui dit si la quête est à rendre (sa version peut demander autre chose que la liste d'ici).
  const rendre = ETAT.mode === 'SPT' ? (ETAT.arendre || []).includes(q.id) : tout;
  // La barre compte comme le jeu : la moyenne de l'avancée des objectifs (1 eau livrée sur 3 = un tiers de l'objectif).
  const part = o => ETAT.coches.includes(o.id) ? 1 : o.n > 1 ? Math.min(1, ((ETAT.compteurs || {})[o.id] || 0) / o.n) : 0;
  const moy = l => l.length ? 100 * l.reduce((s, o) => s + part(o), 0) / l.length : 0;
  // Le pourcentage que le jeu affichait sur ta capture de la liste des quêtes.
  const jeu = (ETAT.avancee || {})[q.id];
  const ecart = !!jeu && Math.abs(jeu.p - moy(liste)) > 3 && Math.abs(jeu.p - moy(q.objectifs)) > 3;
  return h('div', { class: 'carteQ' + (rendre ? ' rendre' : ''), style: couleur ? '--c:' + couleur : null },
    h('div', { class: 'tete', onclick: () => ouvrirQuete(q) }, numQ(q.id), h('h3', null, q.nom),
      h('small', null, q.marchand + ' · ', h('b', null, faits + '/' + liste.length),
        jeu ? h('span', { class: 'etq jeu' + (ecart ? ' ecart' : ''), title: 'Lu sur ta capture de la liste des quêtes, à ' + heureCourte(jeu.t) }, '📷 ' + Math.round(jeu.p) + ' %') : null)),
    h('div', { class: 'avance' }, h('i', { style: 'width:' + Math.round(moy(liste)) + '%' })),
    place || raisons.length ? h('div', { class: 'pourquoi' }, place ? h('b', null, place) : null, place && raisons.length ? ' · ' : null, raisons.join(' · ')) : null,
    rendre ? h('div', { class: 'aRendre' }, '🎁 Tout est fait : va la rendre à ' + (q.marchand || 'ton marchand') + '.') : null,
    ecart ? h('div', { class: 'ecartJeu' }, 'Le jeu dit ' + Math.round(jeu.p) + ' % pour cette quête : ce n\'est pas ce qui est coché ici. ',
      jeu.aide ? ['D\'après ce chiffre, c\'est ', h('b', null, jeu.aide), '. '] : 'Je ne peux pas deviner quel objectif. ',
      'Pour que je le lise tout seul : dans le jeu, clique sur cette quête pour l\'ouvrir, puis ' + toucheCapture() + '.') : null,
    q.objectifs.map(o => ligneObjectif(q, o)),
    h('div', { class: 'actions' },
      h('button', { class: 'bouton petit', onclick: () => ouvrirQuete(q) }, '📷 Photos et aide'),
      q.video ? h('a', { class: 'bouton petit', href: 'https://www.youtube.com/watch?v=' + q.video.id, target: '_blank', rel: 'noopener', style: 'text-decoration:none;color:inherit' }, '▶ Vidéo') : null,
      h('button', { class: 'bouton petit', onclick: () => poster('api/quete', { id: q.id, statut: 'finie' }) }, '✓ Finie')));
}
// Un chapitre de l'histoire, tel que le jeu l'affichait sur ta capture de l'onglet Histoire (on ne peut pas le cocher ici).
function carteHistoire(c) {
  return h('div', { class: 'carteQ histoire' },
    h('div', { class: 'tete' }, h('h3', null, '📖 ' + c.nom),
      h('small', null, 'Histoire' + (c.statut ? ' · ' + c.statut.toLowerCase() : ''), h('span', { class: 'etq jeu', title: 'Lu sur ta capture de l\'onglet Histoire' }, '📷 ' + heureCourte(c.t)))),
    c.objectifs.map(o => h('div', { class: 'obj lu' + (o.fait ? ' fait' : '') },
      h('span', { class: 'caseLue' }, o.fait ? '☑' : '☐'),
      h('span', { class: 't' }, o.t, o.opt ? etq('facultatif') : null),
      o.compte || o.pct != null ? h('span', { class: 'cpt' }, h('b', null, o.compte || (o.pct + ' %'))) : null)),
    h('p', { class: 'doux', style: 'font-size:13px;margin:8px 0 0' }, 'C\'est ce que le jeu affichait sur ta capture. Pour le mettre à jour : refais une capture (' + toucheCapture() + ') de l\'onglet Histoire.'),
    h('div', { class: 'actions' }, h('button', { class: 'bouton petit', onclick: () => poster('api/histoire', { oublier: c.nom }) }, 'Retirer')));
}
function majQuetes(force) {
  const tj = ETAT.trajet && posJoueur() ? ETAT.trajet : null;
  const sig = JSON.stringify([carteId, ETAT.mode, ETAT.quetes, ETAT.coches, ETAT.compteurs, ETAT.auto, ETAT.arendre, ETAT.avancee, ETAT.histoire, ETAT.conseil, tj, tj && ETAT.pos && ETAT.pos.t, ETAT.cible && ETAT.cible.id, ETAT.reglages.guide, ETAT.reglages.niveau, ETAT.reglages.farm, ETAT.bilan, ETAT.modeChoisi, ETAT.cles, C && C.id, tj && ETAT.secours && ETAT.secours.id]);
  if (!force && sig === sigQuetes) return;
  sigQuetes = sig;
  const cont = $('#ongletQuetes'), actives = quetesActives(), couleurs = couleursQuetes(), e = [];
  // Les quêtes s'affichent dans l'ordre conseillé : à rendre d'abord, puis les plus utiles.
  const ici = actives.filter(q => couleurs.has(q.id)).sort(parPriorite), autres = actives.filter(q => !couleurs.has(q.id)).sort(parPriorite);
  const ouvert = cont.querySelector('details.prendre') ? cont.querySelector('details.prendre').open : false;
  const dAutres = cont.querySelector('details.autres'), autresOuvert = dAutres ? dAutres.open : !C;
  const tete = enRaid() && tj ? carteTrajet() : carteConseil();
  if (tete) e.push(tete);
  const bilan = carteBilan();
  if (bilan) { const dv = cont.querySelector('.bilan details'); if (dv && dv.open) bilan.querySelector('details').open = true; e.push(bilan); }
  if (C) {
    const sac = new Set();
    for (const q of ici) {
      for (const k of q.cles || []) if (memeCarte(k.carte)) sac.add('🔑 ' + k.nom);
      for (const o of q.objectifs) {
        if (ETAT.coches.includes(o.id) || !objSurCarte(o)) continue;
        for (const k of o.cles || []) sac.add('🔑 ' + k);
        if (o.apporter) sac.add('🎒 ' + o.apporter);
      }
    }
    if (sac.size) e.push(h('div', { class: 'sac' }, h('b', null, 'À emporter pour ' + C.nom + ' :'), [...sac].map(t => h('div', null, t))));
    e.push(h('h2', null, 'Mes quêtes sur ' + C.nom + ' (' + ici.length + ')'));
    if (!ici.length) e.push(h('p', { class: 'doux' }, 'Aucune quête en cours sur cette carte.'));
    for (const q of ici) e.push(carteQuete(q, couleurs.get(q.id)));
  }
  const hist = ETAT.histoire || [];
  if (hist.length) { e.push(h('h2', null, 'Histoire (' + hist.length + ')')); for (const c of hist) e.push(carteHistoire(c)); }
  if (autres.length) e.push(h('details', { class: 'autres', open: autresOuvert }, h('summary', null, 'Mes autres quêtes en cours (' + autres.length + ')'), autres.map(q => carteQuete(q, null))));
  const prendre = blocAPrendre();
  if (prendre) { prendre.className = 'prendre'; prendre.open = ouvert; e.push(prendre); }
  e.push(h('div', { class: 'actions' }, h('button', { class: 'bouton', onclick: ouvrirRecherche }, '➕ Ajouter ou chercher une quête'),
    LOCAL ? h('button', { class: 'bouton', onclick: ouvrirWipe }, '🔄 Nouveau wipe') : null));
  e.push(h('p', { class: 'doux', style: 'font-size:13.5px;margin-top:14px' }, ETAT.mode === 'SPT'
    ? 'SPT : je lis ton profil. Objectifs validés et compteurs se mettent à jour tout seuls après chaque raid.'
    : 'Jeu officiel : les quêtes prises et finies sont lues dans les journaux du jeu. Un objectif « va à tel endroit » se coche tout seul quand une capture te place dedans.'));
  if (ETAT.mode !== 'SPT') e.push(h('div', { class: 'astuce' }, h('b', null, '📷 Pour que je lise où tu en es : '),
    'dans le jeu, hors raid, ouvre Personnage puis Quêtes, et appuie sur ' + toucheCapture() + '. Onglet Annexes : je lis la liste et le pourcentage de chaque quête. Onglet Histoire : je lis le chapitre affiché et ses objectifs. S\'il y a plus de quêtes que l\'écran n\'en montre, descends dans la liste et refais une capture.',
    ETAT.diag.taches ? h('div', { class: 'doux', style: 'margin-top:6px' }, ETAT.diag.taches) : null));
  remplir(cont, e);
}
function montrerObjectif(q, o) {
  const pts = pointsObjectif(o);
  if (!pts.length) return;
  const uv = pts.map(pt => versCarte(pt.x, pt.z)), us = uv.map(a => a[0]), vs = uv.map(a => a[1]);
  const x0 = Math.min(...us), x1 = Math.max(...us), y0 = Math.min(...vs), y1 = Math.max(...vs), cote = Math.max(170, x1 - x0, y1 - y0);
  suivreJoueur = false; etageAuto = false; etage = etageDe(pts[0].x, pts[0].y, pts[0].z);
  montrerVue('carte');
  appliquerEtage(); majEtages(); majMarques();
  requestAnimationFrame(() => { mesurer(); cadrer((x0 + x1) / 2 - cote / 2, (y0 + y1) / 2 - cote / 2, cote, cote, 0.2); });
  selectionner({ type: 'quete', q, o, pt: pts[0], n: q.objectifs.indexOf(o) + 1 });
}
