# Essai de solidite de BarakTracker, sur une copie a part : fichiers abimes, arret force, port deja pris, demandes bizarres.
# Rien ici ne touche au vrai programme, a ses donnees, ni au jeu.
#
# Usage :
#   1. Compiler dans <Travail>\app :  dotnet build source\BarakTracker.csproj -c Release -o <Travail>\app
#   2. Avoir dans <Travail>\donnees les dossiers brut\ et cartes\ et les fichiers *_fr.json (copie de baraktracker\donnees)
#   3. powershell -File robustesse.ps1 -Travail <Travail>
# Le script finit par "TOUT EST BON" ou par la liste de ce qui a rate (code de sortie 1).
param(
  [Parameter(Mandatory)][string]$Travail,
  [int]$Port = 7433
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
$script:Bons = 0
$script:Rates = @()
$script:Proc = $null

function Write-Resultat([string]$nom, [bool]$ok, [string]$detail = '') {
  if ($ok) { $script:Bons++; "  bon   $nom" } else { $script:Rates += $nom; "  RATE  $nom  $detail" }
}
function Get-Journal { if (Test-Path "$D\journal.txt") { [IO.File]::ReadAllText("$D\journal.txt", [Text.Encoding]::UTF8) } else { '' } }
function Get-Nombre([string]$motif) { ([regex]::Matches((Get-Journal), $motif)).Count }
function Get-Brut($chemin) { (Invoke-WebRequest "$Url/$chemin" -UseBasicParsing -TimeoutSec 8).Content }
function Get-Etat { Get-Brut 'api/etat' | ConvertFrom-Json }
function Send-Brut($chemin, [string]$corps) {
  try { (Invoke-WebRequest "$Url/api/$chemin" -Method Post -ContentType 'application/json' -Body $corps -UseBasicParsing -TimeoutSec 8).StatusCode }
  catch { if ($_.Exception.Response) { [int]$_.Exception.Response.StatusCode } else { -1 } }
}
function Test-Json([string]$fichier) {
  try { $null = [IO.File]::ReadAllText($fichier, [Text.Encoding]::UTF8) | ConvertFrom-Json; $true } catch { $false }
}
function Start-Essai([switch]$SansAttendre) {
  $script:Proc = Start-Process $Exe -ArgumentList '--sans-navigateur', '--muet', '--port', $Port, '--captures', "`"$Travail\captures`"", '--journaux', "`"$Travail\logs`"" -WorkingDirectory "$Travail\app" -PassThru
  if ($SansAttendre) { return }
  foreach ($i in 1..80) { try { $e = Get-Etat; if ($e.mode) { return } } catch { }; Start-Sleep -Milliseconds 500 }
  throw "le programme d'essai ne repond pas sur le port $Port"
}
# Arret force : comme un plantage ou une coupure de courant. Seulement le programme que ce script a lance.
function Stop-Brutal {
  if ($script:Proc -and -not $script:Proc.HasExited) { Stop-Process -Id $script:Proc.Id -Force; $null = $script:Proc.WaitForExit(5000) }
  $script:Proc = $null
}
# Arret propre, par la page. Renvoie vrai si le programme s'est bien ferme tout seul.
function Stop-Propre {
  $null = Send-Brut 'quitter' '{}'
  $fini = $script:Proc.WaitForExit(12000)
  if (-not $fini) { Stop-Brutal }
  $script:Proc = $null
  $fini
}
function Reset-Donnees {
  New-Item -ItemType Directory -Force "$Travail\captures", "$Travail\logs" | Out-Null
  Remove-Item "$Travail\logs\*" -Recurse -Force -ErrorAction SilentlyContinue
  Get-ChildItem "$Travail\captures" -File | Remove-Item -Force -Confirm:$false
  Remove-Item "$D\journal.txt", "$Travail\app\erreur.txt", "$D\en-marche.txt", "$D\etat.json.bak", "$D\config.json.bak", "$D\etat.json.tmp", "$D\config.json.tmp" -Force -ErrorAction SilentlyContinue
  Get-ChildItem $D -Filter '*.illisible-*.json' -ErrorAction SilentlyContinue | Remove-Item -Force -Confirm:$false
  Remove-Item "$D\sauvegardes" -Recurse -Force -ErrorAction SilentlyContinue
  Copy-Item "$Ici\fixtures\etat.json", "$Ici\fixtures\config.json" "$D\" -Force
  $dossier = "$Travail\logs\log_2026.12.25_14-00-00_1.0.0.0"
  New-Item -ItemType Directory -Force $dossier | Out-Null
  Set-Content -Path "$dossier\2026.12.25_14-00-00_1.0.0.0 application_000.log" -Value ((Get-Date).AddHours(-1).ToString('yyyy-MM-dd HH:mm:ss.fff', [Globalization.CultureInfo]::InvariantCulture) + '|1.0.0.0|Info|application|Session mode: Pve') -Encoding utf8
}
# Les quetes vues par la page, sous une forme facile a comparer.
function Get-Quetes { $q = (Get-Etat).quetes; (($q.PSObject.Properties | Sort-Object Name | ForEach-Object { $_.Name + '=' + $_.Value }) -join ';') }

if (-not (Test-Path $Exe)) { throw "pas de programme dans $Travail\app" }
if (Get-Process TarkovSentinel -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq $Exe }) { throw "une copie d'essai tourne deja : ferme-la d'abord" }

