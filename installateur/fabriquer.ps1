# Fabrique le fichier d'installation a distribuer :  outils\distribution\TarkovSentinel-Setup-<version>.exe
#
#   powershell -ExecutionPolicy Bypass -File installateur\fabriquer.ps1
#
# Ce que fait ce script, dans l'ordre :
#   1. compile le programme pour la distribution (sans fichier de mise au point, sans chemin de ce PC dedans) ;
#   2. cherche dans le resultat tout ce qui viendrait de ce PC (nom de session, adresse, cle du telephone...) et s'arrete s'il en trouve ;
#   3. signe les fichiers SI un certificat de signature est configure (voir signature-exemple.json), sinon le dit ;
#   4. met le programme dans une archive, note son empreinte, et compile l'installateur avec le compilateur fourni dans Windows ;
#   5. fait analyser le fichier final par l'antivirus de Windows et ecrit son empreinte SHA-256 a cote.
# Rien n'est telecharge et rien n'est installe sur ce PC.
param(
  [string]$Sortie,                  # dossier ou poser le fichier final (par defaut : outils\distribution)
  [switch]$SansAntivirus,           # ne pas lancer l'analyse de l'antivirus de Windows a la fin
  [switch]$Abimer                   # POUR LES ESSAIS : fabrique un installateur dont le programme ne demarre pas (retour en arriere)
)
$ErrorActionPreference = 'Stop'
$Ici = Split-Path -Parent $MyInvocation.MyCommand.Path
$Racine = Split-Path -Parent $Ici
if (-not $Sortie) { $Sortie = "$Racine\outils\distribution" }
$Travail = Join-Path ([IO.Path]::GetTempPath()) ("ts-fabrique-" + [Guid]::NewGuid().ToString('N').Substring(0, 8))
$Csc = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"

function Write-Etape([string]$texte) { Write-Output ''; Write-Output "== $texte" }

if (@(Get-Process | Where-Object { $_.ProcessName -eq 'EscapeFromTarkov' }).Count -gt 0) { throw 'Le jeu est ouvert : on ne compile pas pendant que le jeu tourne. Ferme le jeu, puis relance.' }
if (-not (Test-Path $Csc)) { throw "Compilateur de Windows introuvable : $Csc" }

$versionLigne = Select-String -LiteralPath "$Racine\source\Programme\Program.cs" -Pattern 'public const string Version = "([^"]+)"' | Select-Object -First 1
if (-not $versionLigne) { throw 'Numero de version introuvable dans Program.cs' }
$Version = $versionLigne.Matches[0].Groups[1].Value
$parties = @($Version.Split('.')) + @('0', '0', '0')
$Version4 = ($parties[0..3] -join '.')
Write-Output "Tarkov Sentinel $Version"
# Le numero est ecrit a deux endroits (Program.cs et BarakTracker.csproj) : ils doivent dire la meme chose,
# sinon l'installateur annonce une version et le fichier du programme une autre.
$versionProjet = [regex]::Match([IO.File]::ReadAllText("$Racine\source\BarakTracker.csproj", [Text.Encoding]::UTF8), '<Version>([^<]+)</Version>')
$Version3 = ((@($Version.Split('.')) + @('0', '0'))[0..2] -join '.')
if (-not $versionProjet.Success -or $versionProjet.Groups[1].Value.Trim() -ne $Version3) {
  throw "Les deux numeros de version ne collent pas : Program.cs dit [$Version], BarakTracker.csproj dit [$($versionProjet.Groups[1].Value)] (attendu : $Version3)."
}

