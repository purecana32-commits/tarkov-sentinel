# Essai de l'installateur (TarkovSentinel-Setup) : installer, lancer, mettre a jour, revenir en arriere, .NET a part, desinstaller.
#
# Tout se passe dans un dossier d'essai et une cle de registre d'essai (option /racine-essai de l'installateur) :
# le vrai Bureau, le vrai menu Demarrer et la vraie liste des applications ne sont pas touches. Rien n'est telecharge sur Internet :
# le "serveur de Microsoft" est joue par un petit serveur sur ce PC, qui sert des archives faites avec le .NET deja present ici.
#
#   powershell -ExecutionPolicy Bypass -File essais\installateur.ps1 -Setup <...Setup-1.5.exe> -SetupAbime <...ABIME-ESSAI.exe> -Travail <dossier d'essai> -Donnees <copie de donnees>
#
# -Donnees : un dossier avec brut\, cartes\ et les fichiers *_fr.json (pour que le programme installe demarre sans Internet).
param(
  [Parameter(Mandatory)][string]$Setup,
  [string]$SetupAbime,
  [Parameter(Mandatory)][string]$Travail,
  [Parameter(Mandatory)][string]$Donnees,
  [int]$Port = 7461,
  [int]$PortServeur = 7462,
  [switch]$SansDotnet     # saute la partie ".NET a part" (la plus longue)
)
$ErrorActionPreference = 'Stop'
# Garde-fous, avant toute chose. Ces essais remettent a zero les donnees du dossier -Travail : jamais pendant que le jeu
# tourne, et jamais dans un Tarkov Sentinel installe pour de vrai. Le chemin est mis au propre (ni "\" a la fin, ni chemin relatif),
# sinon les controles "est-ce bien mon programme d'essai ?" ne reconnaissent plus rien.
if (@(Get-Process | Where-Object { $_.ProcessName -eq 'EscapeFromTarkov' }).Count -gt 0) { throw 'Le jeu est ouvert : pas d''essai pendant que le jeu tourne.' }
$Travail = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Travail).TrimEnd('\')
if ($Travail.Length -lt 4) { throw '-Travail ne peut pas etre la racine d''un disque.' }
if ((Test-Path -LiteralPath "$Travail\Desinstaller.exe") -or (Test-Path -LiteralPath "$Travail\installation.txt") -or $Travail -like "$env:LOCALAPPDATA\Programs\*") { throw "-Travail est un Tarkov Sentinel installe pour de vrai : pas d'essai dedans ($Travail)" }
$script:Bons = 0; $script:Rates = New-Object System.Collections.Generic.List[string]
function Write-Resultat([string]$quoi, $ok, [string]$detail = '') {
  if ($ok) { $script:Bons++; "    bon   $quoi  $detail" } else { $script:Rates.Add($quoi); "    RATE  $quoi  $detail" }
}
if (@(Get-Process | Where-Object { $_.ProcessName -eq 'EscapeFromTarkov' }).Count -gt 0) { throw 'Le jeu est ouvert : pas d''essai pendant que le jeu tourne.' }

$R = "$Travail\pc"                                    # le faux PC : Programs, Bureau, MenuDemarrer
$Dossier = "$R\Programs\TarkovSentinel"
$Exe = "$Dossier\app\TarkovSentinel.exe"
$Cle = 'HKCU:\Software\TarkovSentinel-Essai'
$Url = "http://127.0.0.1:$Port"
$Enc = New-Object Text.UTF8Encoding($false)
$script:Serveur = $null; $script:Proc = $null

function Invoke-Setup([string]$fichier, [string[]]$arguments, [int]$attente = 180) {
  $a = @($arguments) + @('/racine-essai', "`"$R`"")
  $p = Start-Process -FilePath $fichier -ArgumentList $a -PassThru
  if (-not $p.WaitForExit($attente * 1000)) { try { Stop-Process -Id $p.Id -Force } catch { }; return 999 }
  return $p.ExitCode
}
function Get-Texte([string]$f) { if (Test-Path -LiteralPath $f) { [IO.File]::ReadAllText($f, [Text.Encoding]::UTF8) } else { '' } }
function Get-Empreinte([string]$f) { if (Test-Path -LiteralPath $f) { (Get-FileHash -LiteralPath $f -Algorithm SHA256).Hash } else { '' } }
function Get-CibleLien([string]$lien) { try { (New-Object -ComObject WScript.Shell).CreateShortcut($lien).TargetPath } catch { '' } }
function Get-Installes { @(Get-Process -Name TarkovSentinel -ErrorAction SilentlyContinue | Where-Object { $_.Path -like "$Dossier\*" }) }
function Stop-Installes { foreach ($p in Get-Installes) { try { Stop-Process -Id $p.Id -Force; $null = $p.WaitForExit(5000) } catch { } } }
function Start-Installe {
  # Le programme installe, lance comme un essai (aucune fenetre, pas de vrai jeu regarde) sur ses propres donnees.
  New-Item -ItemType Directory -Force "$Travail\captures", "$Travail\logs" | Out-Null
  $script:Proc = Start-Process $Exe -ArgumentList '--sans-navigateur', '--muet', '--port', $Port, '--captures', "`"$Travail\captures`"", '--journaux', "`"$Travail\logs`"" -WorkingDirectory "$Dossier\app" -PassThru
  foreach ($i in 1..80) { try { $e = Invoke-RestMethod "$Url/api/etat" -TimeoutSec 3; if ($e.mode) { return $true } } catch { }; Start-Sleep -Milliseconds 500 }
  return $false
}
function Remove-Tout {
  Stop-Installes
  if (Test-Path $R) { Remove-Item $R -Recurse -Force }
  if (Test-Path $Cle) { Remove-Item $Cle -Recurse -Force }
}

try {
  Remove-Tout
  New-Item -ItemType Directory -Force $Travail, $R | Out-Null

  # ---------- 1. Premiere installation ----------
  '1. Premiere installation (le .NET de Windows convient : rien a telecharger)'
  $code = Invoke-Setup $Setup @('/silencieux', '/sans-lancer', '/journal', "`"$Travail\j1.txt`"")
  $j = Get-Texte "$Travail\j1.txt"
  Write-Resultat 'l''installation reussit' ($code -eq 0) "(code $code)"
  Write-Resultat 'le programme est pose' (Test-Path $Exe)
  Write-Resultat 'le controle de demarrage a reussi' ($j -match 'Controle de demarrage : OK ')
  Write-Resultat 'aucun .NET telecharge quand celui de Windows convient' (($j -match 'celui de Windows convient') -and -not (Test-Path "$Dossier\dotnet"))
  Write-Resultat 'rien de provisoire laisse' (-not (Test-Path "$Dossier\app.nouveau") -and -not (Test-Path "$Dossier\app.precedent") -and -not (Test-Path "$Dossier\telechargement") -and -not (Test-Path "$Dossier\controle.txt"))
  Write-Resultat 'reglages de depart : la touche de capture se regle toute seule' ((Get-Texte "$Dossier\donnees\config.json") -match '"ReglerCapture"\s*:\s*true')
  Write-Resultat 'raccourci du menu Demarrer, vers le programme' ((Get-CibleLien "$R\MenuDemarrer\Tarkov Sentinel.lnk") -eq $Exe)
  Write-Resultat 'raccourci du Bureau, vers le programme' ((Get-CibleLien "$R\Bureau\Tarkov Sentinel.lnk") -eq $Exe)
  $k = Get-ItemProperty "$Cle\Uninstall\TarkovSentinel" -ErrorAction SilentlyContinue
  Write-Resultat 'inscrit dans les applications installees' ($k -and $k.DisplayName -eq 'Tarkov Sentinel' -and $k.DisplayVersion -and $k.UninstallString -match 'Desinstaller\.exe" /desinstaller' -and $k.InstallLocation -eq $Dossier) "(version $($k.DisplayVersion), $($k.EstimatedSize) Ko)"
  Write-Resultat 'pas de lancement avec Windows si on ne le demande pas' (-not (Get-ItemProperty "$Cle\Run" -ErrorAction SilentlyContinue).TarkovSentinel)
  Write-Resultat 'le desinstalleur est pose' (Test-Path "$Dossier\Desinstaller.exe")
  Write-Resultat 'le compte rendu de l''installation est garde' ((Get-Texte "$Dossier\installation.txt") -match '=== Termine ===')
  Write-Resultat 'rien d''autre dans le dossier que le programme, ses donnees et le desinstalleur' (@(Get-ChildItem $Dossier | Where-Object { $_.Name -notin 'app', 'donnees', 'Desinstaller.exe', 'installation.txt' }).Count -eq 0) "($((Get-ChildItem $Dossier | ForEach-Object Name) -join ', '))"

  # ---------- 2. Le programme installe marche ----------
  '2. Le programme installe demarre et range ses donnees a cote de lui'
  foreach ($d in 'brut', 'cartes') { Copy-Item "$Donnees\$d" "$Dossier\donnees\$d" -Recurse -Force }
  Get-ChildItem $Donnees -Filter *_fr.json | ForEach-Object { Copy-Item $_.FullName "$Dossier\donnees" -Force }
  $pret = Start-Installe
  Write-Resultat 'il demarre' $pret
  if ($pret) {
    $null = Invoke-RestMethod "$Url/api/reglages" -Method Post -Body '{"bipSecondes":120}' -ContentType 'application/json'
    Start-Sleep -Milliseconds 600
    Write-Resultat 'ses donnees sont dans le dossier donnees de l''installation (pas dans app)' ((Test-Path "$Dossier\donnees\journal.txt") -and -not (Test-Path "$Dossier\app\donnees"))
    Write-Resultat 'le journal porte le nouveau nom et la version' ((Get-Texte "$Dossier\donnees\journal.txt") -match '=== Tarkov Sentinel \d+(\.\d+)+ d.marre')
    Write-Resultat 'un reglage change est bien enregistre' ((Get-Texte "$Dossier\donnees\config.json") -match '"BipSecondes"\s*:\s*120')
  }

  # ---------- 3. Mise a jour pendant que le programme tourne ----------
  '3. Mise a jour : le programme est ferme proprement, les donnees sont gardees'
  $avantCfg = Get-Texte "$Dossier\donnees\config.json"
  Set-Content -LiteralPath "$Dossier\donnees\temoin.txt" -Value 'mes donnees' -Encoding ascii
  $code = Invoke-Setup $Setup @('/silencieux', '/sans-lancer', '/avec-windows', '/journal', "`"$Travail\j3.txt`"")
  $j = Get-Texte "$Travail\j3.txt"
  Write-Resultat 'la mise a jour reussit' ($code -eq 0) "(code $code)"
  Write-Resultat 'elle a reconnu une mise a jour' ($j -match 'Deja installe .* mise a jour')
  Write-Resultat 'le programme a ete ferme par une demande polie, pas de force' (($j -match 'demande de fermeture envoyee') -and ($j -notmatch 'arrete de force') -and (Get-Installes).Count -eq 0)
  Write-Resultat 'le journal du programme note une fermeture propre' ((Get-Texte "$Dossier\donnees\journal.txt") -match "s'arr.te : tu as choisi . Quitter .")
  Write-Resultat 'les reglages sont intacts' ((Get-Texte "$Dossier\donnees\config.json") -eq $avantCfg)
  Write-Resultat 'les donnees sont intactes' ((Get-Texte "$Dossier\donnees\temoin.txt") -match 'mes donnees' -and (Test-Path "$Dossier\donnees\brut"))
  Write-Resultat 'une copie des reglages est faite avant la mise a jour' (@(Get-ChildItem "$Dossier\donnees\sauvegardes" -Directory -Filter 'avant-*' -ErrorAction SilentlyContinue).Count -ge 1)
  Write-Resultat 'l''ancienne version mise de cote est retiree a la fin' (-not (Test-Path "$Dossier\app.precedent") -and -not (Test-Path "$Dossier\app.nouveau"))
  Write-Resultat 'lancement avec Windows demande : inscrit, sans ouvrir la carte' ("$((Get-ItemProperty "$Cle\Run" -ErrorAction SilentlyContinue).TarkovSentinel)" -match 'TarkovSentinel\.exe" --au-demarrage')

  # ---------- 4. Une mise a jour qui rate : retour a la version d'avant ----------
  if ($SetupAbime) {
    '4. Mise a jour avec un programme qui ne demarre pas : retour en arriere'
    $avantExe = Get-Empreinte "$Dossier\app\TarkovSentinel.dll"
    $code = Invoke-Setup $SetupAbime @('/silencieux', '/sans-lancer', '/journal', "`"$Travail\j4.txt`"")
    $j = Get-Texte "$Travail\j4.txt"
    Write-Resultat 'l''installateur dit que ca a rate' ($code -eq 1) "(code $code)"
    Write-Resultat 'il dit pourquoi' ($j -match 'ECHEC : Le programme est pos., mais il ne d.marre pas')
    Write-Resultat 'la version d''avant est remise' (($j -match 'Retour en arriere : la version d.avant est remise') -and (Test-Path "$Dossier\app\web\index.html") -and (Get-Empreinte "$Dossier\app\TarkovSentinel.dll") -eq $avantExe)
    Write-Resultat 'les donnees n''ont pas bouge' ((Get-Texte "$Dossier\donnees\temoin.txt") -match 'mes donnees' -and (Get-Texte "$Dossier\donnees\config.json") -eq $avantCfg)
    Write-Resultat 'rien de provisoire laisse' (-not (Test-Path "$Dossier\app.nouveau") -and -not (Test-Path "$Dossier\app.precedent"))
    Write-Resultat 'apres le retour en arriere, le programme redemarre' (Start-Installe)
    Stop-Installes
    # Le programme a dit lui-meme pourquoi il ne demarre pas (sa page manque) : le .NET marche, il n'y a rien a telecharger.
    Write-Resultat 'pas de telechargement de .NET quand la panne ne vient pas de .NET' (($j -notmatch 'je pose un \.NET a part') -and -not (Test-Path "$Dossier\dotnet"))
  }

  # ---------- 4 bis. Reparer une installation abimee ----------
  '4 bis. Le fichier du programme a disparu (retire par un antivirus, par exemple) : relancer le Setup repare'
  Stop-Installes
  Remove-Item -LiteralPath $Exe -Force
  $code = Invoke-Setup $Setup @('/silencieux', '/sans-lancer', '/journal', "`"$Travail\j4b.txt`"")
  $j = Get-Texte "$Travail\j4b.txt"
  Write-Resultat 'la reparation reussit' ($code -eq 0 -and (Test-Path $Exe)) "(code $code)"
  Write-Resultat 'elle est traitee comme une mise a jour (rien de desinscrit)' (($j -match 'Deja installe .* mise a jour') -and (Test-Path "$Cle\Uninstall\TarkovSentinel") -and (Test-Path "$Dossier\Desinstaller.exe"))
  Write-Resultat 'les donnees sont intactes' ((Get-Texte "$Dossier\donnees\temoin.txt") -match 'mes donnees' -and (Get-Texte "$Dossier\donnees\config.json") -eq $avantCfg)
  Write-Resultat 'rien de provisoire laisse' (-not (Test-Path "$Dossier\app.nouveau") -and -not (Test-Path "$Dossier\app.precedent"))

  # ---------- 4 ter. Des donnees rangees dans le dossier du programme ----------
  '4 ter. Donnees rangees dans app\donnees (le dossier donnees d''a cote a ete enleve a la main) : une mise a jour les garde'
  Move-Item -LiteralPath "$Dossier\donnees" -Destination "$Dossier\app\donnees"
  $code = Invoke-Setup $Setup @('/silencieux', '/sans-lancer', '/journal', "`"$Travail\j4c.txt`"")
  $j = Get-Texte "$Travail\j4c.txt"
  Write-Resultat 'la mise a jour reussit' ($code -eq 0) "(code $code)"
  Write-Resultat 'les donnees sont remises a leur place avant tout' (($j -match 'Donnees trouvees dans app\\donnees') -and (Test-Path "$Dossier\donnees\brut") -and -not (Test-Path "$Dossier\app\donnees"))
  Write-Resultat 'rien n''est perdu : les reglages et le fichier temoin sont la' ((Get-Texte "$Dossier\donnees\temoin.txt") -match 'mes donnees' -and (Get-Texte "$Dossier\donnees\config.json") -eq $avantCfg)

  # ---------- 5. Desinstallation complete ----------
  '5. Desinstallation'
  # Un fichier a toi qui porte le meme nom que notre raccourci du Bureau, mais qui pointe ailleurs : il ne doit pas etre efface.
  Remove-Item "$R\Bureau\Tarkov Sentinel.lnk" -Force
  $w = New-Object -ComObject WScript.Shell; $l = $w.CreateShortcut("$R\Bureau\Tarkov Sentinel.lnk"); $l.TargetPath = "$env:WINDIR\notepad.exe"; $l.Save()
  $pret = Start-Installe
  $avantTemp = @(Get-ChildItem $env:TEMP -Filter 'TarkovSentinel-desinstallation-*.exe' -ErrorAction SilentlyContinue).Count
  $p = Start-Process "$Dossier\Desinstaller.exe" -ArgumentList '/desinstaller', '/silencieux', '/racine-essai', "`"$R`"", '/journal', "`"$Travail\j5.txt`"" -PassThru
  $null = $p.WaitForExit(30000)
  foreach ($i in 1..80) { if (-not (Test-Path $Dossier) -and (Test-Path "$Travail\j5.txt")) { break }; Start-Sleep -Milliseconds 500 }
  Start-Sleep -Seconds 5
  $j = Get-Texte "$Travail\j5.txt"
  Write-Resultat 'le programme qui tournait a ete ferme' ($pret -and (Get-Installes).Count -eq 0)
  Write-Resultat 'le dossier du programme a disparu (programme, donnees, sauvegardes, journaux)' (-not (Test-Path $Dossier))
  Write-Resultat 'le raccourci du menu Demarrer a disparu' (-not (Test-Path "$R\MenuDemarrer\Tarkov Sentinel.lnk"))
  Write-Resultat 'un raccourci du meme nom qui pointe ailleurs est laisse' ((Test-Path "$R\Bureau\Tarkov Sentinel.lnk") -and ($j -match 'Raccourci laisse'))
  Write-Resultat 'l''inscription dans Windows et le lancement avec Windows ont disparu' (-not (Test-Path $Cle))
  Write-Resultat 'le compte rendu dit que tout est enleve' ($j -match '=== Tout est enleve ===')
  Write-Resultat 'la copie temporaire du desinstalleur s''est effacee' (@(Get-ChildItem $env:TEMP -Filter 'TarkovSentinel-desinstallation-*.exe' -ErrorAction SilentlyContinue).Count -le $avantTemp)
  Remove-Item "$R\Bureau\Tarkov Sentinel.lnk" -Force -ErrorAction SilentlyContinue

  # ---------- 6. Garde-fous ----------
  '6. Garde-fous'
  # Un dossier qui n'est pas le notre : le desinstalleur ne doit rien y effacer.
  New-Item -ItemType Directory -Force "$Travail\autre\TarkovSentinel\donnees" | Out-Null
  Set-Content -LiteralPath "$Travail\autre\TarkovSentinel\donnees\a-garder.txt" -Value 'x' -Encoding ascii
  $code = Invoke-Setup $Setup @('/suite', "`"$Travail\autre\TarkovSentinel`"", '/silencieux', '/journal', "`"$Travail\j6.txt`"")
  Write-Resultat 'le desinstalleur refuse un dossier qui n''est pas celui du programme' ($code -eq 1 -and (Test-Path "$Travail\autre\TarkovSentinel\donnees\a-garder.txt")) "(code $code)"
  # Un fichier d'installation abime pendant le telechargement : il le dit et ne pose rien.
  $copie = "$Travail\Setup-abime-en-route.exe"
  $o = [IO.File]::ReadAllBytes($Setup)
  # La fin de l'archive rangee dans le fichier (marque PK 05 06) : on change un octet juste avant.
  $pk = -1; for ($i = $o.Length - 22; $i -gt 0; $i--) { if ($o[$i] -eq 0x50 -and $o[$i + 1] -eq 0x4B -and $o[$i + 2] -eq 5 -and $o[$i + 3] -eq 6) { $pk = $i; break } }
  $o[$pk - 60] = $o[$pk - 60] -bxor 0xFF
  [IO.File]::WriteAllBytes($copie, $o)
  $code = Invoke-Setup $copie @('/silencieux', '/sans-lancer', '/journal', "`"$Travail\j6b.txt`"")
  Write-Resultat 'un fichier d''installation abime est refuse, et rien n''est pose' ($pk -gt 0 -and $code -eq 1 -and (Get-Texte "$Travail\j6b.txt") -match 'ab.m.' -and -not (Test-Path $Exe) -and -not (Test-Path $Cle)) "(code $code)"
  Remove-Item $copie -Force
  if ($SetupAbime) {
    $code = Invoke-Setup $SetupAbime @('/silencieux', '/sans-lancer', '/journal', "`"$Travail\j6c.txt`"")
    Write-Resultat 'premiere installation qui rate : rien n''est laisse (ni dossier, ni raccourci, ni inscription)' ($code -eq 1 -and -not (Test-Path $Dossier) -and -not (Test-Path "$R\Bureau\Tarkov Sentinel.lnk") -and -not (Test-Path "$R\MenuDemarrer\Tarkov Sentinel.lnk") -and -not (Test-Path "$Cle\Uninstall")) "(code $code)"
  }

  # ---------- 7. Le .NET a part ----------
  if (-not $SansDotnet) {
    '7. PC sans .NET : il est pris sur le serveur (ici : un faux serveur de Microsoft sur ce PC), verifie, et range avec le programme'
    $net = "$env:ProgramFiles\dotnet"
    $v = (Get-ChildItem "$net\shared\Microsoft.AspNetCore.App" -Directory | Where-Object { $_.Name -like '10.*' } | Sort-Object Name | Select-Object -Last 1).Name
    $srv = "$Travail\serveur"; New-Item -ItemType Directory -Force $srv, "$srv\abime" | Out-Null
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    function New-Archive([string]$zip, [string[]]$dossiers, [string]$abimer) {
      if (Test-Path $zip) { Remove-Item $zip -Force }
      $a = [IO.Compression.ZipFile]::Open($zip, 'Create')
      try {
        foreach ($d in $dossiers) {
          Get-ChildItem "$net\$d" -Recurse -File | ForEach-Object {
            $nom = $_.FullName.Substring($net.Length + 1).Replace('\', '/')
            $source = $_.FullName
            if ($abimer -and $_.Name -eq $abimer) {
              # Un fichier modifie apres sa signature : la signature de Microsoft ne tient plus.
              $b = [IO.File]::ReadAllBytes($source); $b[$b.Length / 2] = $b[$b.Length / 2] -bxor 0xFF
              $source = "$srv\abime\$abimer"; [IO.File]::WriteAllBytes($source, $b)
            }
            $null = [IO.Compression.ZipFileExtensions]::CreateEntryFromFile($a, $source, $nom, [IO.Compression.CompressionLevel]::Fastest)
          }
        }
      } finally { $a.Dispose() }
    }
    if (-not (Test-Path "$srv\aspnetcore-runtime-win-x64.zip")) { New-Archive "$srv\aspnetcore-runtime-win-x64.zip" @("host\fxr\$v", "shared\Microsoft.NETCore.App\$v", "shared\Microsoft.AspNetCore.App\$v") $null }
    if (-not (Test-Path "$srv\windowsdesktop-runtime-win-x64.zip")) { New-Archive "$srv\windowsdesktop-runtime-win-x64.zip" @("shared\Microsoft.WindowsDesktop.App\$v") $null }
    Copy-Item "$srv\aspnetcore-runtime-win-x64.zip" "$srv\abime\aspnetcore-runtime-win-x64.zip" -Force
    New-Archive "$srv\abime\windowsdesktop-runtime-win-x64.zip" @("shared\Microsoft.WindowsDesktop.App\$v") 'System.Windows.Forms.dll'
    Remove-Item "$srv\abime\System.Windows.Forms.dll" -Force -ErrorAction SilentlyContinue

    # Le faux serveur : un petit programme PowerShell a part, qui ne sert que ce dossier, sur ce PC seulement.
    $texteServeur = @"
`$l = New-Object System.Net.HttpListener; `$l.Prefixes.Add('http://127.0.0.1:$PortServeur/'); `$l.Start()
while (`$l.IsListening) {
  `$c = `$l.GetContext()
  try {
    `$f = Join-Path '$srv' (`$c.Request.Url.AbsolutePath.TrimStart('/').Replace('/', '\'))
    if ((Test-Path -LiteralPath `$f -PathType Leaf) -and ((Resolve-Path -LiteralPath `$f).Path -like '$srv\*')) {
      `$s = [IO.File]::OpenRead(`$f); `$c.Response.ContentLength64 = `$s.Length; `$s.CopyTo(`$c.Response.OutputStream); `$s.Dispose()
    } else { `$c.Response.StatusCode = 404 }
  } catch { }
  try { `$c.Response.Close() } catch { }
}
"@
    [IO.File]::WriteAllText("$Travail\serveur.ps1", $texteServeur, $Enc)
    $script:Serveur = Start-Process powershell.exe -ArgumentList '-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', "`"$Travail\serveur.ps1`"" -WindowStyle Hidden -PassThru
    Start-Sleep -Seconds 2

    # a) Un fichier de .NET modifie : tout est refuse.
    $code = Invoke-Setup $Setup @('/silencieux', '/sans-lancer', '/forcer-dotnet', '/source', "http://127.0.0.1:$PortServeur/abime/", '/journal', "`"$Travail\j7a.txt`"") 400
    $j = Get-Texte "$Travail\j7a.txt"
    Write-Resultat 'un fichier .NET modifie (signature de Microsoft cassee) est refuse' ($code -eq 1 -and $j -match "n'a pas la signature de Microsoft \(System\.Windows\.Forms\.dll\)") "(code $code)"
    Write-Resultat 'et rien n''est garde : ni .NET, ni programme, ni inscription' (-not (Test-Path $Dossier) -and -not (Test-Path "$Cle\Uninstall"))

    # b) Pas d'Internet : un message clair, rien de pose.
    $code = Invoke-Setup $Setup @('/silencieux', '/sans-lancer', '/forcer-dotnet', '/source', 'http://127.0.0.1:9/', '/journal', "`"$Travail\j7b.txt`"") 120
    Write-Resultat 'sans Internet : il dit de verifier la connexion, et ne laisse rien' ($code -eq 1 -and (Get-Texte "$Travail\j7b.txt") -match 'V.rifie ta connexion Internet' -and -not (Test-Path $Dossier)) "(code $code)"

    # c) Le bon .NET : range a part, et c'est bien lui que le programme utilise.
    $code = Invoke-Setup $Setup @('/silencieux', '/sans-lancer', '/forcer-dotnet', '/source', "http://127.0.0.1:$PortServeur/", '/journal', "`"$Travail\j7c.txt`"") 400
    $j = Get-Texte "$Travail\j7c.txt"
    Write-Resultat 'l''installation avec .NET a part reussit' ($code -eq 0) "(code $code)"
    $ms = [regex]::Match($j, 'signature de Microsoft : (\d+) fichiers sur (\d+)')
    Write-Resultat 'chaque fichier recu porte la signature de Microsoft' ($ms.Success -and $ms.Groups[1].Value -eq $ms.Groups[2].Value -and [int]$ms.Groups[2].Value -gt 500) "($($ms.Value))"
    Write-Resultat 'le .NET est range dans le dossier du programme' ((Test-Path "$Dossier\dotnet\host\fxr\$v") -and (Test-Path "$Dossier\dotnet\shared\Microsoft.WindowsDesktop.App\$v"))
    $mc = [regex]::Match($j, 'Controle de demarrage : (OK [^\r\n]*)')
    Write-Resultat 'le programme demarre avec CE .NET-la (pas celui de Windows)' ($mc.Success -and $mc.Value -like "*$Dossier\dotnet\shared\Microsoft.NETCore.App\$v*") "($($mc.Groups[1].Value))"
    Write-Resultat 'les archives telechargees sont effacees' (-not (Test-Path "$Dossier\telechargement") -and -not (Test-Path "$Dossier\dotnet.nouveau"))
    $taille = [Math]::Round((Get-ChildItem $Dossier -Recurse -File | Measure-Object Length -Sum).Sum / 1MB)
    "    (place prise avec .NET a part : $taille Mo)"

    # d) La desinstallation enleve aussi ce .NET.
    $p = Start-Process "$Dossier\Desinstaller.exe" -ArgumentList '/desinstaller', '/silencieux', '/racine-essai', "`"$R`"", '/journal', "`"$Travail\j7d.txt`"" -PassThru
    $null = $p.WaitForExit(30000)
    foreach ($i in 1..120) { if (-not (Test-Path $Dossier) -and (Test-Path "$Travail\j7d.txt")) { break }; Start-Sleep -Milliseconds 500 }
    Write-Resultat 'la desinstallation enleve aussi le .NET a part' (-not (Test-Path $Dossier) -and -not (Test-Path $Cle) -and (Get-Texte "$Travail\j7d.txt") -match '=== Tout est enleve ===')
  }
}
finally {
  if ($script:Serveur -and -not $script:Serveur.HasExited) { try { Stop-Process -Id $script:Serveur.Id -Force } catch { } }
  Stop-Installes
  if (Test-Path $Cle) { Remove-Item $Cle -Recurse -Force -ErrorAction SilentlyContinue }
}

''
if ($script:Rates.Count -eq 0) { "TOUT EST BON : $($script:Bons) controles." ; exit 0 }
"$($script:Bons) bon(s), $($script:Rates.Count) RATE(S) :"
$script:Rates | ForEach-Object { "  - $_" }
exit 1
