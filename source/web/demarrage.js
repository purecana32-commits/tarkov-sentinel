'use strict';
// demarrage.js : en dernier. Les onglets et les calques, l'arrivée des nouvelles du programme, et le démarrage de la page.

// ---------- Vues et onglets ----------
function montrerOnglet(nom, basculerVue) {
  for (const b of document.querySelectorAll('#onglets button')) b.classList.toggle('actif', b.dataset.onglet === nom);
  $('#ongletQuetes').hidden = nom !== 'quetes';
  $('#ongletSorties').hidden = nom !== 'sorties';
  if (basculerVue) montrerVue(nom);
}
function montrerVue(nom) {
  document.body.className = 'vue-' + nom;
  for (const b of document.querySelectorAll('#barreBas button')) b.classList.toggle('actif', b.dataset.vue === nom);
  if (nom !== 'carte') montrerOnglet(nom);
}
for (const b of document.querySelectorAll('#onglets button')) b.onclick = () => montrerOnglet(b.dataset.onglet);
for (const b of document.querySelectorAll('#barreBas button')) b.onclick = () => montrerVue(b.dataset.vue);
$('#btnReglages').onclick = ouvrirReglages;
$('#mode').onclick = ouvrirMode;
$('#btnBalles').onclick = () => ouvrirBalles();
$('#btnTel').onclick = ouvrirTelephone;
$('#btnTel').hidden = !LOCAL;

function majFiltres() {
  const noms = { sorties: '🚪 Sorties', quetes: '📌 Quêtes', reperes: '🏷️ Lieux', transits: '⇄ Transits', cles: '🔑 Portes à clé', dangers: '⚠️ Dangers', boss: '💀 Boss', scavs: '👥 Scavs', butin: '💰 Butin' };
  // La carte est toujours en satellite. On ne dit quelque chose que quand ce n'est pas possible.
  const aSat = !!(C && C.sat), enSat = satActif();
  remplir($('#filtres'),
    C && !aSat ? [h('button', { class: 'info', disabled: true, title: 'Il n\'existe pas d\'image satellite pour cette carte : je montre le plan dessiné.' }, '🗺️ Pas de satellite pour cette carte'), h('span', { class: 'sep' })] : null,
    C && aSat && !enSat ? [h('button', { class: 'fondActif', title: 'Les images de la carte ne sont pas arrivées. Touche pour les redemander.', onclick: reessayerSat }, C.svg ? '🛰️ Réessayer le satellite' : '🛰️ Réessayer les images'), h('span', { class: 'sep' })] : null,
    Object.keys(noms).map(k => h('button', {
      class: filtres[k] ? 'actif' : '', onclick: () => { filtres[k] = !filtres[k]; noter('filtres', filtres); majFiltres(); majMarques(); }
    }, noms[k])),
    h('span', { class: 'sep' }),
    ETAT ? h('button', { class: ETAT.reglages.farm ? 'fondActif' : '', title: 'En raid, le guide passe aussi par les coffres, caisses, ordinateurs et caches', onclick: () => poster('api/reglages', { farm: !ETAT.reglages.farm }) }, ETAT.reglages.farm ? '💰 Mode farm : activé' : '💰 Mode farm') : null,
    // Téléphone : la carte sur tout l'écran (quand le navigateur le permet).
    document.documentElement.requestFullscreen ? h('button', { class: 'plein', onclick: () => { (document.fullscreenElement ? document.exitFullscreen() : document.documentElement.requestFullscreen()).catch(() => { }); $('#filtres').classList.remove('ouvert'); } },
      document.fullscreenElement ? '⛶ Quitter le plein écran' : '⛶ Plein écran') : null);
}
document.addEventListener('fullscreenchange', () => majFiltres());

function toutMaj() {
  if (!ETAT) return;
  majFiltres(); majSat();
  majBarre(); majEtages(); majMarques(); majGuide(); majQuetes(true); majSorties(true); majBulle();
}

