# Essai de la lecture de la liste des sorties (touche O deux fois, puis capture), sur une copie a part :
#   - le programme reconnait les noms des sorties dans le texte lu sur une capture (cas simples et cas tordus) ;
#   - de fausses captures (une liste dessinee sur une vraie image de raid) sont lues de bout en bout ;
#   - le guide ne propose plus que les sorties de la liste ; la liste peut aussi etre cochee a la main ;
#   - elle survit a un redemarrage en plein raid et disparait a la fin du raid.
# Rien ici ne touche au vrai programme, a ses donnees, ni au jeu.
#
# Les images de cet essai sont dessinees ici : elles prouvent que la lecture marche sur du texte net.
# La vraie liste du jeu a ete lue pour la premiere fois le 28/12/2026 (Point zero, Echangeur, Douanes) : la plupart des
# sorties sont reconnues. Deux fautes vues ce jour-la sont rejouees plus bas (le zero du jeu lu "@") ; une ligne de la
# liste peut encore ne pas etre lue du tout.
#
# Usage : powershell -File sorties.ps1 -Travail <Travail>   (meme dossier d'essai que scenario.ps1)
# Le script finit par "TOUT EST BON" ou par la liste de ce qui a rate (code de sortie 1).
param(
  [Parameter(Mandatory)][string]$Travail,
  [int]$Port = 7437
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
$Reserve = '5704e5fad2720bc05b8b4567'
$JournalDossier = "$Travail\logs\log_2026.12.25_14-00-00_1.0.0.0"
$JournalJeu = "$JournalDossier\2026.12.25_14-00-00_1.0.0.0 application_000.log"
$script:Bons = 0
$script:Rates = @()
$script:Proc = $null
$script:NoCapture = Get-Random -Minimum 1000 -Maximum 900000
$script:Quand = -110          # heure de la prochaine capture, en secondes par rapport a maintenant (elle avance a chaque capture)
Add-Type -AssemblyName System.Web.Extensions
Add-Type -AssemblyName System.Drawing
$Js = New-Object System.Web.Script.Serialization.JavaScriptSerializer
$Js.MaxJsonLength = 500MB

function Write-Resultat([string]$nom, [bool]$ok, [string]$detail = '') {
  if ($ok) { $script:Bons++; "  bon   $nom  $detail" } else { $script:Rates += $nom; "  RATE  $nom  $detail" }
}
function Get-Texte($chemin) { $wc = New-Object System.Net.WebClient; $wc.Encoding = [Text.Encoding]::UTF8; try { $wc.DownloadString("$Url/$chemin") } finally { $wc.Dispose() } }
function Get-Etat { $Js.DeserializeObject((Get-Texte 'api/etat')) }
function Send-Api($chemin, $corps) {
  try { (Invoke-WebRequest "$Url/api/$chemin" -Method Post -ContentType 'application/json; charset=utf-8' -Body ([Text.Encoding]::UTF8.GetBytes(($corps | ConvertTo-Json -Compress -Depth 6))) -UseBasicParsing -TimeoutSec 8).StatusCode }
  catch { if ($_.Exception.Response) { [int]$_.Exception.Response.StatusCode } else { -1 } }
}
function Send-Brut($chemin, [string]$texte) {
  try { (Invoke-WebRequest "$Url/api/$chemin" -Method Post -ContentType 'application/json; charset=utf-8' -Body ([Text.Encoding]::UTF8.GetBytes($texte)) -UseBasicParsing -TimeoutSec 8).StatusCode }
  catch { if ($_.Exception.Response) { [int]$_.Exception.Response.StatusCode } else { -1 } }
}
function Wait-Etat([scriptblock]$test, [int]$max = 60) {
  foreach ($i in 1..$max) { try { $e = Get-Etat; if (& $test $e) { return $e } } catch { }; Start-Sleep -Milliseconds 500 }
  throw "le programme n'est pas arrive a l'etat attendu : $test"
}
function Get-Journal { if (Test-Path "$D\journal.txt") { [IO.File]::ReadAllText("$D\journal.txt", [Text.Encoding]::UTF8) } else { '' } }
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
function Start-Essai {
  $script:Proc = Start-Process $Exe -ArgumentList '--sans-navigateur', '--muet', '--port', $Port, '--captures', "`"$Travail\captures`"", '--journaux', "`"$Travail\logs`"" -WorkingDirectory "$Travail\app" -PassThru
  $null = Wait-Etat { param($e) $e['mode'] -and $e['diag']['journaux'] -like 'Journaux lus*' } 80
}
function Stop-Essai {
  if ($script:Proc -and -not $script:Proc.HasExited) { Stop-Process -Id $script:Proc.Id -Force; $null = $script:Proc.WaitForExit(5000) }
  $script:Proc = $null
}

# ---------- Le texte d'une capture, donne directement au programme (sans image) ----------
function New-Ligne([string]$t, [double]$x = 2000, [double]$y = 200, [double]$largeur = 420) { @{ t = $t; x1 = $x; x2 = $x + $largeur; y1 = $y; y2 = $y + 28 } }
# Une liste de textes, l'un sous l'autre, en haut a droite de l'image.
function New-Lignes([string[]]$textes) { $y = 160; foreach ($t in $textes) { $y += 44; New-Ligne $t 2000 $y } }
function Test-Texte($lignes, [string]$carte = $Douanes) {
  $corps = @{ carte = $carte; w = 2560; h = 1440; lignes = @($lignes) } | ConvertTo-Json -Compress -Depth 6
  $r = Invoke-WebRequest "$Url/api/essai/sorties" -Method Post -ContentType 'application/json; charset=utf-8' -Body ([Text.Encoding]::UTF8.GetBytes($corps)) -UseBasicParsing -TimeoutSec 15
  $Js.DeserializeObject([Text.Encoding]::UTF8.GetString($r.RawContentStream.ToArray()))
}
# Les sorties reconnues dans une reponse, sous la forme "nom" (triees), pour comparer d'un coup d'oeil.
function Get-Noms($rep) { @($rep['lignes'] | Where-Object { $_['ids'].Count -gt 0 } | ForEach-Object { $_['nom'] } | Sort-Object -Unique) }
function Get-Ids($rep) { @($rep['lignes'] | ForEach-Object { $_['ids'] } | ForEach-Object { $_ } | Sort-Object -Unique) }

# ---------- Une fausse capture : la liste dessinee sur une vraie image de raid, la ou le jeu l'affiche ----------
function New-Image([string[]]$Lignes, [string]$Style, [string]$Fichier) {
  $fond = [Drawing.Image]::FromFile("$Ici\fixtures\fond-raid.jpg")
  $bmp = New-Object Drawing.Bitmap $fond.Width, $fond.Height, ([Drawing.Imaging.PixelFormat]::Format24bppRgb)
  $g = [Drawing.Graphics]::FromImage($bmp)
  try {
    $g.DrawImage($fond, 0, 0, $fond.Width, $fond.Height)
    $g.TextRenderingHint = [Drawing.Text.TextRenderingHint]::AntiAlias
    if ($Lignes.Count -gt 0) {
      $nomPolice = if ($Style -eq 'nu') { 'Segoe UI' } else { 'Bahnschrift' }
      $police = New-Object Drawing.Font($nomPolice, [single]27, [Drawing.FontStyle]::Bold, [Drawing.GraphicsUnit]::Pixel)
      $grande = New-Object Drawing.Font($nomPolice, [single]40, [Drawing.FontStyle]::Bold, [Drawing.GraphicsUnit]::Pixel)
      $bande = New-Object Drawing.SolidBrush ([Drawing.Color]::FromArgb(175, 8, 10, 12))
      $vert = New-Object Drawing.SolidBrush ([Drawing.Color]::FromArgb(255, 164, 226, 120))
      $blanc = New-Object Drawing.SolidBrush ([Drawing.Color]::FromArgb(255, 240, 240, 236))
      $ombre = New-Object Drawing.SolidBrush ([Drawing.Color]::FromArgb(230, 0, 0, 0))
      $droite = $bmp.Width - 44
      # L'horloge du raid, au-dessus de la liste.
      $h = '00:38:12'; $th = $g.MeasureString($h, $grande)
      if ($Style -ne 'nu') { $g.FillRectangle($bande, [single]($droite - $th.Width - 14), [single]92, [single]($th.Width + 22), [single]54) }
      $g.DrawString($h, $grande, $ombre, [single]($droite - $th.Width + 2), [single]98)
      $g.DrawString($h, $grande, $blanc, [single]($droite - $th.Width), [single]96)
      $y = 170
      foreach ($l in $Lignes) {
        $t = $g.MeasureString($l, $police)
        if ($Style -eq 'nu') {
          # Sans bande : le texte blanc pose sur le decor, cale a droite.
          $g.DrawString($l, $police, $ombre, [single]($droite - $t.Width + 2), [single]($y + 2))
          $g.DrawString($l, $police, $blanc, [single]($droite - $t.Width), [single]$y)
        } else {
          $g.FillRectangle($bande, [single]($droite - 660), [single]($y - 5), [single]672, [single]42)
          $g.DrawString($l, $police, $vert, [single]($droite - 648), [single]$y)
        }
        $y += 48
      }
      $police.Dispose(); $grande.Dispose(); $bande.Dispose(); $vert.Dispose(); $blanc.Dispose(); $ombre.Dispose()
    }
    $bmp.Save($Fichier, [Drawing.Imaging.ImageFormat]::Png)
  }
  finally { $g.Dispose(); $bmp.Dispose(); $fond.Dispose() }
}
# Pose une capture comme celles du jeu (la position est dans le nom du fichier) et attend que le programme l'ait placee.
# -Lignes : la liste a dessiner (vide = l'image de raid seule). -Brut : le petit fichier d'essai qui n'est pas une vraie image.
function Add-Capture([double]$x, [double]$y, [double]$z, [string[]]$Lignes = @(), [string]$Style = 'bandes', [switch]$Brut) {
  $script:NoCapture++; $script:Quand += 7
  $quand = (Get-Date).AddSeconds($script:Quand)
  $nom = $quand.ToString('yyyy-MM-dd[HH-mm]') + '_' + $x.ToString('0.00', $Inv) + ', ' + $y.ToString('0.00', $Inv) + ', ' + $z.ToString('0.00', $Inv) + "_0.00000, 0.70711, 0.00000, 0.70711_5.00 ($script:NoCapture).png"
  $attente = "$Travail\captures\attente-$script:NoCapture.part"
  if ($Brut) { Copy-Item -LiteralPath "$Ici\fixtures\capture.png" -Destination $attente } else { New-Image $Lignes $Style $attente }
  $fi = Get-Item -LiteralPath $attente; $fi.CreationTime = $quand; $fi.LastWriteTime = $quand
  $nb = (Get-Etat)['diag']['nb']
  Rename-Item -LiteralPath $attente -NewName $nom
  $null = Wait-Etat { param($e) $e['diag']['nb'] -gt $nb }
}
# Attend que la liste des sorties change (lue sur la capture). Rend l'etat, ou $null si rien n'est venu.
function Wait-Liste($avant, [int]$max = 40) {
  foreach ($i in 1..$max) {
    $e = Get-Etat; $s = $e['sorties']
    if ($s -and $s['t'] -ne $avant) { return $e }
    Start-Sleep -Milliseconds 500
  }
  $null
}
function Get-TListe { $s = (Get-Etat)['sorties']; if ($s) { $s['t'] } else { $null } }

if (-not (Test-Path $Exe)) { throw "pas de programme dans $Travail\app" }
if (-not (Test-Path "$Ici\fixtures\fond-raid.jpg")) { throw "il manque fixtures\fond-raid.jpg (une vraie capture de raid, pour le fond des fausses captures)" }
if (Get-Process TarkovSentinel -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq $Exe }) { throw "une copie d'essai tourne deja : ferme-la d'abord" }

