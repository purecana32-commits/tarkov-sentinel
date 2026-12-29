'use strict';
// fenetres.js : les fenêtres qui s'ouvrent par-dessus. Fiche d'une quête et ses photos, recherche, réglages,
// nouveau wipe, mode de jeu, vue téléphone.

// ---------- Fenêtres ----------
const dlg = $('#dlg'), dlgPhoto = $('#dlgPhoto');
for (const d of [dlg, dlgPhoto]) d.addEventListener('click', e => { if (e.target === d) d.close(); });
function ouvrir(titre, sousTitre, corps) {
  dlg.replaceChildren(
    h('div', { class: 'dlgTete' }, h('h2', null, titre, sousTitre ? h('small', null, sousTitre) : null), h('button', { class: 'fermer', onclick: () => dlg.close(), 'aria-label': 'Fermer' }, '×')),
    corps);
  if (!dlg.open) dlg.showModal();
  corps.scrollTop = 0;
}

function ouvrirQuete(q) {
  const corps = h('div', { class: 'dlgCorps' }), statut = ETAT.quetes[q.id];
  const besoin = new Set();
  for (const k of q.cles || []) besoin.add('🔑 ' + k.nom + (k.carte ? ' (' + nomCarte(k.carte) + ')' : ''));
  for (const o of q.objectifs) { if (o.apporter) besoin.add('🎒 À emporter : ' + o.apporter); if (o.objet) besoin.add((o.fir ? '🔎 À trouver en raid : ' : '📦 À donner : ') + o.objet); }
  const photos = h('div', { class: 'galerie' }, h('p', { class: 'doux' }, 'Je cherche les photos…'));
  const source = h('p', { class: 'doux', style: 'font-size:13.5px' });
  // Sa place dans ton plan (son numéro, et pourquoi), puis ce qu'elle rapporte une fois rendue.
  const prio = statut === 'active' ? prioQuete(q.id) : null, gains = [];
  if (q.xp) gains.push(q.xp.toLocaleString('fr-FR') + ' points d\'expérience');
  if ((q.ouvre || []).length) gains.push('ouvre le marchand ' + q.ouvre.join(' et '));
  if (q.offres) gains.push('ouvre ' + (q.offres > 1 ? q.offres + ' achats' : 'un achat') + ' chez les marchands' + ((q.achats || []).length ? ' (' + q.achats.join(', ') + (q.offres > q.achats.length ? '…' : '') + ')' : ''));
  if (q.kappa) gains.push('compte pour le Kappa');
  remplir(corps,
    prio && prio.rang ? h('p', { class: 'placeQ' }, numQ(q.id), h('span', null, h('b', null, 'Numéro ' + prio.rang + ' dans ton plan'),
      prio.groupe === 'raid' ? ' · raid ' + prio.raid + ' : ' + prio.carte : prio.groupe === 'partout' ? ' · en passant, sur la carte que tu veux' : '',
      (prio.raisons || []).length ? [h('br'), prio.raisons.join(' · ')] : null)) : null,
    h('h3', null, 'Ce qu\'il faut faire'),
    q.objectifs.map(o => ligneObjectif(q, o)),
    besoin.size ? [h('h3', null, 'Ce qu\'il te faut'), [...besoin].map(t => h('p', null, t))] : null,
    gains.length ? [h('h3', null, 'Ce qu\'elle rapporte'), h('p', null, '🎁 ' + gains.join(' · '))] : null,
    (q.suite || []).some(id => BASE.quetes[id]) ? [h('h3', null, 'Ce que ça débloque'),
      h('p', null, q.suite.map(id => BASE.quetes[id]).filter(Boolean).map(x => x.nom + (x.marchand ? ' (' + x.marchand + (x.niveau > 1 ? ', niveau ' + x.niveau : '') + ')' : '')).join(' · '))] : null,
    h('h3', null, 'Où chercher (photos du wiki)'), photos, source,
    h('h3', null, 'Aller plus loin'),
    h('div', { class: 'actions' },
      q.video ? h('a', { class: 'bouton', href: 'https://www.youtube.com/watch?v=' + q.video.id, target: '_blank', rel: 'noopener', style: 'text-decoration:none;color:inherit' },
        '▶ Vidéo ' + (q.video.langue === 'fr' ? 'en français' : 'en ' + q.video.langue) + ' · ' + q.video.chaine + ' · ' + q.video.duree) : null,
      /^https:\/\/escapefromtarkov\.fandom\.com\//.test(q.wiki || '') ? h('a', { class: 'bouton', href: q.wiki, target: '_blank', rel: 'noopener', style: 'text-decoration:none;color:inherit' }, '🌐 Page du wiki (anglais)') : null,
      statut === 'active' ? h('button', { class: 'bouton', onclick: () => { poster('api/quete', { id: q.id, statut: 'finie' }); dlg.close(); } }, '✓ Quête finie') : null,
      statut === 'active' ? h('button', { class: 'bouton', onclick: () => { poster('api/quete', { id: q.id, statut: 'retiree' }); dlg.close(); } }, '✕ Retirer de ma liste') : null,
      statut !== 'active' ? h('button', { class: 'bouton fort', onclick: () => { poster('api/quete', { id: q.id, statut: 'active' }); dlg.close(); } }, '➕ Suivre cette quête') : null));
  ouvrir(q.nom, (q.en && q.en !== q.nom ? q.en + ' · ' : '') + q.marchand + (q.niveau ? ' · niveau ' + q.niveau : ''), corps);
  fetch('api/wiki/' + q.id).then(r => r.json()).then(w => {
    const ims = w.images || [];
    if (!ims.length) { photos.replaceChildren(h('p', { class: 'doux' }, w.erreur ? 'Impossible de joindre le wiki pour l\'instant (il faut Internet).' : 'Pas de photo pour cette quête sur le wiki.')); return; }
    remplir(photos, ims.map((im, i) => h('figure', { onclick: () => ouvrirPhoto(ims, i) },
      h('img', { src: im.m || im.u, alt: im.l || '', loading: 'lazy' }), im.l ? h('figcaption', null, im.l) : null)));
    source.textContent = 'Photos : ' + (w.source || 'wiki Escape from Tarkov') + '. Elles viennent directement du wiki (il faut Internet). Les légendes sont en anglais.';
  }).catch(() => photos.replaceChildren(h('p', { class: 'doux' }, 'Impossible de charger les photos.')));
}

