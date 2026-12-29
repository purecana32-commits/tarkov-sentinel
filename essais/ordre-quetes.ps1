# Essai de l'ordre des quetes de Tarkov Sentinel (les numeros, le plan des raids), sur une copie a part, sans Internet :
#   - chaque quete en cours a un numero, de 1 a N, sans trou ni doublon ;
#   - l'ordre suit le plan : a rendre, sans raid, raid 1, raid 2..., en passant, en attente, bloquees ;
#   - chaque raid du plan ne contient que des quetes qui ont quelque chose a y faire ;
#   - une quete toute cochee passe en tete ; une cle qu'on n'a pas bloque la quete ; finir une quete resserre les numeros ;
#   - crash test : toutes les quetes de la base en cours en meme temps, le plan tient toujours.
# Rien ici ne touche au vrai programme, a ses donnees, ni au jeu.
#
# Usage : powershell -File ordre-quetes.ps1 -Travail <Travail>   (meme dossier d'essai que scenario.ps1)
# Le script finit par "TOUT EST BON" ou par la liste de ce qui a rate (code de sortie 1).
param(
  [Parameter(Mandatory)][string]$Travail,
  [int]$Port = 7441
)
$ErrorActionPreference = 'Stop'
# Garde-fous, avant toute chose. Ces essais remettent a zero les donnees du dossier -Travail : jamais pendant que le jeu
# tourne, et jamais dans un Tarkov Sentinel installe pour de vrai. Le chemin est mis au propre (ni "\" a la fin, ni chemin relatif),
# sinon les controles "est-ce bien mon programme d'essai ?" ne reconnaissent plus rien.
if (@(Get-Process | Where-Object { $_.ProcessName -eq 'EscapeFromTarkov' }).Count -gt 0) { throw 'Le jeu est ouvert : pas d''essai pendant que le jeu tourne.' }
$Travail = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Travail).TrimEnd('\')
if ($Travail.Length -lt 4) { throw '-Travail ne peut pas etre la racine d''un disque.' }
if ((Test-Path -LiteralPath "$Travail\Desinstaller.exe") -or (Test-Path -LiteralPath "$Travail\installation.txt") -or $Travail -like "$env:LOCALAPPDATA\Programs\*") { throw "-Travail est un Tarkov Sentinel installe pour de vrai : pas d'essai dedans ($Travail)" }
$Ici = Split-Path -Parent $MyInvocation.MyCommand.Path
$Url = "http://localhost:$Port"
$Donnees = "$Travail\donnees"
$Exe = "$Travail\app\TarkovSentinel.exe"
$script:Bons = 0
$script:Rates = @()
$script:Proc = $null
$script:Base = $null
Add-Type -AssemblyName System.Web.Extensions
$Js = New-Object System.Web.Script.Serialization.JavaScriptSerializer
$Js.MaxJsonLength = 500MB
$Introduction = '5d2495a886f77425cd51e403'   # la quete qui ouvre Jaeger
$Places = @{ 'rendre' = 0; 'planque' = 1; 'raid' = 2; 'partout' = 3; 'attente' = 4; 'bloquee' = 5 }

function Write-Resultat([string]$nom, [bool]$ok, [string]$detail = '') {
  if ($ok) { $script:Bons++; "  bon   $nom  $detail" } else { $script:Rates += $nom; "  RATE  $nom  $detail" }
}
function Get-Texte($chemin) { $wc = New-Object System.Net.WebClient; $wc.Encoding = [Text.Encoding]::UTF8; try { $wc.DownloadString("$Url/$chemin") } finally { $wc.Dispose() } }
function Get-Etat { $Js.DeserializeObject((Get-Texte 'api/etat')) }
function Send-Api($chemin, [string]$corps = '{}') {
  try { (Invoke-WebRequest "$Url/api/$chemin" -Method Post -ContentType 'application/json; charset=utf-8' -Body ([Text.Encoding]::UTF8.GetBytes($corps)) -UseBasicParsing -TimeoutSec 20).StatusCode }
  catch { if ($_.Exception.Response) { [int]$_.Exception.Response.StatusCode } else { -1 } }
}
function Get-Journal { if (Test-Path "$Donnees\journal.txt") { [IO.File]::ReadAllText("$Donnees\journal.txt", [Text.Encoding]::UTF8) } else { '' } }
function Start-Essai {
  $script:Proc = Start-Process $Exe -ArgumentList '--sans-navigateur', '--muet', '--port', $Port, '--captures', "`"$Travail\captures`"", '--journaux', "`"$Travail\logs`"" -WorkingDirectory "$Travail\app" -PassThru
  foreach ($i in 1..80) { try { $etat0 = Get-Etat; if ($etat0['mode']) { return } } catch { }; Start-Sleep -Milliseconds 500 }
  throw "le programme d'essai ne repond pas sur le port $Port"
}
function Stop-Essai {
  if ($script:Proc -and -not $script:Proc.HasExited) {
    $null = Send-Api 'quitter'
    if (-not $script:Proc.WaitForExit(12000)) { Stop-Process -Id $script:Proc.Id -Force; $null = $script:Proc.WaitForExit(5000) }
  }
  $script:Proc = $null
}
function Reset-Donnees {
  New-Item -ItemType Directory -Force "$Travail\captures", "$Travail\logs" | Out-Null
  Get-ChildItem "$Travail\logs" | Remove-Item -Recurse -Force -Confirm:$false
  Get-ChildItem "$Travail\captures" -File | Remove-Item -Force -Confirm:$false
  Remove-Item "$Donnees\journal.txt", "$Travail\app\erreur.txt", "$Donnees\en-marche.txt", "$Donnees\etat.json.bak", "$Donnees\config.json.bak", "$Donnees\etat.json.tmp", "$Donnees\config.json.tmp" -Force -ErrorAction SilentlyContinue
  Get-ChildItem $Donnees -Filter '*.illisible-*.json' -ErrorAction SilentlyContinue | Remove-Item -Force -Confirm:$false
  Remove-Item "$Donnees\sauvegardes" -Recurse -Force -ErrorAction SilentlyContinue
  Copy-Item "$Ici\fixtures\etat.json", "$Ici\fixtures\config.json" "$Donnees\" -Force
  $dossier = "$Travail\logs\log_2026.12.25_14-00-00_1.0.0.0"
  New-Item -ItemType Directory -Force $dossier | Out-Null
  Set-Content -Path "$dossier\2026.12.25_14-00-00_1.0.0.0 application_000.log" -Value ((Get-Date).AddHours(-1).ToString('yyyy-MM-dd HH:mm:ss.fff', [Globalization.CultureInfo]::InvariantCulture) + '|1.0.0.0|Info|application|Session mode: Pve') -Encoding utf8
}

# ---------- Lire le plan ----------
function Get-Actives($etat) { @($etat['quetes'].Keys | Where-Object { $etat['quetes'][$_] -eq 'active' -and $script:Base['quetes'].ContainsKey($_) }) }
# Le lieu d'une carte : l'Usine de jour et de nuit sont le meme lieu.
function Get-Lieu($carte) { $fiche = $script:Base['cartes'][$carte]; if ($fiche -and $fiche['grp']) { $fiche['grp'] } else { $carte } }
# Les cartes ou un objectif se fait (ses cartes et celles de ses endroits).
function Get-LieuxObjectif($objectif) {
  $liste = @()
  if ($objectif['cartes']) { foreach ($x in $objectif['cartes']) { if ($x -and $script:Base['cartes'].ContainsKey($x)) { $liste += (Get-Lieu $x) } } }
  if ($objectif['pts']) { foreach ($pt in $objectif['pts']) { if ($pt['c'] -and $script:Base['cartes'].ContainsKey($pt['c'])) { $liste += (Get-Lieu $pt['c']) } } }
  @($liste | Select-Object -Unique)
}
function Get-Obligatoires($quete) { $l = @($quete['objectifs'] | Where-Object { -not $_['opt'] }); if ($l.Count -gt 0) { $l } else { @($quete['objectifs']) } }
function Get-Ordre($etat) { $prios = $etat['conseil']['priorites']; @(Get-Actives $etat | Where-Object { $prios.ContainsKey($_) } | Sort-Object { [int]$prios[$_]['rang'] }) }

# Tout ce que le plan doit toujours respecter. Renvoie la liste des fautes (vide = tout est bon).
function Test-Plan($etat) {
  $conseil = $etat['conseil']; $prios = $conseil['priorites']; $actives = Get-Actives $etat; $fautes = @()
  if ($conseil.ContainsKey('erreur')) { return @("le conseiller a plante : $($conseil['erreur'])") }
  $rangs = @()
  foreach ($id in $actives) { if (-not $prios.ContainsKey($id) -or -not $prios[$id]['rang']) { $fautes += "quete sans numero : $id" } else { $rangs += [int]$prios[$id]['rang'] } }
  if ($prios.Count -ne $actives.Count) { $fautes += "$($prios.Count) numeros pour $($actives.Count) quetes en cours" }
  $tri = @($rangs | Sort-Object)
  for ($i = 0; $i -lt $tri.Count; $i++) { if ($tri[$i] -ne $i + 1) { $fautes += 'numeros avec un trou ou un doublon'; break } }
  # les groupes dans l'ordre du plan, puis les raids dans l'ordre
  $ordre = Get-Ordre $etat; $placeAvant = -1; $raidAvant = 0
  foreach ($id in $ordre) {
    $groupe = [string]$prios[$id]['groupe']
    if (-not $Places.ContainsKey($groupe)) { $fautes += "groupe inconnu : '$groupe'"; continue }
    if ($Places[$groupe] -lt $placeAvant) { $fautes += "le groupe '$groupe' arrive apres un groupe plus loin dans le plan (numero $($prios[$id]['rang']))" }
    $placeAvant = $Places[$groupe]
    if ($groupe -eq 'raid') {
      $raid = [int]$prios[$id]['raid']
      if ($raid -lt 1 -or -not $prios[$id]['carte']) { $fautes += "quete de raid sans raid ni carte (numero $($prios[$id]['rang']))" }
      if ($raid -lt $raidAvant) { $fautes += "une quete du raid $raid a un numero plus grand qu'une quete du raid $raidAvant" }
      $raidAvant = $raid
      $carte = $null; foreach ($c0 in $conseil['cartes']) { if ([int]$c0['no'] -eq $raid) { $carte = $c0 } }
      if (-not $carte -or @($carte['quetes'] | Where-Object { $_['id'] -eq $id }).Count -ne 1 -or $carte['nom'] -ne $prios[$id]['carte']) { $fautes += "la quete numero $($prios[$id]['rang']) n'est pas dans la carte de son raid" }
    }
    if ($groupe -eq 'rendre' -and -not $prios[$id]['rendre']) { $fautes += 'groupe rendre sans la marque rendre' }
    if ($groupe -eq 'bloquee' -and -not $prios[$id]['cle']) { $fautes += 'quete bloquee sans le nom de la cle' }
  }
  # les raids : numerotes 1, 2, 3 ; chaque quete y a quelque chose a faire ; les comptes sont justes
  $no = 0; $coches = @($etat['coches'])
  foreach ($carte in $conseil['cartes']) {
    $no++; $somme = 0
    if ([int]$carte['no'] -ne $no) { $fautes += "le raid $no porte le numero $($carte['no'])" }
    if (@($carte['quetes']).Count -eq 0) { $fautes += "raid sans quete : $($carte['nom'])" }
    $lieu = Get-Lieu $carte['id']
    foreach ($q in $carte['quetes']) {
      $somme += [int]$q['n']
      if (-not $prios.ContainsKey($q['id'])) { $fautes += "raid sur $($carte['nom']) : quete inconnue"; continue }
      if ([int]$prios[$q['id']]['rang'] -ne [int]$q['no']) { $fautes += "raid sur $($carte['nom']) : le numero de $($q['nom']) n'est pas celui de la quete" }
      if ($prios[$q['id']]['groupe'] -ne 'raid' -or [int]$prios[$q['id']]['raid'] -gt $no) { $fautes += "raid sur $($carte['nom']) : $($q['nom']) est rangee plus loin que le premier raid ou elle avance" }
      $nbIci = 0
      foreach ($o in (Get-Obligatoires $script:Base['quetes'][$q['id']])) { if ($coches -contains $o['id']) { continue }; if ((Get-LieuxObjectif $o) -contains $lieu) { $nbIci++ } }
      if ($nbIci -lt [int]$q['n'] -or [int]$q['n'] -lt 1) { $fautes += "raid sur $($carte['nom']) : $($q['nom']) annonce $($q['n']) objectif(s), j'en trouve $nbIci" }
    }
    if ($somme -ne [int]$carte['objectifs']) { $fautes += "raid sur $($carte['nom']) : total d'objectifs faux" }
  }
  if ($conseil.ContainsKey('premiere')) { $fautes += "l'ancienne ligne 'premiere' est encore la" }
  $fautes
}
function Write-Plan([string]$nom, $etat) { $fautes = @(Test-Plan $etat); Write-Resultat $nom ($fautes.Count -eq 0) (($fautes | Select-Object -First 4) -join ' ; ') }

if (Get-Process EscapeFromTarkov -ErrorAction SilentlyContinue) { throw "le jeu est ouvert : pas d'essai maintenant" }
if (-not (Test-Path $Exe)) { throw "pas de programme dans $Travail\app" }
if (Get-Process TarkovSentinel -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq $Exe }) { throw "une copie d'essai tourne deja : ferme-la d'abord" }

