# Essai de la carte satellite gardee sur le PC, sur une copie a part :
#   - la page ne demande plus les images satellite a Internet, mais au programme (adresses /sat/...) ;
#   - le programme va chercher une image la premiere fois, la range sur le disque, puis la rend sans Internet ;
#   - les demandes bizarres sont refusees proprement.
# Pendant l'essai, les images ne viennent pas d'Internet : elles sont lues dans un dossier d'essai (--sat-source).
# Rien ici ne touche au vrai programme, a ses donnees, ni au jeu.
#
# Usage : powershell -File carte-sat.ps1 -Travail <Travail>   (meme dossier d'essai que scenario.ps1)
# Le script finit par "TOUT EST BON" ou par la liste de ce qui a rate (code de sortie 1).
param(
  [Parameter(Mandatory)][string]$Travail,
  [int]$Port = 7438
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
$Dossier = "$Travail\donnees"
$Exe = "$Travail\app\TarkovSentinel.exe"
$Source = "$Travail\sat-source"
$Garde = "$Dossier\cartes\sat"
$Douanes = '56f40101d2720b2a4d8b45d6'
$script:Bons = 0
$script:Rates = @()
$script:Proc = $null
Add-Type -AssemblyName System.Web.Extensions
Add-Type -AssemblyName System.Drawing
$Js = New-Object System.Web.Script.Serialization.JavaScriptSerializer
$Js.MaxJsonLength = 500MB

function Write-Resultat([string]$nom, [bool]$ok, [string]$detail = '') {
  if ($ok) { $script:Bons++; "  bon   $nom  $detail" } else { $script:Rates += $nom; "  RATE  $nom  $detail" }
}
function Get-Texte($chemin) { $wc = New-Object System.Net.WebClient; $wc.Encoding = [Text.Encoding]::UTF8; try { $wc.DownloadString("$Url/$chemin") } finally { $wc.Dispose() } }
# Demande une adresse. Rend le code, les octets et les en-tetes (code -1 = pas de reponse du tout).
function Get-Reponse([string]$chemin, $entetes = @{}) {
  try {
    $r = Invoke-WebRequest "$Url/$chemin" -UseBasicParsing -TimeoutSec 15 -Headers $entetes
    @{ code = [int]$r.StatusCode; octets = $r.RawContentStream.ToArray(); type = [string]$r.Headers['Content-Type']; cache = [string]$r.Headers['Cache-Control'] }
  } catch {
    if ($_.Exception.Response) { @{ code = [int]$_.Exception.Response.StatusCode; octets = @(); type = ''; cache = '' } } else { @{ code = -1; octets = @(); type = ''; cache = '' } }
  }
}
function New-Png([string]$fichier, [Drawing.Color]$couleur) {
  New-Item -ItemType Directory -Force (Split-Path -Parent $fichier) | Out-Null
  $b = New-Object Drawing.Bitmap 256, 256
  $g = [Drawing.Graphics]::FromImage($b); $g.Clear($couleur); $g.Dispose()
  $b.Save($fichier, [Drawing.Imaging.ImageFormat]::Png); $b.Dispose()
}
function Start-Essai {
  $script:Proc = Start-Process $Exe -ArgumentList '--sans-navigateur', '--muet', '--port', $Port, '--captures', "`"$Travail\captures`"", '--journaux', "`"$Travail\logs`"", '--sat-source', "`"$Source`"" -WorkingDirectory "$Travail\app" -PassThru
  foreach ($i in 1..80) { try { $e = $Js.DeserializeObject((Get-Texte 'api/etat')); if ($e['mode']) { return } } catch { }; Start-Sleep -Milliseconds 500 }
  throw "le programme d'essai ne repond pas sur le port $Port"
}
function Stop-Essai {
  if ($script:Proc -and -not $script:Proc.HasExited) { Stop-Process -Id $script:Proc.Id -Force; $null = $script:Proc.WaitForExit(5000) }
  $script:Proc = $null
}

if (-not (Test-Path $Exe)) { throw "pas de programme dans $Travail\app" }
if (Get-Process TarkovSentinel -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq $Exe }) { throw "une copie d'essai tourne deja : ferme-la d'abord" }