let photoListe = [], photoIndex = 0;
function ouvrirPhoto(liste, i) {
  photoListe = liste; photoIndex = i;
  const img = h('img', { alt: '' }), leg = h('p');
  const aller = d => { photoIndex = (photoIndex + d + photoListe.length) % photoListe.length; img.src = photoListe[photoIndex].u; leg.textContent = (photoIndex + 1) + ' / ' + photoListe.length + (photoListe[photoIndex].l ? ' · ' + photoListe[photoIndex].l : ''); };
  dlgPhoto.replaceChildren(
    h('div', { class: 'img', onclick: e => { if (e.target !== img) dlgPhoto.close(); } }, img),
    h('div', { class: 'bas' },
      h('button', { class: 'fermer', onclick: () => aller(-1), 'aria-label': 'Photo précédente' }, '‹'), leg,
      h('button', { class: 'fermer', onclick: () => aller(1), 'aria-label': 'Photo suivante' }, '›'),
      h('button', { class: 'fermer', onclick: () => dlgPhoto.close(), 'aria-label': 'Fermer' }, '×')));
  dlgPhoto.onkeydown = e => { if (e.key === 'ArrowLeft') aller(-1); if (e.key === 'ArrowRight') aller(1); };
  aller(0);
  if (!dlgPhoto.open) dlgPhoto.showModal();
}

function ouvrirRecherche() {
  const champ = h('input', { class: 'champ', type: 'search', placeholder: 'Nom de la quête (français ou anglais)…' });
  const liste = h('div', { class: 'liste' }), corps = h('div', { class: 'dlgCorps' }, champ, liste);
  const sansAccent = t => t.normalize('NFD').replace(/[\u0300-\u036f]/g, '').toLowerCase();
  const toutes = Object.values(BASE.quetes).sort((a, b) => a.nom.localeCompare(b.nom, 'fr'));
  const maj = () => {
    const t = sansAccent(champ.value.trim());
    const l = toutes.filter(q => !t || sansAccent(q.nom).includes(t) || sansAccent(q.en || '').includes(t)).slice(0, 40);
    remplir(liste, l.map(q => {
      const st = ETAT.quetes[q.id];
      return h('div', { class: 'ligne' },
        h('div', { class: 'n', style: 'cursor:pointer', onclick: () => ouvrirQuete(q) }, h('b', null, q.nom),
          h('small', null, q.marchand + (q.cartes.length ? ' · ' + [...new Set(q.cartes.map(nomCarte))].join(', ') : '') + (st === 'active' ? ' · en cours' : st === 'finie' ? ' · finie' : ''))),
        st === 'active' ? h('button', { class: 'bouton petit', onclick: () => poster('api/quete', { id: q.id, statut: 'retiree' }).then(() => setTimeout(maj, 250)) }, 'Retirer')
          : h('button', { class: 'bouton petit fort', onclick: () => poster('api/quete', { id: q.id, statut: 'active' }).then(() => setTimeout(maj, 250)) }, 'Suivre'));
    }), l.length ? null : h('p', { class: 'doux' }, 'Rien trouvé.'));
  };
  champ.addEventListener('input', maj);
  ouvrir('Chercher une quête', toutes.length + ' quêtes', corps);
  maj();
  if (LOCAL) champ.focus();
}