// Les données du jeu affichées (BASE) ne sont plus celles en service : on recharge la page, mais jamais plus d'une fois
// toutes les 5 secondes (aucun risque de tourner en rond). Trop tôt : on y revient tout seul juste après.
const donneesPerimees = () => !!(ETAT && BASE && BASE.id && ETAT.donnees && ETAT.donnees !== BASE.id);
let minuteurRecharge = 0;
function rechargerUneFois() {
  let attente = 0;
  try {
    attente = 5000 - (Date.now() - (+sessionStorage.getItem('bt-recharge') || 0));
    if (attente <= 0) sessionStorage.setItem('bt-recharge', String(Date.now()));
  } catch { attente = 0; }
  if (attente > 0) {
    clearTimeout(minuteurRecharge);
    minuteurRecharge = setTimeout(() => { if (donneesPerimees()) rechargerUneFois(); }, attente + 200);
    return false;
  }
  location.reload();
  return true;
}

// ---------- Arrivée des nouvelles du programme ----------
function surEtat(e) {
  if (e.build) { if (BUILD && e.build !== BUILD) { location.reload(); return; } BUILD = e.build; }
  // Les données du jeu en service ont changé (passage du PvE au PvP, ou mise à jour) : la page les redemande.
  if (e.donnees && BASE && BASE.id && e.donnees !== BASE.id && rechargerUneFois()) return;
  // Un état plus vieux que celui déjà affiché (arrivé en retard) ne remplace pas le plus récent.
  if (ETAT && e.v != null && ETAT.v != null && e.v < ETAT.v) return;
  ETAT = e; decalage = e.maintenant - Date.now();
  if (e.reglages.camp && e.reglages.camp !== camp) camp = e.reglages.camp;
  // Une capture de la liste des quêtes vient d'être lue : on le dit en clair.
  if (e.lecture && e.lecture.t !== lectureVue) { lectureVue = e.lecture.t; if (e.maintenant - e.lecture.t < 20000) message(e.lecture.texte, 7000); }
  if (!!e.reglages.farm !== farmVu) { farmVu = !!e.reglages.farm; majFiltres(); }
  if (e.alerte && e.alerte.t !== alerteVue) { alerteVue = e.alerte.t; if (e.maintenant - e.alerte.t < 20000) message(e.alerte.texte, 9000); }
  const r = e.raid, actif = r.chargement || (r.debut && !r.fin);
  const cleRaid = actif ? r.carte + '|' + (r.debut || 'chargement') : '';
  if (actif && r.carte && cleRaid !== dernierRaid) {
    // Un nouveau raid : la carte te suit de nouveau et se remet sur ton étage, même si c'est la carte déjà affichée
    // et même si tu avais déplacé la vue pendant le raid d'avant. Ta première capture zoome sur toi.
    suivreJoueur = true; etageAuto = true; dernierePos = 0;
    if (r.carte !== carteId || !C) { dernierRaid = cleRaid; choisirCarte(r.carte); return; }
  }
  dernierRaid = cleRaid || dernierRaid;
  const p = posJoueur(), nouvellePos = !!p && p.t !== dernierePos;
  if (nouvellePos) {
    const premiere = !dernierePos;
    dernierePos = p.t;
    if (etageAuto) { const et = etageDe(p.x, p.y, p.z); if (et !== etage) { etage = et; appliquerEtage(); } }
    majGuide();   // d'abord le panneau : sa hauteur sert à bien centrer la carte sur téléphone
    if (suivreJoueur) centrer(p.x, p.z, premiere ? 360 : null);
  }
  majBarre(); majEtages(); majMarques();
  if (!nouvellePos) majGuide();
  majQuetes(); majSorties(); majBulle();
}

async function demarrer() {
  BASE = await (await fetch('api/base')).json();
  const choix = $('#choixCarte'), vus = new Set();
  for (const id of BASE.ordreCartes) {
    const c = BASE.cartes[id];
    if (!c || vus.has(c.grp)) continue;
    vus.add(c.grp);
    choix.append(h('option', { value: id }, c.nom));
  }
  choix.onchange = () => { suivreJoueur = false; choisirCarte(choix.value); };
  majFiltres();
  mesurer();
  ETAT = await (await fetch('api/etat')).json();
  // Les données ont changé entre les deux demandes (rare) : on repart avec les bonnes.
  if (donneesPerimees() && rechargerUneFois()) return;
  BUILD = ETAT.build || null;
  camp = ETAT.reglages.camp || 'pmc';
  decalage = ETAT.maintenant - Date.now();
  const r = ETAT.raid, actif = r.chargement || (r.debut && !r.fin);
  let depart = actif && r.carte ? r.carte : memo('carte', null);
  if (!depart || (!BASE.cartes[depart] && !actif)) depart = BASE.ordreCartes.find(id => BASE.cartes[id] && BASE.cartes[id].cle === 'customs') || BASE.ordreCartes[0];
  if (actif) dernierRaid = r.carte + '|' + (r.debut || 'chargement');
  await choisirCarte(depart);
  const p = posJoueur();
  if (p) { dernierePos = p.t; if (etageAuto) { etage = etageDe(p.x, p.y, p.z); appliquerEtage(); majEtages(); majMarques(); } centrer(p.x, p.z, 360); }
  ouvrirFlux();
}

