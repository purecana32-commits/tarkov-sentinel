'use strict';
// carte.js : la carte elle-même. Déplacement et zoom, choix de la carte, plan dessiné ou vue satellite, étages.

// ---------- Vue (déplacement, zoom) ----------
function mesurer() { const r = zone.getBoundingClientRect(); if (r.width > 2 && r.height > 2) { W = r.width; H = r.height; } }
function appliquer() {
  if (!W || !H) return;
  const v = vue.x + ' ' + vue.y + ' ' + vue.w + ' ' + vue.h;
  if (svgFond) svgFond.setAttribute('viewBox', v);
  marques.setAttribute('viewBox', v);
  majSat();
  const k = vue.w / W;
  if (Math.abs(k - kPrec) > 1e-9) {
    kPrec = k;
    // Vue de loin : on cache les petits noms pour que la carte reste lisible.
    marques.classList.toggle('loinVue', k > 1.25);
    marques.classList.toggle('tresLoin', k > 2.6);
    for (const m of marques.querySelectorAll('.m')) m.setAttribute('transform', 'translate(' + m.dataset.u + ' ' + m.dataset.v + ') scale(' + k * GROS + ')');
    desencombrer();
  }
}
let enAttente = false;
function demander() { if (enAttente) return; enAttente = true; requestAnimationFrame(() => { enAttente = false; appliquer(); }); }
function cadrer(x, y, w, hh, marge) {
  if (!W || !H) return;
  const m = marge == null ? 0.05 : marge, r = W / H;
  let vw = w * (1 + 2 * m), vh = hh * (1 + 2 * m);
  if (vw / vh < r) vw = vh * r; else vh = vw / r;
  vue = { x: x + w / 2 - vw / 2, y: y + hh / 2 - vh / 2, w: vw, h: vh };
  demander();
}
function toutVoir() { if (C) cadrer(C.vb[0], C.vb[1], C.vb[2], C.vb[3], 0.03); }
function zoomer(f, px, py) {
  if (!C || !W) return;
  if (px == null) { px = W / 2; py = H / 2; }
  // Au plus près : 28 mètres de large à l'écran ; moins sur une toute petite carte (les ponts du Brise-glace).
  const pres = Math.min(28, Math.min(C.vb[2], C.vb[3]) / 3);
  const max = Math.max(C.vb[2], C.vb[3] * W / H) * 1.7, w2 = Math.min(max, Math.max(pres, vue.w * f)), r = w2 / vue.w;
  const ux = vue.x + px / W * vue.w, uy = vue.y + py / H * vue.h;
  vue = { x: ux - (ux - vue.x) * r, y: uy - (uy - vue.y) * r, w: w2, h: w2 * H / W };
  demander();
}
// Sur téléphone, le panneau du haut cache un bout de carte : on centre dans la partie qui reste visible.
function hautGuide() { const g = $('#guide'); return PETIT.matches && !g.hidden ? Math.min(H * 0.5, g.getBoundingClientRect().height + 8) : 0; }
function centrer(x, z, largeur) {
  if (!C || !W) return;
  const [u, v] = versCarte(x, z), w = largeur ? Math.min(vue.w, largeur) : vue.w;
  vue = { x: u - w / 2, y: v - (H + hautGuide()) / 2 * w / W, w, h: w * H / W };
  demander();
}
new ResizeObserver(() => {
  const r = zone.getBoundingClientRect();
  if (r.width < 2 || r.height < 2) return;
  const w0 = W; W = r.width; H = r.height;
  if (!C) return;
  if (!w0) { toutVoir(); return; }
  const k = vue.w / w0, cx = vue.x + vue.w / 2, cy = vue.y + vue.h / 2;
  vue = { w: k * W, h: k * H, x: cx - k * W / 2, y: cy - k * H / 2 };
  appliquer();
}).observe(zone);