// Nouveau wipe : tu recommences un personnage. Tarkov Sentinel repart de zéro pour le mode affiché (rien n'est touché dans le jeu).
function ouvrirWipe() {
  const mode = nomMode(ETAT.mode), occupe = enRaid() || ETAT.raid.chargement;
  const corps = h('div', { class: 'dlgCorps' },
    h('p', null, 'Tu recommences un personnage en ', h('b', null, mode), ' ? Tarkov Sentinel repart alors de zéro pour ce mode :'),
    h('ul', null, ['tes quêtes en cours et finies', 'les cases cochées et les compteurs', 'les clés que tu as dit avoir', 'ton niveau (retour au niveau 1)'].map(t => h('li', null, t))),
    h('p', { class: 'doux' }, 'Les autres modes ne bougent pas. Rien n\'est touché dans le jeu. Une copie de secours est gardée dans le dossier donnees\\sauvegardes.'),
    h('p', { class: 'doux' }, 'Tu as déjà pris des quêtes avec le nouveau personnage ? Après la remise à zéro, fais une capture de ta liste de quêtes (Personnage, puis Quêtes) : elles reviennent.'),
    occupe ? h('p', null, h('b', null, 'Pas pendant un raid : reviens ici une fois sorti.')) : null,
    h('div', { class: 'actions' },
      h('button', { class: 'bouton', onclick: () => dlg.close() }, 'Annuler'),
      h('button', {
        class: 'bouton fort', disabled: occupe, onclick: async ev => {
          // Le mode a pu changer pendant que la fenêtre était ouverte : on ne remet pas à zéro un autre mode que celui écrit ici.
          if (nomMode(ETAT.mode) !== mode) { dlg.close(); message('Le mode de jeu a changé entre-temps : rouvre « Nouveau wipe ».', 6000, 'erreur'); return; }
          ev.target.disabled = true;
          let ok = false;
          try { ok = (await poster('api/nouveau-wipe')).ok; } catch { /* rien */ }
          dlg.close();
          message(ok ? 'Nouveau wipe : ' + mode + ' repart de zéro.' : 'Impossible pour le moment.', 5000);
        }
      }, 'Oui, tout remettre à zéro')));
  ouvrir('Nouveau wipe', mode, corps);
}

// « Tout est prêt ? » : le programme contrôle lui-même ce dont il a besoin, et dit quoi faire quand quelque chose manque.
function ouvrirVerification() {
  const corps = h('div', { class: 'dlgCorps' }, h('p', { class: 'doux' }, 'Je contrôle…'));
  ouvrir('Tout est prêt ?', 'Tarkov Sentinel ' + (ETAT.diag.version || ''), corps);
  const ICONES = { ok: '✅', attention: '⚠️', probleme: '❌' };
  const montrer = v => {
    const pb = v.problemes, at = v.attentions;
    remplir(corps,
      h('p', { class: 'verifResume ' + v.niveau }, pb ? '❌ ' + pb + (pb > 1 ? ' problèmes à régler.' : ' problème à régler.')
        : at ? '⚠️ Ça marche. ' + at + (at > 1 ? ' points à regarder quand tu as le temps.' : ' point à regarder quand tu as le temps.')
          : '✅ Tout est prêt. Bon raid !'),
      // Ce qui demande quelque chose d'abord, le reste ensuite.
      [...v.lignes].sort((a, b) => 'probleme attention ok'.indexOf(a.n) - 'probleme attention ok'.indexOf(b.n)).map(l => h('div', { class: 'verif ' + l.n },
        h('span', { class: 'ic' }, ICONES[l.n] || '•'),
        h('div', null, h('b', null, l.t), h('small', null, l.d), l.f ? h('small', { class: 'faire' }, '👉 ' + l.f) : null))),
      h('p', { class: 'doux' }, 'Ce contrôle ne fait que lire : il ne change aucun réglage, ni ici, ni dans le jeu.'),
      h('div', { class: 'actions' },
        h('button', { class: 'bouton', onclick: charger }, '↻ Recontrôler'),
        h('a', { class: 'bouton', href: 'api/journal', target: '_blank', rel: 'noopener', style: 'text-decoration:none;color:inherit' }, '📒 Journal du programme')));
  };
  function charger() {
    fetch('api/verification', { cache: 'no-store' }).then(r => r.json()).then(montrer)
      .catch(() => remplir(corps, h('p', null, 'Le programme ne répond pas. ' + (LOCAL ? 'Relance-le avec son icône sur le Bureau.' : 'Regarde sur le PC s\'il tourne encore.'))));
  }
  charger();
}

