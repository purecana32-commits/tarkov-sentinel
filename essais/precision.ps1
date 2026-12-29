# Essai de precision de BarakTracker, sur une copie a part :
#   - "tu es arrive" se regle sur la zone de l'objectif (petite piece ou grande zone), pas seulement sur un point ;
#   - le rythme du joueur est appris sur ses raids et mesure a la fin de chaque raid.
# Rien ici ne touche au vrai programme, a ses donnees, ni au jeu.
#
# Usage : powershell -File precision.ps1 -Travail <Travail>   (meme dossier d'essai que scenario.ps1)
# Le script finit par "TOUT EST BON" ou par la liste de ce qui a rate (code de sortie 1).
param(
  [Parameter(Mandatory)][string]$Travail,
  [int]$Port = 7434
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
$D = "$Travail\donnees"
$Exe = "$Travail\app\TarkovSentinel.exe"
$Enc = New-Object System.Text.UTF8Encoding($false)
$Inv = [System.Globalization.CultureInfo]::InvariantCulture
$Douanes = '56f40101d2720b2a4d8b45d6'
$JournalDossier = "$Travail\logs\log_2026.12.25_14-00-00_1.0.0.0"
$JournalJeu = "$JournalDossier\2026.12.25_14-00-00_1.0.0.0 application_000.log"
$script:Bons = 0
$script:Rates = @()
$script:Proc = $null
# Numero de depart tire au hasard : deux essais de suite ne donnent jamais le meme nom de fichier
# (sinon Windows redonne au nouveau fichier l'heure de creation de l'ancien, et la mesure du rythme est faussee).
$script:NoCapture = Get-Random -Minimum 1000 -Maximum 900000
Add-Type -AssemblyName System.Web.Extensions
$Js = New-Object System.Web.Script.Serialization.JavaScriptSerializer
$Js.MaxJsonLength = 500MB

function Write-Resultat([string]$nom, [bool]$ok, [string]$detail = '') {
  if ($ok) { $script:Bons++; "  bon   $nom  $detail" } else { $script:Rates += $nom; "  RATE  $nom  $detail" }
}
function Get-Texte($chemin) { $wc = New-Object System.Net.WebClient; $wc.Encoding = [Text.Encoding]::UTF8; try { $wc.DownloadString("$Url/$chemin") } finally { $wc.Dispose() } }
function Get-Etat { $Js.DeserializeObject((Get-Texte 'api/etat')) }
function Send-Api($chemin, $corps) {
  try { (Invoke-WebRequest "$Url/api/$chemin" -Method Post -ContentType 'application/json; charset=utf-8' -Body ([Text.Encoding]::UTF8.GetBytes(($corps | ConvertTo-Json -Compress))) -UseBasicParsing -TimeoutSec 8).StatusCode }
  catch { if ($_.Exception.Response) { [int]$_.Exception.Response.StatusCode } else { -1 } }
}
function Wait-Etat([scriptblock]$test, [int]$max = 60) {
  foreach ($i in 1..$max) { try { $e = Get-Etat; if (& $test $e) { return $e } } catch { }; Start-Sleep -Milliseconds 500 }
  throw "le programme n'est pas arrive a l'etat attendu : $test"
}
function Get-Journal { if (Test-Path "$D\journal.txt") { [IO.File]::ReadAllText("$D\journal.txt", [Text.Encoding]::UTF8) } else { '' } }
# La derniere phrase que la voix aurait dite (elle est coupee pendant l'essai, mais le journal la garde).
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
# Une capture comme celles du jeu : la position est dans le nom du fichier. L'heure du fichier peut etre mise dans le passe.
function Add-Capture([double]$x, [double]$y, [double]$z, [int]$secondes = 0) {
  $script:NoCapture++
  $quand = (Get-Date).AddSeconds($secondes)
  if (-not $script:PremiereCapture) { $script:PremiereCapture = $quand }
  $script:DerniereCapture = $quand
  $nom = $quand.ToString('yyyy-MM-dd[HH-mm]') + '_' + $x.ToString('0.00', $Inv) + ', ' + $y.ToString('0.00', $Inv) + ', ' + $z.ToString('0.00', $Inv) + "_0.00000, 0.70711, 0.00000, 0.70711_5.00 ($script:NoCapture).png"
  $attente = "$Travail\captures\attente-$script:NoCapture.part"      # pas encore une image : le programme ne la regarde pas
  Copy-Item -LiteralPath "$Ici\fixtures\capture.png" -Destination $attente
  $fi = Get-Item -LiteralPath $attente; $fi.CreationTime = $quand; $fi.LastWriteTime = $quand
  $nb = (Get-Etat)['diag']['nb']
  Rename-Item -LiteralPath $attente -NewName $nom
  $null = Wait-Etat { param($e) $e['diag']['nb'] -gt $nb }
  Start-Sleep -Milliseconds 500
}
function Start-Essai {
  $script:Proc = Start-Process $Exe -ArgumentList '--sans-navigateur', '--muet', '--port', $Port, '--captures', "`"$Travail\captures`"", '--journaux', "`"$Travail\logs`"" -WorkingDirectory "$Travail\app" -PassThru
  $null = Wait-Etat { param($e) $e['mode'] -and $e['diag']['journaux'] -like 'Journaux lus*' } 80
}
function Stop-Essai {
  if ($script:Proc -and -not $script:Proc.HasExited) { Stop-Process -Id $script:Proc.Id -Force; $null = $script:Proc.WaitForExit(5000) }
  $script:Proc = $null
}
function Test-Dedans($contour, [double]$x, [double]$z) {
  $d = $false; $n = $contour.Count; $j = $n - 1
  for ($i = 0; $i -lt $n; $i++) {
    $xi = [double]$contour[$i][0]; $zi = [double]$contour[$i][1]; $xj = [double]$contour[$j][0]; $zj = [double]$contour[$j][1]
    if ((($zi -gt $z) -ne ($zj -gt $z)) -and ($x -lt ($xj - $xi) * ($z - $zi) / ($zj - $zi) + $xi)) { $d = -not $d }
    $j = $i
  }
  $d
}
function Get-Ecart([double]$x1, [double]$z1, [double]$x2, [double]$z2) { [Math]::Sqrt([Math]::Pow($x1 - $x2, 2) + [Math]::Pow($z1 - $z2, 2)) }

if (-not (Test-Path $Exe)) { throw "pas de programme dans $Travail\app" }
if (Get-Process TarkovSentinel -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq $Exe }) { throw "une copie d'essai tourne deja : ferme-la d'abord" }

