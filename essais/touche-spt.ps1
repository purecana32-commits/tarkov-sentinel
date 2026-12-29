# Essai de la touche de capture quand c'est SPT qui tourne, sur une copie a part :
#   - SPT a ses propres reglages (sptSettings\Control.ini), a part de ceux du jeu officiel ;
#   - en mode SPT, le programme lit la touche de SPT, la dit a la page, et la controle dans "Tout est pret ?" ;
#   - en mode jeu officiel, il ne se sert jamais des reglages de SPT.
# Les "reglages de SPT" lus ici sont des faux, fabriques par ce script (option --reglages-spt).
# Rien ici ne touche au vrai programme, a ses donnees, ni au jeu. Le fichier du jeu officiel est seulement lu.
#
# Usage : powershell -File touche-spt.ps1 -Travail <Travail>   (meme dossier d'essai que scenario.ps1)
# Le script finit par "TOUT EST BON" ou par la liste de ce qui a rate (code de sortie 1).
param(
  [Parameter(Mandatory)][string]$Travail,
  [int]$Port = 7445
)
$ErrorActionPreference = 'Stop'
# Garde-fous, avant toute chose. Ces essais remettent a zero les donnees du dossier -Travail : jamais pendant que le jeu
# tourne, et jamais dans un Tarkov Sentinel installe pour de vrai. Le chemin est mis au propre (ni "\" a la fin, ni chemin relatif),
# sinon les controles "est-ce bien mon programme d'essai ?" ne reconnaissent plus rien.
if (@(Get-Process | Where-Object { $_.ProcessName -eq 'EscapeFromTarkov' }).Count -gt 0) { throw 'Le jeu est ouvert : pas d''essai pendant que le jeu tourne.' }
$Travail = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Travail).TrimEnd('\')
if ($Travail.Length -lt 4) { throw '-Travail ne peut pas etre la racine d''un disque.' }
if ((Test-Path -LiteralPath "$Travail\Desinstaller.exe") -or (Test-Path -LiteralPath "$Travail\installation.txt") -or $Travail -like "$env:LOCALAPPDATA\Programs\*") { throw "-Travail est un Tarkov Sentinel installe pour de vrai : pas d'essai dedans ($Travail)" }
$Url = "http://localhost:$Port"
$Donnees = "$Travail\donnees"
$Exe = "$Travail\app\TarkovSentinel.exe"
$Reglages = "$Travail\reglages-spt"       # les faux reglages de SPT
$JournauxSpt = "$Travail\logs-spt"        # un faux dossier de journaux de SPT
$JournauxOff = "$Travail\logs-officiel"   # un faux dossier de journaux du jeu officiel
$Garde = "$Travail\garde-touche-spt"      # l'etat de depart du dossier d'essai, remis a la fin
$Enc = New-Object System.Text.UTF8Encoding($false)
$script:Bons = 0
$script:Rates = @()
$script:Proc = $null
Add-Type -AssemblyName System.Web.Extensions
$Js = New-Object System.Web.Script.Serialization.JavaScriptSerializer
$Js.MaxJsonLength = 900MB

function Write-Resultat([string]$nom, [bool]$ok, [string]$detail = '') {
  if ($ok) { $script:Bons++; "  bon   $nom  $detail" } else { $script:Rates += $nom; "  RATE  $nom  $detail" }
}
function Get-Texte([string]$chemin) { $wc = New-Object System.Net.WebClient; $wc.Encoding = [Text.Encoding]::UTF8; try { $wc.DownloadString("$Url/$chemin") } finally { $wc.Dispose() } }
function Get-Etat { $Js.DeserializeObject((Get-Texte 'api/etat')) }
function Get-LigneControle([string]$motif) { @($Js.DeserializeObject((Get-Texte 'api/verification'))['lignes'] | Where-Object { $_['t'] -match $motif })[0] }
function Wait-Etat([scriptblock]$test, [int]$max = 40) {
  foreach ($i in 1..$max) { try { $e = Get-Etat; if (& $test $e) { return $e } } catch { }; Start-Sleep -Milliseconds 500 }
  $null
}
function Start-Essai([string[]]$Plus) {
  $liste = @('--sans-navigateur', '--muet', '--port', $Port, '--captures', "`"$Travail\captures`"") + $Plus
  $script:Proc = Start-Process $Exe -ArgumentList $liste -WorkingDirectory "$Travail\app" -PassThru
  if (-not (Wait-Etat { param($e) $e['mode'] -and $e['diag']['journaux'] -like 'Journaux lus*' } 80)) { throw "le programme d'essai ne repond pas sur le port $Port" }
}
# Seulement le programme que ce script a lance.
function Stop-Essai {
  if ($script:Proc -and -not $script:Proc.HasExited) { Stop-Process -Id $script:Proc.Id -Force; $null = $script:Proc.WaitForExit(5000) }
  $script:Proc = $null
}
function Remove-Dossier([string]$chemin) { if (Test-Path -LiteralPath $chemin) { Remove-Item -LiteralPath $chemin -Recurse -Force -Confirm:$false } }
# Ecrit le faux fichier des commandes de SPT, avec cette touche (ou ces touches ensemble) pour la capture.
function Set-ToucheSpt([string[]]$codes) {
  $liste = (@($codes) | ForEach-Object { '"' + $_ + '"' }) -join ','
  $t = '{"keyBindings":[{"keyName":"Shoot","variants":[{"keyCode":["Mouse0"]},{"keyCode":[]}],"pressType":"Press"},' +
       '{"keyName":"MakeScreenshot","variants":[{"keyCode":[' + $liste + ']},{"keyCode":[]}],"pressType":"Press"},' +
       '{"keyName":"ToggleInfo","variants":[{"keyCode":["I"]},{"keyCode":[]}],"pressType":"Press"}]}'
  [IO.File]::WriteAllText("$Reglages\Control.ini", $t, $Enc)
}
function Set-EcranSpt([int]$mode) { [IO.File]::WriteAllText("$Reglages\Graphics.ini", '{"DisplaySettings":{"Display":0,"FullScreenMode":' + $mode + '}}', $Enc) }
function Get-Journal { if (Test-Path "$Donnees\journal.txt") { [IO.File]::ReadAllText("$Donnees\journal.txt", [Text.Encoding]::UTF8) } else { '' } }
# La touche de capture du jeu officiel sur ce PC (lue seulement), ou '' si elle n'est pas une touche simple.
function Get-ToucheOfficielle {
  $f = Join-Path $env:APPDATA 'Battlestate Games\Escape from Tarkov\Settings\Control.ini'
  if (-not (Test-Path -LiteralPath $f)) { return '' }
  $m = [regex]::Match([IO.File]::ReadAllText($f), '"keyName"\s*:\s*"MakeScreenshot"\s*,\s*"variants"\s*:\s*\[\s*\{\s*"keyCode"\s*:\s*\[\s*"([^"]+)"\s*\]')
  if ($m.Success) { $m.Groups[1].Value } else { '' }
}

if (-not (Test-Path $Exe)) { throw "pas de programme d'essai dans $Travail\app" }
Remove-Dossier $Garde; New-Item -ItemType Directory -Force $Garde | Out-Null
foreach ($n in 'etat.json', 'config.json', 'journal.txt') { if (Test-Path "$Donnees\$n") { Copy-Item "$Donnees\$n" "$Garde\$n" } }
Remove-Item "$Travail\app\erreur.txt" -Force -ErrorAction SilentlyContinue
$debutJournal = (Get-Journal).Length

try {
  Remove-Dossier $Reglages; Remove-Dossier $JournauxSpt; Remove-Dossier $JournauxOff
  New-Item -ItemType Directory -Force $Reglages, "$JournauxSpt\log_2026.12.27_1-00-00_0.16.9.5.40743", "$Travail\captures" | Out-Null
  $dossierOff = "$JournauxOff\log_2026.12.27_2-00-00_1.0.0.0"
  New-Item -ItemType Directory -Force $dossierOff | Out-Null
  [IO.File]::WriteAllText("$dossierOff\2026.12.27_2-00-00_1.0.0.0 application_000.log", ((Get-Date).AddMinutes(-5).ToString('yyyy-MM-dd HH:mm:ss.fff', [Globalization.CultureInfo]::InvariantCulture) + "|1.0.0.0|Info|application|Session mode: Pve`r`n"), $Enc)

  '--- SPT, avec seulement la touche d''origine (Impr. ecran) ---'
  Set-ToucheSpt @('SysReq'); Set-EcranSpt 1
  Start-Essai @('--journaux', "`"$JournauxSpt`"", '--spt', '--reglages-spt', "`"$Reglages`"")
  $e = Wait-Etat { param($e) $e['mode'] -eq 'SPT' -and $e['touche']['defaut'] }
  Write-Resultat 'le programme est en mode SPT' ($null -ne $e) "(mode $((Get-Etat)['mode']))"
  $e = Get-Etat
  Write-Resultat 'la page sait que la touche de SPT est mal reglee' ($e['touche']['defaut'] -eq $true -and "$($e['touche']['nom'])" -eq '') "(nom '$($e['touche']['nom'])', defaut $($e['touche']['defaut']))"
  $l = Get-LigneControle '^Touche de capture'
  Write-Resultat '"Tout est pret ?" previent : dans SPT, touche d''origine' ($l['n'] -eq 'attention' -and $l['d'] -match '^Dans SPT, seule la touche d.origine') "($($l['n']) : $($l['d']))"
  Write-Resultat 'il explique que SPT a ses propres reglages, et propose F10' ($l['f'] -match 'SPT a ses propres r.glages' -and $l['f'] -match 'F10') "($($l['f']))"
  $l = Get-LigneControle '^Affichage du jeu'
  Write-Resultat 'le mode d''ecran de SPT est lu aussi (sans bordure)' ($l -and $l['n'] -eq 'ok' -and $l['d'] -match '^Sans bordure') "($($l['d']))"

  '--- F10 regle dans SPT ---'
  Set-ToucheSpt @('F10')
  $e = Wait-Etat { param($e) $e['touche']['nom'] -eq 'F10' }
  Write-Resultat 'la nouvelle touche est vue toute seule' ($null -ne $e -and $e['touche']['defaut'] -eq $false) "(nom '$((Get-Etat)['touche']['nom'])')"
  $l = Get-LigneControle '^Touche de capture'
  Write-Resultat '"Tout est pret ?" : dans SPT, la capture est sur F10' ($l['n'] -eq 'ok' -and $l['d'] -eq 'Dans SPT, la capture est sur F10.') "($($l['n']) : $($l['d']))"

  '--- deux touches ensemble ---'
  Set-ToucheSpt @('LeftControl', 'F10')
  $e = Wait-Etat { param($e) "$($e['touche']['nom'])" -like '* + F10' }
  Write-Resultat 'deux touches ensemble : dites dans l''ordre' ($null -ne $e -and $e['touche']['nom'] -eq 'Ctrl gauche + F10') "(nom '$((Get-Etat)['touche']['nom'])')"

  '--- SPT en plein ecran ---'
  Set-EcranSpt 0
  $l = Get-LigneControle '^Affichage du jeu'
  $devant = "$((Get-Etat)['reglages']['toucheDevant'])"
  if ($devant) { Write-Resultat 'plein ecran dans SPT : la carte ne peut pas passer devant, c''est dit' ($l['n'] -eq 'attention' -and $l['d'] -match 'plein .cran') "($($l['n']) : $($l['d']))" }
  else { Write-Resultat 'plein ecran dans SPT : c''est dit' ($l['n'] -eq 'ok' -and $l['d'] -match '^Plein .cran') "($($l['n']) : $($l['d']))" }
  Set-EcranSpt 1

  '--- reglages de SPT effaces (bouton du lanceur) ---'
  Remove-Item "$Reglages\Control.ini", "$Reglages\Graphics.ini" -Force
  $e = Wait-Etat { param($e) "$($e['touche']['nom'])" -eq '' -and $e['touche']['defaut'] -eq $false }
  Write-Resultat 'fichier parti : plus de touche annoncee, rien ne plante' ($null -ne $e) "(nom '$((Get-Etat)['touche']['nom'])', defaut $((Get-Etat)['touche']['defaut']))"
  $l = Get-LigneControle '^Touche de capture'
  Write-Resultat '"Tout est pret ?" dit qu''il ne trouve pas les reglages de SPT' ($l['n'] -eq 'attention' -and $l['d'] -match '^Je ne trouve pas les r.glages de SPT' -and $l['f'] -match '^Lance SPT une fois') "($($l['n']) : $($l['d']))"
  Write-Resultat 'sans fichier de graphismes : pas de ligne "Affichage du jeu"' ($null -eq (Get-LigneControle '^Affichage du jeu'))
  # Le jeu recree son fichier : la touche revient.
  Set-ToucheSpt @('F10')
  $e = Wait-Etat { param($e) $e['touche']['nom'] -eq 'F10' }
  Write-Resultat 'fichier revenu : la touche est relue' ($null -ne $e)
  Stop-Essai

  '--- jeu officiel : les reglages de SPT ne servent pas ---'
  Set-ToucheSpt @('F7'); Set-EcranSpt 1
  $officielle = Get-ToucheOfficielle
  Start-Essai @('--journaux', "`"$JournauxOff`"", '--reglages-spt', "`"$Reglages`"")
  $e = Wait-Etat { param($e) $e['mode'] -eq 'Pve' } 20
  Write-Resultat 'le programme est en mode jeu officiel (PvE)' ($null -ne $e) "(mode $((Get-Etat)['mode']))"
  Start-Sleep -Seconds 3
  $e = Get-Etat
  Write-Resultat 'la touche de SPT (F7) n''est pas prise pour celle du jeu officiel' ("$($e['touche']['nom'])" -ne 'F7' -or $officielle -eq 'F7') "(nom '$($e['touche']['nom'])', jeu officiel sur ce PC : '$officielle')"
  if ($officielle -match '^F\d+$') { Write-Resultat 'c''est bien la touche du jeu officiel qui est dite' ($e['touche']['nom'] -eq $officielle) "(nom '$($e['touche']['nom'])')" }
  $l = Get-LigneControle '^Touche de capture'
  Write-Resultat '"Tout est pret ?" ne parle pas de SPT' ($l -and "$($l['d']) $($l['f'])" -notmatch 'SPT') "($($l['n']) : $($l['d']))"
  Stop-Essai

  $suite = (Get-Journal); if ($suite.Length -gt $debutJournal) { $suite = $suite.Substring($debutJournal) }
  Write-Resultat 'pas d''erreur imprevue' (-not (Test-Path "$Travail\app\erreur.txt") -and $suite -notmatch 'ERREUR')
}
finally {
  Stop-Essai
  # Le dossier d'essai retrouve son etat de depart.
  Remove-Dossier $Reglages; Remove-Dossier $JournauxSpt; Remove-Dossier $JournauxOff
  foreach ($n in 'etat.json', 'config.json', 'journal.txt') { if (Test-Path "$Garde\$n") { Copy-Item "$Garde\$n" "$Donnees\$n" -Force } }
  Remove-Dossier $Garde
}

''
if ($script:Rates.Count -eq 0) { "TOUT EST BON : $($script:Bons) controles." ; exit 0 }
"$($script:Bons) bon(s), $($script:Rates.Count) RATE(S) :"
$script:Rates | ForEach-Object { "  - $_" }
exit 1
