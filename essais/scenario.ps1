# Essai automatique de BarakTracker : rejoue de faux raids sur une copie a part et garde les reponses du programme.
# Sert a verifier qu'un changement du code ne change pas le comportement : on lance l'essai avant, puis apres, et on compare.
# Rien ici ne touche au vrai programme, a ses donnees, ni au jeu.
#
# Usage :
#   1. Compiler dans <Travail>\app :  dotnet build source\BarakTracker.csproj -c Release -o <Travail>\app
#   2. Avoir dans <Travail>\donnees les dossiers brut\ et cartes\ et les fichiers *_fr.json (copie de baraktracker\donnees)
#   3. powershell -File scenario.ps1 -Travail <Travail> -Sortie <dossier ou ecrire les reponses>
#   4. Comparer deux dossiers de reponses avec comparer.ps1
param(
  [Parameter(Mandatory)][string]$Travail,
  [Parameter(Mandatory)][string]$Sortie,
  [int]$Port = 7432,
  [switch]$GarderEnRaid   # s'arrete en plein raid et laisse le programme d'essai tourner, pour regarder la page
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
$Enc = New-Object System.Text.UTF8Encoding($false)
$JournalDossier = "$Travail\logs\log_2026.12.25_14-00-00_1.0.0.0"
$JournalJeu = "$JournalDossier\2026.12.25_14-00-00_1.0.0.0 application_000.log"
$Oli = '5ad5cfbd86f7742c825d6104'            # cle du bureau logistique OLI (quete A Big Loss)
$ObjUltra = '5ae4543686f7742dc043c903'       # un objectif a compteur, pour l'essai du bouton +1

function Get-Brut($chemin) { (Invoke-WebRequest "$Url/$chemin" -UseBasicParsing -TimeoutSec 10).Content }
function Get-Etat { Get-Brut 'api/etat' | ConvertFrom-Json }
function Send-Api($chemin, $corps) {
  try { (Invoke-WebRequest "$Url/api/$chemin" -Method Post -ContentType 'application/json' -Body ($corps | ConvertTo-Json -Compress) -UseBasicParsing -TimeoutSec 10).StatusCode }
  catch { if ($_.Exception.Response) { [int]$_.Exception.Response.StatusCode } else { throw } }
}
function Wait-Etat([scriptblock]$test, [int]$max = 40) {
  foreach ($i in 1..$max) { try { $e = Get-Etat; if (& $test $e) { return $e } } catch { }; Start-Sleep -Milliseconds 500 }
  throw "le programme n'est pas arrive a l'etat attendu : $test"
}
function Get-Heure($secondes) { (Get-Date).AddSeconds($secondes).ToString('yyyy-MM-dd HH:mm:ss.fff', [Globalization.CultureInfo]::InvariantCulture) }
# Ecrit une ligne a la suite d'un fichier, comme le vrai jeu : sans exiger d'etre seul dessus (le programme le lit en meme temps).
# Add-Content, lui, refuse d'ecrire pendant qu'un autre programme lit le fichier : l'essai s'arretait alors au hasard.
function Add-Suite([string]$fichier, [string]$ligne) {
  if (-not (Test-Path -LiteralPath $fichier)) { Add-Content -Path $fichier -Value $ligne -Encoding utf8; return }
  $fs = [IO.File]::Open($fichier, [IO.FileMode]::Append, [IO.FileAccess]::Write, [IO.FileShare]::ReadWrite)
  try { $o = [Text.Encoding]::UTF8.GetBytes($ligne + "`r`n"); $fs.Write($o, 0, $o.Length) } finally { $fs.Dispose() }
}
function Add-Ligne($texte, $niveau = 'Info') { Add-Suite $JournalJeu ((Get-Heure 0) + "|1.0.0.0|$niveau|application|$texte") }
function Add-Capture([double]$x, [double]$y, [double]$z) {
  $c = [System.Globalization.CultureInfo]::InvariantCulture
  $script:NoCapture++
  $nom = (Get-Date).ToString('yyyy-MM-dd[HH-mm]') + '_' + $x.ToString('0.00', $c) + ', ' + $y.ToString('0.00', $c) + ', ' + $z.ToString('0.00', $c) + "_0.00000, 0.70711, 0.00000, 0.70711_5.00 ($script:NoCapture).png"
  Copy-Item -LiteralPath "$Ici\fixtures\capture.png" -Destination "$Travail\captures\$nom"
  $fi = Get-Item -LiteralPath "$Travail\captures\$nom"; $fi.CreationTime = Get-Date; $fi.LastWriteTime = Get-Date
  $nb = (Get-Etat).diag.nb
  $null = Wait-Etat { param($e) $e.diag.nb -gt $nb }
}
# Ce qui change a chaque lancement (heures, compteurs de version) est remplace par un mot fixe, pour pouvoir comparer.
function Get-Stable([string]$json) {
  $t = $json -replace '"(maintenant|v)":\d+', '"$1":0' -replace '"build":"\d+"', '"build":"0"'
  $t = $t -replace '\b1[6-9]\d{11}\b', '0' -replace '\b\d{2}:\d{2}(:\d{2})?\b', 'HH:MM' -replace '\b\d{2}/\d{2}( HH:MM)?', 'JJ/MM'
  $t = $t -replace '\(\d+\)\.png', '(n).png' -replace '\d{4}-\d{2}-\d{2}\[\d{2}-\d{2}\]', 'DATE'
  $t
}
function Save-Texte($nom, [string]$texte) { [IO.File]::WriteAllText("$Sortie\$nom", $texte, $Enc) }
# Une valeur par ligne : la comparaison montre exactement ce qui a change.
function Save-Json($nom, [string]$json) { Save-Texte $nom ((Get-Stable $json) -replace ',"', ",`n`"" -replace '\{"', "{`n`"") }
function Save-Etat($nom) { Start-Sleep -Milliseconds 700; Save-Json "$nom.json" (Get-Brut 'api/etat') }
function Stop-Essai {
  if (Test-Path "$Travail\pid.txt") {
    $id = [int](Get-Content "$Travail\pid.txt"); $p = Get-Process -Id $id -ErrorAction SilentlyContinue
    if ($p -and $p.Path -eq "$Travail\app\TarkovSentinel.exe") { Stop-Process -Id $id -Force; $null = $p.WaitForExit(5000) }
    Remove-Item "$Travail\pid.txt" -Force
  }
}
function Start-Essai {
  $p = Start-Process "$Travail\app\TarkovSentinel.exe" -ArgumentList '--sans-navigateur', '--muet', '--port', $Port, '--captures', "`"$Travail\captures`"", '--journaux', "`"$Travail\logs`"" -WorkingDirectory "$Travail\app" -PassThru
  $p.Id | Set-Content "$Travail\pid.txt"
  $null = Wait-Etat { param($e) $e.mode -and $e.diag.journaux -like 'Journaux lus*' } 60
}

# ---------- Depart propre ----------
# Rien n'est efface avant d'etre sur des deux dossiers : -Travail doit etre une copie d'essai (elle a le programme),
# et -Sortie ne doit contenir que des reponses d'un essai precedent (sinon on n'y touche pas : ce n'est pas le bon dossier).
if (-not (Test-Path -LiteralPath "$Travail\app\TarkovSentinel.exe")) { throw "pas de programme dans $Travail\app" }
$Sortie = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Sortie).TrimEnd('\')
$connus = '^(\d\d-[a-z0-9-]+\.json|base\.json|base\.sha256\.txt|captures\.json|telephone\.json|reponses\.txt|journal\.txt|erreur\.txt|fichiers-captures\.txt)$'
if (Test-Path -LiteralPath $Sortie) {
  $autres = @(Get-ChildItem -LiteralPath $Sortie -Force | Where-Object { $_.PSIsContainer -or $_.Name -notmatch $connus })
  if ($autres.Count -gt 0) { throw "-Sortie contient autre chose que des reponses d'essai ($($autres[0].Name)...) : je n'y touche pas ($Sortie)" }
}
Stop-Essai
New-Item -ItemType Directory -Force $Sortie, "$Travail\captures" | Out-Null
Get-ChildItem -LiteralPath $Sortie -File | Remove-Item -Force -Confirm:$false
Remove-Item "$Travail\logs\*" -Recurse -Force -ErrorAction SilentlyContinue
Get-ChildItem "$Travail\captures" -File | Remove-Item -Force -Confirm:$false
Remove-Item "$Travail\donnees\journal.txt", "$Travail\app\erreur.txt", "$Travail\donnees\en-marche.txt", "$Travail\donnees\etat.json.bak", "$Travail\donnees\config.json.bak", "$Travail\donnees\etat.json.tmp", "$Travail\donnees\config.json.tmp" -Force -ErrorAction SilentlyContinue
Get-ChildItem "$Travail\donnees" -Filter "*.illisible-*.json" -ErrorAction SilentlyContinue | Remove-Item -Force -Confirm:$false
Remove-Item "$Travail\donnees\sauvegardes" -Recurse -Force -ErrorAction SilentlyContinue
Copy-Item "$Ici\fixtures\etat.json", "$Ici\fixtures\config.json" "$Travail\donnees\" -Force
New-Item -ItemType Directory -Force $JournalDossier | Out-Null
Set-Content -Path $JournalJeu -Value ((Get-Heure -3600) + '|1.0.0.0|Info|application|Session mode: Pve') -Encoding utf8
$script:NoCapture = 0
# Quoi qu'il arrive ensuite (une attente trop longue, une erreur), le programme d'essai est arrete a la fin.
$script:Laisser = $false
try {
Start-Essai

# ---------- Hors raid ----------
Save-Texte 'base.sha256.txt' ((Get-FileHash -InputStream ([IO.MemoryStream]::new($Enc.GetBytes((Get-Brut 'api/base')))) -Algorithm SHA256).Hash)
Save-Json 'base.json' (Get-Brut 'api/base')
Save-Etat '01-depart'
$r = @()
$r += "cle OLI = non : " + (Send-Api 'cle' @{ id = $Oli; a = $false })
$r += "cle inconnue : " + (Send-Api 'cle' @{ id = 'xxxx'; a = $true })
Save-Etat '02-cle-manquante'

# ---------- Raid 1 : Echangeur, la cle manque ----------
Add-Ligne 'scene preset path:maps/shopping_mall.bundle rcid:shopping_mall.ScenesPreset.asset'
$null = Wait-Etat { param($e) $e.raid.chargement }
Save-Etat '03-chargement-echangeur'
$r += "mode pendant le chargement (refus attendu) : " + (Send-Api 'mode' @{ mode = 'Regular' })
Add-Ligne 'GameStarted:70.79(0) real:96.52(0) diff:25.72'
$null = Wait-Etat { param($e) $e.raid.debut -and -not $e.raid.chargement }
Add-Capture 60 28.2 60
Save-Etat '04-raid-premiere-capture'
$r += "pas la : " + (Send-Api 'passer' @{})
Save-Etat '05-cle-pas-la'
$r += "cle trouvee : " + (Send-Api 'cle' @{ id = $Oli; a = $true })
Save-Etat '06-cle-trouvee'
$r += "cle : plus rien de dit : " + (Send-Api 'cle' @{ id = $Oli })
Add-Capture 62 28.2 64
Add-Capture 64 28.2 68
Save-Etat '07-alerte-cle'
$r += "compteur 3 : " + (Send-Api 'compteur' @{ id = $ObjUltra; n = 3 })
$e = Get-Etat
$r += "cible a la main : " + (Send-Api 'cible' @{ type = 'point'; id = 'essai'; nom = 'Point essai'; x = 100; z = 100 })
Add-Capture 80 28.2 90
Save-Etat '08-cible-a-la-main'
if ($GarderEnRaid) { $script:Laisser = $true; "essai laisse en raid : $Url (pid $(Get-Content "$Travail\pid.txt"))"; return }
$r += "cible enlevee : " + (Send-Api 'cible' @{})
$r += "passer : " + (Send-Api 'passer' @{})
Save-Etat '09-passer'
Start-Sleep -Seconds 6
Add-Ligne 'Init: pstrGameVersion: Escape from Tarkov 1.0.0.0, uiAddress: 0, usPort: 0' 'Debug'
$e = Wait-Etat { param($e) $e.raid.fin }
$null = Wait-Etat { param($e) $e.bilan -and $e.bilan.dernier -and $e.bilan.dernier.fin } 60
Save-Etat '10-fin-raid'
$e = Get-Etat
$r += "bilan vivant : " + (Send-Api 'bilan' @{ debut = $e.bilan.dernier.debut; vivant = $true })
Save-Etat '11-bilan'

# ---------- Raid 2 : Douanes, mode farm, la cle OLI manque encore ----------
$r += "cle OLI = non : " + (Send-Api 'cle' @{ id = $Oli; a = $false })
$r += "farm : " + (Send-Api 'reglages' @{ farm = $true })
Add-Ligne 'scene preset path:maps/customs_preset.bundle rcid:customs_preset.ScenesPreset.asset'
$null = Wait-Etat { param($e) $e.raid.chargement }
Save-Etat '12-chargement-douanes'
Add-Ligne 'GameStarted:70.79(0) real:96.52(0) diff:25.72'
$null = Wait-Etat { param($e) $e.raid.debut -and -not $e.raid.chargement }
Add-Capture 300 1.5 20
Save-Etat '13-douanes-farm'
$e = Get-Etat
$premier = $e.trajet.etapes | Where-Object { $_.type -eq 'quete' } | Select-Object -First 1
if ($premier) { $r += "cocher le premier objectif du trajet : " + (Send-Api 'cocher' @{ id = $premier.id; fait = $true }) }
Add-Capture 230 4 139
Save-Etat '14-douanes-dortoirs'
$r += "farm coupe : " + (Send-Api 'reglages' @{ farm = $false })
Save-Etat '15-sans-farm'
Start-Sleep -Seconds 6
Add-Ligne 'Init: pstrGameVersion: Escape from Tarkov 1.0.0.0, uiAddress: 0, usPort: 0' 'Debug'
$null = Wait-Etat { param($e) $e.raid.fin }
$null = Wait-Etat { param($e) $e.bilan -and $e.bilan.dernier -and $e.bilan.dernier.carte -like 'Douanes*' -and $e.bilan.dernier.fin } 60
Save-Etat '16-fin-raid-2'

# ---------- Hors raid : modes, quetes, reglages ----------
$r += "mode PvP : " + (Send-Api 'mode' @{ mode = 'Regular' })
Save-Etat '17-mode-pvp'
$r += "mode inconnu : " + (Send-Api 'mode' @{ mode = 'nimporte' })
$r += "mode auto : " + (Send-Api 'mode' @{ mode = 'auto' })
$e = Get-Etat
$uneActive = ($e.quetes.PSObject.Properties | Where-Object { $_.Value -eq 'active' } | Sort-Object Name | Select-Object -First 1).Name
$r += "quete finie : " + (Send-Api 'quete' @{ id = $uneActive; statut = 'finie' })
$r += "quete inconnue : " + (Send-Api 'quete' @{ id = 'xxxx'; statut = 'finie' })
$r += "reglages : " + (Send-Api 'reglages' @{ bipSecondes = 45; camp = 'scav'; niveau = 12; guide = $false })
Save-Etat '18-reglages'
$r += "reglages remis : " + (Send-Api 'reglages' @{ bipSecondes = 60; camp = 'pmc'; guide = $true })
Save-Json 'captures.json' (Get-Brut 'api/captures')
Save-Json 'telephone.json' ((Get-Brut 'api/telephone') -replace '\d+\.\d+\.\d+\.\d+', 'IP')
Save-Texte 'reponses.txt' ($r -join "`n")

# ---------- Redemarrage : tout doit etre garde ----------
Start-Sleep -Seconds 3
Stop-Essai
Start-Essai
Save-Etat '19-apres-redemarrage'

# ---------- Le journal du programme, sans les heures ----------
$j = Get-Content "$Travail\donnees\journal.txt" -Encoding utf8 | ForEach-Object { Get-Stable ($_ -replace '^\d{4}-\d{2}-\d{2} \d{2}:\d{2}:\d{2} \| ', '') }
Save-Texte 'journal.txt' ($j -join "`n")
Save-Texte 'erreur.txt' $(if (Test-Path "$Travail\app\erreur.txt") { Get-Content "$Travail\app\erreur.txt" -Raw } else { 'aucune' })
Save-Texte 'fichiers-captures.txt' ((Get-ChildItem "$Travail\captures" -File | ForEach-Object { Get-Stable $_.Name } | Sort-Object) -join "`n")
}
finally { if (-not $script:Laisser) { Stop-Essai } }
"essai fini : " + @(Get-ChildItem $Sortie).Count + " fichiers dans $Sortie"