try {
  # ---------- Depart propre, avec deux anciens raids deja mesures (60 et 80 metres par minute) ----------
  New-Item -ItemType Directory -Force "$Travail\captures", $JournalDossier | Out-Null
  Remove-Item "$Travail\logs\*" -Recurse -Force -ErrorAction SilentlyContinue
  Get-ChildItem "$Travail\captures" -File | Remove-Item -Force -Confirm:$false
  Remove-Item "$D\journal.txt", "$Travail\app\erreur.txt", "$D\en-marche.txt", "$D\etat.json.bak", "$D\config.json.bak", "$D\etat.json.tmp", "$D\config.json.tmp" -Force -ErrorAction SilentlyContinue
  Get-ChildItem $D -Filter '*.illisible-*.json' -ErrorAction SilentlyContinue | Remove-Item -Force -Confirm:$false
  Remove-Item "$D\sauvegardes" -Recurse -Force -ErrorAction SilentlyContinue
  Copy-Item "$Ici\fixtures\config.json" "$D\" -Force
  $etat = $Js.DeserializeObject([IO.File]::ReadAllText("$Ici\fixtures\etat.json", [Text.Encoding]::UTF8))
  $anciens = @(
    @{ Debut = '2026-12-20T10:00:00'; Fin = '2026-12-20T10:20:00'; Carte = $Douanes; Mode = 'Pve'; Captures = 6; Metres = 600; SecondesTrace = 600; Faits = @(); SortieObjs = @(); Vivant = $true },
    @{ Debut = '2026-12-21T10:00:00'; Fin = '2026-12-21T10:20:00'; Carte = $Douanes; Mode = 'Pve'; Captures = 8; Metres = 800; SecondesTrace = 600; Faits = @(); SortieObjs = @(); Vivant = $true },
    @{ Debut = '2026-12-22T10:00:00'; Fin = '2026-12-22T10:02:00'; Carte = $Douanes; Mode = 'Pve'; Captures = 2; Metres = 900; SecondesTrace = 60; Faits = @(); SortieObjs = @(); Vivant = $false }
  )
  $etat['Raids'] = $anciens
  [IO.File]::WriteAllText("$D\etat.json", $Js.Serialize($etat), $Enc)
  New-Item -ItemType Directory -Force $JournalDossier | Out-Null
  Set-Content -Path $JournalJeu -Value ((Get-Date).AddHours(-1).ToString('yyyy-MM-dd HH:mm:ss.fff', [Globalization.CultureInfo]::InvariantCulture) + '|1.0.0.0|Info|application|Session mode: Pve') -Encoding utf8
  Start-Essai

  # ---------- 1. Le rythme, avant le raid ----------
  '1. Rythme appris'
  $v = $Js.DeserializeObject((Get-Texte 'api/verification'))
  $ligne = @($v['lignes'] | Where-Object { $_['t'] -like 'Ton rythme*' })[0]
  Write-Resultat 'deux raids mesures (le raid trop court ne compte pas) : pas encore appris' ($ligne['d'] -match 'Pas encore appris') $ligne['d']

  # ---------- 2. Les zones : quelles zones de Douanes a-t-on ? ----------
  $base = $Js.DeserializeObject((Get-Texte 'api/base'))
  $petite = $null; $grande = $null
  foreach ($q in $base['quetes'].Values) {
    foreach ($o in @($q['objectifs'])) {
      foreach ($pt in @($o['pts'])) {
        if (-not $pt -or $pt['c'] -ne $Douanes -or -not $pt['o'] -or $pt['o'].Count -lt 3) { continue }
        $rayon = ($pt['o'] | ForEach-Object { Get-Ecart $_[0] $_[1] $pt['x'] $pt['z'] } | Measure-Object -Maximum).Maximum
        $z = @{ quete = $q['id']; nom = $q['nom']; obj = $o['id']; texte = $o['t']; pt = $pt; rayon = $rayon }
        if ($rayon -lt 4 -and (Test-Dedans $pt['o'] $pt['x'] $pt['z']) -and (-not $petite)) { $petite = $z }
        if ($rayon -ge 40 -and $rayon -le 200 -and (-not $grande -or $rayon -gt $grande.rayon)) { $grande = $z }
      }
    }
  }
  if (-not $petite -or -not $grande) { throw 'pas de petite ou de grande zone trouvee sur Douanes dans les donnees' }
  "   petite zone : $($petite.nom) (coins a $([Math]::Round($petite.rayon, 1)) m du point) ; grande zone : $($grande.nom) (coins jusqu'a $([Math]::Round($grande.rayon)) m)"
  $null = Send-Api 'quete' @{ id = $petite.quete; statut = 'active' }
  $null = Send-Api 'quete' @{ id = $grande.quete; statut = 'active' }
  $null = Send-Api 'reglages' @{ guide = $false }      # pas de guide automatique : la cible reste celle qu'on choisit

  # Un raid sur Douanes, commence il y a 6 minutes (pour pouvoir mesurer un rythme sans attendre 6 minutes)
  Add-Ligne 'scene preset path:maps/customs_preset.bundle rcid:customs_preset.ScenesPreset.asset' -400
  Add-Ligne 'GameStarted:70.79(0) real:96.52(0) diff:25.72' -360
  $null = Wait-Etat { param($e) $e['raid']['debut'] -and -not $e['raid']['chargement'] }

  # ---------- 3. Petite zone (une piece) ----------
  '2. Petite zone : on n''est plus "arrive" a 10 metres, derriere le mur'
  $p = $petite.pt
  $null = Send-Api 'cible' @{ type = 'quete'; id = $petite.obj; nom = $petite.nom; obj = $petite.texte; x = $p['x']; z = $p['z']; y = $p['y'] }
  $xMax = ($p['o'] | ForEach-Object { [double]$_[0] } | Measure-Object -Maximum).Maximum
  Add-Capture ($xMax + 9) $p['y'] $p['z'] -340
  $c = (Get-Etat)['cible']
  Write-Resultat 'a 9 m du bord : distance jusqu''au bord, pas "dedans"' ($c['bord'] -ge 8 -and $c['bord'] -le 10 -and -not $c['dans']) "(bord $($c['bord']) m)"
  $ph = Get-Phrase
  Write-Resultat 'la voix donne encore la distance et la direction' ($ph -match "Objectif .*, 10 m.tres" -and $ph -notmatch 'arriv') ($ph -replace '^.*pas dit\) : ', '')
  Add-Capture ($xMax + 3) $p['y'] $p['z'] -330
  $c = (Get-Etat)['cible']; $ph = Get-Phrase
  Write-Resultat 'a 3 m du bord : arrive' ($c['bord'] -ge 2 -and $c['bord'] -le 4 -and $ph -match 'Tu es arriv. : ') ($ph -replace '^.*pas dit\) : ', '')
  Add-Capture $p['x'] $p['y'] $p['z'] -320
  $c = (Get-Etat)['cible']; $ph = Get-Phrase
  Write-Resultat 'dans la piece : "dedans" et arrive' ($c['dans'] -eq $true -and $null -eq $c['bord'] -and $ph -match 'Tu es arriv. : ') ($ph -replace '^.*pas dit\) : ', '')

  # ---------- 4. Grande zone ----------
  '3. Grande zone : on est arrive des qu''on est dedans, meme loin du point'
  $g = $grande.pt
  $null = Send-Api 'cible' @{ type = 'quete'; id = $grande.obj; nom = $grande.nom; obj = $grande.texte; x = $g['x']; z = $g['z']; y = $g['y'] }
  # un endroit dans la zone, a plus de 15 m du point
  $dedans = $null
  foreach ($s in $g['o']) {
    foreach ($part in 0.8, 0.6, 0.4) {
      $x = $g['x'] + ($s[0] - $g['x']) * $part; $z = $g['z'] + ($s[1] - $g['z']) * $part
      if (-not $dedans -and (Test-Dedans $g['o'] $x $z) -and (Get-Ecart $x $z $g['x'] $g['z']) -ge 15) { $dedans = @($x, $z) }
    }
  }
  # un endroit hors de la zone : 40 m plus loin que le coin le plus eloigne
  $loin = $g['o'] | Sort-Object { Get-Ecart $_[0] $_[1] $g['x'] $g['z'] } -Descending | Select-Object -First 1
  $dl = Get-Ecart $loin[0] $loin[1] $g['x'] $g['z']
  $dehors = @(($loin[0] + ($loin[0] - $g['x']) / $dl * 40), ($loin[1] + ($loin[1] - $g['z']) / $dl * 40))
  if (-not $dedans -or (Test-Dedans $g['o'] $dehors[0] $dehors[1])) { throw 'impossible de trouver un endroit dedans et un endroit dehors pour la grande zone' }
  Add-Capture $dehors[0] $g['y'] $dehors[1] -230
  $c = (Get-Etat)['cible']; $ph = Get-Phrase
  $auPoint = Get-Ecart $dehors[0] $dehors[1] $g['x'] $g['z']
  Write-Resultat 'dehors : la distance va jusqu''au bord de la zone, pas jusqu''au point' ($c['bord'] -ge 30 -and $c['bord'] -le 41 -and $c['bord'] -lt $auPoint - 30 -and -not $c['dans']) "(bord $($c['bord']) m, point a $([Math]::Round($auPoint)) m)"
  Write-Resultat 'la voix annonce la distance jusqu''au bord' ($ph -match "Objectif .*, (30|40) m.tres") ($ph -replace '^.*pas dit\) : ', '')
  Add-Capture $dedans[0] $g['y'] $dedans[1] -130
  $c = (Get-Etat)['cible']; $ph = Get-Phrase
  Write-Resultat "dedans, a $([Math]::Round((Get-Ecart $dedans[0] $dedans[1] $g['x'] $g['z']))) m du point : ""dedans""" ($c['dans'] -eq $true)
  Write-Resultat 'la voix dit "Tu es dans la zone"' ($ph -match 'Tu es dans la zone : ') ($ph -replace '^.*pas dit\) : ', '')

  # ---------- 5. Cible sans zone : rien ne change ----------
  '4. Cible sans zone (un point pose a la main) : la regle des 12 metres reste'
  $null = Send-Api 'cible' @{ type = 'point'; id = 'essai'; nom = 'Point essai'; x = ($dedans[0] + 10); z = $dedans[1] }
  Add-Capture $dedans[0] $g['y'] $dedans[1] -30
  $c = (Get-Etat)['cible']; $ph = Get-Phrase
  Write-Resultat 'a 10 m d''un point sans zone : arrive, comme avant' ($null -eq $c['bord'] -and -not $c['dans'] -and $ph -match 'Tu es arriv. : Point essai') ($ph -replace '^.*pas dit\) : ', '')

  # ---------- 6. Fin du raid : le rythme est mesure ----------
  '5. Fin du raid : rythme mesure et appris'
  $trace = (Get-Etat)['trace'].Count
  Add-Ligne 'Init: pstrGameVersion: Escape from Tarkov 1.0.0.0, uiAddress: 0, usPort: 0' 0 'Debug'
  $null = Wait-Etat { param($e) $e['raid']['fin'] }
  # le bilan du raid est range quelques secondes apres la fin : on attend sa ligne dans le journal, puis l'ecriture sur le disque
  foreach ($i in 1..80) { if ((Get-Journal) -match 'bilan : raid de') { break }; Start-Sleep -Milliseconds 500 }
  Start-Sleep -Seconds 3
  $j = Get-Journal
  $m = [regex]::Match($j, 'rythme : (\d+) m par minute pendant ce raid ; rythme appris : (\d+) m par minute sur (\d+) raid')
  Write-Resultat 'le journal note le rythme du raid' $m.Success ($m.Value)
  $sauve = $Js.DeserializeObject([IO.File]::ReadAllText("$D\etat.json", [Text.Encoding]::UTF8))
  $dernier = $sauve['Raids'][$sauve['Raids'].Count - 1]
  # la duree attendue : le temps entre la premiere et la derniere capture, d'apres les heures que cet essai leur a donnees
  $dureeAttendue = [int][Math]::Floor(($script:DerniereCapture - $script:PremiereCapture).TotalSeconds)
  Write-Resultat 'le raid est enregistre avec sa duree mesuree (le temps entre la premiere et la derniere capture)' ($dureeAttendue -ge 305 -and $dureeAttendue -le 400 -and [Math]::Abs($dernier['SecondesTrace'] - $dureeAttendue) -le 1 -and $dernier['Captures'] -eq $trace) "($($dernier['SecondesTrace']) s, attendu $dureeAttendue s, $($dernier['Captures']) captures, $($dernier['Metres']) m)"
  if ($m.Success) {
    $attendu = [Math]::Round($dernier['Metres'] / ($dernier['SecondesTrace'] / 60.0))
    Write-Resultat 'le rythme du raid est le bon calcul (metres / minutes)' ([Math]::Abs([int]$m.Groups[1].Value - $attendu) -le 1) "(attendu $attendu)"
    $tous = @(60.0, 80.0, [double]($dernier['Metres'] / ($dernier['SecondesTrace'] / 60.0))) | Sort-Object
    $mediane = [Math]::Min(120, [Math]::Max(45, $tous[1]))
    Write-Resultat 'le rythme appris est la valeur du milieu des 3 raids, entre 45 et 120' ([Math]::Abs([int]$m.Groups[2].Value - [Math]::Round($mediane)) -le 1 -and [int]$m.Groups[3].Value -eq 3) "(attendu $([Math]::Round($mediane)))"
  }
  $v = $Js.DeserializeObject((Get-Texte 'api/verification'))
  $ligne = @($v['lignes'] | Where-Object { $_['t'] -like 'Ton rythme*' })[0]
  Write-Resultat 'le controle "Tout est pret ?" affiche le rythme appris' ($ligne['d'] -match 'Environ \d+ m.tres par minute, appris sur tes 3 derniers raids') $ligne['d']
  Write-Resultat 'pas d''erreur imprevue' (-not (Test-Path "$Travail\app\erreur.txt") -and $j -notmatch 'ERREUR')
}
finally { Stop-Essai }

''
if ($script:Rates.Count -eq 0) { "TOUT EST BON : $($script:Bons) controles." ; exit 0 }
"$($script:Bons) bon(s), $($script:Rates.Count) RATE(S) :"
$script:Rates | ForEach-Object { "  - $_" }
exit 1