try {
  Reset-Donnees
  Start-Essai
  $script:Base = $Js.DeserializeObject((Get-Texte 'api/base'))

  ''; '1. Les numeros et le plan, avec les quetes de depart'
  $etat = Get-Etat; $conseil = $etat['conseil']; $prios = $conseil['priorites']; $actives = Get-Actives $etat
  Write-Resultat 'le programme d''essai est en PvE, avec des quetes en cours' ($etat['mode'] -eq 'Pve' -and $actives.Count -ge 5) "($($actives.Count) quetes)"
  Write-Plan 'numeros de 1 a N, groupes et raids dans l''ordre, raids justes' $etat
  $raids = @($conseil['cartes'])
  Write-Resultat 'le plan a au moins un raid, et le premier porte le numero 1' ($raids.Count -ge 1 -and [int]$raids[0]['no'] -eq 1) "($($raids.Count) raids : $((@($raids | ForEach-Object { $_['nom'] }) -join ', ')))"
  $deRaid = @(Get-Ordre $etat | Where-Object { $prios[$_]['groupe'] -eq 'raid' })
  Write-Resultat 'des quetes sont rangees dans un raid' ($deRaid.Count -ge 2) "($($deRaid.Count))"
  $premiereDeRaid = $deRaid[0]
  Write-Resultat 'la premiere quete de raid est dans le raid 1' ([int]$prios[$premiereDeRaid]['raid'] -eq 1 -and $prios[$premiereDeRaid]['carte'] -eq $raids[0]['nom'])
  $ordreUn = (Get-Ordre $etat) -join ','; $ordreDeux = (Get-Ordre (Get-Etat)) -join ','
  Write-Resultat 'deux lectures de suite donnent le meme ordre' ($ordreUn -eq $ordreDeux)
  $sansRaison = @($actives | Where-Object { $prios[$_]['groupe'] -in 'rendre', 'planque', 'bloquee' -and @($prios[$_]['raisons']).Count -eq 0 })
  Write-Resultat 'a rendre, sans raid, bloquee : la raison est toujours ecrite' ($sansRaison.Count -eq 0)

  ''; '2. Une quete dont tout est coche passe en tete'
  $cible = $null
  for ($i = $deRaid.Count - 1; $i -ge 0 -and -not $cible; $i--) { $objs = @(Get-Obligatoires $script:Base['quetes'][$deRaid[$i]]); if (@($objs | Where-Object { -not $_['id'] }).Count -eq 0) { $cible = $deRaid[$i] } }
  $objs = @(Get-Obligatoires $script:Base['quetes'][$cible]); $rangAvant = [int]$prios[$cible]['rang']
  foreach ($o in $objs) { $null = Send-Api 'cocher' ('{"id":"' + $o['id'] + '","fait":true}') }
  $etat = Get-Etat; $prios = $etat['conseil']['priorites']
  $aRendre = @(Get-Actives $etat | Where-Object { $prios[$_]['groupe'] -eq 'rendre' })
  Write-Resultat 'tout coche : la quete est a rendre, parmi les premiers numeros' ($prios[$cible]['groupe'] -eq 'rendre' -and $prios[$cible]['rendre'] -eq $true -and [int]$prios[$cible]['rang'] -le $aRendre.Count -and [int]$prios[$cible]['rang'] -le $rangAvant) "(numero $rangAvant -> $($prios[$cible]['rang']))"
  Write-Resultat 'sa raison dit qu''il reste a la rendre' ((@($prios[$cible]['raisons']) -join '|') -match 'tout est fait')
  Write-Resultat 'elle n''est plus dans aucun raid' (@($etat['conseil']['cartes'] | Where-Object { @($_['quetes'] | Where-Object { $_['id'] -eq $cible }).Count -gt 0 }).Count -eq 0)
  Write-Plan 'le plan reste juste' $etat
  foreach ($o in $objs) { $null = Send-Api 'cocher' ('{"id":"' + $o['id'] + '","fait":false}') }
  $etat = Get-Etat; $prios = $etat['conseil']['priorites']
  Write-Resultat 'decochee : elle retourne dans son raid, au meme numero' ($prios[$cible]['groupe'] -eq 'raid' -and [int]$prios[$cible]['rang'] -eq $rangAvant)

  ''; '3. Une cle qu''on n''a pas'
  $demandees = @($etat['conseil']['cles'] | Where-Object { [int]$_['statut'] -eq 0 })
  if ($demandees.Count -eq 0) {
    # aucune quete de depart ne demande de cle : on en prend une dans la base
    foreach ($id in $script:Base['quetes'].Keys) {
      if ($etat['quetes'][$id]) { continue }
      if (@($script:Base['quetes'][$id]['objectifs'] | Where-Object { $_['clesId'] -and -not $_['opt'] }).Count -gt 0) { $null = Send-Api 'quete' ('{"id":"' + $id + '","statut":"active"}'); break }
    }
    $etat = Get-Etat; $demandees = @($etat['conseil']['cles'] | Where-Object { [int]$_['statut'] -eq 0 })
  }
  Write-Resultat 'une quete en cours demande une cle' ($demandees.Count -ge 1)
  if ($demandees.Count -ge 1) {
    $cle = $demandees[0]; $queteCle = [string]$cle['quete']
    Write-Plan 'avant de repondre : le plan est juste' $etat
    foreach ($id in $cle['ids']) { $null = Send-Api 'cle' ('{"id":"' + $id + '","a":false}') }
    $etat = Get-Etat; $prios = $etat['conseil']['priorites']; $pq = $prios[$queteCle]; $texte = (@($pq['raisons']) -join '|')
    Write-Resultat 'je ne l''ai pas : la quete est bloquee, ou il est ecrit qu''une partie est derriere une porte' ($pq['groupe'] -eq 'bloquee' -or $texte -match 'porte') "(groupe $($pq['groupe']))"
    if ($pq['groupe'] -eq 'bloquee') {
      $apres = @(Get-Ordre $etat | Where-Object { [int]$prios[$_]['rang'] -gt [int]$pq['rang'] -and $prios[$_]['groupe'] -ne 'bloquee' })
      Write-Resultat 'bloquee : elle passe apres toutes les autres et donne le nom de la cle' ($apres.Count -eq 0 -and $pq['cle'] -and $texte -match 'il te manque la cl')
    }
    $ferme = [string]$cle['objectif']; $compte = $false
    foreach ($carte in $etat['conseil']['cartes']) { foreach ($q in $carte['quetes']) { if ($q['id'] -eq $queteCle) {
      $lieu = Get-Lieu $carte['id']; $nbIci = 0
      foreach ($o in (Get-Obligatoires $script:Base['quetes'][$queteCle])) { if (@($etat['coches']) -contains $o['id'] -or $o['id'] -eq $ferme) { continue }; if ((Get-LieuxObjectif $o) -contains $lieu) { $nbIci++ } }
      if ([int]$q['n'] -gt $nbIci) { $compte = $true } } } }
    Write-Resultat 'l''objectif derriere la porte fermee ne compte plus dans aucun raid' (-not $compte)
    Write-Plan 'le plan reste juste' $etat
    $null = Send-Api 'cle' ('{"id":"' + $cle['ids'][0] + '","a":true}')
    $etat = Get-Etat; $pq = $etat['conseil']['priorites'][$queteCle]
    Write-Resultat 'je l''ai : la quete n''est plus bloquee par cette cle' ($pq['groupe'] -ne 'bloquee' -or $pq['cle'] -ne $cle['nom'])
    foreach ($id in $cle['ids']) { $null = Send-Api 'cle' ('{"id":"' + $id + '"}') }
  }

  ''; '4. Ce que les quetes rapportent'
  $intro = $script:Base['quetes'][$Introduction]
  Write-Resultat 'la base dit que la quete Introduction ouvre Jaeger, et combien elle rapporte' ($intro -and (@($intro['ouvre']) -contains 'Jaeger') -and [int]$intro['xp'] -gt 0) "(xp $($intro['xp']))"
  if ($etat['quetes'][$Introduction] -ne 'active') { $null = Send-Api 'quete' ('{"id":"' + $Introduction + '","statut":"active"}') }
  $etat = Get-Etat; $prios = $etat['conseil']['priorites']
  Write-Resultat 'en cours, sa raison dit qu''elle ouvre le marchand Jaeger' ((@($prios[$Introduction]['raisons']) -join '|') -match 'ouvre le marchand Jaeger')
  $memeRaid = @(Get-Ordre $etat | Where-Object { $prios[$_]['groupe'] -eq $prios[$Introduction]['groupe'] -and [int]$prios[$_]['raid'] -eq [int]$prios[$Introduction]['raid'] })
  Write-Resultat 'une quete qui ouvre un marchand passe en tete de son groupe' ($memeRaid[0] -eq $Introduction) "(numero $($prios[$Introduction]['rang']), groupe $($prios[$Introduction]['groupe']))"
  $avecAchat = $null
  foreach ($id in $script:Base['quetes'].Keys) { if ([int]$script:Base['quetes'][$id]['offres'] -gt 0 -and -not $etat['quetes'][$id]) { $avecAchat = $id; break } }
  Write-Resultat 'la base connait des quetes qui ouvrent des achats' ($null -ne $avecAchat)
  if ($avecAchat) {
    $null = Send-Api 'quete' ('{"id":"' + $avecAchat + '","statut":"active"}')
    $etat = Get-Etat
    Write-Resultat 'en cours, sa raison parle des achats qu''elle ouvre' ((@($etat['conseil']['priorites'][$avecAchat]['raisons']) -join '|') -match 'achat')
  }
  Write-Plan 'le plan reste juste avec ces quetes en plus' $etat

  ''; '5. Finir une quete : les numeros se resserrent'
  $avant = @(Get-Actives $etat).Count; $finie = (Get-Ordre $etat)[0]
  $null = Send-Api 'quete' ('{"id":"' + $finie + '","statut":"finie"}')
  $etat = Get-Etat
  Write-Resultat 'une quete de moins, et elle n''a plus de numero' (@(Get-Actives $etat).Count -eq $avant - 1 -and -not $etat['conseil']['priorites'].ContainsKey($finie))
  Write-Plan 'les numeros vont toujours de 1 a N' $etat

  ''; '6. Les quetes a aller prendre'
  $conseil = $etat['conseil']; $total = 0
  foreach ($m in $conseil['prendreMarchands']) { $total += [int]$m['n'] }
  Write-Resultat 'le compte par marchand donne le total' ($total -eq [int]$conseil['prendreTotal']) "($total)"
  Write-Resultat 'chaque quete a prendre a son nom et son marchand' (@($conseil['prendre'] | Where-Object { -not $_['id'] -or -not $_['nom'] }).Count -eq 0)
  Write-Resultat 'aucune quete a prendre n''est deja en cours ou finie' (@($conseil['prendre'] | Where-Object { $etat['quetes'][$_['id']] }).Count -eq 0)

  ''; '6 bis. Objets a remettre : trouves en raid, ou pas'
  # "remets tel objet trouve en raid" sans objectif "trouve-le" a cote : il faut un raid, ce n'est pas "sans raid"
  $aTrouver = $null; $aDonner = $null
  foreach ($id in $script:Base['quetes'].Keys) {
    if ($etat['quetes'][$id]) { continue }
    $obligatoires = @(Get-Obligatoires $script:Base['quetes'][$id])
    if ($obligatoires.Count -eq 0 -or @($obligatoires | Where-Object { $_['type'] -ne 'giveItem' -or -not $_['id'] }).Count -gt 0) { continue }
    $enRaid = @($obligatoires | Where-Object { $_['fir'] }).Count
    if ($enRaid -eq $obligatoires.Count -and -not $aTrouver) { $aTrouver = $id }
    if ($enRaid -eq 0 -and -not $aDonner) { $aDonner = $id }
  }
  Write-Resultat 'la base a une quete ou il faut remettre des objets trouves en raid' ($null -ne $aTrouver)
  if ($aTrouver) {
    $null = Send-Api 'quete' ('{"id":"' + $aTrouver + '","statut":"active"}')
    $etat = Get-Etat; $pq = $etat['conseil']['priorites'][$aTrouver]
    Write-Resultat 'objets a trouver en raid : la quete n''est pas rangee dans "sans raid", et la raison le dit' ($pq['groupe'] -eq 'partout' -and (@($pq['raisons']) -join '|') -match 'trouver en raid') "(groupe $($pq['groupe']))"
  }
  if ($aDonner) {
    $null = Send-Api 'quete' ('{"id":"' + $aDonner + '","statut":"active"}')
    $etat = Get-Etat; $pq = $etat['conseil']['priorites'][$aDonner]
    Write-Resultat 'objets qu''on peut acheter : la quete est bien "sans raid"' ($pq['groupe'] -eq 'planque' -and $pq['planque'] -eq $true) "(groupe $($pq['groupe']))"
  }
  # quand le texte du jeu dit lui-meme "trouve en raid", la base le marque aussi (meme si le drapeau des donnees manque)
  $oublis = 0
  foreach ($qq in $script:Base['quetes'].Values) { foreach ($o in $qq['objectifs']) { if ($o['type'] -eq 'giveItem' -and -not $o['fir'] -and $o['t'] -match 'trouv\w* en raid') { $oublis++ } } }
  Write-Resultat 'aucune remise dont le texte dit "trouve en raid" n''est comptee comme achetable' ($oublis -eq 0) "($oublis)"
  Write-Plan 'le plan reste juste' $etat

  ''; '7. Crash test : toutes les quetes de la base en cours en meme temps'
  $n = 0
  foreach ($id in @($script:Base['quetes'].Keys)) { if ($etat['quetes'][$id] -ne 'active') { $null = Send-Api 'quete' ('{"id":"' + $id + '","statut":"active"}'); $n++ } }
  $chrono = [Diagnostics.Stopwatch]::StartNew(); $etat = Get-Etat; $chrono.Stop()
  $actives = Get-Actives $etat
  Write-Resultat 'presque toute la base est en cours' ($actives.Count -ge 400) "($($actives.Count) quetes, $n ajoutees)"
  Write-Plan 'avec tout en cours : numeros de 1 a N, groupes et raids dans l''ordre, raids justes' $etat
  Write-Resultat 'le programme repond vite' ($chrono.ElapsedMilliseconds -lt 4000) "($($chrono.ElapsedMilliseconds) ms)"
  $lieux = @($etat['conseil']['cartes'] | ForEach-Object { Get-Lieu $_['id'] })
  Write-Resultat 'aucune carte ne revient deux fois dans le plan' (@($lieux | Select-Object -Unique).Count -eq $lieux.Count) "($($lieux.Count) raids)"
  $ordreUn = (Get-Ordre $etat) -join ','; $ordreDeux = (Get-Ordre (Get-Etat)) -join ','
  Write-Resultat 'l''ordre ne bouge pas d''une lecture a l''autre' ($ordreUn -eq $ordreDeux)
  Write-Resultat 'le journal n''a aucune erreur du conseiller' ((Get-Journal) -notmatch 'conseiller')
}
finally { Stop-Essai }

''
if ($script:Rates.Count -eq 0) { "TOUT EST BON ($($script:Bons) verifications)"; exit 0 }
"$($script:Rates.Count) RATE(S) sur $($script:Bons + $script:Rates.Count) :"
$script:Rates | ForEach-Object { "  - $_" }
exit 1