// ---------- Le flux d'état en direct, et sa surveillance ----------
// Le programme envoie l'état dès qu'il change, et un petit signe toutes les 15 secondes quand il n'a rien à dire.
let flux = null, dernierSigne = 0;
function ouvrirFlux() {
  if (flux) { flux.onmessage = flux.onerror = null; flux.close(); }
  dernierSigne = Date.now();
  flux = new EventSource('api/flux');
  flux.onmessage = ev => { dernierSigne = Date.now(); liaison(true); try { surEtat(JSON.parse(ev.data)); } catch (err) { console.error(err); signaler('affichage : ' + (err && err.message || err)); } };
  flux.addEventListener('ping', () => { dernierSigne = Date.now(); liaison(true); });
  flux.onerror = () => liaison(false);
}
// Liaison fermée pour de bon, ou plus aucun signe depuis 40 secondes (Wi-Fi coupé sans prévenir, téléphone qui sort de
// veille) : la page la rouvre toute seule, et l'état complet revient aussitôt. Rien à toucher.
const fluxMuet = delai => !!flux && (flux.readyState === 2 || Date.now() - dernierSigne > delai);
setInterval(() => { if (!document.hidden && fluxMuet(40000)) { liaison(false); ouvrirFlux(); } }, 5000);
document.addEventListener('visibilitychange', () => { if (!document.hidden && fluxMuet(20000)) ouvrirFlux(); });
window.addEventListener('online', () => { if (flux) ouvrirFlux(); });

// ---------- Liaison avec le programme ----------
// Perdue : on le dit tout de suite. Si elle ne revient pas, c'est que le programme est arrêté : on dit quoi faire.
// La page réessaie toute seule ; dès que le programme répond de nouveau, tout se remet à jour.
const ARRETE = LOCAL ? 'Tarkov Sentinel est arrêté. Relance-le avec son icône sur le Bureau : la carte reviendra toute seule.'
  : 'Tarkov Sentinel ne répond plus. Regarde sur le PC s\'il tourne encore : la carte reviendra toute seule.';
let perduDepuis = 0, minuteurPerdu = 0;
function liaison(ok) {
  const el = $('#perdu');
  if (ok) { perduDepuis = 0; clearTimeout(minuteurPerdu); el.hidden = true; el.classList.remove('arrete'); return; }
  if (perduDepuis) return;
  perduDepuis = Date.now();
  el.textContent = 'Connexion perdue… je réessaie.'; el.hidden = false;
  minuteurPerdu = setTimeout(() => { el.textContent = ARRETE; el.classList.add('arrete'); }, 8000);
}
// Le programme ne répondait pas à l'ouverture de la page : on attend qu'il revienne, puis on recharge.
function attendreProgramme() {
  const el = $('#perdu');
  el.textContent = ARRETE; el.classList.add('arrete'); el.hidden = false;
  const essai = () => fetch('api/etat', { cache: 'no-store' }).then(r => { if (r.ok) location.reload(); else setTimeout(essai, 3000); }).catch(() => setTimeout(essai, 3000));
  setTimeout(essai, 3000);
}
const finOuverture = () => { const o = $('#ouverture'); if (o) { o.classList.add('fini'); setTimeout(() => o.remove(), 600); } };
demarrer().then(finOuverture).catch(err => {
  finOuverture();
  console.error(err);
  // Le programme répond-il ? Non : on attend qu'il revienne. Oui : c'est la page qui a un souci, on le signale sans tourner en rond.
  fetch('api/etat', { cache: 'no-store' }).then(r => {
    if (!r.ok) throw new Error('pas de réponse');
    signaler('démarrage de la page : ' + (err && err.message || err));
    message('Un souci d\'affichage. Ferme cette fenêtre, puis rouvre Tarkov Sentinel.');
  }).catch(() => attendreProgramme());
});
