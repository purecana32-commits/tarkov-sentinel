# Essai des reglages que le programme fait tout seul, sur une copie a part :
#   1. SPT est trouve tout seul sur un autre disque (ici : de faux disques, option --disques) ;
#   2. la touche de capture (F10) est mise toute seule quand elle manque : seulement jeu ferme, avec une copie du fichier d'avant,
#      sans rien changer d'autre dans le fichier, et jamais si le reglage est coupe ;
#   3. si le port de la page est deja pris, le programme prend le suivant tout seul et le retient ;
#   4. si la touche "carte devant le jeu" (F9) est deja prise par un autre programme, il en prend une autre ;
#   5. le controle de demarrage demande par l'installateur (--controle).
# Les "reglages du jeu" ecrits ici sont des faux, dans le dossier d'essai. Les vrais fichiers du jeu sont seulement lus,
# et le script verifie a la fin qu'ils n'ont pas bouge.
#
# Usage : powershell -File reglages-auto.ps1 -Travail <Travail>   (meme dossier d'essai que scenario.ps1)
param(
  [Parameter(Mandatory)][string]$Travail,
  [int]$Port = 7451,
  [int]$PortPris = 7453
)
$ErrorActionPreference = 'Stop'
# Garde-fous, avant toute chose. Ces essais remettent a zero les donnees du dossier -Travail : jamais pendant que le jeu
# tourne, et jamais dans un Tarkov Sentinel installe pour de vrai. Le chemin est mis au propre (ni "\" a la fin, ni chemin relatif),
# sinon les controles "est-ce bien mon programme d'essai ?" ne reconnaissent plus rien.
if (@(Get-Process | Where-Object { $_.ProcessName -eq 'EscapeFromTarkov' }).Count -gt 0) { throw 'Le jeu est ouvert : pas d''essai pendant que le jeu tourne.' }
$Travail = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Travail).TrimEnd('\')
if ($Travail.Length -lt 4) { throw '-Travail ne peut pas etre la racine d''un disque.' }
if ((Test-Path -LiteralPath "$Travail\Desinstaller.exe") -or (Test-Path -LiteralPath "$Travail\installation.txt") -or $Travail -like "$env:LOCALAPPDATA\Programs\*") { throw "-Travail est un Tarkov Sentinel installe pour de vrai : pas d'essai dedans ($Travail)" }
$Url = "http://127.0.0.1:$Port"
$Donnees = "$Travail\donnees"
$Exe = "$Travail\app\TarkovSentinel.exe"
$Faux = "$Travail\faux-pc"
$C = "$Faux\C"; $D = "$Faux\D"
$Spt1 = "$D\Mes jeux\SPT 4.1"                       # SPT d'aujourd'hui (reglages dans SPT_Runtime\user\sptSettings)
$Spt2 = "$D\vieux\SPT-3.9"                          # un vieux SPT (reglages dans user\sptSettings)
$F1 = "$Spt1\SPT_Runtime\user\sptSettings\Control.ini"
$F2 = "$Spt2\user\sptSettings\Control.ini"
$Off = "$Travail\faux-reglages-jeu"                 # les faux reglages du jeu officiel
$F3 = "$Off\Control.ini"
$Ouvert = "$Faux\jeu-ouvert.txt"                    # tant que ce fichier existe, le programme croit le jeu ouvert
$Copies = "$Donnees\sauvegardes\reglages-du-jeu"
$Garde = "$Travail\garde-reglages-auto"
$Enc = New-Object System.Text.UTF8Encoding($false)
$script:Bons = 0; $script:Rates = @(); $script:Proc = $null; $script:Ecoute = $null
Add-Type -AssemblyName System.Web.Extensions
$Js = New-Object System.Web.Script.Serialization.JavaScriptSerializer
$Js.MaxJsonLength = 900MB
Add-Type -Namespace Essai -Name Touches -MemberDefinition @'
[DllImport("user32.dll")] public static extern bool RegisterHotKey(IntPtr h, int id, uint modificateurs, uint touche);
[DllImport("user32.dll")] public static extern bool UnregisterHotKey(IntPtr h, int id);
'@

function Write-Resultat([string]$nom, [bool]$ok, [string]$detail = '') {
  if ($ok) { $script:Bons++; "  bon   $nom  $detail" } else { $script:Rates += $nom; "  RATE  $nom  $detail" }
}
function Get-Texte([string]$chemin, [string]$base = $Url) { $wc = New-Object System.Net.WebClient; $wc.Encoding = [Text.Encoding]::UTF8; try { $wc.DownloadString("$base/$chemin") } finally { $wc.Dispose() } }
function Get-Etat([string]$base = $Url) { $Js.DeserializeObject((Get-Texte 'api/etat' $base)) }
function Get-LigneControle([string]$motif) { @($Js.DeserializeObject((Get-Texte 'api/verification'))['lignes'] | Where-Object { $_['t'] -match $motif })[0] }
function Send-Reglage([string]$json) { $wc = New-Object System.Net.WebClient; $wc.Encoding = [Text.Encoding]::UTF8; $wc.Headers['Content-Type'] = 'application/json'; try { $null = $wc.UploadString("$Url/api/reglages", $json) } finally { $wc.Dispose() } }
function Wait-Etat([scriptblock]$test, [int]$max = 40, [string]$base = $Url) {
  foreach ($i in 1..$max) { try { $e = Get-Etat $base; if (& $test $e) { return $e } } catch { }; Start-Sleep -Milliseconds 500 }
  $null
}
function Start-Programme([string[]]$arguments) {
  $script:Proc = Start-Process $Exe -ArgumentList (@('--sans-navigateur', '--muet', '--captures', "`"$Travail\captures`"") + $arguments) -WorkingDirectory "$Travail\app" -PassThru
}
function Stop-Essai {
  if ($script:Proc -and -not $script:Proc.HasExited) { Stop-Process -Id $script:Proc.Id -Force; $null = $script:Proc.WaitForExit(5000) }
  $script:Proc = $null
}
function Remove-Dossier([string]$chemin) { if (Test-Path -LiteralPath $chemin) { Get-ChildItem -LiteralPath $chemin -Recurse -Force -File | ForEach-Object { $_.IsReadOnly = $false }; Remove-Item -LiteralPath $chemin -Recurse -Force -Confirm:$false } }
function Get-Journal { if (Test-Path "$Donnees\journal.txt") { [IO.File]::ReadAllText("$Donnees\journal.txt", [Text.Encoding]::UTF8) } else { '' } }
function Get-Suite { $t = Get-Journal; if ($t.Length -gt $script:Debut) { $t.Substring($script:Debut) } else { '' } }
function Get-Octets([string]$f) { [Convert]::ToBase64String([IO.File]::ReadAllBytes($f)) }
function Get-Empreinte([string]$f) { if (Test-Path -LiteralPath $f) { (Get-FileHash -LiteralPath $f -Algorithm SHA256).Hash } else { 'absent' } }
function Set-Fichier([string]$f, [string]$texte, [switch]$Marque) {
  if (Test-Path -LiteralPath $f) { (Get-Item -LiteralPath $f).IsReadOnly = $false }
  $o = $Enc.GetBytes($texte); if ($Marque) { $o = [byte[]](0xEF, 0xBB, 0xBF) + $o }
  [IO.File]::WriteAllBytes($f, $o)
}
function Test-Pareil([string]$f, [string]$texte, [switch]$Marque) {
  $o = $Enc.GetBytes($texte); if ($Marque) { $o = [byte[]](0xEF, 0xBB, 0xBF) + $o }
  (Get-Octets $f) -eq [Convert]::ToBase64String($o)
}
# Demande au programme de regarder tout de suite (le reglage coupe puis remis), puis laisse le temps d'ecrire.
function Invoke-Reglage { Send-Reglage '{"reglerCapture":false}'; Send-Reglage '{"reglerCapture":true}'; Start-Sleep -Seconds 3 }
function Get-Copies { @(Get-ChildItem -LiteralPath $Copies -Filter 'Control-*.ini' -ErrorAction SilentlyContinue) }

# Le fichier des commandes, en une seule ligne (comme certains SPT l'ecrivent).
function Get-Compact([string]$touches) {
  '{"Version":7,"keyBindings":[{"keyName":"Shoot","variants":[{"keyCode":["Mouse0"]},{"keyCode":[]}],"pressType":"Press"},' +
  '{"keyName":"MakeScreenshot","variants":[{"keyCode":[' + $touches + ']},{"keyCode":[]}],"pressType":"Press"},' +
  '{"keyName":"ToggleInfo","variants":[{"keyCode":["I"]},{"keyCode":[]}],"pressType":"Press"},' +
  '{"keyName":"Autre","variants":[{"keyCode":[AUTRE]},{"keyCode":[]}],"pressType":"Press"}]}'
}
# Le meme, mis en page comme le jeu l'ecrit (une chose par ligne, fins de ligne de Windows).
function Get-MisEnPage([string]$capture, [string]$autre) {
  $l = @(
    '{', '  "Version": 7,', '  "keyBindings": [',
    '    {', '      "keyName": "ToggleInfo",', '      "variants": [', '        {', '          "keyCode": [', "            `"$autre`"", '          ]', '        },',
    '        {', '          "keyCode": []', '        }', '      ],', '      "pressType": "Press"', '    },',
    '    {', '      "keyName": "MakeScreenshot",', '      "variants": [', '        {', "          `"keyCode`": $capture", '        },',
    '        {', '          "keyCode": []', '        }', '      ],', '      "pressType": "Press"', '    }',
    '  ]', '}')
  ($l -join "`r`n") + "`r`n"
}

if (-not (Test-Path $Exe)) { throw "pas de programme d'essai dans $Travail\app" }
if (@(Get-Process | Where-Object { $_.ProcessName -eq 'EscapeFromTarkov' }).Count -gt 0) { throw 'Le jeu est ouvert : pas d''essai pendant que le jeu tourne.' }
Remove-Dossier $Garde; New-Item -ItemType Directory -Force $Garde | Out-Null
foreach ($n in 'etat.json', 'config.json', 'journal.txt') { if (Test-Path "$Donnees\$n") { Copy-Item "$Donnees\$n" "$Garde\$n" } }
Remove-Item "$Travail\app\erreur.txt" -Force -ErrorAction SilentlyContinue
$script:Debut = (Get-Journal).Length
# Les vrais fichiers du jeu sur ce PC : lus seulement. Leur empreinte est comparee a la fin.
$VraiOff = Join-Path $env:APPDATA 'Battlestate Games\Escape from Tarkov\Settings\Control.ini'
$VraisSpt = @(Get-ChildItem 'C:\Games\SPT\SPT_Runtime\user\sptSettings\Control.ini', 'C:\Games\SPT\user\sptSettings\Control.ini' -ErrorAction SilentlyContinue | ForEach-Object FullName)
$avantVrais = @($VraiOff) + $VraisSpt | ForEach-Object { "$_=$(Get-Empreinte $_)" }

try {
  Remove-Dossier $Faux; Remove-Dossier $Off; Remove-Dossier $Copies
  # ---------- Le faux PC ----------
  New-Item -ItemType Directory -Force "$C\Jeux\Escape from Tarkov", "$C\Windows\SPT\BepInEx", "$C\Windows\SPT\SPT_Runtime", "$C\a\b\c\d\SPT-trop-loin\BepInEx", "$C\a\b\c\d\SPT-trop-loin\SPT_Runtime",
    "$Spt1\BepInEx", "$Spt1\SPT_Runtime\user\sptSettings", "$Spt1\SPT_Runtime\user\profiles", "$Spt1\Logs\log_2026.12.27_1-00-00_0.16.9.5.40743",
    "$Spt2\BepInEx", "$Spt2\Aki_Data", "$Spt2\user\sptSettings", "$Spt2\Logs\log_2025.03.01_1-00-00_0.14.9.1.30626", $Off, "$Travail\captures" | Out-Null
  foreach ($dossierJeu in "$C\Jeux\Escape from Tarkov", "$C\Windows\SPT", "$C\a\b\c\d\SPT-trop-loin", $Spt1, $Spt2) { [IO.File]::WriteAllBytes("$dossierJeu\EscapeFromTarkov.exe", [byte[]]@()) }
  (Get-Item "$Spt2\Logs").LastWriteTime = [datetime]'2025-03-01'
  (Get-Item "$Spt1\Logs").LastWriteTime = Get-Date

  $t1 = (Get-Compact '"SysReq"').Replace('AUTRE', '"K"')                 # SPT d'aujourd'hui : seulement Impr. ecran
  $t1bon = (Get-Compact '"F10"').Replace('AUTRE', '"K"')
  $t2 = Get-MisEnPage '[]' 'F10'                                          # vieux SPT : aucune touche, et F10 sert deja a autre chose
  $t2bon = Get-MisEnPage '[ "F11" ]' 'F10'
  # Jeu officiel : le vrai fichier de ce PC sert de modele (copie, avec la touche remise a "Impr. ecran"), s'il a F10 une seule fois.
  $modele = if (Test-Path -LiteralPath $VraiOff) { [IO.File]::ReadAllText($VraiOff, $Enc) } else { '' }
  $vraiModele = ([regex]::Matches($modele, '"F10"')).Count -eq 1 -and $modele -match '"MakeScreenshot"[\s\S]{0,200}?"F10"' -and ([regex]::Matches($modele, '"SysReq"')).Count -eq 0
  if ($vraiModele) { $t3bon = $modele; $t3 = $modele.Replace('"F10"', '"SysReq"') }
  else { $t3 = Get-MisEnPage ("[`r`n            `"SysReq`"`r`n          ]") 'I'; $t3bon = $t3.Replace('"SysReq"', '"F10"') }
  Set-Fichier $F1 $t1; Set-Fichier $F2 $t2; Set-Fichier $F3 $t3
  Set-Content -LiteralPath $Ouvert -Value 'ouvert' -Encoding ascii

  '--- 1. SPT trouve tout seul sur un autre disque ---'
  Start-Programme @('--port', $Port, '--disques', "`"$C;$D`"", '--reglages-jeu', "`"$Off`"", '--jeu-ouvert-si', "`"$Ouvert`"", '--regler-tout-seul')
  $depart = Get-Date
  $e = Wait-Etat { param($e) $e['mode'] -eq 'SPT' } 80
  Write-Resultat 'le programme demarre et passe en mode SPT, sans qu''on lui dise ou est SPT' ($null -ne $e) "(mode $(try { (Get-Etat)['mode'] } catch { 'pas de reponse' }))"
  $ligne = @((Get-Suite) -split "`n" | Where-Object { $_ -match 'SPT : trouv. tout seul dans' })[0]
  Write-Resultat 'le journal dit ou il l''a trouve' ($ligne -and $ligne.Contains($Spt1)) "($("$ligne".Trim()))"
  Write-Resultat 'les deux SPT sont trouves, celui qui a servi en dernier d''abord' ($ligne -and $ligne.Contains($Spt1) -and $ligne.Contains($Spt2) -and $ligne.IndexOf($Spt1) -lt $ligne.IndexOf($Spt2))
  Write-Resultat 'le jeu officiel (sans BepInEx) n''est pas pris pour SPT' ($ligne -and -not $ligne.Contains("$C\Jeux"))
  Write-Resultat 'les dossiers de Windows ne sont pas fouilles' ($ligne -and -not $ligne.Contains("$C\Windows"))
  Write-Resultat 'la recherche ne descend pas trop profond' ($ligne -and -not $ligne.Contains('SPT-trop-loin'))
  $e = Wait-Etat { param($e) $e['touche']['defaut'] -eq $true } 20
  Write-Resultat 'la touche de SPT est lue dans le SPT trouve (ici : mal reglee)' ($null -ne $e)

  '--- 2. La touche de capture : jamais pendant que le jeu est ouvert ---'
  $reste = 9 - ((Get-Date) - $depart).TotalSeconds; if ($reste -gt 0) { Start-Sleep -Milliseconds ([int]($reste * 1000)) }
  Write-Resultat 'jeu ouvert : aucun des trois fichiers n''est touche' ((Test-Pareil $F1 $t1) -and (Test-Pareil $F2 $t2) -and (Test-Pareil $F3 $t3))
  Write-Resultat 'jeu ouvert : aucune copie, rien dans le journal' ((Get-Copies).Count -eq 0 -and (Get-Suite) -notmatch "j'ai mis F1")

  '--- jeu ferme : la touche est mise toute seule, dans la minute ---'
  Remove-Item -LiteralPath $Ouvert -Force
  $ferme = Get-Date
  $fait = $false; foreach ($i in 1..120) { if (-not (Test-Pareil $F1 $t1)) { $fait = $true; break }; Start-Sleep -Milliseconds 500 }
  $delai = [int]((Get-Date) - $ferme).TotalSeconds
  Start-Sleep -Seconds 2
  Write-Resultat 'le fichier de SPT est regle moins d''une minute apres la fermeture du jeu' ($fait -and $delai -lt 60) "($delai s)"
  Write-Resultat 'SPT : F10 a la place de Impr. ecran, et rien d''autre ne change (a l''octet pres)' (Test-Pareil $F1 $t1bon)
  Write-Resultat 'vieux SPT : F10 sert deja a autre chose, il met F11 ; la mise en page est gardee' (Test-Pareil $F2 $t2bon)
  Write-Resultat "jeu officiel : F10 mis, et rien d'autre ne change $(if ($vraiModele) { '(modele : le vrai fichier de ce PC)' } else { '(modele fabrique)' })" (Test-Pareil $F3 $t3bon)
  $gardees = Get-Copies
  Write-Resultat 'une copie de chaque fichier d''avant est gardee dans les donnees du programme' ($gardees.Count -eq 3 -and @($gardees | Where-Object { $_.Name -like 'Control-spt-*' }).Count -eq 2 -and @($gardees | Where-Object { $_.Name -like 'Control-officiel-*' }).Count -eq 1) "($(($gardees | ForEach-Object Name) -join ', '))"
  $avant = @($t1, $t2, $t3 | ForEach-Object { [Convert]::ToBase64String($Enc.GetBytes($_)) })
  Write-Resultat 'chaque copie est le fichier d''avant, a l''octet pres' ($gardees.Count -eq 3 -and @($gardees | Where-Object { $avant -contains (Get-Octets $_.FullName) }).Count -eq 3)
  Write-Resultat 'rien d''autre n''est pose dans les dossiers du jeu' (@(Get-ChildItem (Split-Path $F1), (Split-Path $F2), $Off -Force | Where-Object { $_.Name -ne 'Control.ini' }).Count -eq 0)
  $e = Wait-Etat { param($e) $e['touche']['nom'] -eq 'F10' -and $e['touche']['defaut'] -eq $false } 20
  Write-Resultat 'la page annonce tout de suite la nouvelle touche' ($null -ne $e)
  $l = Get-LigneControle '^Touche de capture'
  Write-Resultat '"Tout est pret ?" dit ce qu''il a regle et que le fichier d''avant est garde' ($l['n'] -eq 'ok' -and $l['d'] -match "^Dans SPT, la capture est sur F10\. J'ai mis F1\d sur la capture d..cran dans " -and $l['d'] -match "dans SPT le \d\d/\d\d" -and $l['d'] -match "Le fichier d'avant est gard.\.$") "($($l['d']))"
  $j = Get-Suite
  Write-Resultat 'le journal note chaque reglage, avec le fichier et sa copie' (([regex]::Matches($j, "touche de capture : .{3,20} n'avait pas de touche qui marche")).Count -eq 3 -and $j.Contains($F1) -and $j.Contains($F3) -and $j -match 'Le fichier d.avant est gard. : ')

  '--- le reglage coupe est respecte ---'
  Send-Reglage '{"reglerCapture":false}'
  Set-Fichier $F1 $t1
  Start-Sleep -Seconds 24                                                  # plus qu'un tour complet de surveillance (20 s)
  Write-Resultat 'reglage coupe : le fichier n''est pas touche, meme jeu ferme' ((Test-Pareil $F1 $t1) -and (Get-Etat)['reglages']['reglerCapture'] -eq $false)
  Write-Resultat 'reglage coupe : c''est retenu dans les reglages' ((Get-Content "$Donnees\config.json" -Raw) -match '"ReglerCapture"\s*:\s*false')
  Send-Reglage '{"reglerCapture":true}'
  $fait = $false; foreach ($i in 1..12) { if (Test-Pareil $F1 $t1bon) { $fait = $true; break }; Start-Sleep -Milliseconds 500 }
  Write-Resultat 'reglage remis : la touche est mise tout de suite' $fait

  '--- ce qu''il ne touche jamais ---'
  $nb = (Get-Copies).Count
  $t = (Get-Compact '"F7"').Replace('AUTRE', '"K"'); Set-Fichier $F1 $t; Invoke-Reglage
  Write-Resultat 'une touche deja choisie par le joueur (F7) est laissee' (Test-Pareil $F1 $t)
  $t = (Get-Compact '"LeftControl","P"').Replace('AUTRE', '"K"'); Set-Fichier $F1 $t; Invoke-Reglage
  Write-Resultat 'deux touches ensemble choisies par le joueur sont laissees' (Test-Pareil $F1 $t)
  # La molette de la souris, comme le jeu l'ecrit : a part des touches ("isAxis", "axisName"), avec "keyCode" vide.
  $molette = '{"isAxis":true,"keyCode":[],"axisName":"Mouse Scroll","positiveAxis":true}'
  $t = (Get-Compact '"SysReq"').Replace('AUTRE', '"K"').Replace('{"keyName":"MakeScreenshot","variants":[{"keyCode":["SysReq"]}', '{"keyName":"MakeScreenshot","variants":[' + $molette); Set-Fichier $F1 $t; Invoke-Reglage
  Write-Resultat 'la capture reglee sur la molette de la souris est laissee (rien n''est ecrit dedans)' ($t.Contains('"Mouse Scroll"') -and (Test-Pareil $F1 $t))
  $e = Wait-Etat { param($e) $e['touche']['defaut'] -eq $false -and $e['touche']['nom'] -match 'molette' } 10
  Write-Resultat 'et la page annonce la molette, pas "aucune touche"' ($null -ne $e) "($(try { (Get-Etat)['touche']['nom'] } catch { 'pas de reponse' }))"
  $t = (Get-Compact '"SysReq"').Replace('AUTRE', '"K"').Replace('{"keyCode":["SysReq"]},{"keyCode":[]}', '{"keyCode":["SysReq"]},' + $molette); Set-Fichier $F1 $t; Invoke-Reglage
  Write-Resultat 'Impr. ecran en premier choix et la molette en deuxieme : laisse aussi' ($t.Contains('"Mouse Scroll"') -and (Test-Pareil $F1 $t))
  $t = $t1.Substring(0, $t1.Length - 9); Set-Fichier $F1 $t; Invoke-Reglage
  Write-Resultat 'un fichier abime (illisible) est laisse tel quel' ((Test-Pareil $F1 $t) -and (Get-Suite) -match "n'a pas la forme attendue, je n'y touche pas")
  $t = (Get-Compact '"SysReq"').Replace('AUTRE', '"F10","F11"'); Set-Fichier $F1 $t; Invoke-Reglage
  Write-Resultat 'F10 et F11 deja pris par le jeu : il laisse le joueur choisir' ((Test-Pareil $F1 $t) -and (Get-Suite) -match 'F10 et F11 servent d.j. . autre chose')
  $t = '{"Version":7,"keyBindings":[{"keyName":"Shoot","variants":[{"keyCode":["Mouse0"]},{"keyCode":[]}],"pressType":"Press"}]}'; Set-Fichier $F1 $t; Invoke-Reglage
  Write-Resultat 'un fichier sans la commande de capture est laisse' (Test-Pareil $F1 $t)
  Set-Fichier $F1 $t1; (Get-Item -LiteralPath $F1).IsReadOnly = $true; Invoke-Reglage
  Write-Resultat 'un fichier protege en ecriture par le joueur est respecte' ((Test-Pareil $F1 $t1) -and (Get-Suite) -match "je n'ai pas pu r.gler SPT")
  (Get-Item -LiteralPath $F1).IsReadOnly = $false
  Set-Content -LiteralPath $Ouvert -Value 'ouvert' -Encoding ascii
  Set-Fichier $F1 $t1; Invoke-Reglage
  Write-Resultat 'le jeu rouvert entre-temps : il ne touche plus a rien' (Test-Pareil $F1 $t1)
  Write-Resultat 'aucun de ces cas ne laisse de copie ni de fichier provisoire' ((Get-Copies).Count -eq $nb -and @(Get-ChildItem (Split-Path $F1) -Force | Where-Object { $_.Name -ne 'Control.ini' }).Count -eq 0)
  Remove-Item -LiteralPath $Ouvert -Force
  Set-Fichier $F1 $t1 -Marque; Invoke-Reglage
  Write-Resultat 'un fichier avec une marque de debut (BOM) : regle, la marque est gardee' (Test-Pareil $F1 $t1bon -Marque)
  $l = Get-LigneControle '^Touche de capture'
  Write-Resultat 'apres tout ca, le programme repond toujours' ($null -ne $l)
  Stop-Essai

  '--- 3. Le port de la page est deja pris : il prend le suivant tout seul ---'
  $cfg = [IO.File]::ReadAllText("$Garde\config.json", [Text.Encoding]::UTF8)
  $cfgPort = [regex]::Replace($cfg, '"Port"\s*:\s*\d+', "`"Port`": $PortPris")
  if ($cfgPort -notmatch "`"Port`": $PortPris") { throw 'pas de port dans le fichier de reglages de la copie d''essai' }
  [IO.File]::WriteAllText("$Donnees\config.json", $cfgPort, $Enc)
  $script:Ecoute = New-Object System.Net.Sockets.TcpListener([Net.IPAddress]::Loopback, $PortPris); $script:Ecoute.Start()
  New-Item -ItemType Directory -Force "$Travail\logs-vides" | Out-Null
  Start-Programme @('--journaux', "`"$Travail\logs-vides`"")              # pas de --port : c'est le port des reglages qui sert
  $nouveau = 0
  foreach ($i in 1..80) {
    $m = if (Test-Path "$Donnees\en-marche.txt") { [IO.File]::ReadAllText("$Donnees\en-marche.txt").Split('|') } else { @() }
    if ($m.Length -ge 3 -and "$($m[0])" -eq "$($script:Proc.Id)" -and [int]$m[2] -ne $PortPris) { $nouveau = [int]$m[2]; break }
    Start-Sleep -Milliseconds 500
  }
  Write-Resultat 'il demarre quand meme, sur un autre port' ($nouveau -gt $PortPris) "(port $nouveau au lieu de $PortPris)"
  $e = if ($nouveau) { Wait-Etat { param($e) $e['mode'] } 40 "http://127.0.0.1:$nouveau" } else { $null }
  Write-Resultat 'sa page repond sur ce nouveau port' ($null -ne $e)
  Write-Resultat 'le nouveau port est retenu dans les reglages' ((Get-Content "$Donnees\config.json" -Raw) -match "`"Port`"\s*:\s*$nouveau\b")
  Write-Resultat 'le journal le dit en clair' ((Get-Suite) -match "port : le $PortPris est d.j. pris par un autre programme de ce PC, je passe sur le $nouveau")
  Stop-Essai
  $avantRelance = ([regex]::Matches((Get-Suite), 'port : le ')).Count
  Start-Programme @('--journaux', "`"$Travail\logs-vides`"")
  $e = if ($nouveau) { Wait-Etat { param($e) $e['mode'] } 80 "http://127.0.0.1:$nouveau" } else { $null }
  Write-Resultat 'au lancement suivant, il reprend ce port directement' ($null -ne $e -and ([regex]::Matches((Get-Suite), 'port : le ')).Count -eq $avantRelance)
  Stop-Essai
  # Port impose au lancement et deja pris : il le dit en clair et s'arrete (il ne change rien tout seul).
  [IO.File]::WriteAllText("$Donnees\config.json", $cfg, $Enc)
  Start-Programme @('--journaux', "`"$Travail\logs-vides`"", '--port', $PortPris)
  $fini = $script:Proc.WaitForExit(40000)
  Write-Resultat 'port impose et deja pris : il s''arrete et dit pourquoi' ($fini -and (Get-Suite) -match "Le port $PortPris de ce PC est d.j. utilis. par un autre programme")
  Stop-Essai
  $script:Ecoute.Stop(); $script:Ecoute = $null
  Remove-Item "$Travail\app\erreur.txt" -Force -ErrorAction SilentlyContinue

  '--- 4. La touche "carte devant le jeu" est deja prise : il en prend une autre ---'
  $cfgF9 = if ($cfg -match '"ToucheDevant"') { [regex]::Replace($cfg, '"ToucheDevant"\s*:\s*("[^"]*"|null)', '"ToucheDevant": "F9"') } else { $cfg }
  [IO.File]::WriteAllText("$Donnees\config.json", $cfgF9, $Enc)
  # F9 est tenue par "un autre programme" : ce script (ou deja par un programme de ce PC, ce qui revient au meme).
  $aMoi = [Essai.Touches]::RegisterHotKey([IntPtr]::Zero, 0x5109, 0x4000, 0x78)
  try {
    $debutTouche = (Get-Suite).Length
    Start-Programme @('--port', $Port, '--journaux', "`"$Travail\logs-vides`"", '--fenetre', 'ts-essai-aucune-fenetre', '--regler-tout-seul')
    $e = Wait-Etat { param($e) $e['mode'] -and "$($e['reglages']['toucheDevant'])" -ne '' -and "$($e['reglages']['toucheDevant'])" -ne 'F9' } 80
    $neuve = if ($e) { "$($e['reglages']['toucheDevant'])" } else { '' }
    Write-Resultat 'F9 deja prise : il choisit une autre touche tout seul' ($neuve -in 'F8', 'F7', 'F6', 'F4', 'F3', 'F2', 'Pause', 'ScrollLock', 'Insert', 'End') "(F9 tenue par $(if ($aMoi) { 'ce script' } else { 'un programme de ce PC' }) ; nouvelle touche : $neuve)"
    $j = (Get-Suite).Substring($debutTouche)
    Write-Resultat 'le journal dit laquelle, et que ca se change dans les reglages' ($j -match "F9 est d.j. prise par un autre programme, j'ai mis $neuve . la place")
    Write-Resultat 'elle est retenue dans les reglages' ((Get-Content "$Donnees\config.json" -Raw) -match "`"ToucheDevant`"\s*:\s*`"$neuve`"")
    $l = Get-LigneControle '^Carte devant le jeu'
    Write-Resultat '"Tout est pret ?" le dit aussi' ($l -and $l['n'] -eq 'ok' -and $l['d'] -match "F9 .tait d.j. prise par un autre programme : j'ai mis $neuve . la place") "($($l['d']))"
    $codes = @{ F8 = 0x77; F7 = 0x76; F6 = 0x75; F4 = 0x73; F3 = 0x72; F2 = 0x71; Pause = 0x13; ScrollLock = 0x91; Insert = 0x2D; End = 0x23 }
    if ($neuve -and $codes.ContainsKey($neuve)) {
      $libre = [Essai.Touches]::RegisterHotKey([IntPtr]::Zero, 0x510A, 0x4000, $codes[$neuve])
      if ($libre) { $null = [Essai.Touches]::UnregisterHotKey([IntPtr]::Zero, 0x510A) }
      Write-Resultat 'la nouvelle touche est vraiment reservee par le programme' (-not $libre)
    }
    Stop-Essai
  } finally { if ($aMoi) { $null = [Essai.Touches]::UnregisterHotKey([IntPtr]::Zero, 0x5109) } }

  '--- 5. Le controle de demarrage demande par l''installateur ---'
  [IO.File]::WriteAllText("$Donnees\config.json", $cfg, $Enc)
  $tailleJournal = (Get-Item "$Donnees\journal.txt").Length
  $nbFichiers = @(Get-ChildItem $Donnees -File).Count
  $p = Start-Process $Exe -ArgumentList '--controle', "`"$Travail\controle.txt`"" -WorkingDirectory "$Travail\app" -PassThru
  $fini = $p.WaitForExit(30000)
  $r = if (Test-Path "$Travail\controle.txt") { [IO.File]::ReadAllText("$Travail\controle.txt") } else { '' }
  Write-Resultat 'le controle repond OK, avec la version et le .NET utilise' ($fini -and $p.ExitCode -eq 0 -and $r -match '^OK \d+(\.\d+)+ \| \.NET 10\.') "($r)"
  Write-Resultat 'le controle ne touche pas aux donnees (ni journal, ni fichier en plus)' ((Get-Item "$Donnees\journal.txt").Length -eq $tailleJournal -and @(Get-ChildItem $Donnees -File).Count -eq $nbFichiers)
  Remove-Item "$Travail\controle.txt" -Force -ErrorAction SilentlyContinue

  '--- les vrais fichiers du jeu ---'
  $apresVrais = @($VraiOff) + $VraisSpt | ForEach-Object { "$_=$(Get-Empreinte $_)" }
  Write-Resultat 'les vrais reglages du jeu et de SPT sur ce PC n''ont pas bouge' ((@($avantVrais) -join '|') -eq (@($apresVrais) -join '|')) "($(@($avantVrais).Count) fichier(s) compares)"
  $suite = Get-Suite
  Write-Resultat 'pas d''erreur imprevue' (-not (Test-Path "$Travail\app\erreur.txt") -and @($suite -split "`n" | Where-Object { $_ -match 'ERREUR' -and $_ -notmatch 'Le port \d+ de ce PC' }).Count -eq 0)
}
finally {
  Stop-Essai
  if ($script:Ecoute) { try { $script:Ecoute.Stop() } catch { } }
  try { [IO.File]::WriteAllText("$Travail\journal-reglages-auto.txt", (Get-Suite), $Enc) } catch { }   # le journal de cet essai, garde pour comprendre un controle rate
  Remove-Dossier $Faux; Remove-Dossier $Off; Remove-Dossier $Copies; Remove-Dossier "$Travail\logs-vides"
  foreach ($n in 'etat.json', 'config.json', 'journal.txt') { if (Test-Path "$Garde\$n") { Copy-Item "$Garde\$n" "$Donnees\$n" -Force } }
  Remove-Dossier $Garde
}

''
if ($script:Rates.Count -eq 0) { "TOUT EST BON : $($script:Bons) controles." ; exit 0 }
"$($script:Bons) bon(s), $($script:Rates.Count) RATE(S) :"
$script:Rates | ForEach-Object { "  - $_" }
exit 1