try {
  # ---------- Depart propre ----------
  New-Item -ItemType Directory -Force "$Travail\captures", $JournalDossier | Out-Null
  Remove-Item "$Travail\logs\*" -Recurse -Force -ErrorAction SilentlyContinue
  Get-ChildItem "$Travail\captures" -File | Remove-Item -Force -Confirm:$false
  Remove-Item "$D\journal.txt", "$Travail\app\erreur.txt", "$D\en-marche.txt", "$D\etat.json.bak", "$D\config.json.bak", "$D\etat.json.tmp", "$D\config.json.tmp" -Force -ErrorAction SilentlyContinue
  Get-ChildItem $D -Filter '*.illisible-*.json' -ErrorAction SilentlyContinue | Remove-Item -Force -Confirm:$false
  Remove-Item "$D\sauvegardes" -Recurse -Force -ErrorAction SilentlyContinue
  Copy-Item "$Ici\fixtures\config.json" "$D\" -Force
  Copy-Item "$Ici\fixtures\etat.json" "$D\" -Force
  New-Item -ItemType Directory -Force $JournalDossier | Out-Null
  Set-Content -Path $JournalJeu -Value ((Get-Date).AddHours(-1).ToString('yyyy-MM-dd HH:mm:ss.fff', [Globalization.CultureInfo]::InvariantCulture) + '|1.0.0.0|Info|application|Session mode: Pve') -Encoding utf8
  Start-Essai

  $base = $Js.DeserializeObject((Get-Texte 'api/base'))
  $sorties = @($base['cartes'][$Douanes]['sorties'])
  function Get-Sortie([string]$motif, [string]$camp = 'pmc') {
    $s = @($sorties | Where-Object { $_['nom'] -like $motif -and $_['f'] -ne $(if ($camp -eq 'pmc') { 'scav' } else { 'pmc' }) })
    if ($s.Count -ne 1) { throw "sortie '$motif' ($camp) : $($s.Count) trouvee(s) sur Douanes" }
    $s[0]
  }
  $carrefour = Get-Sortie 'Carrefour'; $parc = Get-Sortie 'Parc*remorques'; $zb11 = Get-Sortie 'ZB-1011'; $zb13 = Get-Sortie 'ZB-1013'
  $bunker = Get-Sortie '*ZB-1012*'; $bateau = Get-Sortie 'Bateau*'; $station = Get-Sortie '*station-service'; $barrage = Get-Sortie 'Barrage RUAF'
  $stationScav = Get-Sortie '*station-service' 'scav'; $barrageScav = Get-Sortie 'Barrage RUAF' 'scav'

  # ---------- 1. Reconnaitre les noms dans le texte ----------
  '1. Les noms des sorties dans le texte lu sur une capture'
  $r = Test-Texte (New-Lignes 'EXFIL01 Carrefour', 'EXFIL02 Parc a remorques', 'EXFIL03 ZB-1011')
  Write-Resultat 'trois lignes avec etiquette EXFIL : les trois sorties' ($r['vue'] -and $r['etiquettes'] -eq 3 -and ((Get-Ids $r) -join ',') -eq ((@($carrefour['id'], $parc['id'], $zb11['id']) | Sort-Object) -join ',')) ((Get-Noms $r) -join ' / ')
  $r = Test-Texte (New-Lignes 'EXFILO1 Carrefour', 'EXF1L 02 ZB-1O13')
  Write-Resultat 'etiquette et chiffres mal lus (O pour 0, 1 pour I) : reconnus quand meme' ($r['vue'] -and ((Get-Ids $r) -join ',') -eq ((@($carrefour['id'], $zb13['id']) | Sort-Object) -join ',')) ((Get-Noms $r) -join ' / ')
  $r = Test-Texte (New-Lignes 'ZB-1012')
  Write-Resultat 'ZB-1012 seul : le bunker, et ni ZB-1011 ni ZB-1013' ($r['vue'] -and ((Get-Ids $r) -join ',') -eq $bunker['id']) ((Get-Noms $r) -join ' / ')
  $r = Test-Texte (New-Lignes 'EXFIL01 ZB-1014', 'ZB-1021')
  Write-Resultat 'un numero qui n''existe pas (ZB-1014) : aucune sortie inventee' ((Get-Ids $r).Count -eq 0)
  $r = Test-Texte (New-Lignes 'EXFIL01 Carrefour ???', 'EXFIL02 ZB-1011 00:31:42', 'EXFIL03 Parc a remorques ??:??')
  $doutes = @{}; foreach ($l in $r['lignes']) { if ($l['ids'].Count) { $doutes[$l['ids'][0]] = $l['doute'] } }
  Write-Resultat 'les "???" marquent la sortie "pas sure" ; un minuteur, non' ($doutes[$carrefour['id']] -eq $true -and $doutes[$zb11['id']] -eq $false -and $doutes[$parc['id']] -eq $true)
  # Ce que le lecteur de Windows rend vraiment sur une image nette : 01 devient OI, 1011 devient IOII, ??? devient 9??
  $r = Test-Texte (New-Lignes 'EXFILOI Carrefour', 'EXFIL02 Parc a remorques', 'EXFIL03 ZB-IOII', 'EXFIL04 Bateau des contrebandiers 9??')
  $doutes = @{}; foreach ($l in $r['lignes']) { if ($l['ids'].Count) { $doutes[$l['ids'][0]] = $l['doute'] } }
  Write-Resultat 'les vraies fautes du lecteur de Windows (OI, IOII, 9??) : 4 sorties, 4 etiquettes, la derniere "pas sure"' ($r['etiquettes'] -eq 4 -and (Get-Ids $r).Count -eq 4 -and $doutes[$bateau['id']] -eq $true -and $doutes[$zb11['id']] -eq $false -and @($r['lignes'] | Where-Object { $_['texte'] -match 'pas lue' }).Count -eq 0)
  # Vu pour de vrai le 28/12/2026 sur Douanes : le zero du jeu est barre, le lecteur de Windows le rend "@".
  $r = Test-Texte (New-Lignes 'EXFIL01 Carrefour', 'EXFIL02 ZB-1@13', 'EXFIL03 ZB-I@II')
  Write-Resultat 'le zero barre lu "@" (ZB-1@13, ZB-I@II) : ZB-1013 et ZB-1011 sont reconnus' (((Get-Ids $r) -join ',') -eq ((@($carrefour['id'], $zb13['id'], $zb11['id']) | Sort-Object) -join ',')) ((Get-Noms $r) -join ' / ')
  $r = Test-Texte (New-Lignes 'EXFIL01 Carrefour', 'EXFIL02 ZB-1@14')
  Write-Resultat 'un "@" ne fait pas inventer une sortie (ZB-1@14 n''existe pas)' (((Get-Ids $r) -join ',') -eq $carrefour['id']) ((Get-Noms $r) -join ' / ')
  $r = Test-Texte (New-Lignes 'EXFIL01 Bateau des contrebandiars', 'EXFIL02 Carrefour')
  Write-Resultat 'une lettre mal lue dans un nom long : reconnu' ((Get-Ids $r) -contains $bateau['id'])
  $r = Test-Texte @((New-Ligne 'Carrefour' 120 1300))
  Write-Resultat 'un seul nom, en bas a gauche de l''image : ce n''est pas la liste' (-not $r['vue'])
  $r = Test-Texte @((New-Ligne 'Carrefour' 2000 200))
  Write-Resultat 'un seul nom, sans faute, en haut a droite : c''est la liste' ($r['vue'] -eq $true)
  $r = Test-Texte (New-Lignes 'BLESSE', 'MP5', 'SR-2M', 'AS VAL', 'M4A1', '1.3.5.1.49322 | LOCAL | PvE', 'Balonnett...', '00:38:12')
  Write-Resultat 'le texte habituel de l''ecran de jeu (armes, etat, version) : pas de liste' (-not $r['vue'] -and $r['lignes'].Count -eq 0) "(horloge lue : $($r['horloge']))"
  $r = Test-Texte @((New-Ligne 'EXFIL01' 2000 200 110), (New-Ligne 'Carrefour' 2140 201 200), (New-Ligne 'EXFIL02' 2000 248 110), (New-Ligne 'ZB-1011' 2140 249 150))
  Write-Resultat 'etiquette et nom lus en deux morceaux sur la meme ligne : recolles' ($r['vue'] -and ((Get-Ids $r) -join ',') -eq ((@($carrefour['id'], $zb11['id']) | Sort-Object) -join ','))
  $r = Test-Texte (New-Lignes 'EXFIL01 Carrefour', 'EXFIL03 ZB-1011')
  Write-Resultat 'le numero 02 manque : une ligne "pas lue" est signalee' (@($r['lignes'] | Where-Object { $_['texte'] -match 'pas lue' }).Count -eq 1)
  $r = Test-Texte (New-Lignes 'EXFIL01 Carrefour', 'EXFIL02 Zzyzx Gate')
  Write-Resultat 'une ligne de la liste au nom inconnu : gardee comme "pas reconnue"' (@($r['lignes'] | Where-Object { $_['etiquette'] -and $_['ids'].Count -eq 0 -and $_['texte'] -match 'Zzyzx' }).Count -eq 1)
  $r = Test-Texte (New-Lignes 'Barrage RUAF', 'Carrefour')
  Write-Resultat 'meme nom pour le PMC et pour le scav (Barrage RUAF) : les deux' ((Get-Ids $r) -contains $barrage['id'] -and (Get-Ids $r) -contains $barrageScav['id'])
  $r = Test-Texte (New-Lignes 'EXFIL01 D-2', 'EXFIL02 Falaise') $Reserve
  Write-Resultat 'un nom tres court (D-2, Base militaire) : reconnu quand il est seul sur sa ligne' ((Get-Noms $r) -contains 'D-2' -and (Get-Noms $r).Count -eq 2)
  $r = Test-Texte (New-Lignes 'SORTIE 01 D-2', 'SORTIE 02 Falaise') $Reserve
  Write-Resultat 'une etiquette ecrite autrement (SORTIE 01) : le nom est trouve quand meme' ((Get-Noms $r) -contains 'D-2' -and $r['vue'])
  $r = Test-Texte (New-Lignes 'AD-22 truc', 'RD-2000') $Reserve
  Write-Resultat 'D-2 cache dans un autre mot : pas pris pour la sortie' ((Get-Ids $r).Count -eq 0)

  '2. Crash test du lecteur : du texte n''importe comment'
  $hasard = New-Object Random 42
  $bazar = foreach ($i in 1..300) {
    $n = $hasard.Next(0, 90); $t = -join (1..$n | ForEach-Object { [char]$hasard.Next(32, 1200) })
    New-Ligne $t ($hasard.Next(-50, 3000)) ($hasard.Next(-50, 1600))
  }
  $ok = $true; try { $r = Test-Texte $bazar } catch { $ok = $false }
  Write-Resultat '300 lignes de caracteres au hasard : une reponse, pas de plantage' $ok
  $longue = 'EXFIL01 ' + ('Carrefour ' * 400); $signes = '?' * 3000
  $tordues = @((New-Ligne $longue), (New-Ligne ''), (New-Ligne '???'), (New-Ligne 'EXFIL'), (New-Ligne 'EXFIL99'), (New-Ligne '((((((((((' ), (New-Ligne $signes))
  $ok = $true; try { $r = Test-Texte $tordues } catch { $ok = $false }
  Write-Resultat 'lignes vides, enormes, ou faites de signes : une reponse, pas de plantage' $ok
  Write-Resultat 'une carte inconnue : refus propre (404)' ((Send-Api 'essai/sorties' @{ carte = 'nimporte'; lignes = @() }) -eq 404)
  Write-Resultat 'une demande mal ecrite : refus propre, pas de plantage' ((Send-Brut 'essai/sorties' '{{{ pas du json') -in 404, 400)

  # ---------- 3. Un raid sur Douanes ----------
  Write-Resultat 'hors raid : on ne peut pas cocher une sortie (409)' ((Send-Api 'sorties' @{ id = $carrefour['id']; dans = $true }) -eq 409)
  $null = Send-Api 'reglages' @{ guide = $true; camp = 'pmc' }
  Add-Ligne 'scene preset path:maps/customs_preset.bundle rcid:customs_preset.ScenesPreset.asset' -160
  Add-Ligne 'GameStarted:70.79(0) real:96.52(0) diff:25.72' -125
  $null = Wait-Etat { param($e) $e['raid']['debut'] -and -not $e['raid']['chargement'] }

  '3. Une capture sans liste : rien ne change, et la voix rappelle le geste une seule fois'
  # Le joueur est a la station-service : sans liste, le guide peut proposer n'importe quelle sortie de la carte.
  Add-Capture $station['x'] $station['y'] ($station['z'] + 25)
  Start-Sleep -Seconds 4
  $e = Get-Etat
  Write-Resultat 'image de raid sans liste : aucune liste retenue' ($null -eq $e['sorties'])
  $ph = Get-Phrase
  Write-Resultat 'la voix rappelle : O deux fois, puis la touche de capture' ($ph -match 'liste de sorties : appuie deux fois sur O') ($ph -replace '^.*pas dit\) : ', '')
  Add-Capture $station['x'] $station['y'] ($station['z'] + 24)
  $ph2 = Get-Phrase
  Write-Resultat 'le rappel n''est dit qu''une fois par raid' ($ph2 -notmatch 'appuie deux fois sur O') ($ph2 -replace '^.*pas dit\) : ', '')
  $finAvant = if ($e['trajet']) { $e['trajet']['etapes'][$e['trajet']['etapes'].Count - 1] } else { $e['cible'] }
  "   sans liste, le guide finit a : $($finAvant['nom'])"

  '4. Fausse capture, liste avec etiquettes EXFIL (texte vert sur bandes sombres)'
  $attendus = @($carrefour['id'], $parc['id'], $zb11['id'], $bateau['id']) | Sort-Object
  $chrono = [Diagnostics.Stopwatch]::StartNew()
  Add-Capture $station['x'] $station['y'] ($station['z'] + 22) @("EXFIL01 $($carrefour['nom'])", "EXFIL02 $($parc['nom'])", "EXFIL03 $($zb11['nom'])", "EXFIL04 $($bateau['nom'])  ???")
  $e = Wait-Liste $null
  $chrono.Stop()
  if (-not $e) { Write-Resultat 'la liste est lue sur la capture' $false '(rien en 20 secondes)' }
  else {
    $s = $e['sorties']
    Write-Resultat 'la liste est lue sur la capture : les 4 sorties, et seulement elles' (((@($s['ids']) | Sort-Object) -join ',') -eq ($attendus -join ',')) "($(@($s['ids']).Count) sorties, en $([Math]::Round($chrono.Elapsed.TotalSeconds, 1)) s)"
    Write-Resultat 'la sortie marquee "???" est notee "pas sure"' ((@($s['doute']) -join ',') -eq $bateau['id'])
    Write-Resultat 'elle n''est pas dite "cochee a la main"' ($s['main'] -eq $false -and @($s['inconnues']).Count -eq 0)
    $fin = if ($e['trajet']) { $e['trajet']['etapes'][$e['trajet']['etapes'].Count - 1] } else { $e['cible'] }
    Write-Resultat 'le guide finit maintenant a une sortie de la liste (pas la "???")' ($fin['type'] -eq 'sortie' -and $attendus -contains $fin['id'] -and $fin['id'] -ne $bateau['id']) "($($fin['nom']))"
    Start-Sleep -Milliseconds 600
    $j = Get-Journal
    Write-Resultat 'le journal note la lecture' ($j -match 'liste des sorties lue sur la capture de .* : .*Carrefour.*marqu.es \?\?\? : Bateau.*4 ligne\(s\) EXFIL')
    $ph = Get-Phrase
    Write-Resultat 'la voix dit combien de sorties, lesquelles, puis ou aller' ($ph -match 'J.ai lu 4 sorties : .*Carrefour.*Pas s.re d..tre ouverte : Bateau') ($ph -replace '^.*pas dit\) : ', '')
    Write-Resultat 'l''ecran recoit le message "J''ai lu 4 sorties dans ta liste"' ($e['lecture'] -and $e['lecture']['texte'] -match 'J.ai lu 4 sorties dans ta liste : ')
  }

  '5. Une sortie choisie a la main qui n''est pas dans la liste'
  $null = Send-Api 'cible' @{ type = 'sortie'; id = $zb13['id']; nom = $zb13['nom']; x = $zb13['x']; y = $zb13['y']; z = $zb13['z'] }
  Add-Capture $station['x'] $station['y'] ($station['z'] + 20)
  Start-Sleep -Seconds 3
  $ph = Get-Phrase
  Write-Resultat 'la voix previent : pas dans ta liste de sorties' ($ph -match 'Attention : ZB-1013 n.est pas dans ta liste de sorties') ($ph -replace '^.*pas dit\) : ', '')
  Write-Resultat 'une capture sans liste ne fait pas oublier la liste deja lue' ((@((Get-Etat)['sorties']['ids']) | Sort-Object) -join ',' -eq ($attendus -join ','))
  $null = Send-Api 'cible' @{}

  '6. Une capture abimee (pas une vraie image)'
  Add-Capture $station['x'] $station['y'] ($station['z'] + 18) -Brut
  Add-Capture $station['x'] $station['y'] ($station['z'] + 16) -Brut
  Start-Sleep -Seconds 4
  $j = Get-Journal
  Write-Resultat 'pas de plantage, et la panne n''est notee qu''une fois' (([regex]::Matches($j, 'liste des sorties : capture de .* pas lue')).Count -eq 1 -and -not (Test-Path "$Travail\app\erreur.txt"))
  Write-Resultat 'la liste deja lue est toujours la' ((@((Get-Etat)['sorties']['ids']) | Sort-Object) -join ',' -eq ($attendus -join ','))

  '7. Cas difficile, pour information : texte blanc pose directement sur un ciel clair, sans bande sombre'
  # Ce cas n'est pas note bon ou rate : il montre la limite du lecteur de texte de Windows. Ce qui compte :
  # il ne doit jamais inventer une sortie, et il ne doit pas planter.
  $t0 = Get-TListe
  Add-Capture $station['x'] $station['y'] ($station['z'] + 15) @('ZB-1012', $station['nom'], "$($barrage['nom'])  00:31:42") 'nu'
  $e = Wait-Liste $t0 12
  $possibles = @($bunker['id'], $station['id'], $stationScav['id'], $barrage['id'], $barrageScav['id'])
  if ($e) {
    $lus = @($e['sorties']['ids'])
    "   lu : $(@($lus | Where-Object { $_ -in $bunker['id'], $station['id'], $barrage['id'] }).Count) sortie(s) sur 3"
    Write-Resultat 'texte difficile : aucune sortie inventee' (@($lus | Where-Object { $possibles -notcontains $_ }).Count -eq 0)
  } else {
    '   lu : rien (la liste d''avant est gardee)'
    Write-Resultat 'texte difficile : rien d''invente, la liste d''avant est gardee' ((@((Get-Etat)['sorties']['ids']) | Sort-Object) -join ',' -eq ($attendus -join ','))
  }

  '8. Nouvelle capture, autre liste : sans etiquette EXFIL, avec un minuteur'
  $t0 = Get-TListe
  Add-Capture $station['x'] $station['y'] ($station['z'] + 14) @('ZB-1012', $station['nom'], "$($barrage['nom'])  00:31:42")
  $e = Wait-Liste $t0
  if (-not $e) { Write-Resultat 'la nouvelle liste remplace l''ancienne' $false '(rien en 20 secondes)' }
  else {
    $ids = @($e['sorties']['ids'])
    Write-Resultat 'la nouvelle liste remplace l''ancienne' ($ids -contains $bunker['id'] -and $ids -contains $station['id'] -and $ids -contains $barrage['id'] -and $ids -notcontains $carrefour['id'])
    Write-Resultat 'ZB-1012 n''est pas confondu avec ZB-1011 ni ZB-1013' ($ids -notcontains $zb11['id'] -and $ids -notcontains $zb13['id'])
    Write-Resultat 'les sorties de meme nom cote scav sont gardees aussi' ($ids -contains $stationScav['id'] -and $ids -contains $barrageScav['id'])
    Write-Resultat 'le minuteur n''est pas pris pour des "???"' (@($e['sorties']['doute']).Count -eq 0)
    $fin = if ($e['trajet']) { $e['trajet']['etapes'][$e['trajet']['etapes'].Count - 1] } else { $e['cible'] }
    Write-Resultat 'le guide suit la nouvelle liste' ($fin['type'] -eq 'sortie' -and $ids -contains $fin['id']) "($($fin['nom']))"
  }

  '9. La liste cochee a la main'
  Write-Resultat 'oublier la liste' ((Send-Api 'sorties' @{ oublier = $true }) -eq 200 -and $null -eq (Get-Etat)['sorties'])
  Write-Resultat 'cocher une sortie' ((Send-Api 'sorties' @{ id = $carrefour['id']; dans = $true }) -eq 200)
  $s = (Get-Etat)['sorties']
  Write-Resultat 'la liste a une sortie, dite "a la main"' ($s -and $s['main'] -eq $true -and (@($s['ids']) -join ',') -eq $carrefour['id'])
  $null = Send-Api 'sorties' @{ id = $zb11['id']; dans = $true }
  $null = Send-Api 'sorties' @{ id = $zb11['id']; dans = $true }     # deux fois : pas de doublon
  Write-Resultat 'cocher deux fois la meme : une seule fois dans la liste' (@((Get-Etat)['sorties']['ids']).Count -eq 2)
  $e = Get-Etat; $fin = if ($e['trajet']) { $e['trajet']['etapes'][$e['trajet']['etapes'].Count - 1] } else { $e['cible'] }
  Write-Resultat 'le guide suit la liste cochee a la main' ($fin['type'] -eq 'sortie' -and @($carrefour['id'], $zb11['id']) -contains $fin['id']) "($($fin['nom']))"
  Write-Resultat 'une sortie qui n''existe pas : refus (404)' ((Send-Api 'sorties' @{ id = 'nimporte'; dans = $true }) -eq 404)
  Write-Resultat 'une demande incomplete : refus (400)' ((Send-Api 'sorties' @{ id = $carrefour['id'] }) -eq 400)
  Write-Resultat 'une demande mal ecrite : refus (400), pas de plantage' ((Send-Brut 'sorties' '[[[ pas du json') -eq 400)
  Write-Resultat 'la liste n''a pas bouge apres ces refus' (@((Get-Etat)['sorties']['ids']).Count -eq 2)

  '10. Le programme redemarre en plein raid'
  Start-Sleep -Seconds 4          # le temps que la liste soit ecrite sur le disque
  Stop-Essai
  Start-Essai
  $e = Wait-Etat { param($e) $e['raid']['debut'] -and -not $e['raid']['fin'] }
  $s = $e['sorties']
  Write-Resultat 'la liste est retrouvee apres le redemarrage' ($s -and $s['main'] -eq $true -and ((@($s['ids']) | Sort-Object) -join ',') -eq ((@($carrefour['id'], $zb11['id']) | Sort-Object) -join ','))
  $null = Send-Api 'sorties' @{ id = $carrefour['id']; dans = $false }
  $null = Send-Api 'sorties' @{ id = $zb11['id']; dans = $false }
  Write-Resultat 'decocher la derniere sortie : plus de liste' ($null -eq (Get-Etat)['sorties'])

  '11. Fin du raid, puis nouveau raid'
  $null = Send-Api 'sorties' @{ id = $carrefour['id']; dans = $true }
  Add-Ligne 'Init: pstrGameVersion: Escape from Tarkov 1.0.0.0, uiAddress: 0, usPort: 0' 0 'Debug'
  $e = Wait-Etat { param($e) $e['raid']['fin'] }
  Write-Resultat 'raid fini : la liste n''est plus envoyee a l''ecran' ($null -eq $e['sorties'])
  Write-Resultat 'raid fini : on ne peut plus cocher (409)' ((Send-Api 'sorties' @{ id = $carrefour['id']; dans = $true }) -eq 409)
  Start-Sleep -Seconds 2
  Add-Ligne 'scene preset path:maps/customs_preset.bundle rcid:customs_preset.ScenesPreset.asset' 1
  Add-Ligne 'GameStarted:70.79(0) real:96.52(0) diff:25.72' 2
  $e = Wait-Etat { param($e) $e['raid']['debut'] -and -not $e['raid']['fin'] -and -not $e['raid']['chargement'] }
  Start-Sleep -Seconds 1
  Write-Resultat 'nouveau raid : la liste repart de zero' ($null -eq (Get-Etat)['sorties'])
  $j = Get-Journal
  Write-Resultat 'pas d''erreur imprevue' (-not (Test-Path "$Travail\app\erreur.txt") -and $j -notmatch 'ERREUR')
}
finally { Stop-Essai }

''
if ($script:Rates.Count -eq 0) { "TOUT EST BON : $($script:Bons) controles." ; exit 0 }
"$($script:Bons) bon(s), $($script:Rates.Count) RATE(S) :"
$script:Rates | ForEach-Object { "  - $_" }
exit 1
