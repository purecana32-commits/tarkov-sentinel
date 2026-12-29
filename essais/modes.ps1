# Essai des donnees du bon mode (PvP ou PvE), de la mise a jour, du premier lancement et de la sortie de secours,
# sur une copie a part :
#   - sans donnees du PvP, le programme marche comme avant (donnees du PvE) et le dit dans "Tout est pret ?" ;
#   - avec les donnees du PvP, passer en PvP charge les quetes du PvP ; repasser en PvE recharge celles du PvE ;
#   - un fichier du PvP abime ne plante rien : le programme garde les donnees du PvE et le dit ;
#   - la mise a jour prend les deux jeux de donnees ; si elle rate, rien n'est remplace ;
#   - une installation d'avant recoit les donnees du PvP toute seule ;
#   - premier lancement dans un dossier vide : les donnees sont prises, ou un message clair sans Internet ;
#   - en raid, le guide donne une sortie de secours.
# Aucun telechargement : les "donnees d'Internet" sont un dossier fabrique ici (option --donnees-source).
# Les fausses donnees du PvP = celles du PvE de la copie d'essai, avec une quete en plus et une en moins.
# Rien ici ne touche au vrai programme, a ses donnees, ni au jeu.
#
# Usage : powershell -File modes.ps1 -Travail <Travail>   (meme dossier d'essai que scenario.ps1)
# Le script finit par "TOUT EST BON" ou par la liste de ce qui a rate (code de sortie 1).
param(
  [Parameter(Mandatory)][string]$Travail,
  [int]$Port = 7439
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
$Port2 = $Port + 1
$Url2 = "http://localhost:$Port2"
$Donnees = "$Travail\donnees"
$DossierPvp = "$Donnees\brut\regular"
$Exe = "$Travail\app\TarkovSentinel.exe"
$Internet = "$Travail\source-donnees"      # le faux Internet : les fichiers que le programme "telecharge"
$Vide = "$Travail\vide"                    # un dossier neuf, pour le premier lancement
$Enc = New-Object System.Text.UTF8Encoding($false)
$Inv = [System.Globalization.CultureInfo]::InvariantCulture
$Douanes = '56f40101d2720b2a4d8b45d6'
$IdModele = '657315ddab5a49b71f098853'     # une vraie quete, recopiee pour fabriquer la quete d'essai
$IdEssai = 'ffffffffffffffffffffff01'      # la quete qui n'existe que dans les fausses donnees du PvP
$IdEssai2 = 'ffffffffffffffffffffff02'     # celle de la "mise a jour"
$FichiersPvp = 'tasks.json', 'tasks_fr.json', 'tasks_en.json', 'maps.json', 'maps_fr.json'
$FichiersPve = $FichiersPvp + @('items_fr.json', 'traders_fr.json', 'cartes_def.json')
$JournalDossier = "$Travail\logs\log_2026.12.25_14-00-00_1.0.0.0"
$JournalJeu = "$JournalDossier\2026.12.25_14-00-00_1.0.0.0 application_000.log"
$script:Bons = 0
$script:Rates = @()
$script:Proc = $null
$script:Proc2 = $null
$script:IdRetiree = $null
$script:NoCapture = Get-Random -Minimum 1000 -Maximum 900000
$script:Quand = -110
Add-Type -AssemblyName System.Web.Extensions
$Js = New-Object System.Web.Script.Serialization.JavaScriptSerializer
$Js.MaxJsonLength = 900MB

function Write-Resultat([string]$nom, [bool]$ok, [string]$detail = '') {
  if ($ok) { $script:Bons++; "  bon   $nom  $detail" } else { $script:Rates += $nom; "  RATE  $nom  $detail" }
}
function Get-Texte([string]$chemin, [string]$racine = $Url) { $wc = New-Object System.Net.WebClient; $wc.Encoding = [Text.Encoding]::UTF8; try { $wc.DownloadString("$racine/$chemin") } finally { $wc.Dispose() } }
function Get-Etat([string]$racine = $Url) { $Js.DeserializeObject((Get-Texte 'api/etat' $racine)) }
function Get-Base([string]$racine = $Url) { $Js.DeserializeObject((Get-Texte 'api/base' $racine)) }
function Get-Controle { $Js.DeserializeObject((Get-Texte 'api/verification')) }
function Get-LigneControle([string]$motif) { @((Get-Controle)['lignes'] | Where-Object { $_['t'] -match $motif })[0] }
function Send-Api($chemin, $corps) {
  try { (Invoke-WebRequest "$Url/api/$chemin" -Method Post -ContentType 'application/json; charset=utf-8' -Body ([Text.Encoding]::UTF8.GetBytes(($corps | ConvertTo-Json -Compress -Depth 6))) -UseBasicParsing -TimeoutSec 8).StatusCode }
  catch { if ($_.Exception.Response) { [int]$_.Exception.Response.StatusCode } else { -1 } }
}
# Le bouton "Mettre a jour" : rend la reponse du programme (ok, date ou erreur).
function Send-MiseAJour {
  $r = Invoke-WebRequest "$Url/api/maj-donnees" -Method Post -ContentType 'application/json; charset=utf-8' -Body ([Text.Encoding]::UTF8.GetBytes('{}')) -UseBasicParsing -TimeoutSec 120
  $Js.DeserializeObject([Text.Encoding]::UTF8.GetString($r.RawContentStream.ToArray()))
}
function Wait-Etat([scriptblock]$test, [int]$max = 60) {
  foreach ($i in 1..$max) { try { $e = Get-Etat; if (& $test $e) { return $e } } catch { }; Start-Sleep -Milliseconds 500 }
  throw "le programme n'est pas arrive a l'etat attendu : $test"
}
# Attend que les donnees en service soient celles de ce jeu ("pve" ou "regular"). Rend l'etat, ou $null si rien en $max demi-secondes.
function Wait-Jeu([string]$jeu, [int]$max = 60) {
  foreach ($i in 1..$max) { try { $e = Get-Etat; if ("$($e['donnees'])" -like "$jeu-*") { return $e } } catch { }; Start-Sleep -Milliseconds 500 }
  $null
}
function Get-Journal([string]$dossier = $Donnees) { if (Test-Path "$dossier\journal.txt") { [IO.File]::ReadAllText("$dossier\journal.txt", [Text.Encoding]::UTF8) } else { '' } }
function Get-Phrase { @((Get-Journal) -split "`r?`n" | Where-Object { $_ -match 'voix \(coup' })[-1] }
# Ecrit une ligne a la suite d'un fichier, comme le vrai jeu : sans exiger d'etre seul dessus (le programme le lit en meme temps).
# Add-Content, lui, refuse d'ecrire pendant qu'un autre programme lit le fichier : l'essai s'arretait alors au hasard.
function Add-Suite([string]$fichier, [string]$ligne) {
  if (-not (Test-Path -LiteralPath $fichier)) { Add-Content -Path $fichier -Value $ligne -Encoding utf8; return }
  $fs = [IO.File]::Open($fichier, [IO.FileMode]::Append, [IO.FileAccess]::Write, [IO.FileShare]::ReadWrite)
  try { $o = [Text.Encoding]::UTF8.GetBytes($ligne + "`r`n"); $fs.Write($o, 0, $o.Length) } finally { $fs.Dispose() }
}
function Add-Ligne([string]$texte, [int]$secondes = 0, [string]$niveau = 'Info') {
  Add-Suite $JournalJeu ((Get-Date).AddSeconds($secondes).ToString('yyyy-MM-dd HH:mm:ss.fff', [Globalization.CultureInfo]::InvariantCulture) + "|1.0.0.0|$niveau|application|$texte")
}
function Start-Essai([string[]]$Plus = @()) {
  $liste = @('--sans-navigateur', '--muet', '--port', $Port, '--captures', "`"$Travail\captures`"", '--journaux', "`"$Travail\logs`"") + $Plus
  $script:Proc = Start-Process $Exe -ArgumentList $liste -WorkingDirectory "$Travail\app" -PassThru
  $null = Wait-Etat { param($e) $e['mode'] -and $e['diag']['journaux'] -like 'Journaux lus*' } 80
}
function Stop-Essai {
  if ($script:Proc -and -not $script:Proc.HasExited) { Stop-Process -Id $script:Proc.Id -Force; $null = $script:Proc.WaitForExit(5000) }
  $script:Proc = $null
}
function Stop-Essai2 {
  if ($script:Proc2 -and -not $script:Proc2.HasExited) { Stop-Process -Id $script:Proc2.Id -Force; $null = $script:Proc2.WaitForExit(5000) }
  $script:Proc2 = $null
}
function Remove-Dossier([string]$chemin) { if (Test-Path -LiteralPath $chemin) { Remove-Item -LiteralPath $chemin -Recurse -Force -Confirm:$false } }
function Get-Empreinte([string]$fichier) { (Get-FileHash -LiteralPath $fichier -Algorithm SHA256).Hash }

# Fabrique de fausses donnees du PvP dans un dossier : celles du PvE, avec la quete d'essai en plus et une quete en moins.
function New-JeuPvp([string]$Dossier, [string]$Id, [string]$Nom) {
  New-Item -ItemType Directory -Force $Dossier | Out-Null
  $t = $Js.DeserializeObject([IO.File]::ReadAllText("$Donnees\brut\tasks.json", [Text.Encoding]::UTF8))
  $taches = $t['data']['tasks']
  if (-not $taches.ContainsKey($IdModele)) { throw "la quete modele $IdModele n'est pas dans les donnees d'essai" }
  $copie = $Js.DeserializeObject($Js.Serialize($taches[$IdModele]))
  $copie['id'] = $Id; $copie['name'] = "$Id name"
  $n = 0; foreach ($o in $copie['objectives']) { $n++; $o['id'] = "$Id" + 'a' + $n }
  $taches[$Id] = $copie
  if (-not $script:IdRetiree) { $script:IdRetiree = @($taches.Keys | Where-Object { $_ -ne $IdModele -and $_ -ne $Id })[-1] }
  [void]$taches.Remove($script:IdRetiree)
  [IO.File]::WriteAllText("$Dossier\tasks.json", $Js.Serialize($t), $Enc)
  $fr = $Js.DeserializeObject([IO.File]::ReadAllText("$Donnees\brut\tasks_fr.json", [Text.Encoding]::UTF8))
  $fr['data']["$Id name"] = $Nom
  [IO.File]::WriteAllText("$Dossier\tasks_fr.json", $Js.Serialize($fr), $Enc)
  foreach ($f in 'tasks_en.json', 'maps.json', 'maps_fr.json') { Copy-Item -LiteralPath "$Donnees\brut\$f" -Destination "$Dossier\$f" -Force }
}
# Le faux Internet : tout ce que le programme va chercher (donnees du PvE, du PvP, plans des cartes).
function New-Internet([string]$Id, [string]$Nom) {
  Remove-Dossier $Internet
  New-Item -ItemType Directory -Force "$Internet\cartes" | Out-Null
  foreach ($f in $FichiersPve) { Copy-Item -LiteralPath "$Donnees\brut\$f" -Destination "$Internet\$f" -Force }
  Get-ChildItem -LiteralPath "$Donnees\cartes" -Filter *.svg -File | ForEach-Object { Copy-Item -LiteralPath $_.FullName -Destination "$Internet\cartes\$($_.Name)" -Force }
  New-JeuPvp "$Internet\regular" $Id $Nom
}
# Pose une capture comme celles du jeu (la position est dans le nom du fichier) et attend que le programme l'ait placee.
function Add-Capture([double]$x, [double]$y, [double]$z) {
  $script:NoCapture++; $script:Quand += 7
  $quand = (Get-Date).AddSeconds($script:Quand)
  $nom = $quand.ToString('yyyy-MM-dd[HH-mm]') + '_' + $x.ToString('0.00', $Inv) + ', ' + $y.ToString('0.00', $Inv) + ', ' + $z.ToString('0.00', $Inv) + "_0.00000, 0.70711, 0.00000, 0.70711_5.00 ($script:NoCapture).png"
  $attente = "$Travail\captures\attente-$script:NoCapture.part"
  Copy-Item -LiteralPath "$Ici\fixtures\capture.png" -Destination $attente
  $fi = Get-Item -LiteralPath $attente; $fi.CreationTime = $quand; $fi.LastWriteTime = $quand
  $nb = (Get-Etat)['diag']['nb']
  Rename-Item -LiteralPath $attente -NewName $nom
  $null = Wait-Etat { param($e) $e['diag']['nb'] -gt $nb }
}
function Get-Metres($a, $b) { [Math]::Sqrt([Math]::Pow($a['x'] - $b['x'], 2) + [Math]::Pow($a['z'] - $b['z'], 2)) }

if (-not (Test-Path $Exe)) { throw "pas de programme dans $Travail\app" }
foreach ($f in $FichiersPve) { if (-not (Test-Path "$Donnees\brut\$f")) { throw "il manque $f dans $Donnees\brut" } }
if (Get-Process TarkovSentinel -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq $Exe -or $_.Path -eq "$Vide\app\TarkovSentinel.exe" }) { throw "une copie d'essai tourne deja : ferme-la d'abord" }

try {
  # ---------- Depart propre ----------
  New-Item -ItemType Directory -Force "$Travail\captures", $JournalDossier | Out-Null
  Get-ChildItem -LiteralPath "$Travail\logs" | ForEach-Object { Remove-Item -LiteralPath $_.FullName -Recurse -Force -Confirm:$false }
  Get-ChildItem "$Travail\captures" -File | Remove-Item -Force -Confirm:$false
  Remove-Item "$Donnees\journal.txt", "$Travail\app\erreur.txt", "$Donnees\en-marche.txt", "$Donnees\etat.json.bak", "$Donnees\config.json.bak", "$Donnees\etat.json.tmp", "$Donnees\config.json.tmp", "$Donnees\brut\jeu.txt" -Force -ErrorAction SilentlyContinue
  Get-ChildItem $Donnees -Filter '*.illisible-*.json' -ErrorAction SilentlyContinue | Remove-Item -Force -Confirm:$false
  Remove-Dossier "$Donnees\sauvegardes"; Remove-Dossier $DossierPvp; Remove-Dossier $Internet; Remove-Dossier $Vide
  Remove-Dossier "$Donnees\brut_tmp"; Remove-Dossier "$Donnees\brut_tmp_pvp"
  Copy-Item "$Ici\fixtures\config.json" "$Donnees\" -Force
  Copy-Item "$Ici\fixtures\etat.json" "$Donnees\" -Force
  New-Item -ItemType Directory -Force $JournalDossier | Out-Null
  Set-Content -Path $JournalJeu -Value ((Get-Date).AddHours(-1).ToString('yyyy-MM-dd HH:mm:ss.fff', [Globalization.CultureInfo]::InvariantCulture) + '|1.0.0.0|Info|application|Session mode: Pve') -Encoding utf8

  # ---------- 1. Sans donnees du PvP ----------
  '1. Sans donnees du PvP : tout marche comme avant'
  Start-Essai
  $base = Get-Base; $e = Get-Etat
  $nbPve = $base['quetes'].Count
  Write-Resultat 'les donnees en service sont celles du PvE' ($base['jeu'] -eq 'pve' -and "$($base['id'])" -like 'pve-*') "($nbPve quetes, $($base['cartes'].Count) cartes)"
  Write-Resultat 'l''etat dit a la page quelles donnees sont en service' ($e['donnees'] -eq $base['id'])
  Write-Resultat 'passer en PvP a la main : accepte' ((Send-Api 'mode' @{ mode = 'Regular' }) -eq 200 -and (Wait-Etat { param($e) $e['mode'] -eq 'Regular' })['mode'] -eq 'Regular')
  Start-Sleep -Seconds 2
  Write-Resultat 'pas de donnees du PvP : le programme garde celles du PvE' ("$((Get-Etat)['donnees'])" -like 'pve-*')
  $l = Get-LigneControle 'Donn.es du PvP'
  Write-Resultat '"Tout est pret ?" le dit : donnees du PvP pas encore la' ($l -and $l['n'] -eq 'attention' -and $l['d'] -match 'pas encore sur ce PC')
  Write-Resultat 'pas d''erreur' (-not (Test-Path "$Travail\app\erreur.txt") -and (Get-Journal) -notmatch 'ERREUR')

  # ---------- 2. Avec les donnees du PvP ----------
  '2. Les donnees du PvP sont la'
  Stop-Essai
  New-JeuPvp $DossierPvp $IdEssai 'Quete PvP d''essai'
  "   quete retiree des fausses donnees du PvP : $script:IdRetiree"
  Start-Essai
  $null = Send-Api 'mode' @{ mode = 'Regular' }
  $e = Wait-Jeu 'regular'
  if (-not $e) { Write-Resultat 'en PvP, les donnees du PvP sont chargees' $false '(rien en 30 secondes)' }
  else {
    $base = Get-Base
    Write-Resultat 'en PvP, les donnees du PvP sont chargees' ($base['jeu'] -eq 'regular' -and $base['id'] -eq $e['donnees'])
    Write-Resultat 'la quete qui n''existe qu''en PvP est la, avec son nom' ($base['quetes'].ContainsKey($IdEssai) -and $base['quetes'][$IdEssai]['nom'] -eq 'Quete PvP d''essai')
    Write-Resultat 'la quete retiree du PvP n''y est plus' (-not $base['quetes'].ContainsKey($script:IdRetiree))
    Write-Resultat 'meme nombre de quetes (une en plus, une en moins)' ($base['quetes'].Count -eq $nbPve)
    Write-Resultat 'le journal le note' ((Get-Journal) -match 'qu.tes et cartes du PvP charg.es')
    $l = Get-LigneControle 'Donn.es du jeu'
    Write-Resultat '"Tout est pret ?" dit : celles du PvP' ($l -and $l['n'] -eq 'ok' -and $l['d'] -match 'Celles du PvP' -and -not (Get-LigneControle 'Donn.es du PvP'))
    Write-Resultat 'le choix est note pour le prochain demarrage' ((Get-Content -LiteralPath "$Donnees\brut\jeu.txt" -Raw).Trim() -eq 'regular')
  }

  # ---------- 3. Retour en PvE, mode automatique ----------
  '3. Retour en PvE, puis le jeu passe lui-meme en PvP'
  $null = Send-Api 'mode' @{ mode = 'Pve' }
  $e = Wait-Jeu 'pve'
  $base = Get-Base
  Write-Resultat 'en PvE, les donnees du PvE reviennent' ($e -and $base['jeu'] -eq 'pve' -and -not $base['quetes'].ContainsKey($IdEssai) -and $base['quetes'].ContainsKey($script:IdRetiree))
  $null = Send-Api 'mode' @{ mode = 'auto' }
  Start-Sleep -Seconds 2
  Write-Resultat 'mode automatique (le jeu dit PvE) : toujours le PvE' ("$((Get-Etat)['donnees'])" -like 'pve-*' -and (Get-Etat)['modeChoisi'] -eq '')
  Add-Ligne 'Session mode: Regular' 0
  $e = Wait-Jeu 'regular'
  Write-Resultat 'le jeu passe en PvP (journal du jeu) : les donnees du PvP sont chargees toutes seules' ($e -and $e['mode'] -eq 'Regular' -and $e['modeJeu'] -eq 'Regular')
  Add-Ligne 'Session mode: Pve' 1
  $e = Wait-Jeu 'pve'
  Write-Resultat 'le jeu repasse en PvE : les donnees du PvE reviennent' ($e -and $e['mode'] -eq 'Pve')

  # ---------- 4. Crash test ----------
  '4. Crash test : changer de mode 40 fois de suite, sans attendre'
  $refus = 0
  foreach ($i in 1..40) { if ((Send-Api 'mode' @{ mode = $(if ($i % 2) { 'Regular' } else { 'Pve' }) }) -ne 200) { $refus++ } }
  $e = Wait-Jeu 'pve'
  Start-Sleep -Seconds 2
  $e2 = Get-Etat; $base = Get-Base
  Write-Resultat 'aucun refus, et a la fin : mode PvE, donnees du PvE, la page et le programme d''accord' ($refus -eq 0 -and $e -and $e2['mode'] -eq 'Pve' -and "$($e2['donnees'])" -like 'pve-*' -and $base['id'] -eq $e2['donnees'])
  $null = Send-Api 'mode' @{ mode = 'Regular' }
  $e = Wait-Jeu 'regular'
  Write-Resultat 'encore un passage en PvP apres ca : donnees du PvP' ($e -and (Get-Base)['quetes'].ContainsKey($IdEssai))
  Write-Resultat 'pas de plantage, pas d''erreur au journal' (-not (Test-Path "$Travail\app\erreur.txt") -and (Get-Journal) -notmatch 'ERREUR')

  # ---------- 5. Redemarrage en PvP ----------
  '5. Le programme redemarre en PvP'
  Start-Sleep -Seconds 3
  Stop-Essai
  $avant = ([regex]::Matches((Get-Journal), 'cartes du PvP charg')).Count
  Start-Essai
  $base = Get-Base; $e = Get-Etat
  Write-Resultat 'il retrouve le mode PvP et ses donnees' ($e['mode'] -eq 'Regular' -and $base['jeu'] -eq 'regular' -and $base['quetes'].ContainsKey($IdEssai)) "(mode $($e['mode']), donnees $($e['donnees']))"
  Write-Resultat 'il les a lues directement (pas deux lectures)' (([regex]::Matches((Get-Journal), 'cartes du PvP charg')).Count -eq $avant)

  # ---------- 6. Fichier abime ----------
  '6. Un fichier du PvP abime'
  Stop-Essai
  [IO.File]::WriteAllText("$DossierPvp\tasks.json", '{"data": {"tasks": {"abime', $Enc)
  $ok = $true; try { Start-Essai } catch { $ok = $false }
  Write-Resultat 'le programme demarre quand meme' $ok
  if ($ok) {
    $null = Send-Api 'mode' @{ mode = 'Regular' }
    Start-Sleep -Seconds 2
    $base = Get-Base; $e = Get-Etat
    Write-Resultat 'en PvP, il se sert des donnees du PvE en attendant' ($e['mode'] -eq 'Regular' -and $base['jeu'] -eq 'pve' -and $base['quetes'].Count -eq $nbPve)
    Write-Resultat 'le journal dit pourquoi' ((Get-Journal) -match 'donn.es du PvP illisibles')
    $l = Get-LigneControle 'Donn.es du PvP'
    Write-Resultat '"Tout est pret ?" le dit : fichier abime, quoi faire' ($l -and $l['n'] -eq 'attention' -and $l['d'] -match 'ab.m.' -and $l['f'] -match 'Mettre . jour')
    $nbLignes = ([regex]::Matches((Get-Journal), 'donn.es du PvP illisibles')).Count
    foreach ($i in 1..6) { $null = Send-Api 'reglages' @{ guide = $true } }
    Start-Sleep -Seconds 2
    Write-Resultat 'il ne reessaie pas en boucle (une seule ligne au journal)' (([regex]::Matches((Get-Journal), 'donn.es du PvP illisibles')).Count -eq $nbLignes)
  }

  # ---------- 7. La mise a jour ----------
  '7. Le bouton "Mettre a jour" (le faux Internet est un dossier)'
  Stop-Essai
  New-Internet $IdEssai2 'Quete PvP de la mise a jour'
  Start-Essai @('--donnees-source', "`"$Internet`"")
  $null = Send-Api 'mode' @{ mode = 'Regular' }
  Start-Sleep -Seconds 1
  $r = Send-MiseAJour
  Write-Resultat 'la mise a jour reussit' ($r['ok'] -eq $true) "$($r['erreur'])"
  $e = Wait-Jeu 'regular'
  $base = Get-Base
  Write-Resultat 'elle a repare les donnees du PvP : en PvP, la quete de la mise a jour est la' ($e -and $base['jeu'] -eq 'regular' -and $base['quetes'].ContainsKey($IdEssai2) -and -not $base['quetes'].ContainsKey($IdEssai))
  Write-Resultat 'les fichiers du PvP sont ranges dans brut\regular' (@($FichiersPvp | Where-Object { Test-Path "$DossierPvp\$_" }).Count -eq 5 -and -not (Test-Path "$Donnees\brut_tmp"))
  Write-Resultat '"Tout est pret ?" : plus de souci sur les donnees du PvP' (-not (Get-LigneControle 'Donn.es du PvP'))
  Write-Resultat 'le journal dit ce qui a ete mis a jour' ((Get-Journal) -match 'donn.es du jeu mises . jour : \d+ qu.tes en PvE, \d+ en PvP ; en service : celles du PvP')
  # Sans Internet : rien ne change.
  $idAvant = (Get-Etat)['donnees']; $h1 = Get-Empreinte "$DossierPvp\tasks.json"; $h2 = Get-Empreinte "$Donnees\brut\tasks.json"
  Set-Content -LiteralPath "$Internet\panne.txt" -Value 'panne' -Encoding ascii
  $r = Send-MiseAJour
  Write-Resultat 'sans Internet : la mise a jour dit qu''elle a rate' ($r['ok'] -eq $false -and "$($r['erreur'])".Length -gt 0) "($($r['erreur']))"
  Write-Resultat 'sans Internet : rien n''est remplace' ((Get-Etat)['donnees'] -eq $idAvant -and (Get-Empreinte "$DossierPvp\tasks.json") -eq $h1 -and (Get-Empreinte "$Donnees\brut\tasks.json") -eq $h2 -and -not (Test-Path "$Donnees\brut_tmp"))
  Remove-Item -LiteralPath "$Internet\panne.txt" -Force
  # Un fichier recu abime : rien ne change non plus.
  Copy-Item -LiteralPath "$Internet\regular\maps.json" -Destination "$Internet\maps-pvp-bon.json" -Force
  [IO.File]::WriteAllText("$Internet\regular\maps.json", '{"data": {"maps": [', $Enc)
  $r = Send-MiseAJour
  Write-Resultat 'un fichier recu abime : la mise a jour dit qu''elle a rate' ($r['ok'] -eq $false)
  Write-Resultat 'un fichier recu abime : rien n''est remplace' ((Get-Etat)['donnees'] -eq $idAvant -and (Get-Empreinte "$DossierPvp\tasks.json") -eq $h1 -and (Get-Empreinte "$Donnees\brut\tasks.json") -eq $h2)
  Move-Item -LiteralPath "$Internet\maps-pvp-bon.json" -Destination "$Internet\regular\maps.json" -Force
  # Des donnees du PvP vides (aucune quete) : refusees aussi.
  Copy-Item -LiteralPath "$Internet\regular\tasks.json" -Destination "$Internet\tasks-pvp-bon.json" -Force
  [IO.File]::WriteAllText("$Internet\regular\tasks.json", '{"data": {"tasks": {}}}', $Enc)
  $r = Send-MiseAJour
  Write-Resultat 'des donnees du PvP vides : refusees, rien n''est remplace' ($r['ok'] -eq $false -and (Get-Empreinte "$DossierPvp\tasks.json") -eq $h1)
  Move-Item -LiteralPath "$Internet\tasks-pvp-bon.json" -Destination "$Internet\regular\tasks.json" -Force
  $r = Send-MiseAJour
  Write-Resultat 'apres ces rates, une mise a jour normale marche encore' ($r['ok'] -eq $true)

  # ---------- 8. Une installation d'avant ----------
  '8. Une installation d''avant (sans donnees du PvP)'
  Stop-Essai
  Remove-Dossier $DossierPvp; Remove-Item "$Donnees\brut\jeu.txt" -Force -ErrorAction SilentlyContinue
  Set-Content -LiteralPath "$Internet\panne.txt" -Value 'panne' -Encoding ascii
  Start-Essai @('--donnees-source', "`"$Internet`"")
  Start-Sleep -Seconds 4
  Write-Resultat 'sans Internet : il demarre, garde les donnees du PvE et le note au journal' ((Get-Base)['jeu'] -eq 'pve' -and (Get-Journal) -match 'donn.es du PvP : pas pu les t.l.charger' -and -not (Test-Path "$DossierPvp\tasks.json"))
  Stop-Essai
  Remove-Item -LiteralPath "$Internet\panne.txt" -Force
  Start-Essai @('--donnees-source', "`"$Internet`"")
  $la = $false; foreach ($i in 1..40) { if ((Get-Journal) -match 'donn.es du PvP t.l.charg.es') { $la = $true; break }; Start-Sleep -Milliseconds 500 }
  Write-Resultat 'avec Internet : il va chercher les donnees du PvP tout seul, une fois' ($la -and @($FichiersPvp | Where-Object { Test-Path "$DossierPvp\$_" }).Count -eq 5 -and -not (Test-Path "$Donnees\brut_tmp_pvp"))
  $null = Send-Api 'mode' @{ mode = 'Regular' }
  $e = Wait-Jeu 'regular'
  Write-Resultat 'et en PvP il s''en sert' ($e -and (Get-Base)['quetes'].ContainsKey($IdEssai2))
  Stop-Essai
  # Redemarre AVEC le faux Internet (sans lui, le programme d'essai ne telecharge jamais rien et ce controle ne pouvait pas rater),
  # et laisse le temps a un telechargement de se faire s'il devait y en avoir un.
  Start-Essai @('--donnees-source', "`"$Internet`"")
  Start-Sleep -Seconds 8
  Write-Resultat 'au demarrage suivant, il ne retelecharge rien' (([regex]::Matches((Get-Journal), 'donn.es du PvP t.l.charg.es')).Count -eq 1)

  # ---------- 9. Premier lancement ----------
  '9. Premier lancement dans un dossier vide'
  Stop-Essai
  New-Item -ItemType Directory -Force "$Vide\app", "$Vide\captures", "$Vide\logs" | Out-Null
  Get-ChildItem -LiteralPath "$Travail\app" | Where-Object { $_.Name -ne 'donnees' -and $_.Name -ne 'erreur.txt' } | ForEach-Object { Copy-Item -LiteralPath $_.FullName -Destination "$Vide\app" -Recurse -Force }
  $args2 = @('--sans-navigateur', '--muet', '--port', $Port2, '--captures', "`"$Vide\captures`"", '--journaux', "`"$Vide\logs`"", '--donnees-source', "`"$Internet`"")
  # Sans Internet d'abord : un message clair, et le programme s'arrete tout seul.
  Set-Content -LiteralPath "$Internet\panne.txt" -Value 'panne' -Encoding ascii
  $script:Proc2 = Start-Process "$Vide\app\TarkovSentinel.exe" -ArgumentList $args2 -WorkingDirectory "$Vide\app" -PassThru
  $fini = $script:Proc2.WaitForExit(30000)
  $trace = ''; foreach ($f in "$Vide\app\erreur.txt", "$Vide\app\donnees\journal.txt") { if (Test-Path $f) { $trace += [IO.File]::ReadAllText($f, [Text.Encoding]::UTF8) } }
  Write-Resultat 'sans Internet : il s''arrete tout seul, sans rester bloque' $fini
  Write-Resultat 'sans Internet : il dit en clair qu''il faut Internet cette premiere fois' ($trace -match 'Premier lancement' -and $trace -match 'Il faut Internet')
  Write-Resultat 'sans Internet : les fichiers de depart sont deja poses (sorties, lieux, cles)' (@('sorties_fr.json', 'lieux_fr.json', 'cles_fr.json' | Where-Object { Test-Path "$Vide\app\donnees\$_" }).Count -eq 3)
  Stop-Essai2
  Remove-Item -LiteralPath "$Internet\panne.txt" -Force
  Remove-Item "$Vide\app\erreur.txt" -Force -ErrorAction SilentlyContinue
  $debutVide = (Get-Journal "$Vide\app\donnees").Length      # l'erreur voulue du lancement sans Internet ne compte pas pour la suite
  # Avec Internet : il prend tout et demarre.
  $script:Proc2 = Start-Process "$Vide\app\TarkovSentinel.exe" -ArgumentList $args2 -WorkingDirectory "$Vide\app" -PassThru
  $pret = $false; foreach ($i in 1..80) { try { $e = Get-Etat $Url2; if ($e['mode']) { $pret = $true; break } } catch { }; Start-Sleep -Milliseconds 500 }
  Write-Resultat 'avec Internet : il demarre' $pret
  if ($pret) {
    $base = Get-Base $Url2
    Write-Resultat 'les quetes et les cartes sont la' ($base['quetes'].Count -eq $nbPve -and $base['cartes'].Count -gt 5 -and $base['jeu'] -eq 'pve') "($($base['quetes'].Count) quetes, $($base['cartes'].Count) cartes)"
    $dv = "$Vide\app\donnees"
    Write-Resultat 'tout est range : donnees du PvE, du PvP, plans des cartes' ((Test-Path "$dv\brut\tasks.json") -and (Test-Path "$dv\brut\regular\tasks.json") -and @(Get-ChildItem "$dv\cartes" -Filter *.svg).Count -gt 0 -and -not (Test-Path "$dv\brut_tmp"))
    Write-Resultat 'le journal note le premier lancement' ((Get-Journal $dv) -match 'premier lancement : donn.es du jeu t.l.charg.es')
    $douanes2 = $base['cartes'][$Douanes]
    Write-Resultat 'les conditions des sorties (fichier de depart) sont lues' ($douanes2 -and @($douanes2['sorties'] | Where-Object { $_['simple'] -or $_['s'] }).Count -gt 0)
    $suiteVide = (Get-Journal $dv); if ($suiteVide.Length -gt $debutVide) { $suiteVide = $suiteVide.Substring($debutVide) }
    $mauvaises = @($suiteVide -split "`r?`n" | Where-Object { $_ -match 'ERREUR' })
    Write-Resultat 'pas d''erreur' (-not (Test-Path "$Vide\app\erreur.txt") -and $mauvaises.Count -eq 0) ($mauvaises -join ' | ')
  }
  Stop-Essai2

  # ---------- 10. La sortie de secours ----------
  '10. En raid : la sortie de secours'
  $debutJournal = (Get-Journal).Length      # les erreurs voulues des essais d'avant (fichier abime) ne comptent pas ici
  Start-Essai
  $null = Send-Api 'mode' @{ mode = 'auto' }
  Add-Ligne 'Session mode: Pve' 2
  $null = Wait-Etat { param($e) $e['mode'] -eq 'Pve' }
  $null = Wait-Jeu 'pve'
  $base = Get-Base
  $sorties = @($base['cartes'][$Douanes]['sorties'])
  function Get-Sortie([string]$motif) {
    $s = @($sorties | Where-Object { $_['nom'] -like $motif -and $_['f'] -ne 'scav' })
    if ($s.Count -ne 1) { throw "sortie '$motif' : $($s.Count) trouvee(s) sur Douanes" }
    $s[0]
  }
  function Get-SortieParId([string]$id) { @($sorties | Where-Object { $_['id'] -eq $id })[0] }
  $carrefour = Get-Sortie 'Carrefour'; $zb11 = Get-Sortie 'ZB-1011'; $station = Get-Sortie '*station-service'
  Write-Resultat 'hors raid : pas de sortie de secours dans l''etat' ($null -eq (Get-Etat)['secours'])
  $null = Send-Api 'reglages' @{ guide = $true; camp = 'pmc' }
  Add-Ligne 'scene preset path:maps/customs_preset.bundle rcid:customs_preset.ScenesPreset.asset' -160
  Add-Ligne 'GameStarted:70.79(0) real:96.52(0) diff:25.72' -125
  $null = Wait-Etat { param($e) $e['raid']['debut'] -and -not $e['raid']['chargement'] }
  Write-Resultat 'en raid : changer de mode est refuse (409), les donnees ne bougent pas' ((Send-Api 'mode' @{ mode = 'Regular' }) -eq 409 -and "$((Get-Etat)['donnees'])" -like 'pve-*')
  Add-Capture $station['x'] $station['y'] ($station['z'] + 25)
  $e = Wait-Etat { param($e) $e['trajet'] -and $e['trajet']['etapes'].Count -gt 0 }
  $fin = $e['trajet']['etapes'][$e['trajet']['etapes'].Count - 1]
  $sec = $e['secours']
  if (-not $sec) { Write-Resultat 'le guide donne une sortie de secours' $false '(pas de secours dans l''etat)' }
  else {
    $deAttendu = if ($e['cible'] -and $e['cible']['type'] -eq 'sortie') { $e['cible']['id'] } else { $fin['id'] }
    $sp = Get-SortieParId $sec['de']; $ss = Get-SortieParId $sec['id']
    Write-Resultat 'le guide donne une sortie de secours' ($fin['type'] -eq 'sortie' -and $sec['de'] -eq $deAttendu -and $sec['id'] -ne $sec['de']) "($($fin['nom']) -> secours : $($sec['nom']), a $($sec['d']) m)"
    Write-Resultat 'c''est une sortie de ton camp, sans condition speciale' ($ss -and $ss['f'] -ne 'scav' -and -not $ss['s'])
    Write-Resultat 'la distance annoncee est la bonne' ($sp -and $ss -and [Math]::Abs((Get-Metres $sp $ss) - $sec['d']) -le 2)
    $autres = @($sorties | Where-Object { $_['f'] -ne 'scav' -and $_['simple'] -and $_['id'] -ne $sec['de'] })
    if ($autres.Count -gt 0) {
      $loin = @($autres | Where-Object { (Get-Metres $sp $_) -ge 40 })
      $choix = if ($loin.Count -gt 0) { $loin } else { $autres }
      $plusProche = @($choix | Sort-Object { Get-Metres $sp $_ })[0]
      Write-Resultat 'c''est la sortie simple la plus proche de la premiere' ($plusProche['id'] -eq $sec['id']) "(attendue : $($plusProche['nom']))"
    }
  }
  # Une sortie choisie a la main : le secours se cale sur elle, et la voix le dit une seule fois.
  $null = Send-Api 'cible' @{ type = 'sortie'; id = $carrefour['id']; nom = $carrefour['nom']; x = $carrefour['x']; y = $carrefour['y']; z = $carrefour['z'] }
  Add-Capture $station['x'] $station['y'] ($station['z'] + 23)
  Start-Sleep -Seconds 1
  $e = Get-Etat; $sec = $e['secours']
  Write-Resultat 'sortie choisie a la main : le secours est calcule pour elle' ($sec -and $sec['de'] -eq $carrefour['id'] -and $sec['id'] -ne $carrefour['id']) "(secours : $($sec['nom']))"
  $ph = Get-Phrase
  Write-Resultat 'la voix dit la sortie de secours' ($sec -and $ph -match ('Sortie de secours : ' + [regex]::Escape($sec['nom']))) ($ph -replace '^.*pas dit\) : ', '')
  Add-Capture $station['x'] $station['y'] ($station['z'] + 21)
  Start-Sleep -Seconds 1
  $ph2 = Get-Phrase
  Write-Resultat 'elle ne le repete pas a chaque capture' ($ph2 -ne $ph -and $ph2 -notmatch 'Sortie de secours') ($ph2 -replace '^.*pas dit\) : ', '')
  # Avec ta liste de sorties : le secours est pris dans ta liste, jamais ailleurs.
  $null = Send-Api 'sorties' @{ id = $carrefour['id']; dans = $true }
  $null = Send-Api 'sorties' @{ id = $zb11['id']; dans = $true }
  $sec = (Get-Etat)['secours']
  Write-Resultat 'liste de 2 sorties : le secours est l''autre sortie de ta liste' ($sec -and $sec['de'] -eq $carrefour['id'] -and $sec['id'] -eq $zb11['id'])
  $null = Send-Api 'sorties' @{ id = $zb11['id']; dans = $false }
  Write-Resultat 'liste d''une seule sortie : pas de secours invente hors de ta liste' ($null -eq (Get-Etat)['secours'])
  $null = Send-Api 'sorties' @{ oublier = $true }
  $null = Send-Api 'cible' @{}
  Start-Sleep -Seconds 1
  $e = Get-Etat
  Write-Resultat 'liste oubliee, guide automatique : le secours revient' ($null -ne $e['secours'])
  # Fin du raid.
  Add-Ligne 'Init: pstrGameVersion: Escape from Tarkov 1.0.0.0, uiAddress: 0, usPort: 0' 3 'Debug'
  $e = Wait-Etat { param($e) $e['raid']['fin'] }
  Write-Resultat 'raid fini : plus de sortie de secours' ($null -eq $e['secours'])
  $suite = (Get-Journal); if ($suite.Length -gt $debutJournal) { $suite = $suite.Substring($debutJournal) }
  Write-Resultat 'pas d''erreur imprevue' (-not (Test-Path "$Travail\app\erreur.txt") -and $suite -notmatch 'ERREUR')
}
finally {
  Stop-Essai; Stop-Essai2
  # Le dossier d'essai retrouve son etat de depart : sans donnees du PvP, sans faux Internet.
  Remove-Dossier $Internet; Remove-Dossier $Vide; Remove-Dossier $DossierPvp
  Remove-Dossier "$Donnees\brut_tmp"; Remove-Dossier "$Donnees\brut_tmp_pvp"
  Remove-Item "$Donnees\brut\jeu.txt" -Force -ErrorAction SilentlyContinue
}

''
if ($script:Rates.Count -eq 0) { "TOUT EST BON : $($script:Bons) controles." ; exit 0 }
"$($script:Bons) bon(s), $($script:Rates.Count) RATE(S) :"
$script:Rates | ForEach-Object { "  - $_" }
exit 1