const TAILLES_CAPTURES = [[0, 'Pas de limite'], [500, '500 Mo'], [1024, '1 Go'], [2048, '2 Go'], [5120, '5 Go']];
// Les touches possibles pour « carte devant le jeu » (les mêmes que dans le programme, avec leur nom sur le clavier).
const TOUCHES_DEVANT = [['', 'Aucune'], ['F2', 'F2'], ['F3', 'F3'], ['F4', 'F4'], ['F6', 'F6'], ['F7', 'F7'], ['F8', 'F8'], ['F9', 'F9'], ['Pause', 'Pause'], ['Insert', 'Inser'], ['End', 'Fin'], ['ScrollLock', 'Arrêt défil']];
const nomToucheDevant = () => (TOUCHES_DEVANT.find(([v]) => v === ETAT.reglages.toucheDevant) || ['', ''])[1];
function ouvrirReglages() {
  if (!ETAT) return;   // la page n'a pas encore reçu l'état du programme
  const corps = h('div', { class: 'dlgCorps' }), rg = ETAT.reglages, d = ETAT.diag;
  const ligne = (titre, detail, controle) => h('div', { class: 'reglage' }, h('div', { class: 'n' }, h('b', null, titre), h('small', null, detail)), controle);
  const liste = (valeur, options, surChoix) => h('select', { onchange: e => surChoix(e.target.value) }, options.map(([v, t]) => h('option', { value: v, selected: String(v) === String(valeur) }, t)));
  const etatMaj = h('span', { class: 'doux' }), etatCap = h('small', null, 'Je compte…'), etatMenus = h('small', null, '');
  const etatSat = h('small', null, 'La carte est toujours en vue satellite. Chaque endroit regardé est gardé sur ce PC : il revient tout de suite, même sans Internet.');
  const compter = () => fetch('api/captures').then(x => x.json()).then(c => {
    if (c.sat) etatSat.textContent = 'La carte est toujours en vue satellite. Chaque endroit regardé est gardé sur ce PC : il revient tout de suite, même sans Internet, et le téléphone n\'a besoin que du PC. '
      + (c.sat.n ? 'Déjà gardé : ' + c.sat.n + ' image' + (c.sat.n > 1 ? 's' : '') + ' (' + String(c.sat.mo).replace('.', ',') + ' Mo).' : 'Rien de gardé pour l\'instant.')
      + ' Phare et Rues de Tarkov n\'ont pas d\'image satellite : là, je montre le plan dessiné.';
    etatCap.textContent = c.n ? c.n + ' capture' + (c.n > 1 ? 's' : '') + ' dans le dossier du jeu (' + String(c.mo).replace('.', ',') + ' Mo).' : 'Aucune capture dans le dossier du jeu.';
    etatMenus.textContent = c.menus ? c.menus + ' capture' + (c.menus > 1 ? 's' : '') + ' faite' + (c.menus > 1 ? 's' : '') + ' dans les menus du jeu. Je relis les plus récentes.' : 'Aucune capture faite dans les menus du jeu.';
  }).catch(() => { etatCap.textContent = ''; });
  compter();
  remplir(corps,
    h('h3', null, 'Tout est prêt ?'),
    d.reprise ? h('p', { class: 'attention' }, '⚠️ ' + d.reprise) : null,
    ligne(d.soucis ? '❌ ' + d.soucis + (d.soucis > 1 ? ' problèmes à régler' : ' problème à régler') : 'Vérifier que tout marche',
      'Je contrôle moi-même le jeu, la touche de capture, la voix, l\'enregistrement de tes quêtes et la place sur le disque, et je te dis quoi faire s\'il manque quelque chose.',
      h('button', { class: 'bouton' + (d.soucis ? ' fort' : ''), onclick: ouvrirVerification }, 'Vérifier')),
    h('h3', null, 'Guide'),
    ligne('Guide automatique', 'En raid, je choisis tout seul où aller : l\'objectif de quête le plus proche, puis la sortie.', h('input', { type: 'checkbox', checked: rg.guide, onchange: e => poster('api/reglages', { guide: e.target.checked }) })),
    ligne('Mode farm (butin, argent)', 'En option. En raid, je te fais aussi passer par les coffres, caisses, ordinateurs et caches près de toi, puis la sortie. S\'il manque du temps, je laisse le butin d\'abord, pas tes quêtes.', h('input', { type: 'checkbox', checked: rg.farm, onchange: e => poster('api/reglages', { farm: e.target.checked }) })),
    h('h3', null, 'Mode de jeu'),
    ligne('Mode affiché : ' + nomMode(ETAT.mode) + (ETAT.modeChoisi ? ' (choisi à la main)' : ' (lu dans le jeu)'), 'PvE et PvP ont chacun leurs quêtes, leurs cases cochées, leurs compteurs et leur niveau. Rien ne se mélange.', h('button', { class: 'bouton', onclick: ouvrirMode }, 'Changer')),
    LOCAL ? ligne('Nouveau wipe', 'Quand tu recommences un personnage : les quêtes, les cases, les clés et le niveau du mode ' + nomMode(ETAT.mode) + ' repartent de zéro. Rien n\'est touché dans le jeu.',
      h('button', { class: 'bouton', onclick: ouvrirWipe }, 'Nouveau wipe…')) : null,
    ligne('En PvP : voix courte', 'La voix ne dit que l\'essentiel (distance, direction, dangers), pour ne pas couvrir les bruits de pas.', h('input', { type: 'checkbox', checked: rg.voixCourtePvp, onchange: e => poster('api/reglages', { voixCourtePvp: e.target.checked }) })),
    h('h3', null, 'Aide en jeu'),
    ligne('Voix française', 'À chaque capture, le PC dit où tu es et où aller.', h('input', { type: 'checkbox', checked: rg.voix, onchange: e => poster('api/reglages', { voix: e.target.checked, essai: e.target.checked }) })),
    ligne('Bip de rappel', 'Un petit bip pour te dire : refais une capture.', h('input', { type: 'checkbox', checked: rg.bip, onchange: e => poster('api/reglages', { bip: e.target.checked }) })),
    ligne('Rappel tous les…', 'Le temps entre deux bips.', liste(rg.bipSecondes || 60, [[30, '30 secondes'], [60, '1 minute'], [120, '2 minutes']], v => poster('api/reglages', { bipSecondes: +v }))),
    LOCAL ? [h('h3', null, 'Carte devant le jeu'),
      ligne('Touche', 'Appuie dessus pendant que tu joues : la carte passe devant ton jeu. Rappuie : elle retourne à sa place. Le jeu garde le clavier et la souris. Il faut que le jeu soit en « Sans bordure » ou en « Fenêtré ».'
        + (rg.toucheDevant && !rg.toucheDevantPrise ? ' ⚠️ Cette touche est déjà prise par un autre programme : choisis-en une autre.' : ''),
        liste(rg.toucheDevant || '', TOUCHES_DEVANT.map(([v, t]) => [v, t + ((rg.touchesJeu || []).includes(v) ? ' (sert déjà dans le jeu)' : '')]), v => {
          poster('api/reglages', { toucheDevant: v });
          // La réponse de Windows (touche libre ou non) arrive avec l'état suivant.
          setTimeout(() => {
            const r = ETAT.reglages;
            message(!r.toucheDevant ? 'Plus de touche pour la carte devant le jeu.'
              : r.toucheDevantPrise ? 'C\'est réglé : ' + nomToucheDevant() + ' fait passer la carte devant le jeu.'
                : '⚠️ ' + nomToucheDevant() + ' est déjà prise par un autre programme. Choisis-en une autre.', 5000);
          }, 800);
        })),
      ligne('Taille devant le jeu', 'La place que prend la carte quand elle est devant.',
        liste(rg.devantTaille || 'grand', [['grand', 'Grande, au milieu'], ['moyen', 'Moyenne, à droite'], ['petit', 'Petite, en haut à droite']], v => poster('api/reglages', { devantTaille: v }))),
      ligne('Essayer', 'Fait la même chose que la touche. Clique encore une fois pour remettre la carte à sa place.', h('button', { class: 'bouton', onclick: () => poster('api/devant') }, 'Essayer'))] : null,
    h('h3', null, 'Carte'),
    ligne('Taille des marques', 'Sorties, quêtes et noms sur la carte.', liste(GROS, [[1, 'Normale'], [1.3, 'Grande'], [1.6, 'Très grande']], v => { GROS = +v; noter('gros', GROS); kPrec = 0; majMarques(); appliquer(); })),
    h('div', { class: 'reglage' }, h('div', { class: 'n' }, h('b', null, 'Carte satellite gardée sur ce PC'), etatSat)),
    h('h3', null, 'Captures'),
    ligne('Ménage automatique', 'Une capture ne sert qu\'à te placer sur la carte ou à lire tes quêtes. Dès qu\'elle a servi, elle part : celles d\'un raid à la fin du raid, celles des menus une fois lues.' + (LOCAL ? '' : ' (Se règle sur le PC.)'),
      h('input', { type: 'checkbox', checked: rg.nettoyer, disabled: !LOCAL, onchange: e => poster('api/reglages', { nettoyer: e.target.checked }).then(() => setTimeout(compter, 1500)) })),
    LOCAL ? ligne('Taille maximum du dossier', 'Si les captures du jeu dépassent cette taille, les plus vieilles partent toutes seules. La toute dernière est toujours gardée.',
      liste(rg.capturesMaxMo, TAILLES_CAPTURES.some(([v]) => v === rg.capturesMaxMo) ? TAILLES_CAPTURES : [...TAILLES_CAPTURES, [rg.capturesMaxMo, rg.capturesMaxMo + ' Mo']],
        v => poster('api/reglages', { capturesMaxMo: +v }).then(() => setTimeout(compter, 1500)))) : null,
    LOCAL ? ligne('Effacer pour de bon', 'Coupé : les captures vont dans la corbeille de Windows. Tu peux les reprendre, mais elles gardent leur place sur le disque tant que la corbeille n\'est pas vidée. Activé : elles sont effacées tout de suite, sans retour possible.',
      h('input', { type: 'checkbox', checked: rg.capturesDefinitif, onchange: e => { poster('api/reglages', { capturesDefinitif: e.target.checked }); if (e.target.checked) message('Les captures seront effacées pour de bon, sans passer par la corbeille.', 5000); } })) : null,
    h('div', { class: 'reglage' }, h('div', { class: 'n' }, h('b', null, 'Celles qui restent'), etatCap),
      LOCAL ? h('button', {
        class: 'bouton', onclick: async ev => {
          ev.target.disabled = true;
          try {
            const x = await (await poster('api/nettoyer')).json(), pl = x.n > 1 ? 's' : '';
            message(!x.n ? 'Rien à effacer.' : x.n + ' capture' + pl + (x.pourDeBon ? ' effacée' + pl + ' pour de bon.' : ' à la corbeille.'), 3500);
          } catch { /* rien */ }
          ev.target.disabled = false; compter();
        }
      }, 'Effacer maintenant') : null),
    LOCAL ? h('div', { class: 'reglage' }, h('div', { class: 'n' }, h('b', null, 'Relire mes quêtes'), etatMenus),
      h('button', {
        class: 'bouton', onclick: async ev => {
          ev.target.disabled = true;
          try { const x = await (await poster('api/relire')).json(); message(x.n ? 'Je relis ' + x.n + ' capture' + (x.n > 1 ? 's' : '') + '…' : 'Aucune capture de menu à relire.', 3500); } catch { /* rien */ }
          ev.target.disabled = false;
        }
      }, 'Relire')) : null,

    h('h3', null, 'Sécurité'),
    h('p', null, 'Tarkov Sentinel ne touche pas au jeu qui tourne. Il lit seulement des fichiers : les journaux, les réglages des commandes, et les captures d\'écran que le jeu enregistre quand TU appuies sur ' + toucheCapture() + '. Il n\'appuie sur aucune touche à ta place et ne lit pas la mémoire du jeu.'),
    LOCAL ? ligne('Régler la touche de capture tout seul', 'C\'est la seule chose que j\'écris côté jeu. Si la capture d\'écran n\'a pas de touche qui marche (seulement « Impr. écran »), je mets F10 dans le fichier des commandes du jeu. Seulement quand le jeu est fermé, et je garde une copie du fichier d\'avant. Coupé : je ne fais que lire, et je te dis quoi régler.',
      h('input', { type: 'checkbox', checked: rg.reglerCapture, onchange: e => poster('api/reglages', { reglerCapture: e.target.checked }) })) : null,
    LOCAL && rg.toucheDevant ? h('p', null, 'La touche « carte devant le jeu » (' + nomToucheDevant() + ') est un raccourci de Windows. Elle déplace seulement la fenêtre de la carte : rien n\'est envoyé au jeu.') : null,
    ETAT.mode === 'SPT' ? h('p', null, 'En SPT, il lit aussi ton fichier de profil (sans jamais l\'écrire) pour savoir où tu en es dans tes quêtes.') : null,
    h('p', { class: 'doux' }, 'Aucun outil de ce genre n\'est approuvé officiellement par BSG : je ne peux pas promettre zéro risque.'),
    LOCAL ? [h('h3', null, 'Données'),
      ligne('Données du ' + BASE.dateDonnees + (BASE.jeu === 'regular' ? ' (quêtes et cartes du PvP)' : ' (quêtes et cartes du PvE)'), 'À refaire après une mise à jour du jeu (il faut Internet). Le bouton prend les données du PvE et du PvP.', h('button', {
        class: 'bouton', onclick: async ev => {
          ev.target.disabled = true; etatMaj.textContent = ' Téléchargement…';
          try { const r = await (await poster('api/maj-donnees')).json(); if (r.ok) { etatMaj.textContent = ' Fait. Je recharge…'; setTimeout(() => location.reload(), 900); } else { etatMaj.textContent = ' Échec : ' + r.erreur; ev.target.disabled = false; } }
          catch { etatMaj.textContent = ' Échec.'; ev.target.disabled = false; }
        }
      }, 'Mettre à jour')), etatMaj] : null,
    h('h3', null, 'Ce que je vois'),
    h('p', { class: 'diag' }, d.journaux), h('p', { class: 'diag' }, d.captures),
    h('p', { class: 'diag' }, 'Captures lues depuis le démarrage : ' + d.nb + (d.inconnu ? ' · nom non compris : ' + d.inconnu : '')),
    d.profil ? h('p', { class: 'diag' }, d.profil) : null,
    d.nettoyage ? h('p', { class: 'diag' }, d.nettoyage) : null,
    d.taches ? h('p', { class: 'diag' }, d.taches) : null,
    d.sauvegarde ? h('p', { class: 'diag' }, d.sauvegarde) : null,
    h('p', { class: 'diag' }, h('a', { href: 'api/journal', target: '_blank', rel: 'noopener', style: 'color:inherit' }, '📒 Voir le journal du programme'), ' : tout ce qu\'il a vu et fait, ligne par ligne (le plus récent en haut).'),
    LOCAL ? [h('h3', null, 'Programme'),
      ligne('Quitter Tarkov Sentinel', 'Il s\'arrête proprement (tes quêtes sont enregistrées). Pour le relancer : son icône sur le Bureau.',
        h('button', {
          class: 'bouton', onclick: ev => {
            // Deux clics, pour ne pas quitter par erreur.
            const b = ev.target;
            if (b.dataset.sur) { b.disabled = true; poster('api/quitter').catch(() => { }); dlg.close(); return; }
            b.dataset.sur = '1'; b.textContent = 'Sûr ? Oui, quitter'; b.classList.add('fort');
            setTimeout(() => { delete b.dataset.sur; b.textContent = 'Quitter'; b.classList.remove('fort'); }, 8000);
          }
        }, 'Quitter'))] : null,
    h('h3', null, 'Merci à'),
    h('p', { class: 'diag' }, 'Cartes : Shebuka, via tarkov.dev (licence CC BY-NC-SA 4.0). Vue satellite : images de tarkov.dev, gardées sur ce PC une fois vues. Données des quêtes, des sorties et des offres des marchands : tarkov.dev. Photos : wiki Escape from Tarkov (Fandom, CC BY-NC-SA). Usage personnel, non commercial.'),
    h('p', { class: 'diag' }, 'Tarkov Sentinel ' + (d.version || '') + ' · Your Tactical Companion · Anticipe. Oriente-toi. Survis.'),
    h('p', { class: 'diag' }, 'Outil gratuit et non officiel, sans lien avec Battlestate Games.'));
  ouvrir('Réglages', d.version ? 'Tarkov Sentinel ' + d.version : null, corps);
}