const doigts = new Map();
let bouge = false, pince = null;
const SUR_CARTE = '#guide,#etages,#outils,#filtres,#bulle,#message';
zone.addEventListener('pointerdown', e => {
  bouge = false;
  // Toucher la carte referme les petits volets (calques, étages).
  if (!e.target.closest('#filtres,#btnCalques')) $('#filtres').classList.remove('ouvert');
  if (!e.target.closest('#etages')) $('#etages').classList.remove('ouvert');
  if (e.target.closest(SUR_CARTE)) return;
  // Un premier doigt qui se pose : aucun autre n'est sur l'écran. On oublie ceux dont la fin s'est perdue
  // (doigt sorti de l'écran, appel, autre appli) : sinon le déplacement suivant serait pris pour un zoom à deux doigts.
  if (e.isPrimary) doigts.clear();
  doigts.set(e.pointerId, { x: e.clientX, y: e.clientY });
  pince = null;
});
window.addEventListener('pointermove', e => {
  const d = doigts.get(e.pointerId);
  if (!d || !W) return;
  if (doigts.size === 1) {
    const dx = e.clientX - d.x, dy = e.clientY - d.y;
    if (!bouge && Math.hypot(dx, dy) < 6) return;
    bouge = true; suivreJoueur = false; zone.classList.add('glisse');
    vue.x -= dx * vue.w / W; vue.y -= dy * vue.h / H;
    d.x = e.clientX; d.y = e.clientY;
    demander();
  } else if (doigts.size === 2) {
    d.x = e.clientX; d.y = e.clientY;
    const [a, b] = [...doigts.values()], r = zone.getBoundingClientRect();
    const ecart = Math.max(10, Math.hypot(a.x - b.x, a.y - b.y)), mx = (a.x + b.x) / 2 - r.left, my = (a.y + b.y) / 2 - r.top;
    if (pince) {
      vue.x -= (mx - pince.mx) * vue.w / W; vue.y -= (my - pince.my) * vue.h / H;
      zoomer(pince.ecart / ecart, mx, my);
    }
    pince = { ecart, mx, my }; bouge = true; suivreJoueur = false;
  }
});
const finDoigt = e => { doigts.delete(e.pointerId); pince = null; if (!doigts.size) zone.classList.remove('glisse'); };
window.addEventListener('pointerup', finDoigt);
window.addEventListener('pointercancel', finDoigt);
// La page n'est plus devant (autre appli, écran éteint) : plus aucun doigt n'est suivi.
const plusDeDoigts = () => { doigts.clear(); pince = null; zone.classList.remove('glisse'); };
window.addEventListener('blur', plusDeDoigts);
document.addEventListener('visibilitychange', () => { if (document.hidden) plusDeDoigts(); });
zone.addEventListener('wheel', e => {
  if (e.target.closest(SUR_CARTE)) return;
  e.preventDefault();
  const r = zone.getBoundingClientRect();
  zoomer(e.deltaY > 0 ? 1.22 : 1 / 1.22, e.clientX - r.left, e.clientY - r.top);
}, { passive: false });
zone.addEventListener('click', e => {
  if (bouge) { e.stopPropagation(); e.preventDefault(); bouge = false; return; }
  if (!e.target.closest('.m,' + SUR_CARTE)) selectionner(null);
}, true);
$('#btnPlus').onclick = () => zoomer(1 / 1.5);
$('#btnMoins').onclick = () => zoomer(1.5);
$('#btnTout').onclick = () => { suivreJoueur = false; toutVoir(); };
$('#btnCalques').onclick = () => $('#filtres').classList.toggle('ouvert');
// Écran qui passe de la taille téléphone à la taille PC (ou l'inverse) : on refait les marques et les volets.
PETIT.addEventListener('change', () => { $('#filtres').classList.remove('ouvert'); $('#etages').classList.remove('ouvert'); if (ETAT) { majMarques(); majGuide(); } });
$('#btnMoi').onclick = () => {
  if (!ETAT) return;   // la page n'a pas encore reçu l'état du programme
  const p = posJoueur();
  if (!p) { message('Je ne sais pas encore où tu es. En raid, appuie sur ' + toucheCapture() + '.', 3500); return; }
  suivreJoueur = true; etageAuto = true; etage = etageDe(p.x, p.y, p.z);
  appliquerEtage(); majEtages(); majMarques(); centrer(p.x, p.z, 300);
};