New-Item -ItemType Directory -Force -Path $Travail, $Sortie | Out-Null
try {
  # ---------- 1. Le programme ----------
  Write-Etape 'Compilation du programme'
  $app = "$Travail\app"
  $journal = & dotnet publish "$Racine\source\BarakTracker.csproj" -c Release -o $app --nologo -v q -p:DebugType=none -p:DebugSymbols=false "-p:PathMap=$Racine\source=C:\TarkovSentinel\source" | Out-String
  Remove-Item "$Racine\source\bin", "$Racine\source\obj" -Recurse -Force -ErrorAction SilentlyContinue
  if ($LASTEXITCODE -ne 0 -or -not (Test-Path "$app\TarkovSentinel.exe")) { Write-Output $journal; throw 'La compilation du programme a rate.' }
  Get-ChildItem $app -Recurse -File -Include *.pdb | Remove-Item -Force
  if ($Abimer) { Remove-Item "$app\web\index.html" -Force; Write-Output '  ESSAI : la page du programme est retiree, ce programme-la ne passera pas son controle de demarrage' }
  $fichiers = @(Get-ChildItem $app -Recurse -File)
  Write-Output "  $($fichiers.Count) fichiers, $([Math]::Round(($fichiers | Measure-Object Length -Sum).Sum / 1MB, 1)) Mo"

  # ---------- 2. Rien de ce PC dans ce qui part ----------
  Write-Etape 'Recherche de donnees de ce PC'
  $mots = New-Object System.Collections.Generic.List[string]
  foreach ($m in @($env:USERNAME, $env:COMPUTERNAME, $env:USERPROFILE, $Racine, (Split-Path -Leaf (Split-Path -Parent $Racine)))) { if ($m -and $m.Length -ge 4) { $mots.Add($m) } }
  # Ce que les donnees de ce PC contiennent de personnel : la cle de la vue telephone, l'identifiant du profil SPT, les dossiers imposes.
  # On regarde les reglages du dossier de travail ET ceux du programme installe sur ce PC (ce sont eux qui servent vraiment).
  foreach ($config in @("$Racine\donnees\config.json", "$env:LOCALAPPDATA\Programs\TarkovSentinel\donnees\config.json")) {
    if (-not (Test-Path -LiteralPath $config)) { continue }
    try {
      $c = [IO.File]::ReadAllText($config, [Text.Encoding]::UTF8) | ConvertFrom-Json
      foreach ($m in @($c.Cle, $c.DossierJournauxSpt, $c.DossierJournaux, $c.DossierCaptures, $c.DossierProfilsSpt)) { if ($m -and "$m".Length -ge 6) { $mots.Add("$m") } }
    } catch { Write-Output "  (reglages illisibles, ignores : $config)" }
  }
  # Les identifiants des profils SPT de ce PC : dans chaque installation SPT trouvee (C:\Games\SPT*, et celle des reglages).
  $racinesSpt = New-Object System.Collections.Generic.List[string]
  if (Test-Path 'C:\Games') { Get-ChildItem 'C:\Games' -Directory -Filter 'SPT*' | ForEach-Object { $racinesSpt.Add($_.FullName) } }
  foreach ($m in @($mots)) { if ($m -match '^[A-Za-z]:\\.+\\Logs\\?$') { $racinesSpt.Add((Split-Path -Parent $m.TrimEnd('\'))) } }
  foreach ($rs in ($racinesSpt | Sort-Object -Unique)) {
    $profils = Join-Path $rs 'SPT_Runtime\user\profiles'
    if (Test-Path $profils) { Get-ChildItem $profils -Filter *.json | ForEach-Object { $mots.Add($_.BaseName) } }
  }
  # Les adresses de courriel : aucune n'a sa place dans le programme.
  $trouves = New-Object System.Collections.Generic.List[string]
  $latin = [Text.Encoding]::GetEncoding(28591)
  foreach ($f in $fichiers) {
    $octets = [IO.File]::ReadAllBytes($f.FullName)
    $t8 = $latin.GetString($octets)                      # texte ordinaire (un octet par lettre)
    $t16 = [Text.Encoding]::Unicode.GetString($octets)   # texte range dans les programmes (deux octets par lettre)
    # Dans un programme, un texte de deux octets par lettre peut commencer a un octet pair ou impair : on lit les deux cas.
    $t16b = if ($octets.Length -gt 2) { [Text.Encoding]::Unicode.GetString($octets, 1, $octets.Length - 1) } else { '' }
    $vues = @($t8, $t16, $t16b)
    foreach ($m in ($mots | Sort-Object -Unique)) {
      # Un mot court (un nom de session de 4 lettres) se cache dans des mots ordinaires : on ne le compte que s'il est entier.
      $motif = '(?i)(?<![A-Za-z0-9])' + [regex]::Escape($m) + '(?![A-Za-z0-9])'
      if (@($vues | Where-Object { [regex]::IsMatch($_, $motif) }).Count -gt 0) { $trouves.Add("$($f.FullName.Substring($app.Length + 1)) : [$m]") }
    }
    foreach ($vue in $vues) {
      foreach ($mm in [regex]::Matches($vue, '[A-Za-z0-9._-]{3,}@[A-Za-z0-9-]{3,}\.(com|fr|net|org)')) { $trouves.Add("$($f.FullName.Substring($app.Length + 1)) : adresse [$($mm.Value)]") }
      foreach ($mm in [regex]::Matches($vue, '[A-Za-z]:\\Users\\[^\\"<>|\r\n\0]{2,}')) { $trouves.Add("$($f.FullName.Substring($app.Length + 1)) : dossier [$($mm.Value)]") }
    }
  }
  if ($trouves.Count -gt 0) { $trouves | Sort-Object -Unique | ForEach-Object { Write-Output "  TROUVE : $_" }; throw 'Des donnees de ce PC sont dans le programme : rien n''est fabrique.' }
  Write-Output "  rien trouve ($($mots.Count) mots cherches dans $($fichiers.Count) fichiers, plus les adresses de courriel et les dossiers d'utilisateur)"
  foreach ($interdit in 'donnees', 'config.json', 'etat.json', 'journal.txt', 'erreur.txt') { if (Test-Path "$app\$interdit") { throw "Le dossier du programme contient [$interdit] : rien n'est fabrique." } }

  # ---------- 3. Signature (seulement si un certificat est configure) ----------
  Write-Etape 'Signature'
  $signe = $false; $sig = $null
  if (Test-Path "$Ici\signature.json") { $sig = [IO.File]::ReadAllText("$Ici\signature.json", [Text.Encoding]::UTF8) | ConvertFrom-Json }
  function Add-Signature([string[]]$cibles) {
    # signtool vient du [Windows SDK] de Microsoft. Le certificat reste dans le magasin de Windows ou sur sa cle : jamais dans ce dossier.
    $a = @('sign', '/fd', 'SHA256', '/tr', $sig.Horodatage, '/td', 'SHA256', '/d', 'Tarkov Sentinel')
    if ($sig.Empreinte) { $a += @('/sha1', $sig.Empreinte) } elseif ($sig.Nom) { $a += @('/n', $sig.Nom) } else { throw 'signature.json : il faut [Empreinte] ou [Nom].' }
    & $sig.Signtool @a @cibles
    if ($LASTEXITCODE -ne 0) { throw 'La signature a rate.' }
  }
  # Un fichier signature.json qui ne mene a aucun signtool : on s'arrete, plutot que de sortir sans le dire un fichier pas signe.
  if ($sig -and -not ($sig.Signtool -and (Test-Path $sig.Signtool))) { throw "signature.json existe, mais signtool est introuvable ([$($sig.Signtool)]) : corrige le chemin, ou retire signature.json pour fabriquer sans signature." }
  if ($sig -and $sig.Signtool -and (Test-Path $sig.Signtool)) {
    Add-Signature @("$app\TarkovSentinel.exe", "$app\TarkovSentinel.dll")
    $signe = $true
    Write-Output '  programme signe'
  } else { Write-Output '  pas de certificat configure : le programme et l''installateur ne sont PAS signes (voir signature-exemple.json)' }

  # ---------- 4. L'installateur ----------
  Write-Etape "Fabrication de l'installateur"
  Add-Type -AssemblyName System.IO.Compression.FileSystem
  $zip = "$Travail\app.zip"
  [IO.Compression.ZipFile]::CreateFromDirectory($app, $zip, [IO.Compression.CompressionLevel]::Optimal, $false)
  $empreinte = (Get-FileHash -LiteralPath $zip -Algorithm SHA256).Hash.ToLowerInvariant()
  $paquet = @"
// Ecrit par fabriquer.ps1 : ne pas modifier a la main.
using System.Reflection;
[assembly: AssemblyTitle("Installation de Tarkov Sentinel")]
[assembly: AssemblyProduct("Tarkov Sentinel")]
[assembly: AssemblyDescription("Installe, met a jour ou desinstalle Tarkov Sentinel. Outil gratuit, non officiel.")]
[assembly: AssemblyCompany("Tarkov Sentinel")]
[assembly: AssemblyCopyright("Outil gratuit, non officiel, sans lien avec Battlestate Games.")]
[assembly: AssemblyVersion("$Version4")]
[assembly: AssemblyFileVersion("$Version4")]
[assembly: AssemblyInformationalVersion("$Version")]
namespace TarkovSentinelSetup
{
    static class Paquet
    {
        public const string Version = "$Version";
        public const string Empreinte = "$empreinte";
    }
}
"@
  [IO.File]::WriteAllText("$Travail\Paquet.cs", $paquet, (New-Object Text.UTF8Encoding($false)))
  # Le fichier est fabrique, signe et analyse dans le dossier de travail. Il n'arrive dans le dossier de sortie qu'a la toute fin :
  # si une etape rate, rien qui ressemble a un fichier fini n'y traine.
  $nomFinal = if ($Abimer) { "TarkovSentinel-Setup-$Version-ABIME-ESSAI.exe" } else { "TarkovSentinel-Setup-$Version.exe" }
  $final = "$Travail\$nomFinal"
  $cadre = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
  $refs = 'System.dll', 'System.Core.dll', 'System.Drawing.dll', 'System.Windows.Forms.dll', 'System.IO.Compression.dll', 'System.IO.Compression.FileSystem.dll', 'Microsoft.CSharp.dll' | ForEach-Object { "/r:$cadre\$_" }
  $sortieCsc = & $Csc /nologo /target:winexe /platform:anycpu /optimize+ /codepage:65001 /warn:4 "/win32icon:$Racine\source\barak.ico" "/win32manifest:$Ici\app.manifest" "/resource:$zip,app.zip" @refs "/out:$final" "$Ici\Setup.cs" "$Travail\Paquet.cs" | Out-String
  if ($LASTEXITCODE -ne 0 -or -not (Test-Path $final)) { Write-Output $sortieCsc; throw "La compilation de l'installateur a rate." }
  if ($sortieCsc.Trim()) { Write-Output $sortieCsc.Trim() }
  if ($signe) { Add-Signature @($final); Write-Output '  installateur signe' }
  $taille = (Get-Item $final).Length
  $sha = (Get-FileHash -LiteralPath $final -Algorithm SHA256).Hash.ToLowerInvariant()
  Write-Output "  $nomFinal"
  Write-Output "  $([Math]::Round($taille / 1MB, 2)) Mo ; SHA-256 : $sha"
  Write-Output "  signature : $((Get-AuthenticodeSignature -LiteralPath $final).Status)"

  # ---------- 5. L'antivirus de Windows ----------
  if (-not $SansAntivirus -and -not $Abimer) {
    Write-Etape "Analyse par l'antivirus de Windows"
    $mp = "$env:ProgramFiles\Windows Defender\MpCmdRun.exe"
    if (Test-Path $mp) {
      $r = & $mp -Scan -ScanType 3 -File $final -DisableRemediation | Out-String
      Write-Output "  code $LASTEXITCODE (0 = rien trouve, 2 = menace trouvee)"
      ($r.Trim().Split("`n") | Where-Object { $_.Trim() } | Select-Object -Last 3) | ForEach-Object { Write-Output "  $($_.Trim())" }
      if ($LASTEXITCODE -eq 2) { throw "L'antivirus de Windows signale le fichier : ne le distribue pas, regarde pourquoi." }
    } else { Write-Output '  antivirus de Windows introuvable sur ce PC : analyse non faite' }
  }
  # ---------- 6. Tout est bon : le fichier, son empreinte et son mode d'emploi arrivent dans le dossier de sortie ----------
  $pose = "$Sortie\$nomFinal"
  Copy-Item -LiteralPath $final -Destination $pose -Force
  if ((Get-FileHash -LiteralPath $pose -Algorithm SHA256).Hash.ToLowerInvariant() -ne $sha) { throw "La copie vers $Sortie n'est pas identique au fichier fabrique." }
  if (-not $Abimer) { [IO.File]::WriteAllText("$Sortie\TarkovSentinel-Setup-$Version.sha256.txt", "$sha  TarkovSentinel-Setup-$Version.exe`r`n", (New-Object Text.UTF8Encoding($false))) }
  if (-not $Abimer -and (Test-Path "$Ici\LISEZ-MOI.txt")) {
    # Le mode d'emploi pour celui qui recoit le fichier (avec la marque d'encodage, pour que le Bloc-notes affiche bien les accents).
    $mode = [IO.File]::ReadAllText("$Ici\LISEZ-MOI.txt", [Text.Encoding]::UTF8).Replace('{VERSION}', $Version).Replace("`r`n", "`n").Replace("`n", "`r`n")
    [IO.File]::WriteAllText("$Sortie\LISEZ-MOI.txt", $mode, (New-Object Text.UTF8Encoding($true)))
  }
  Write-Output ''
  Write-Output "FAIT : $pose"
}
finally { Remove-Item $Travail -Recurse -Force -ErrorAction SilentlyContinue }