try {
  # ---------- 1. Demarrage et arret propres ----------
  '1. Demarrage et arret propres'
  Reset-Donnees
  Start-Essai
  Write-Resultat 'le journal note le demarrage avec la version' ((Get-Nombre '=== Tarkov Sentinel \d+(\.\d+)+ d.marre \(port \d+, essai\) ===') -eq 1)
  Write-Resultat 'le fichier en-marche est pose' ((Test-Path "$D\en-marche.txt") -and ((Get-Content "$D\en-marche.txt" -Raw) -like "$($script:Proc.Id)|*"))
  Write-Resultat 'pas de fausse alerte au premier lancement' ((Get-Nombre 'ATTENTION') -eq 0)
  $reference = Get-Quetes
  Write-Resultat 'les quetes de depart sont lues' ($reference.Length -gt 100)

  # ---------- 2. Le controle "Tout est pret ?" ----------
  '2. Controle "Tout est pret ?"'
  $v = Get-Brut 'api/verification' | ConvertFrom-Json
  Write-Resultat 'le controle repond' (@('ok', 'attention', 'probleme') -contains $v.niveau)
  Write-Resultat 'au moins 10 points controles' ($v.lignes.Count -ge 10) "($($v.lignes.Count))"
  Write-Resultat 'chaque point a un niveau, un titre et un detail' (@($v.lignes | Where-Object { -not $_.n -or -not $_.t -or -not $_.d }).Count -eq 0)
  Write-Resultat 'chaque point a regler dit quoi faire' (@($v.lignes | Where-Object { $_.n -ne 'ok' -and -not $_.f }).Count -eq 0)
  $e = Get-Etat
  Write-Resultat 'la page recoit la version et le nombre de problemes' ($e.diag.version -eq $v.version -and $e.diag.soucis -eq $v.problemes)
  "     niveau : $($v.niveau), $($v.problemes) probleme(s), $($v.attentions) point(s) a regarder"

  # ---------- 3. Demandes bizarres ----------
  '3. Demandes bizarres'
  $r = Invoke-WebRequest "$Url/" -UseBasicParsing -TimeoutSec 8
  Write-Resultat 'en-tetes de protection sur la page' ($r.Headers['X-Content-Type-Options'] -eq 'nosniff' -and $r.Headers['X-Frame-Options'] -eq 'DENY')
  $r = Invoke-WebRequest "$Url/api/etat" -UseBasicParsing -TimeoutSec 8
  Write-Resultat 'en-tetes de protection sur les donnees' ($r.Headers['X-Content-Type-Options'] -eq 'nosniff')
  # Une vraie reponse est attendue (entre 200 et 499) : pas de reponse du tout (-1), c'est un programme plante ou bloque.
  $code = Send-Brut 'cle' '{ceci nest pas du json'
  Write-Resultat 'demande mal ecrite : pas de plantage' ($code -ge 200 -and $code -lt 500) "(code $code)"
  $code = Send-Brut 'cle' ''
  Write-Resultat 'demande vide : pas de plantage' ($code -ge 200 -and $code -lt 500) "(code $code)"
  $code = Send-Brut 'cle' ('{"id":"' + ('x' * 100000) + '","a":true}')
  Write-Resultat 'demande de 100 Ko : ignoree' ($code -ge 200 -and $code -lt 500) "(code $code)"
  $code = Send-Brut 'cle' ('{"id":"' + ('x' * 400000) + '","a":true}')
  Write-Resultat 'demande de 400 Ko : refusee sans plantage' ($code -ne 500) "(code $code)"
  Write-Resultat 'les quetes n''ont pas bouge' ((Get-Quetes) -eq $reference)
  foreach ($i in 1..35) { $null = Send-Brut 'erreur-page' ('{"texte":"essai de solidite ' + $i + ' ' + ('y' * 600) + '"}') }
  Start-Sleep -Milliseconds 400
  $notees = Get-Nombre 'ERREUR \(page, [^)]*\) : essai de solidite'
  Write-Resultat 'les erreurs de la page vont au journal, 30 au plus' ($notees -eq 30) "($notees)"
  $longue = ((Get-Journal) -split "`n" | Where-Object { $_ -match 'essai de solidite 1 ' } | Select-Object -First 1)
  Write-Resultat 'une erreur trop longue est coupee' ($longue.Length -gt 100 -and $longue.Length -lt 480) "($($longue.Length) caracteres)"
  $h = try { (Invoke-WebRequest "$Url/api/etat" -UseBasicParsing -TimeoutSec 8 -Headers @{ Host = 'exemple.invalid' }).StatusCode } catch { if ($_.Exception.Response) { [int]$_.Exception.Response.StatusCode } else { -1 } }
  Write-Resultat 'un autre site ne peut pas interroger le programme' ($h -eq 403) "(code $h)"

  # ---------- 4. Arret propre ----------
  '4. Arret propre'
  $null = Send-Brut 'cle' '{"id":"5ad5cfbd86f7742c825d6104","a":true}'   # un changement, pour qu'il y ait quelque chose a enregistrer
  Start-Sleep -Milliseconds 300
  $apresChangement = (Get-Etat).cles | ConvertTo-Json -Compress -Depth 5
  Write-Resultat 'le programme se ferme tout seul' (Stop-Propre)
  Write-Resultat 'le journal dit pourquoi il s''est arrete' ((Get-Nombre "=== Tarkov Sentinel s'arr.te : tu as choisi . Quitter . dans les r.glages ===") -eq 1)
  Write-Resultat 'le fichier en-marche est retire' (-not (Test-Path "$D\en-marche.txt"))
  Write-Resultat 'etat.json est entier' (Test-Json "$D\etat.json")
  Write-Resultat 'la copie d''avant (etat.json.bak) existe et se lit' ((Test-Path "$D\etat.json.bak") -and (Test-Json "$D\etat.json.bak"))
  Write-Resultat 'aucun fichier a moitie ecrit ne traine' (-not (Test-Path "$D\etat.json.tmp") -and -not (Test-Path "$D\config.json.tmp"))
  Start-Essai
  Write-Resultat 'relance apres un arret propre : pas d''alerte' ((Get-Nombre "ne s'est pas arr.t. proprement") -eq 0)
  Write-Resultat 'le dernier changement est bien revenu' (((Get-Etat).cles | ConvertTo-Json -Compress -Depth 5) -eq $apresChangement)

  # ---------- 5. Arret force ----------
  '5. Arret force (comme un plantage ou une coupure de courant)'
  Stop-Brutal
  Write-Resultat 'le fichier en-marche reste apres un arret force' (Test-Path "$D\en-marche.txt")
  Start-Essai
  Write-Resultat 'le journal le signale au lancement suivant' ((Get-Nombre "ne s'est pas arr.t. proprement") -eq 1)
  $v = Get-Brut 'api/verification' | ConvertFrom-Json
  Write-Resultat 'le controle le dit aussi, sans en faire un probleme' ($v.lignes[0].n -eq 'attention' -and $v.problemes -eq 0)
  $bonnes = Get-Quetes
  Stop-Brutal

  # ---------- 6. etat.json abime : reprise depuis la copie d'avant ----------
  '6. Fichier de quetes abime'
  $bon = [IO.File]::ReadAllText("$D\etat.json", [Text.Encoding]::UTF8)
  [IO.File]::WriteAllText("$D\etat.json", $bon.Substring(0, [int]($bon.Length / 2)), $Enc)   # coupe au milieu
  Start-Essai
  Write-Resultat 'coupe au milieu : repris depuis etat.json.bak' ((Get-Nombre 'ATTENTION : etat\.json illisible .*Repris depuis etat\.json\.bak') -eq 1)
  Write-Resultat 'les quetes sont toutes la' ((Get-Quetes) -eq $bonnes)
  Write-Resultat 'le fichier abime est garde de cote' (@(Get-ChildItem $D -Filter 'etat.illisible-*.json').Count -eq 1)
  Write-Resultat 'la page est prevenue' ((Get-Etat).diag.reprise -match 'ab.m')
  Start-Sleep -Milliseconds 500
  Write-Resultat 'un bon etat.json est reecrit tout de suite' (Test-Json "$D\etat.json")
  Stop-Brutal

  # vide (0 octet) et copie d'avant abimee aussi : il reste la sauvegarde du jour
  Get-ChildItem $D -Filter 'etat.illisible-*.json' | Remove-Item -Force -Confirm:$false
  [IO.File]::WriteAllBytes("$D\etat.json", (New-Object byte[] 0))
  [IO.File]::WriteAllBytes("$D\etat.json.bak", (New-Object byte[] 4096))   # que des zeros, comme apres une coupure de courant
  $jour = @(Get-ChildItem "$D\sauvegardes" -Filter 'etat-????-??-??.json' -ErrorAction SilentlyContinue)
  Write-Resultat 'une sauvegarde du jour existe' ($jour.Count -ge 1)
  Start-Essai
  Write-Resultat 'vide + copie abimee : repris depuis la sauvegarde du jour' ((Get-Nombre 'Repris depuis etat-\d{4}-\d{2}-\d{2}\.json') -eq 1)
  Write-Resultat 'les quetes de la sauvegarde sont la' ((Get-Quetes) -eq $reference)
  Write-Resultat 'la sauvegarde du jour n''a pas ete remplacee par le fichier abime' (Test-Json $jour[0].FullName)
  Stop-Brutal

  # plus rien de lisible nulle part : depart de zero, sans plantage, et le fichier abime est garde
  Get-ChildItem $D -Filter 'etat.illisible-*.json' | Remove-Item -Force -Confirm:$false
  Remove-Item "$D\sauvegardes" -Recurse -Force
  [IO.File]::WriteAllText("$D\etat.json", 'null', $Enc)
  [IO.File]::WriteAllText("$D\etat.json.bak", '{"Quetes": {"Pve": {', $Enc)
  Start-Essai
  Write-Resultat 'rien de lisible : le programme demarre quand meme' ((Get-Nombre 'aucune copie lisible : d.part de z.ro') -eq 1)
  Write-Resultat 'le fichier abime est garde de cote' (@(Get-ChildItem $D -Filter 'etat.illisible-*.json').Count -eq 1)
  Write-Resultat 'pas d''erreur imprevue' ((Get-Nombre 'ERREUR IMPR') -eq 0 -and -not (Test-Path "$Travail\app\erreur.txt"))
  Stop-Brutal

  # ---------- 7. config.json abime ou farfelu ----------
  '7. Fichier de reglages abime'
  Reset-Donnees
  Start-Essai
  $null = Send-Brut 'reglages' '{"bipSecondes":90}'
  Start-Sleep -Milliseconds 300
  $null = Send-Brut 'reglages' '{"bipSecondes":120}'      # deux ecritures : la copie d'avant contient 90
  Start-Sleep -Milliseconds 300
  $null = Stop-Propre
  Write-Resultat 'la copie d''avant des reglages existe' ((Test-Path "$D\config.json.bak") -and (Test-Json "$D\config.json.bak"))
  [IO.File]::WriteAllText("$D\config.json", '{ "Port": 7431, "Tele', $Enc)
  Start-Essai
  Write-Resultat 'reglages abimes : repris depuis la copie d''avant' ((Get-Nombre 'ATTENTION : config\.json illisible .*repris depuis la copie') -eq 1)
  Write-Resultat 'le fichier abime est garde de cote' (@(Get-ChildItem $D -Filter 'config.illisible-*.json').Count -eq 1)
  Write-Resultat 'un bon config.json est reecrit' (Test-Json "$D\config.json")
  $null = Stop-Propre
  $c = [IO.File]::ReadAllText("$D\config.json", [Text.Encoding]::UTF8) | ConvertFrom-Json
  Write-Resultat 'apres une reprise, par prudence : plus de reglage automatique de la touche, plus d''effacement pour de bon' ($c.ReglerCapture -eq $false -and $c.CapturesDefinitif -eq $false -and (Get-Nombre 'Par prudence, deux r.glages sont coup.s') -eq 1)
  $c.BipSecondes = 3; $c.Port = 99999; $c.CapturesMaxMo = -5; $c.DevantTaille = 'geant'; $c.ToucheDevant = 'ToucheQuiNexistePas'; $c.Niveau = 500
  [IO.File]::WriteAllText("$D\config.json", ($c | ConvertTo-Json -Depth 5), $Enc)
  Start-Essai
  $null = Send-Brut 'reglages' '{"bip":false}'             # fait reecrire le fichier, avec les valeurs corrigees
  Start-Sleep -Milliseconds 400
  $null = Stop-Propre
  $c = [IO.File]::ReadAllText("$D\config.json", [Text.Encoding]::UTF8) | ConvertFrom-Json
  Write-Resultat 'valeurs impossibles remises dans les limites' ($c.BipSecondes -ge 20 -and $c.Port -eq 7420 -and $c.CapturesMaxMo -ge 0 -and $c.DevantTaille -eq 'grand' -and $c.ToucheDevant -eq '' -and $c.Niveau -eq 0) "(bip $($c.BipSecondes), port $($c.Port), max $($c.CapturesMaxMo), taille $($c.DevantTaille), touche '$($c.ToucheDevant)', niveau $($c.Niveau))"

  # ---------- 7 bis. Un fichier que le joueur peut modifier, mal ecrit (une virgule oubliee) ----------
  '7 bis. Fichier modifiable mal ecrit'
  $lieux = [IO.File]::ReadAllBytes("$D\lieux_fr.json"); $sortiesFr = [IO.File]::ReadAllBytes("$D\sorties_fr.json")
  try {
    [IO.File]::WriteAllText("$D\lieux_fr.json", '{ "Dorms": "Dortoirs" "Gas Station": "Station" }', $Enc)
    [IO.File]::WriteAllText("$D\sorties_fr.json", '[ 1, 2 ]', $Enc)
    Start-Essai
    Write-Resultat 'lieux_fr.json et sorties_fr.json mal ecrits : le programme demarre quand meme' ([bool](Get-Etat).mode)
    Write-Resultat 'il le dit au journal, pour chacun des deux fichiers' ((Get-Nombre 'ATTENTION : lieux_fr\.json ne se lit pas') -ge 1 -and (Get-Nombre 'ATTENTION : sorties_fr\.json ne se lit pas') -ge 1)
    Write-Resultat 'pas d''erreur imprevue' ((Get-Nombre 'ERREUR IMPR') -eq 0 -and -not (Test-Path "$Travail\app\erreur.txt"))
    $null = Stop-Propre
  }
  finally { [IO.File]::WriteAllBytes("$D\lieux_fr.json", $lieux); [IO.File]::WriteAllBytes("$D\sorties_fr.json", $sortiesFr) }

  # ---------- 8. Port deja pris par un autre programme ----------
  '8. Port deja pris'
  Reset-Donnees
  $ecoute = New-Object System.Net.Sockets.TcpListener([System.Net.IPAddress]::Loopback, $Port)
  $ecoute.Start()
  try {
    Start-Essai -SansAttendre
    $fini = $script:Proc.WaitForExit(20000)
    Write-Resultat 'le programme renonce tout seul, sans rester bloque' $fini
    if (-not $fini) { Stop-Brutal }
    $script:Proc = $null
  } finally { $ecoute.Stop() }
  $err = if (Test-Path "$Travail\app\erreur.txt") { [IO.File]::ReadAllText("$Travail\app\erreur.txt", [Text.Encoding]::UTF8) } else { '' }
  Write-Resultat 'le message dit que le port est deja utilise' ($err -match "Le port $Port de ce PC est d.j. utilis.")
  Write-Resultat 'le journal note le demarrage impossible' ((Get-Nombre "=== Tarkov Sentinel s'arr.te : d.marrage impossible") -eq 1)
  Write-Resultat 'pas de fichier en-marche laisse derriere' (-not (Test-Path "$D\en-marche.txt"))
  Remove-Item "$Travail\app\erreur.txt" -Force -ErrorAction SilentlyContinue
  Start-Essai
  Write-Resultat 'le port libere, il redemarre normalement' ((Get-Nombre "ne s'est pas arr.t. proprement") -eq 0 -and (Get-Etat).mode -eq 'Pve')
  $null = Stop-Propre

  # ---------- 9. Captures au nom inhabituel ----------
  '9. Captures au nom inhabituel'
  Reset-Donnees
  Start-Essai
  # On attend que le programme ait fait son premier tour du dossier : ce qui arrive ensuite compte comme une nouvelle capture.
  foreach ($i in 1..40) { if ((Get-Etat).diag.captures -like 'Captures surveill*') { break }; Start-Sleep -Milliseconds 500 }
  Start-Sleep -Milliseconds 1500
  function Add-Image([string]$nom) { Copy-Item -LiteralPath "$Ici\fixtures\capture.png" -Destination "$Travail\captures\$nom" }
  function Wait-Diag([scriptblock]$test) { foreach ($i in 1..30) { if (& $test (Get-Etat).diag) { return $true }; Start-Sleep -Milliseconds 500 }; $false }
  $quand = (Get-Date).ToString('yyyy-MM-dd[HH-mm]')
  Add-Image "${quand}_2.01 (0).png"                # nom vu pour de vrai le 28/12/2026 : le jeu n'avait pas ecrit la position
  Write-Resultat 'capture sans position : lue comme une capture de menu' (Wait-Diag { param($d) $d.taches -like 'Capture *' })
  Write-Resultat 'pas de message "nom pas compris" pour elle' ((Get-Etat).diag.inconnu -eq '' -and (Get-Nombre 'capture : nom pas compris') -eq 0)
  Add-Image 'photo de vacances.png'
  Write-Resultat 'nom vraiment inconnu : la page est prevenue' (Wait-Diag { param($d) $d.inconnu -eq 'photo de vacances.png' })
  Write-Resultat 'le journal le note, une seule fois' ((Get-Nombre 'capture : nom pas compris : photo de vacances\.png') -eq 1)
  Add-Image "${quand}_10.00, 2.00, -30.00_0.00000, 0.70711, 0.00000, 0.70711_5.00 (1).png"
  Write-Resultat 'une capture comprise ensuite retire le message' (Wait-Diag { param($d) $d.inconnu -eq '' })
  Write-Resultat 'pas d''erreur imprevue' ((Get-Nombre 'ERREUR IMPR') -eq 0 -and -not (Test-Path "$Travail\app\erreur.txt"))
  $null = Stop-Propre
}
finally { Stop-Brutal }

''
if ($script:Rates.Count -eq 0) { "TOUT EST BON : $($script:Bons) controles." ; exit 0 }
"$($script:Bons) bon(s), $($script:Rates.Count) RATE(S) :"
$script:Rates | ForEach-Object { "  - $_" }
exit 1