// Le message du moment (quelques secondes). genre : 'erreur' (bord rouge) ou 'ok' (bord vert) ; rien = information.
// Il se pose dans la fenêtre ouverte s'il y en a une : sinon elle le cacherait.
let minuterieMsg = 0;
const elMessage = $('#message');
function message(texte, duree, genre) {
  const m = elMessage;
  clearTimeout(minuterieMsg);
  if (!texte) { m.hidden = true; return; }
  const hote = document.querySelector('dialog[open]') || document.body;
  if (m.parentNode !== hote) hote.append(m);
  remplir(m, texte);
  m.className = genre || '';
  m.hidden = true; void m.offsetWidth; m.hidden = false;   // rejoue la petite animation d'arrivée
  if (duree) minuterieMsg = setTimeout(() => { m.hidden = true; }, duree);
}

// ---------- Carte ----------
function representant(grp) { return BASE.ordreCartes.find(id => BASE.cartes[id] && BASE.cartes[id].grp === grp); }

async function choisirCarte(id) {
  message(null);
  const j = ++jeton;
  if (!BASE.cartes[id]) {
    carteId = id; C = null; svgFond = null; svgCharge = null; selection = null;
    ombre.replaceChildren(); marques.replaceChildren();
    message('Je n\'ai pas de carte pour ce lieu : ' + nomCarte(id) + '.');
    toutMaj();
    return;
  }
  carteId = id; C = BASE.cartes[id]; etage = 0; selection = null;
  // Le délai « la vue satellite n'arrive pas » repart de zéro pour cette carte : celui de la carte d'avant ne compte plus.
  clearTimeout(minuterieSat); minuterieSat = 0;
  $('#choixCarte').value = representant(C.grp);
  noter('carte', id);
  // Carte sans plan dessiné (Le labo, Le labyrinthe, Brise-glace) : il n'y a que les images, rien à charger ici.
  if (!C.svg) { svgFond = null; svgCharge = null; ombre.replaceChildren(); }
  else if (svgCharge !== C.svg) {
    try {
      const txt = await (await fetch('cartes/' + C.svg)).text();
      if (j !== jeton) return;
      const racine = new DOMParser().parseFromString(txt, 'image/svg+xml').documentElement;
      if (!racine || racine.nodeName.toLowerCase() !== 'svg' || racine.namespaceURI !== NS) throw new Error('pas un dessin');
      // Un plan n'est qu'un dessin. On n'en garde que du dessin : pas de programme, rien qui ne soit pas du SVG,
      // aucun lien ni aucune image qui partirait ailleurs que dans le fichier lui-même. La racine est nettoyée aussi.
      racine.querySelectorAll('script,foreignObject').forEach(n => n.remove());
      const dehors = /url\(\s*['"]?\s*[^#'")\s]/i;
      for (const n of [racine, ...racine.querySelectorAll('*')]) {
        if (n.namespaceURI !== NS || (n.localName === 'style' && (/@import/i.test(n.textContent) || dehors.test(n.textContent)))) { n.remove(); continue; }
        for (const a of [...n.attributes])
          if (/^on/i.test(a.name) || (/href$/i.test(a.name) && !/^\s*(#|data:image\/)/i.test(a.value)) || dehors.test(a.value)) n.removeAttribute(a.name);
      }
      racine.removeAttribute('width'); racine.removeAttribute('height');
      racine.setAttribute('preserveAspectRatio', 'xMidYMid meet');
      racine.setAttribute('style', 'position:absolute;left:0;top:0;width:100%;height:100%;display:block');
      ombre.replaceChildren(document.importNode(racine, true));
      svgFond = ombre.firstElementChild; svgCharge = C.svg;
    } catch (err) {
      svgFond = null; svgCharge = null; ombre.replaceChildren();
      message('Le dessin de la carte est illisible (' + C.svg + ').');
    }
  }
  mesurer(); kPrec = 0;
  toutVoir(); appliquerEtage(); toutMaj();
}

// ---------- Vue satellite ----------
// La carte est toujours en vue satellite. Les images sont demandées au programme (adresses « sat/… ») : il les garde
// sur le PC, donc elles reviennent tout de suite, même sans Internet. Le plan dessiné ne sert plus que de secours :
// une carte ou un étage sans image satellite, ou des images qui n'arrivent pas.
let satPanne = '', satVu = '', minuterieSat = 0;
// Les carrés d'image qui n'ont pas pu être chargés, avec l'heure : on ne les redemande pas pendant une minute.
const satAbsents = new Map(), SAT_OUBLI = 60000;
const sat = $('#sat'), satBase = s('g'), satNet = s('g'), satEtage = s('g');
sat.append(satBase, satNet, satEtage);
const satActif = () => !!(C && C.sat && satPanne !== C.sat.u);
// Redemander les images satellite (après une panne d'Internet).
function reessayerSat() { satPanne = ''; satAbsents.clear(); majFiltres(); majSat(); }
const tuilesEtage = () => (satActif() && etage > 0 && C.etages[etage] && C.etages[etage].t) || null;
// Un étage sans image satellite (l'intérieur du centre commercial de l'Échangeur…) : on dessine seulement cet étage,
// posé sur la vue satellite assombrie. Dehors, on garde donc toujours le satellite.
const etageDessine = () => satActif() && etage > 0 && !tuilesEtage();

// Les carrés d'image qui touchent à la fois la carte et ce qu'on regarde.
function tuilesVoulues(z, marge) {
  const S = C.sat, T = S.t, n = 2 ** z, pu = S.kx / n, pv = S.ky / n;
  const [a, b] = versCarte(S.b[0], S.b[1]), [c, d] = versCarte(S.b[2], S.b[3]);
  let u1 = Math.min(a, c), u2 = Math.max(a, c), v1 = Math.min(b, d), v2 = Math.max(b, d);
  if (marge != null) {
    u1 = Math.max(u1, vue.x - marge * vue.w); u2 = Math.min(u2, vue.x + vue.w * (1 + marge));
    v1 = Math.max(v1, vue.y - marge * vue.h); v2 = Math.min(v2, vue.y + vue.h * (1 + marge));
  }
  const l = [];
  if (u2 <= u1 || v2 <= v1) return l;
  const x1 = Math.max(0, Math.floor((u1 - S.ox) / pu / T)), x2 = Math.floor((u2 - S.ox) / pu / T - 1e-9);
  const y1 = Math.max(0, Math.floor((v1 - S.oy) / pv / T)), y2 = Math.floor((v2 - S.oy) / pv / T - 1e-9);
  if ((x2 - x1 + 1) * (y2 - y1 + 1) > 300) return l;
  for (let y = y1; y <= y2; y++) for (let x = x1; x <= x2; x++) l.push(z + '/' + x + '/' + y);
  return l;
}
function poserTuiles(groupe, modele, z, liste) {
  const S = C.sat, n = 2 ** z, lu = S.t * S.kx / n, lv = S.t * S.ky / n, bord = 0.6 * vue.w / (W || 1);
  const veux = new Set(liste);
  for (const im of [...groupe.children]) { if (im.dataset.m !== modele || !veux.has(im.dataset.c)) im.remove(); else veux.delete(im.dataset.c); }
  for (const c of veux) {
    // Carré qui n'est pas arrivé (il n'existe pas, ou Internet a coupé) : on ne le redemande pas tout de suite, mais on réessaie plus tard.
    if (Date.now() - (satAbsents.get(modele + '|' + c) || 0) < SAT_OUBLI) continue;
    const [, x, y] = c.split('/').map(Number);
    const im = s('image', { x: S.ox + x * lu, y: S.oy + y * lv, width: lu + bord, height: lv + bord, preserveAspectRatio: 'none' });
    im.dataset.m = modele; im.dataset.c = c;
    im.addEventListener('load', () => { satVu = S.u; });
    im.addEventListener('error', () => { if (satVu === S.u) satAbsents.set(modele + '|' + c, Date.now()); im.remove(); });
    im.setAttribute('href', modele.replace('{z}', z).replace('{x}', x).replace('{y}', y));
    groupe.append(im);
  }
}
function majSat() {
  const actif = satActif(), dessin = etageDessine();
  $('#fond').style.display = !actif || dessin ? '' : 'none';
  sat.style.display = actif ? '' : 'none';
  if (!actif) { satBase.replaceChildren(); satNet.replaceChildren(); satEtage.replaceChildren(); return; }
  if (!W) return;
  sat.setAttribute('viewBox', vue.x + ' ' + vue.y + ' ' + vue.w + ' ' + vue.h);
  const S = C.sat, dpr = Math.min(window.devicePixelRatio || 1, 2);
  const z = Math.max(S.zmin, Math.min(S.zmax, Math.ceil(Math.log2(S.kx * W * dpr / vue.w) - 0.4)));
  poserTuiles(satBase, S.u, S.zmin, tuilesVoulues(S.zmin, null));
  poserTuiles(satNet, S.u, z, z > S.zmin ? tuilesVoulues(z, 0.25) : []);
  const te = tuilesEtage();
  poserTuiles(satEtage, te || '', z, te ? tuilesVoulues(z, 0.25) : []);
  satBase.style.opacity = satNet.style.opacity = te || dessin ? '0.45' : '1';
  // Aucune image n'arrive (pas d'Internet, et cet endroit n'a pas encore été gardé sur le PC) : le plan, en secours.
  if (satVu !== S.u && !minuterieSat) minuterieSat = setTimeout(() => {
    minuterieSat = 0;
    if (!C || !C.sat || satVu === C.sat.u || !satActif()) return;
    satPanne = C.sat.u; majFiltres(); majSat();
    message('La vue satellite n\'arrive pas : il faut Internet la première fois qu\'on regarde une carte. '
      + (C.svg ? 'Je montre le plan en attendant.' : 'Cette carte n\'a pas de plan dessiné : je ne montre que les marques en attendant.'), 7000);
  }, 8000);
}

function appliquerEtage() {
  majSat();
  if (!svgFond || !C) return;
  const base = C.etages[0].g, ids = C.etages.map(e => e.g).filter(Boolean), surSat = etageDessine();
  const connus = /^(Ground|First|Second|Third|Fourth|Fifth|Underground|Basement|Bunkers)(_Level|_Floor)?$/;
  for (const g of svgFond.querySelectorAll('g[id]')) {
    const lie = g.getAttribute('data-keep-with-group');
    if (!ids.includes(g.id) && !connus.test(g.id) && !lie) continue;
    let id = lie || g.id;
    if (!ids.includes(id)) id = base;
    // Le dessin du sol est caché quand le satellite est dessous : il ne reste que l'étage.
    if (id === base) { g.style.display = surSat ? 'none' : 'inline'; g.style.opacity = etage === 0 ? '1' : '0.45'; }
    else { g.style.display = C.etages[etage] && C.etages[etage].g === id ? 'inline' : 'none'; g.style.opacity = '1'; }
  }
}

function majEtages() {
  const cont = $('#etages');
  cont.replaceChildren();
  if (!C || C.etages.length < 2) return;
  const ordre = C.etages.map((e, i) => i).sort((a, b) => rangEtage(b) - rangEtage(a));
  // Sur téléphone, on ne montre que l'étage affiché : le toucher déplie la liste.
  const deplier = () => { if (PETIT.matches && !cont.classList.contains('ouvert')) { cont.classList.add('ouvert'); return true; } cont.classList.remove('ouvert'); return false; };
  for (const i of ordre) cont.append(h('button', {
    class: i === etage ? 'actif courant' : '',
    onclick: () => { if (deplier()) return; etage = i; etageAuto = false; appliquerEtage(); majEtages(); majMarques(); }
  }, C.etages[i].nom));
  cont.append(h('button', {
    class: 'auto' + (etageAuto ? ' actif' : ''), title: 'L\'étage change tout seul selon ta position',
    onclick: () => { cont.classList.remove('ouvert'); etageAuto = !etageAuto; const p = posJoueur(); if (etageAuto && p) etage = etageDe(p.x, p.y, p.z); appliquerEtage(); majEtages(); majMarques(); }
  }, 'Étage auto'));
}