try {
  # ---------- Depart propre : rien de garde, un dossier source vide ----------
  New-Item -ItemType Directory -Force "$Travail\captures", "$Travail\logs" | Out-Null
  Remove-Item $Source, $Garde -Recurse -Force -ErrorAction SilentlyContinue
  New-Item -ItemType Directory -Force $Source | Out-Null
  Remove-Item "$Dossier\journal.txt", "$Travail\app\erreur.txt", "$Dossier\en-marche.txt" -Force -ErrorAction SilentlyContinue
  Copy-Item "$Ici\fixtures\etat.json", "$Ici\fixtures\config.json" "$Dossier\" -Force
  Start-Essai

  '1. Les adresses donnees a la page'
  $brut = Get-Texte 'api/base'
  $base = $Js.DeserializeObject($brut)
  $avec = 0; $sans = @(); $mauvaises = @(); $etages = 0
  foreach ($id in $base['cartes'].Keys) {
    $c = $base['cartes'][$id]
    if ($c['sat']) { $avec++; if ($c['sat']['u'] -notmatch '^sat/[A-Za-z0-9_.-]+/\{z\}/\{x\}/\{y\}\.png$') { $mauvaises += $c['sat']['u'] } } else { $sans += $c['nom'] }
    foreach ($e in @($c['etages'])) { if ($e -and $e['t']) { $etages++; if ($e['t'] -notmatch '^sat/[A-Za-z0-9_.-]+/\{z\}/\{x\}/\{y\}\.png$') { $mauvaises += $e['t'] } } }
  }
  Write-Resultat 'les cartes qui ont une vue satellite la demandent au programme (adresses sat/...)' ($avec -ge 6 -and $mauvaises.Count -eq 0) "($avec cartes, $etages etages ; sans satellite : $(($sans | Sort-Object -Unique) -join ', '))"
  Write-Resultat 'plus aucune adresse d''image satellite d''Internet dans ce que recoit la page' ($brut -notmatch 'tarkov\.dev/[^"]*\{z\}')
  $modele = $base['cartes'][$Douanes]['sat']['u']
  $cle = ($modele -split '/')[1]; $z = [int]$base['cartes'][$Douanes]['sat']['zmin']
  "   Douanes : cle $cle, zoom de depart $z"

  '2. Une image : cherchee une fois, puis gardee sur le PC'
  New-Png "$Source\$cle\$z\0\0.png" ([Drawing.Color]::FromArgb(40, 120, 60))
  $origine = [IO.File]::ReadAllBytes("$Source\$cle\$z\0\0.png")
  $r = Get-Reponse "sat/$cle/$z/0/0.png"
  Write-Resultat 'premiere demande : l''image arrive' ($r.code -eq 200 -and $r.type -like 'image/png*' -and $r.octets.Length -eq $origine.Length)
  Write-Resultat 'le navigateur peut la garder (une semaine)' ($r.cache -match 'max-age=604800')
  $range = "$Garde\$cle\$z\0_0.png"
  Write-Resultat 'elle est rangee dans donnees\cartes\sat' ((Test-Path $range) -and (Get-Item $range).Length -eq $origine.Length)
  # Internet coupe (le dossier source dit "panne") : l'image deja vue revient quand meme, une image jamais vue non.
  Set-Content "$Source\panne.txt" 'panne' -Encoding ascii
  $r = Get-Reponse "sat/$cle/$z/0/0.png"
  Write-Resultat 'sans Internet : l''image deja vue revient du disque' ($r.code -eq 200 -and $r.octets.Length -eq $origine.Length)
  New-Png "$Source\$cle\$z\1\0.png" ([Drawing.Color]::FromArgb(60, 60, 140))
  $r = Get-Reponse "sat/$cle/$z/1/0.png"
  Write-Resultat 'sans Internet : une image jamais vue repond "pas joignable" (502), sans plantage' ($r.code -eq 502)
  Remove-Item "$Source\panne.txt" -Force
  $r = Get-Reponse "sat/$cle/$z/1/0.png"
  Write-Resultat 'Internet revenu : la meme image arrive (la panne n''a pas ete retenue)' ($r.code -eq 200 -and (Test-Path "$Garde\$cle\$z\1_0.png"))
  $r = Get-Reponse "sat/$cle/$z/0/1.png"
  Write-Resultat 'une image qui n''existe pas : 404' ($r.code -eq 404 -and -not (Test-Path "$Garde\$cle\$z\0_1.png"))
  # Elle apparait ensuite a la source : le programme ne la redemande pas tout de suite (il a retenu qu'elle manquait).
  New-Png "$Source\$cle\$z\0\1.png" ([Drawing.Color]::FromArgb(140, 60, 60))
  $r = Get-Reponse "sat/$cle/$z/0/1.png"
  Write-Resultat 'une image notee "absente" n''est pas redemandee a chaque fois' ($r.code -eq 404)
  # Un fichier qui n'est pas une image : refuse, et pas range.
  $faux = "$Source\$cle\$($z + 1)\0\0.png"
  New-Item -ItemType Directory -Force (Split-Path -Parent $faux) | Out-Null
  Set-Content $faux '<html>ceci n''est pas une image</html>' -Encoding ascii
  $r = Get-Reponse "sat/$cle/$($z + 1)/0/0.png"
  Write-Resultat 'un fichier qui n''est pas une image : refuse et pas garde' ($r.code -eq 404 -and -not (Test-Path "$Garde\$cle\$($z + 1)\0_0.png"))

  '3. Demandes bizarres'
  Write-Resultat 'une carte inconnue : 404' ((Get-Reponse "sat/nimporte/$z/0/0.png").code -eq 404)
  Write-Resultat 'un zoom impossible : 404' ((Get-Reponse "sat/$cle/99/0/0.png").code -eq 404)
  Write-Resultat 'une case hors de la carte : 404' ((Get-Reponse "sat/$cle/$z/99999/0.png").code -eq 404 -and (Get-Reponse "sat/$cle/$z/0/99999.png").code -eq 404)
  Write-Resultat 'un nombre negatif : 404' ((Get-Reponse "sat/$cle/$z/-1/0.png").code -eq 404)
  Write-Resultat 'un nom de fichier bizarre : 404' ((Get-Reponse "sat/$cle/$z/0/0.txt").code -eq 404 -and (Get-Reponse "sat/$cle/$z/0/abc.png").code -eq 404 -and (Get-Reponse "sat/$cle/$z/0/0.png.exe").code -eq 404)
  $codes = @((Get-Reponse "sat/..%2F..%2Fconfig.json/$z/0/0.png").code, (Get-Reponse "sat/$cle/$z/0/..%2F..%2F..%2Fconfig.json").code, (Get-Reponse "sat/%2e%2e/$z/0/0.png").code)
  Write-Resultat 'une adresse qui essaie de sortir du dossier : refusee' (@($codes | Where-Object { $_ -ne 404 -and $_ -ne 400 }).Count -eq 0) "(codes $($codes -join ', '))"
  $h = Get-Reponse "sat/$cle/$z/0/0.png" @{ Host = 'exemple.invalid' }
  Write-Resultat 'un autre site ne peut pas se servir du programme pour les images' ($h.code -eq 403) "(code $($h.code))"
  Write-Resultat 'rien d''autre n''a ete ecrit dans le dossier garde' (@(Get-ChildItem $Garde -Recurse -File).Count -eq 2)

  '4. Crash test : beaucoup de demandes a la fois'
  foreach ($x in 0..7) { foreach ($y in 0..7) { New-Png "$Source\$cle\$($z + 2)\$x\$y.png" ([Drawing.Color]::FromArgb(20 + $x * 20, 20 + $y * 20, 90)) } }
  $taches = foreach ($n in 1..4) {
    Start-Job -ArgumentList $Url, $cle, ($z + 2) -ScriptBlock {
      param($u, $c, $zz)
      $ok = 0; $autres = 0
      foreach ($tour in 1..3) { foreach ($x in 0..7) { foreach ($y in 0..7) {
        try { $r = Invoke-WebRequest "$u/sat/$c/$zz/$x/$y.png" -UseBasicParsing -TimeoutSec 20; if ($r.StatusCode -eq 200 -and $r.RawContentLength -gt 50) { $ok++ } else { $autres++ } } catch { $autres++ }
      } } }
      "$ok $autres"
    }
  }
  $res = $taches | Wait-Job -Timeout 120 | Receive-Job; $taches | Remove-Job -Force
  $servies = 0; $autres = 0; foreach ($l in $res) { $morceaux = "$l".Split(' '); $servies += [int]$morceaux[0]; $autres += [int]$morceaux[1] }
  Write-Resultat '768 demandes en meme temps (4 a la fois, les memes 64 images) : toutes servies' ($servies -eq 768 -and $autres -eq 0) "($servies bonnes, $autres autres)"
  $gardees = @(Get-ChildItem "$Garde\$cle\$($z + 2)" -File)
  Write-Resultat 'les 64 images sont gardees, entieres, sans fichier a moitie ecrit' ($gardees.Count -eq 64 -and @($gardees | Where-Object { $_.Extension -ne '.png' -or $_.Length -lt 50 }).Count -eq 0) "($($gardees.Count) fichiers)"
  $c = $Js.DeserializeObject((Get-Texte 'api/captures'))
  Write-Resultat 'les reglages savent combien d''images sont gardees' ($c['sat'] -and $c['sat']['n'] -eq 66) "($($c['sat']['n']) images, $($c['sat']['mo']) Mo)"
  $e = $Js.DeserializeObject((Get-Texte 'api/etat'))
  Write-Resultat 'le programme repond toujours, sans erreur imprevue' ($e['mode'] -and -not (Test-Path "$Travail\app\erreur.txt") -and ((Get-Content "$Dossier\journal.txt" -Raw -Encoding UTF8) -notmatch 'ERREUR'))

  '5. Les cartes sans plan dessine (Le labo, Le labyrinthe, Brise-glace) : leurs images servent de carte'
  $parCle = @{}; foreach ($id in $base['cartes'].Keys) { $parCle[$base['cartes'][$id]['cle']] = $base['cartes'][$id] }
  $labo = $parCle['the-lab']; $laby = $parCle['the-labyrinth']; $brise = $parCle['icebreaker']
  $trois = @($labo, $laby, $brise | Where-Object { $_ })
  Write-Resultat 'les trois cartes sont la' ($trois.Count -eq 3) "($(($trois | ForEach-Object { $_['nom'] }) -join ', '))"
  if ($trois.Count -eq 3) {
    Write-Resultat 'elles n''ont pas de plan, mais des images' (@($trois | Where-Object { $_['svg'] -or -not $_['sat'] -or $_['sat']['u'] -notmatch '^sat/' }).Count -eq 0)
    Write-Resultat 'elles ne sont plus dans la liste des lieux sans carte' (@($trois | Where-Object { $base['sansCarte'].ContainsKey($_['id']) }).Count -eq 0)
    Write-Resultat 'les cartes dessinees gardent leur plan' ($base['cartes'][$Douanes]['svg'] -eq 'Customs.svg' -and $parCle['terminal']['svg'] -eq 'Terminal.svg')
    # Le cadre est en metres (comme les plans dessines) : le Brise-glace fait environ 44 m sur 181 m.
    $vb = $brise['vb']
    Write-Resultat 'le cadre du Brise-glace est a la bonne taille, en metres' ([math]::Abs($vb[2] - 44) -lt 1 -and [math]::Abs($vb[3] - 180.9) -lt 1) "($([math]::Round($vb[2], 1)) x $([math]::Round($vb[3], 1)))"
    # Chaque sortie tombe dans le cadre, et les images couvrent tout le cadre.
    $dehors = @(); $trous = @(); $nbSorties = 0
    foreach ($c in $trois) {
      $a = $c['aff']; $v = $c['vb']; $s = $c['sat']
      foreach ($x in @($c['sorties'])) {
        $nbSorties++
        $pu = $a[0] * $x['x'] + $a[1] * $x['z'] + $a[2]; $pv = $a[3] * $x['x'] + $a[4] * $x['z'] + $a[5]
        if ($pu -lt $v[0] - 20 -or $pu -gt $v[0] + $v[2] + 20 -or $pv -lt $v[1] - 20 -or $pv -gt $v[1] + $v[3] + 20) { $dehors += "$($c['nom']) : $($x['nom'])" }
      }
      $monde = $s['t'] * $s['kx']; $mondeV = $s['t'] * $s['ky']
      if ($s['ox'] -gt $v[0] + 0.5 -or $s['oy'] -gt $v[1] + 0.5 -or $s['ox'] + $monde -lt $v[0] + $v[2] - 0.5 -or $s['oy'] + $mondeV -lt $v[1] + $v[3] - 0.5) { $trous += $c['nom'] }
    }
    Write-Resultat 'leurs sorties tombent dans la carte' ($nbSorties -ge 5 -and $dehors.Count -eq 0) "($nbSorties sorties ; dehors : $($dehors -join ', '))"
    Write-Resultat 'les images couvrent toute la carte' ($trous.Count -eq 0) "($($trous -join ', '))"
    # Les etages : des images, un nom en francais, et un rang qui suit la hauteur.
    $eb = @($brise['etages']); $el = @($labo['etages'])
    $rangs = @($eb | ForEach-Object { $_['r'] } | Sort-Object)
    Write-Resultat 'Brise-glace : 13 ponts, ranges du -3 au 9' ($eb.Count -eq 13 -and ($rangs -join ' ') -eq ((-3..9) -join ' ') -and $eb[0]['r'] -eq 0) "($($eb.Count) etages)"
    Write-Resultat 'Brise-glace : le rang suit le numero du pont' (@($eb | Where-Object { $_['nom'] -notmatch "\(($($_['r']))\)$" }).Count -eq 0) "($(($eb | Sort-Object { $_['r'] } | ForEach-Object { $_['nom'] }) -join ' | '))"
    Write-Resultat 'Brise-glace : chaque pont a ses images, gardees sur le PC' (@($eb | Select-Object -Skip 1 | Where-Object { $_['t'] -notmatch '^sat/[A-Za-z0-9_.-]+/\{z\}/\{x\}/\{y\}\.png$' }).Count -eq 0)
    Write-Resultat 'Le labo : niveau 1, niveau 2, niveau technique' ($el.Count -eq 3 -and $el[0]['nom'] -eq 'Niveau 1' -and (($el | ForEach-Object { "$($_['nom'])=$($_['r'])" }) -join ' ') -eq 'Niveau 1=0 Niveau 2=1 Niveau technique=-1')
    Write-Resultat 'Le labyrinthe : un seul niveau' (@($laby['etages']).Count -eq 1)
    # Les pieges du Labyrinthe sont petits. La zone qui couvre toute la carte (sous le sol) ne doit pas etre montree.
    $grands = @($laby['dangers'] | Where-Object { $_['o'] } | Where-Object { $xs = @($_['o'] | ForEach-Object { $_[0] }); $zs = @($_['o'] | ForEach-Object { $_[1] }); (($xs | Measure-Object -Maximum).Maximum - ($xs | Measure-Object -Minimum).Minimum) -gt 25 -and (($zs | Measure-Object -Maximum).Maximum - ($zs | Measure-Object -Minimum).Minimum) -gt 25 })
    Write-Resultat 'Le labyrinthe : les pieges sont marques, pas la zone qui couvre toute la carte' (@($laby['dangers']).Count -ge 10 -and $grands.Count -eq 0) "($(@($laby['dangers']).Count) pieges)"
    Write-Resultat 'Brise-glace : la sortie se paie en euros' (@($brise['sorties'] | Where-Object { $_['c'] -match 'Prix : 2 400 .$' }).Count -eq 1)
    Write-Resultat 'Le labo : les noms des salles sont en francais' (@($labo['reperes']).Count -ge 25 -and @($labo['reperes'] | Where-Object { $_['t'] -match 'Room|Office|Warehouse|Area' }).Count -eq 0) "($(@($labo['reperes']).Count) noms)"
    # Une image d'un pont : demandee au programme comme les autres, et gardee.
    $clePont = ($eb[1]['t'] -split '/')[1]; $zb = [int]$brise['sat']['zmin']
    New-Png "$Source\$clePont\$zb\0\0.png" ([Drawing.Color]::FromArgb(90, 90, 40))
    $r = Get-Reponse "sat/$clePont/$zb/0/0.png"
    Write-Resultat 'une image d''un pont du Brise-glace arrive et elle est gardee' ($r.code -eq 200 -and (Test-Path "$Garde\$clePont\$zb\0_0.png")) "(cle $clePont)"
  }
  # Une carte que personne ne sait dessiner reste annoncee "sans carte", sans plantage.
  $sansNoms = @($base['sansCarte'].Values)
  Write-Resultat 'aucune erreur apres ces demandes' (-not (Test-Path "$Travail\app\erreur.txt") -and ((Get-Content "$Dossier\journal.txt" -Raw -Encoding UTF8) -notmatch 'ERREUR')) "(lieux encore sans carte : $($sansNoms -join ', '))"
}
# Menage : les fausses images de l'essai ne doivent pas rester a la place des vraies images satellite.
finally { Stop-Essai; Remove-Item $Source, $Garde -Recurse -Force -ErrorAction SilentlyContinue }

''
if ($script:Rates.Count -eq 0) { "TOUT EST BON : $($script:Bons) controles." ; exit 0 }
"$($script:Bons) bon(s), $($script:Rates.Count) RATE(S) :"
$script:Rates | ForEach-Object { "  - $_" }
exit 1