// Choix du mode de jeu : automatique (d'après le jeu), PvE ou PvP.
function ouvrirMode() {
  if (!ETAT) return;   // la page n'a pas encore reçu l'état du programme
  const corps = h('div', { class: 'dlgCorps' }), occupe = enRaid() || ETAT.raid.chargement, choisi = ETAT.modeChoisi || '';
  const choisir = m => async () => {
    const r = await poster('api/mode', { mode: m });
    if (r.status === 409) { message('Pas pendant un raid : attends la fin.', 4000); return; }
    dlg.close(); message(m ? 'Mode ' + nomMode(m) + ' affiché.' : 'Mode automatique : je suis le jeu.', 3500);
  };
  const carte = (m, titre, texte) => h('button', { class: 'choixMode' + (choisi === m ? ' actif' : ''), disabled: occupe, onclick: choisir(m) }, h('b', null, titre), h('small', null, texte), choisi === m ? h('span', { class: 'etq auto' }, 'choisi') : null);
  remplir(corps,
    h('p', null, 'Le jeu dit : ', h('b', null, nomMode(ETAT.modeJeu)), '. J\'affiche : ', h('b', null, nomMode(ETAT.mode)), '.'),
    occupe ? h('p', { class: 'attention' }, 'Pas de changement pendant un raid.') : null,
    carte('', '🤖 Automatique', 'Je regarde dans les journaux du jeu si tu es en PvE ou en PvP, et je change tout seul. C\'est le réglage conseillé.'),
    carte('Pve', '🟢 PvE', 'Contre l\'ordinateur. Tes quêtes, cases et compteurs du PvE.'),
    carte('Regular', '🔴 PvP', 'Contre de vrais joueurs. Tes quêtes, cases et compteurs du PvP, séparés du PvE.'),
    carte('PvpSeason', '🟠 PvP saison', 'Le PvP de la saison en cours (personnage à part). Séparé aussi.'),
    h('p', { class: 'doux' }, 'Chaque mode garde ses propres quêtes, ses cases cochées, ses compteurs, son niveau et ses raids : rien ne se mélange. Si tu choisis un mode à la main, je reviens tout seul au mode du jeu dès que tu lances un raid ou que tu fais une capture.'),
    h('p', { class: 'doux' }, BASE.jeu === 'regular' ? 'En PvP : la voix est plus courte (réglable). Les quêtes et les chances des boss sont celles du PvP.'
      : 'En PvP : la voix est plus courte (réglable). Tant que les données du PvP ne sont pas chargées, les quêtes et les chances des boss sont celles du PvE.'));
  ouvrir('Mode de jeu', null, corps);
}

