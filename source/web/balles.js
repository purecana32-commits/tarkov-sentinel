'use strict';
// balles.js : la fenêtre « Quelles balles acheter ? ». Pour chaque calibre, la meilleure balle que tes marchands
// vendent maintenant, et la suivante à viser. Le programme ne voit ni ton argent ni ta réserve et n'achète rien :
// il compare seulement les offres publiques des marchands avec le niveau que tu lui donnes.

const nombreFr = n => Number(n).toLocaleString('fr-FR');
// Le prix d'une balle : en roubles, ou dans la monnaie du marchand avec l'équivalent en roubles.
const prixBalle = o => o.monnaie === 'RUB' ? nombreFr(Math.round(o.prix)) + ' ₽'
  : nombreFr(o.prixMonnaie) + (o.monnaie === 'USD' ? ' $' : o.monnaie === 'EUR' ? ' €' : ' ' + o.monnaie) + ' (environ ' + nombreFr(Math.round(o.prix)) + ' ₽)';
// Pour chercher sans se soucier des accents, des espaces, des points ni des tirets : « 7,62 x 39 » et « 7.62x39 » donnent « 76239 ».
const cleBalles = t => String(t || '').normalize('NFD').replace(/[\u0300-\u036f]/g, '').toLowerCase().replace(/(\d)\s*[x×]\s*(?=\d)/g, '$1').replace(/[\s,.\-/"'«»()]/g, '');
const texteClasse = b => b.classe ? 'perce classe ' + b.classe : 'ne perce pas';
// Pourquoi une offre n'est pas encore pour toi. Quand il ne manque que le niveau du marchand, déjà écrit au début de la ligne, on ne le répète pas.
const pasEncore = x => x.manque === x.marchand + ' niveau ' + x.niv ? ' — ton marchand n\'est pas encore à ce niveau' : ' — il te faut : ' + x.manque;

function ouvrirBalles() {
  if (!ETAT) return;   // la page n'a pas encore reçu l'état du programme
  const corps = h('div', { class: 'dlgCorps balles' }), zMarchands = h('div'), zTrouve = h('div', { class: 'liste' }), zPrincipal = h('div'), zPied = h('div');
  const champ = h('input', { class: 'champ', type: 'search', placeholder: 'Ton arme ou ton calibre (AKM, 5.45…)', 'aria-label': 'Ton arme ou ton calibre' });
  const etatMaj = h('span', { class: 'doux' });
  let D = null, calibre = null, arme = null, premiere = true;

  const charger = () => fetch('api/balles', { cache: 'no-store' }).then(r => r.json()).then(d => { D = d; montrer(); })
    .catch(() => remplir(corps, h('p', null, 'Le programme ne répond pas. ' + (LOCAL ? 'Relance-le avec son icône sur le Bureau.' : 'Regarde sur le PC s\'il tourne encore.'))));

  async function mettreAJour(ev) {
    const b = ev.target; b.disabled = true; etatMaj.textContent = ' Téléchargement (environ 17 Mo)…';
    try {
      const r = await (await poster('api/maj-balles')).json();
      if (r.ok) { etatMaj.textContent = ' Fait.'; await charger(); } else etatMaj.textContent = ' Échec : ' + r.erreur;
    } catch { etatMaj.textContent = ' Échec.'; }
    b.disabled = false;
  }

  const regler = (m, n) => poster('api/marchand', { id: m.id, niveau: n }).then(charger);
  const choisirArme = id => poster('api/mon-arme', id ? { id } : {}).then(charger);
  const allerA = (c, a) => { calibre = c; arme = a || null; champ.value = ''; remplir(zTrouve); principal(); corps.scrollTop = 0; };
  const degats = b => (b.nb > 1 ? b.nb + ' × ' : '') + b.deg;
  const badge = b => h('span', { class: 'classe c' + b.classe, title: 'Repère : pénétration divisée par 10' }, texteClasse(b));

  // ----- Tes marchands : leur niveau, que tu donnes toi-même -----
  function blocMarchands() {
    const ancien = zMarchands.querySelector('details'), ouvert = ancien ? ancien.open : !D.marchandsDits;
    remplir(zMarchands, h('details', { class: 'marchands', open: ouvert },
      h('summary', null, h('b', null, 'Tes marchands : '), D.marchands.map(m => m.nom + ' ' + (m.niveau || '🔒')).join(' · '), h('span', { class: 'changer' }, 'changer')),
      h('p', { class: 'doux note' }, 'Je ne vois pas le niveau de tes marchands : dis-le-moi. Dans le jeu, il est écrit sur la page de chaque marchand, en chiffres romains (I, II, III, IV).'),
      D.marchands.map(m => h('div', { class: 'marchand' }, h('b', null, m.nom),
        h('div', { class: 'niveaux' },
          m.peutFermer ? h('button', { class: m.niveau === 0 ? 'actif' : '', title: 'Pas encore ouvert', 'aria-label': m.nom + ' : pas encore ouvert', onclick: () => regler(m, 0) }, '🔒') : null,
          [1, 2, 3, 4].filter(n => n <= m.max).map(n => h('button', { class: m.niveau === n ? 'actif' : '', 'aria-label': m.nom + ' niveau ' + n, onclick: () => regler(m, n) }, String(n)))),
        m.note ? h('small', null, m.note) : null)),
      h('div', { class: 'actions', style: 'margin:8px 0 2px' }, h('button', { class: 'bouton petit fort', onclick: ev => { ev.target.closest('details').open = false; corps.scrollTop = 0; } }, '✔ C\'est réglé'))));
  }

  // ----- Recherche : une arme ou un calibre -----
  function chercher() {
    const t = cleBalles(champ.value);
    if (!t || !D || !D.pret) { remplir(zTrouve); return; }
    const l = [];
    for (const c of D.calibres) {
      if (cleBalles(c.nom).includes(t)) l.push({ c, a: null });
      for (const a of c.armes) if (cleBalles(a.court).includes(t) || cleBalles(a.nom).includes(t)) l.push({ c, a });
    }
    remplir(zTrouve, l.slice(0, 12).map(x => h('div', { class: 'ligne trouve', onclick: () => allerA(x.c.id, x.a) },
      h('div', { class: 'n' }, h('b', null, x.a ? x.a.court : x.c.nom), h('small', null, x.a ? x.a.nom + ' · ' + x.c.nom : 'Calibre · ' + x.c.armes.length + ' arme' + (x.c.armes.length > 1 ? 's' : ''))),
      h('span', { class: 'fl' }, '›'))),
      l.length ? null : h('p', { class: 'doux' }, 'Rien trouvé. Essaie le nom court de l\'arme (celui écrit sous son image dans le jeu), ou son calibre.'));
  }
  champ.addEventListener('input', chercher);

  // ----- Tous les calibres : une ligne chacun, celui qui perce le plus en tête -----
  function ligneCalibre(c) {
    const b = c.meilleure && c.balles.find(x => x.id === c.meilleure), o = b && b.offres.find(x => x.ok);
    const ens = c.ensuite && c.balles.find(x => x.id === c.ensuite.id);
    return h('div', { class: 'calibre' + (b ? '' : ' vide'), onclick: () => allerA(c.id, null) },
      b ? badge(b) : h('span', { class: 'classe c0' }, 'rien'),
      h('div', { class: 'n' }, h('b', null, c.nom + (b ? ' — ' + b.court : '')),
        b ? h('small', { class: 'pt' }, 'Pénétration ' + b.pen + ' · dégâts ' + degats(b) + ' · ' + prixBalle(o) + ' chez ' + o.marchand + ' (niveau ' + o.niv + ')')
          : h('small', { class: 'pt' }, ens ? 'La première à viser : ' + ens.court + '. Il te faut : ' + c.ensuite.comment + '.' : 'Aucun marchand ne vend ce calibre contre de l\'argent.'),
        h('small', null, 'Armes : ' + c.armes.slice(0, 6).map(a => a.court).join(', ') + (c.armes.length > 6 ? '…' : ''))),
      h('span', { class: 'fl' }, '›'));
  }
  function vueCalibres() {
    const avec = D.calibres.filter(c => c.meilleure), sans = D.calibres.filter(c => !c.meilleure);
    return [
      D.monArme ? h('div', { class: 'actions', style: 'margin:0 0 6px' }, h('button', { class: 'bouton petit fort', onclick: () => allerA(D.monArme.cal, D.monArme) }, '⭐ Mon arme : ' + D.monArme.court)) : null,
      h('h3', null, 'Ce qui perce le mieux chez tes marchands'),
      h('p', { class: 'doux note' }, 'Une ligne par calibre, avec la meilleure balle que tu peux acheter maintenant. Touche une ligne pour voir toutes ses balles.'),
      avec.length ? avec.map(ligneCalibre) : h('p', null, 'Rien à acheter avec ces niveaux de marchands. Vérifie-les en haut.'),
      sans.length ? [h('h3', null, 'Rien à acheter pour l\'instant'), sans.map(ligneCalibre)] : null];
  }

  // ----- Un calibre : le conseil, puis toutes ses balles -----
  function carteBalle(c, b) {
    return h('div', { class: 'balle ' + b.etat },
      h('div', { class: 'tete' }, badge(b), h('b', null, b.court), b.id === c.meilleure ? etq('⭐ le meilleur achat', 'auto') : null,
        b.type === 'buckshot' ? etq('chevrotine') : null, b.trac ? etq('traçante') : null),
      b.nom !== b.court ? h('small', null, b.nom) : null,
      h('small', null, 'Pénétration ' + b.pen + ' · dégâts ' + degats(b) + ' · abîme le gilet : ' + b.arm),
      b.offres.map(o => h('small', { class: o.ok ? 'ok' : 'non' }, (o.ok ? '✅ ' : '🔒 ') + o.marchand + ' niveau ' + o.niv + ' : ' + prixBalle(o)
        + (o.ok ? (o.limite ? ' (' + nombreFr(o.limite) + ' au plus à chaque réassort)' : '') : pasEncore(o)))),
      b.trocs.map(t => h('small', { class: t.ok ? 'ok' : 'non' }, (t.ok ? '🤝 ' : '🔒 ') + 'Troc chez ' + t.marchand + ' niveau ' + t.niv + ' : ' + t.nb + ' balle' + (t.nb === '1' ? '' : 's')
        + ' contre ' + t.contre.join(' + ') + (t.ok ? '' : pasEncore(t)))),
      !b.offres.length && !b.trocs.length ? h('small', { class: 'non' }, 'Aucun marchand ne la vend : à trouver en raid (ou à fabriquer dans la planque, pour certaines).') : null);
  }
  function vueCalibre(c) {
    const b = c.meilleure && c.balles.find(x => x.id === c.meilleure), o = b && b.offres.find(x => x.ok);
    const ens = c.ensuite && c.balles.find(x => x.id === c.ensuite.id);
    const mienne = !!(D.monArme && arme && D.monArme.id === arme.id);
    const troc = !b && c.balles.find(x => x.etat === 'troc');
    return [
      h('div', { class: 'actions', style: 'margin:0 0 4px' }, h('button', { class: 'bouton petit', onclick: () => allerA(null, null) }, '‹ Tous les calibres')),
      h('h3', null, c.nom + (arme ? ' — ' + arme.court : '')),
      h('p', { class: 'doux note' }, arme ? arme.nom : 'Armes : ' + c.armes.map(a => a.court).join(', ')),
      arme ? h('div', { class: 'actions', style: 'margin:4px 0 8px' }, mienne
        ? [h('span', { class: 'etq auto' }, '⭐ C\'est ton arme'), h('button', { class: 'bouton petit', onclick: () => choisirArme(null) }, 'Ce n\'est plus mon arme')]
        : h('button', { class: 'bouton petit', onclick: () => choisirArme(arme.id) }, '⭐ C\'est mon arme')) : null,
      h('div', { class: 'conseil achat' },
        b ? h('div', { class: 'ligne' }, h('span', { class: 'ic' }, '✅'),
          h('div', null, h('b', null, 'Achète : ' + b.court),
            h('small', { class: 'pt' }, o.marchand + ' niveau ' + o.niv + ' · ' + prixBalle(o) + ' la balle · les 100 : ' + nombreFr(Math.round(o.prix * 100)) + ' ₽'),
            h('small', null, b.classe ? 'Elle perce bien les gilets jusqu\'à la classe ' + b.classe + (b.presque && b.classe < 6 ? ', et parfois la classe ' + (b.classe + 1) : '') + '.'
              : 'Elle ne perce aucun gilet : vise la tête ou les jambes.'),
            o.limite ? h('small', null, 'Pas plus de ' + nombreFr(o.limite) + ' à chaque réassort du marchand.') : null))
          : h('div', { class: 'ligne alerteDouce' }, h('span', { class: 'ic' }, '❌'),
            h('div', null, h('b', null, 'Rien à acheter pour ce calibre'), h('small', null, 'Avec le niveau de tes marchands, aucun ne vend de balle de ce calibre contre de l\'argent.'),
              troc ? h('small', { class: 'pt' }, 'En troc seulement : ' + troc.court + ' (voir plus bas).') : null)),
        ens ? h('div', { class: 'ligne' }, h('span', { class: 'ic' }, '⏭'),
          h('div', null, h('b', null, (b ? 'Ensuite : ' : 'La première à viser : ') + ens.court),
            h('small', { class: 'pt' }, 'Pénétration ' + ens.pen + ' (' + texteClasse(ens) + '). Il te faut : ' + c.ensuite.comment + '.'))) : null),
      h('h3', null, 'Toutes les balles de ce calibre'),
      c.balles.map(x => carteBalle(c, x))];
  }
  function principal() {
    const c = calibre && D.calibres.find(x => x.id === calibre);
    remplir(zPrincipal, c ? vueCalibre(c) : vueCalibres());
  }

  function pied() {
    remplir(zPied,
      h('p', { class: 'doux note' }, 'Repère : une balle perce bien un gilet quand sa pénétration vaut au moins 10 fois la classe du gilet (30 pour une classe 3). Les scavs portent souvent du 2 ou du 3, les PMC et les boss du 4 au 6. Contre un gilet trop fort, vise les jambes.'),
      D.puces ? null : h('p', { class: 'doux note' }, 'D\'après ces données, aucune balle ne s\'achète au marché aux puces : il reste les marchands, les trocs et ce que tu trouves en raid.'),
      ETAT.mode === 'SPT' ? h('p', { class: 'doux note' }, 'En SPT, les offres peuvent être un peu différentes : celles-ci sont celles du jeu officiel.') : null,
      h('p', { class: 'doux note' }, 'Offres des marchands du ' + D.date + (D.age > 45 ? ' (plus de 45 jours : les prix ont pu changer)' : '') + ', jeu officiel, données de tarkov.dev. Je ne vois ni ton argent ni ta réserve, et je n\'achète rien à ta place.'),
      LOCAL ? h('div', { class: 'actions' }, h('button', { class: 'bouton petit', onclick: mettreAJour }, '↻ Mettre à jour les prix'), etatMaj) : null);
  }

  function montrer() {
    if (!D.pret) {
      remplir(corps, h('p', null, 'Les offres des marchands ne sont pas encore sur ce PC.'),
        LOCAL ? [h('p', { class: 'doux' }, 'Je les télécharge sur tarkov.dev (environ 17 Mo, il faut Internet), puis je n\'en garde que les balles.'),
          h('div', { class: 'actions' }, h('button', { class: 'bouton fort', onclick: mettreAJour }, 'Télécharger'), etatMaj)]
          : h('p', { class: 'doux' }, 'À faire sur le PC : bouton « Balles », puis « Télécharger ».'));
      return;
    }
    if (premiere) {
      premiere = false;
      remplir(corps, zMarchands, champ, zTrouve, zPrincipal, zPied);
      // Tu as dit quelle est ton arme : on ouvre directement dessus.
      if (D.monArme) { calibre = D.monArme.cal; arme = D.monArme; }
    }
    blocMarchands(); chercher(); principal(); pied();
  }

  remplir(corps, h('p', { class: 'doux' }, 'Je regarde les offres…'));
  ouvrir('🔫 Balles à acheter', nomMode(ETAT.mode), corps);
  charger();
}