function ouvrirTelephone() {
  const corps = h('div', { class: 'dlgCorps' });
  ouvrir('📱 La carte sur ton téléphone', null, corps);
  const maj = async () => {
    if (!dlg.open) return;
    let t;
    try { t = await (await fetch('api/telephone')).json(); }
    catch { corps.replaceChildren(h('p', null, 'Redémarrage en cours…')); setTimeout(maj, 900); return; }
    const basculer = actif => async () => { corps.replaceChildren(h('p', null, 'Un instant…')); try { await poster('api/telephone', { actif }); } catch { /* le programme redémarre */ } setTimeout(maj, 2200); };
    if (!t.actif) corps.replaceChildren(
      h('p', null, 'Ton téléphone doit être sur le même Wi-Fi que le PC.'),
      h('p', null, 'Quand tu actives, Windows peut afficher une fenêtre « Pare-feu ». C\'est à toi de cliquer sur « Autoriser » : sans ça, le téléphone ne verra rien.'),
      h('div', { class: 'actions' }, h('button', { class: 'bouton fort', onclick: basculer(true) }, 'Activer l\'envoi vers le téléphone')));
    else corps.replaceChildren(
      h('p', null, h('b', null, '1.'), ' Ouvre l\'appareil photo du téléphone. ', h('b', null, '2.'), ' Vise ce carré. ', h('b', null, '3.'), ' Touche le lien.'),
      h('img', { class: 'qr', alt: 'QR code', src: 'api/qr?t=' + Date.now(), onerror: e => setTimeout(() => { e.target.src = 'api/qr?t=' + Date.now(); }, 1200) }),
      h('p', { class: 'doux' }, t.ip ? 'Adresse du PC : ' + t.ip + '. Le code contient une clé secrète : seuls les appareils de chez toi qui l\'ont scanné voient la carte.' : 'Je ne trouve pas de réseau sur ce PC.'),
      h('p', { class: 'doux' }, 'Si le téléphone n\'affiche rien : vérifie le Wi-Fi, puis le pare-feu Windows (Tarkov Sentinel doit être autorisé).'),
      h('div', { class: 'actions' }, h('button', { class: 'bouton', onclick: basculer(false) }, 'Désactiver')));
  };
  maj();
}
