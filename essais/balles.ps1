# Essai du conseiller de balles de BarakTracker, sur une copie a part, sans Internet :
#   - de faux fichiers "marchands" (meme forme que ceux de tarkov.dev) sont reduits en balles.json ;
#   - la meilleure balle suit le niveau des marchands, les quetes finies, les trocs, l'arme choisie ;
#   - un fichier abime ou des donnees incompletes ne cassent rien.
# Rien ici ne touche au vrai programme, a ses donnees, ni au jeu.
#
# Usage : powershell -File balles.ps1 -Travail <Travail>   (meme dossier d'essai que scenario.ps1)
# Le script finit par "TOUT EST BON" ou par la liste de ce qui a rate (code de sortie 1).
param(
  [Parameter(Mandatory)][string]$Travail,
  [int]$Port = 7436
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
$Donnees = "$Travail\donnees"
$Exe = "$Travail\app\TarkovSentinel.exe"
$Brut = "$Travail\balles-brut"
$Fichier = "$Donnees\brut\balles.json"
$Enc = New-Object System.Text.UTF8Encoding($false)
$script:Bons = 0
$script:Rates = @()
$script:Proc = $null
Add-Type -AssemblyName System.Web.Extensions
$Js = New-Object System.Web.Script.Serialization.JavaScriptSerializer
$Js.MaxJsonLength = 500MB

# Identifiants du jeu (les vrais, pour que les noms francais soient trouves).
$Prapor = '54cb50c76803fa8b248b4571'; $Jaeger = '5c0647fdd443bc2504c2d371'; $Peacekeeper = '5935c25fb3acc3127c3d8cd9'; $Ref = '6617beeaa9cfa777ca915b7c'; $Toubib = '54cb57776803fa99248b456e'
$T45 = '59e4cf5286f7741778269d8a'; $PS = '5656d7c34bdc2d9d198b4587'; $HP = '59e4d3d286f774176a36250a'; $BP = '59e0d99486f7744a32234762'; $PP = '64b7af434b75259c590fa893'
$M855 = '54527a984bdc2d4e668b4567'; $Chevrotine = '560d5e524bdc2d25448b4571'; $Fusee = '62389aaba63f32501b1b444f'; $Grenade40 = '5ede4739e0350d05467f73e8'
$SKS = '574d967124597745970e7c94'; $M4 = '5447a9cd4bdc2dbd208b4567'; $MP133 = '54491c4f4bdc2db1078b4568'
$PieceGP = '5d235b4d86f7742e017bc88a'; $Saliere = '62a09ee4cf4a99369e262453'
$QuetePS = '59c50c8886f7745fed3193bf'      # The Punisher - Part 3
$QueteJaeger = '5d2495a886f77425cd51e403'  # Introduction
$C762 = 'Caliber762x39'; $C556 = 'Caliber556x45NATO'; $C12 = 'Caliber12g'

function Write-Resultat([string]$nom, [bool]$ok, [string]$detail = '') {
  if ($ok) { $script:Bons++; "  bon   $nom  $detail" } else { $script:Rates += $nom; "  RATE  $nom  $detail" }
}
function Get-Texte($chemin) { $wc = New-Object System.Net.WebClient; $wc.Encoding = [Text.Encoding]::UTF8; try { $wc.DownloadString("$Url/$chemin") } finally { $wc.Dispose() } }
function Get-Etat { $Js.DeserializeObject((Get-Texte 'api/etat')) }
function Get-Balles { $Js.DeserializeObject((Get-Texte 'api/balles')) }
function Send-Api($chemin, [string]$corps = '{}') {
  try { (Invoke-WebRequest "$Url/api/$chemin" -Method Post -ContentType 'application/json; charset=utf-8' -Body ([Text.Encoding]::UTF8.GetBytes($corps)) -UseBasicParsing -TimeoutSec 20).StatusCode }
  catch { if ($_.Exception.Response) { [int]$_.Exception.Response.StatusCode } else { -1 } }
}
function Send-Maj { $Js.DeserializeObject((Invoke-WebRequest "$Url/api/maj-balles" -Method Post -ContentType 'application/json' -Body '{}' -UseBasicParsing -TimeoutSec 30).Content) }
function Get-Journal { if (Test-Path "$Donnees\journal.txt") { [IO.File]::ReadAllText("$Donnees\journal.txt", [Text.Encoding]::UTF8) } else { '' } }
function Get-Calibre($d, $id) { @($d['calibres'] | Where-Object { $_['id'] -eq $id })[0] }
function Get-Balle($c, $id) { @($c['balles'] | Where-Object { $_['id'] -eq $id })[0] }
function Get-Marchand($d, $id) { @($d['marchands'] | Where-Object { $_['id'] -eq $id })[0] }
function Set-Marchand($id, $niveau) { Send-Api 'marchand' ('{"id":"' + $id + '","niveau":' + $niveau + '}') }
function Start-Essai {
  $script:Proc = Start-Process $Exe -ArgumentList '--sans-navigateur', '--muet', '--port', $Port, '--captures', "`"$Travail\captures`"", '--journaux', "`"$Travail\logs`"", '--balles-brut', "`"$Brut`"" -WorkingDirectory "$Travail\app" -PassThru
  foreach ($i in 1..80) { try { $e = Get-Etat; if ($e['mode']) { return } } catch { }; Start-Sleep -Milliseconds 500 }
  throw "le programme d'essai ne repond pas sur le port $Port"
}
function Stop-Essai {
  if ($script:Proc -and -not $script:Proc.HasExited) {
    $null = Send-Api 'quitter'
    if (-not $script:Proc.WaitForExit(12000)) { Stop-Process -Id $script:Proc.Id -Force; $null = $script:Proc.WaitForExit(5000) }
  }
  $script:Proc = $null
}
function Reset-Donnees {
  New-Item -ItemType Directory -Force "$Travail\captures", "$Travail\logs", $Brut | Out-Null
  Get-ChildItem "$Travail\logs" | Remove-Item -Recurse -Force -Confirm:$false
  Get-ChildItem "$Travail\captures" -File | Remove-Item -Force -Confirm:$false
  Remove-Item "$Donnees\journal.txt", "$Travail\app\erreur.txt", "$Donnees\en-marche.txt", "$Donnees\etat.json.bak", "$Donnees\config.json.bak", "$Donnees\etat.json.tmp", "$Donnees\config.json.tmp", $Fichier, "$Fichier.bak", "$Fichier.tmp" -Force -ErrorAction SilentlyContinue
  Get-ChildItem $Donnees -Filter '*.illisible-*.json' -ErrorAction SilentlyContinue | Remove-Item -Force -Confirm:$false
  Remove-Item "$Donnees\sauvegardes" -Recurse -Force -ErrorAction SilentlyContinue
  Copy-Item "$Ici\fixtures\etat.json", "$Ici\fixtures\config.json" "$Donnees\" -Force
  $dossier = "$Travail\logs\log_2026.12.25_14-00-00_1.0.0.0"
  New-Item -ItemType Directory -Force $dossier | Out-Null
  Set-Content -Path "$dossier\2026.12.25_14-00-00_1.0.0.0 application_000.log" -Value ((Get-Date).AddHours(-1).ToString('yyyy-MM-dd HH:mm:ss.fff', [Globalization.CultureInfo]::InvariantCulture) + '|1.0.0.0|Info|application|Session mode: Pve') -Encoding utf8
}

# ---------- De faux fichiers, de la meme forme que ceux de tarkov.dev ----------
function Format-Offre($marchand, $prix, $roubles, $monnaie, $niveau, $quete, $limite) {
  $q = if ($quete) { '"' + $quete + '"' } else { 'null' }
  '{"trader":"' + $marchand + '","price":' + $prix + ',"priceRUB":' + $roubles + ',"currency":"' + $monnaie + '","minTraderLevel":' + $niveau + ',"taskUnlock":' + $q + ',"buyLimit":' + $limite + '}'
}
function Format-Balle($id, $nn, $cal, $type, $plombs, $degats, $pen, [string[]]$offres) {
  '"' + $id + '":{"id":"' + $id + '","normalizedName":"' + $nn + '","types":["ammo","noFlea"],"properties":{"propertiesType":"ItemPropertiesAmmo","caliber":"' + $cal + '","ammoType":"' + $type +
  '","projectileCount":' + $plombs + ',"damage":' + $degats + ',"armorDamage":40,"penetrationPower":' + $pen + ',"initialSpeed":700,"tracer":false},"buyFromTrader":[' + ($offres -join ',') + ']}'
}
function Format-Arme($id, $nn, [string[]]$balles) {
  '"' + $id + '":{"id":"' + $id + '","normalizedName":"' + $nn + '","types":["gun"],"properties":{"propertiesType":"ItemPropertiesWeapon","caliber":"x","allowedAmmo":["' + ($balles -join '","') + '"]},"buyFromTrader":[]}'
}
function Format-Marchand($id, $nom, [int[]]$joueur) {
  $n = 0; $niveaux = @($joueur | ForEach-Object { $n++; '{"level":' + $n + ',"requiredPlayerLevel":' + $_ + ',"requiredReputation":' + (($n - 1) * 0.5).ToString([Globalization.CultureInfo]::InvariantCulture) + ',"requiredCommerce":0}' })
  '"' + $id + '":{"id":"' + $id + '","normalizedName":"' + $nom + '","levels":[' + ($niveaux -join ',') + ']}'
}
function Write-Brut([switch]$Vide) {
  $objets = @(
    (Format-Balle $T45 '762x39mm-t-45m1-gzh' $C762 'bullet' 1 65 30 @((Format-Offre $Prapor 272 272 'RUB' 1 $null 1000))),
    (Format-Balle $PS '762x39mm-ps-gzh' $C762 'bullet' 1 61 35 @((Format-Offre $Prapor 327 327 'RUB' 3 $QuetePS 300))),
    (Format-Balle $HP '762x39mm-hp' $C762 'bullet' 1 80 15 @((Format-Offre $Jaeger 92 92 'RUB' 1 $null 1000))),
    (Format-Balle $BP '762x39mm-bp-gzh' $C762 'bullet' 1 58 47 @()),
    (Format-Balle $PP '762x39mm-pp-gzh' $C762 'bullet' 1 59 41 @((Format-Offre $Prapor 1256 1256 'RUB' 4 $null 240))),
    (Format-Balle $M855 '556x45mm-m855' $C556 'bullet' 1 54 31 @((Format-Offre $Peacekeeper 1 151 'USD' 1 $null 300))),
    (Format-Balle $Chevrotine '1270-7mm-buckshot' $C12 'buckshot' 8 39 3 @((Format-Offre $Jaeger 60 60 'RUB' 1 $null 500), (Format-Offre $Prapor 50 50 'RUB' 1 $null 500))),
    # Pas des balles : une fusee eclairante, une grenade de lance-grenades, une grenade a main.
    (Format-Balle $Fusee '26x75mm-flare' 'Caliber26x75' 'bullet' 1 37 0 @((Format-Offre $Prapor 9000 9000 'RUB' 1 $null 5))),
    (Format-Balle $Grenade40 '40x46mm-m406' 'Caliber40x46' 'grenade' 1 199 1 @()),
    '"grenade-main":{"id":"grenade-main","normalizedName":"f-1","types":["ammo","grenade"],"properties":{"propertiesType":"ItemPropertiesGrenade"},"buyFromTrader":[]}',
    # Une boite de 20 balles BP.
    ('"boite-bp":{"id":"boite-bp","normalizedName":"bp-pack","types":["ammo","ammoBox","noFlea"],"properties":null,"containsItems":[{"item":"' + $BP + '","count":20}],"buyFromTrader":[]}'),
    (Format-Arme $SKS 'sks' @($T45, $PS, $HP, $BP, $PP)),
    (Format-Arme $M4 'm4a1' @($M855)),
    (Format-Arme $MP133 'mp-133' @($Chevrotine)),
    (Format-Arme 'pistolet-fusees' 'flare-gun' @($Fusee))
  )
  if ($Vide) { $objets = @($objets | Select-Object -Last 4) }
  [IO.File]::WriteAllText("$Brut\items.json", '{"data":{"items":{' + ($objets -join ',') + '}},"translations":{}}', $Enc)
  $marchands = @((Format-Marchand $Prapor 'prapor' @(0, 6, 21, 36)), (Format-Marchand $Jaeger 'jaeger' @(1, 9, 17, 33)), (Format-Marchand $Peacekeeper 'peacekeeper' @(1, 8, 19, 37)),
    (Format-Marchand $Ref 'ref' @(1, 15, 25, 35)), (Format-Marchand $Toubib 'therapist' @(0, 5, 18, 37)))
  [IO.File]::WriteAllText("$Brut\traders.json", '{"data":{' + ($marchands -join ',') + '},"translations":{}}', $Enc)
  # Trocs : 3 boites de BP contre 2 salieres (ecrit deux fois : en boites, et en balles) ; 1 M855 contre 1,25 piece GP (= 4 contre 5) ;
  # 20 PP contre 19,62 pieces GP (un prix qui ne tombe pas juste : on compte 20 pieces).
  $trocs = @(
    ('{"id":"t1","trader":"' + $Prapor + '","taskUnlock":null,"requiredItems":[{"item":"' + $Saliere + '","count":2,"attributes":{}}],"buyLimit":2,"minTraderLevel":2,"offeredItem":{"item":"boite-bp","count":3,"attributes":{}}}'),
    ('{"id":"t2","trader":"' + $Prapor + '","taskUnlock":null,"requiredItems":[{"item":"' + $Saliere + '","count":2,"attributes":{}}],"buyLimit":2,"minTraderLevel":2,"offeredItem":{"item":"' + $BP + '","count":60,"attributes":{}}}'),
    ('{"id":"t3","trader":"' + $Ref + '","taskUnlock":null,"requiredItems":[{"item":"' + $PieceGP + '","count":1.25,"attributes":{}}],"buyLimit":5,"minTraderLevel":1,"offeredItem":{"item":"' + $M855 + '","count":1,"attributes":{}}}'),
    ('{"id":"t4","trader":"' + $Toubib + '","taskUnlock":null,"requiredItems":[{"item":"' + $Saliere + '","count":1,"attributes":{}}],"buyLimit":5,"minTraderLevel":1,"offeredItem":{"item":"' + $Saliere + '","count":2,"attributes":{}}}'),
    ('{"id":"t5","trader":"' + $Ref + '","taskUnlock":null,"requiredItems":[{"item":"' + $PieceGP + '","count":19.62,"attributes":{}}],"buyLimit":3,"minTraderLevel":2,"offeredItem":{"item":"' + $PP + '","count":20,"attributes":{}}}')
  )
  [IO.File]::WriteAllText("$Brut\barters.json", '{"data":[' + ($trocs -join ',') + '],"translations":{}}', $Enc)
}

if (-not (Test-Path $Exe)) { throw "pas de programme dans $Travail\app" }
if (Get-Process TarkovSentinel -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq $Exe }) { throw "une copie d'essai tourne deja : ferme-la d'abord" }

try {
  # ---------- 1. Sans le fichier des balles ----------
  '1. Sans le fichier des balles'
  Reset-Donnees
  Write-Brut
  Start-Essai
  # Les noms des deux quetes, tels que le programme les affiche.
  $quetes = $Js.DeserializeObject((Get-Texte 'api/base'))['quetes']
  $NomPS = $quetes[$QuetePS]['nom']; $NomJaeger = $quetes[$QueteJaeger]['nom']
  $d = Get-Balles
  Write-Resultat 'pas de fichier : la fenetre le dit (pret = faux)' ($d['pret'] -eq $false)
  $e = Get-Etat
  Write-Resultat 'le conseil des quetes a sa ligne "balles", pas prete' ($e['conseil'].ContainsKey('balles') -and $e['conseil']['balles']['pret'] -eq $false)
  $v = $Js.DeserializeObject((Get-Texte 'api/verification'))
  $ligne = @($v['lignes'] | Where-Object { $_['t'] -like 'Offres des marchands*' })[0]
  Write-Resultat 'le controle "Tout est pret ?" le signale sans en faire un probleme' ($ligne -and $ligne['n'] -eq 'attention' -and $ligne['f'] -and $v['problemes'] -eq 0)
  Write-Resultat 'regler un marchand sans donnees : refuse' ((Set-Marchand $Prapor 2) -eq 400)

  # ---------- 2. Telechargement (faux fichiers) et reduction ----------
  '2. Reduction des fichiers des marchands'
  $r = Send-Maj
  Write-Resultat 'la mise a jour reussit' ($r['ok'] -eq $true -and $r['balles'] -eq 7) "($($r['balles']) balles)"
  Write-Resultat 'balles.json est ecrit et se lit' (Test-Path $Fichier)
  $f = $Js.DeserializeObject([IO.File]::ReadAllText($Fichier, [Text.Encoding]::UTF8))
  Write-Resultat '7 balles gardees (fusee, grenades et boite laissees de cote)' ($f['balles'].Count -eq 7 -and @($f['balles'] | Where-Object { $_['cal'] -like '*26x75*' -or $_['cal'] -like '*40x46*' }).Count -eq 0)
  Write-Resultat '3 armes gardees (le pistolet a fusees est laisse de cote)' ($f['armes'].Count -eq 3)
  Write-Resultat '4 marchands gardes (celui qui ne vend pas de balles est laisse de cote)' ($f['marchands'].Count -eq 4 -and @($f['marchands'] | Where-Object { $_['id'] -eq $Toubib }).Count -eq 0)
  $fbp = @($f['balles'] | Where-Object { $_['id'] -eq $BP })[0]
  Write-Resultat 'le troc ecrit deux fois (boite et balles) n''est garde qu''une fois : 60 balles contre 2' ($fbp['trocs'].Count -eq 1 -and $fbp['trocs'][0]['nb'] -eq 60 -and $fbp['trocs'][0]['contre'][0]['nb'] -eq 2)
  $fm = @($f['balles'] | Where-Object { $_['id'] -eq $M855 })[0]
  Write-Resultat 'un troc a virgule devient entier : 4 balles contre 5 pieces' ($fm['trocs'].Count -eq 1 -and $fm['trocs'][0]['nb'] -eq 4 -and $fm['trocs'][0]['contre'][0]['nb'] -eq 5)
  $fp = @($f['balles'] | Where-Object { $_['id'] -eq $PP })[0]
  Write-Resultat 'un prix en pieces qui ne tombe pas juste est arrondi a la piece au-dessus : 20 contre 20' ($fp['trocs'].Count -eq 1 -and $fp['trocs'][0]['nb'] -eq 20 -and $fp['trocs'][0]['contre'][0]['nb'] -eq 20)
  Write-Resultat 'le journal note la mise a jour' ((Get-Journal) -match 'offres des marchands mises . jour : 7 balles, 7 offres, 3 trocs, 3 armes')

  # ---------- 3. Le conseil avec des marchands au niveau 1 ----------
  '3. Marchands au niveau 1'
  $d = Get-Balles
  Write-Resultat 'la fenetre a ses donnees' ($d['pret'] -eq $true -and $d['calibres'].Count -eq 3 -and $d['date'] -match '^\d\d/\d\d/\d\d\d\d$')
  Write-Resultat 'aucune balle au marche aux puces dans cet essai' ($d['puces'] -eq $false)
  $mp = Get-Marchand $d $Prapor; $mj = Get-Marchand $d $Jaeger
  Write-Resultat 'Prapor : niveau 1 par defaut, pas encore dit' ($mp['niveau'] -eq 1 -and $mp['dit'] -eq $false -and $mp['max'] -eq 4 -and $mp['nom'] -eq 'Prapor')
  Write-Resultat 'Prapor : la note dit ce qu''il faut pour son niveau 2' ($mp['note'] -match 'niveau 2' -and $mp['note'] -match 'niveau 6')
  Write-Resultat 'Jaeger : pas encore ouvert, avec la quete qui l''ouvre' ($mj['niveau'] -eq 0 -and $mj['peutFermer'] -eq $true -and $mj['note'].Contains($NomJaeger))
  Write-Resultat 'les calibres sont ranges du plus percant au moins percant' ((($d['calibres'] | ForEach-Object { $_['id'] }) -join ',') -eq "$C556,$C762,$C12")
  $c = Get-Calibre $d $C762
  Write-Resultat '7,62 x 39 : nom francais et arme SKS' ($c['nom'] -eq '7,62 x 39 mm' -and $c['armes'].Count -eq 1 -and $c['armes'][0]['court'] -eq 'SKS')
  Write-Resultat '7,62 x 39 : la meilleure a acheter est T-45M1' ($c['meilleure'] -eq $T45)
  $b = Get-Balle $c $T45
  Write-Resultat 'T-45M1 : nom court, classe 3, offre Prapor 272 roubles' ($b['court'] -eq 'T-45M1' -and $b['classe'] -eq 3 -and $b['etat'] -eq 'achat' -and $b['offres'][0]['ok'] -eq $true -and $b['offres'][0]['prix'] -eq 272 -and $b['offres'][0]['limite'] -eq 1000)
  Write-Resultat 'les balles sont rangees par penetration' ((($c['balles'] | ForEach-Object { $_['pen'] }) -join ',') -eq '47,41,35,30,15')
  Write-Resultat 'ensuite : PS (le moins de chemin), avec ce qu''il faut' ($c['ensuite']['id'] -eq $PS -and $c['ensuite']['comment'] -match 'Prapor niveau 3' -and $c['ensuite']['comment'].Contains($NomPS))
  $b = Get-Balle $c $PS
  Write-Resultat 'PS : pas encore, il manque le niveau et la quete' ($b['etat'] -eq 'plusTard' -and $b['offres'][0]['ok'] -eq $false -and $b['offres'][0]['manque'] -match 'niveau 3' -and $b['presque'] -eq $true)
  $b = Get-Balle $c $HP
  Write-Resultat 'HP : Jaeger pas encore ouvert' ($b['etat'] -eq 'plusTard' -and $b['offres'][0]['manque'] -match 'pas encore ouvert')
  $b = Get-Balle $c $BP
  Write-Resultat 'BP : seulement en troc, pas encore (Prapor niveau 2)' ($b['etat'] -eq 'plusTard' -and $b['offres'].Count -eq 0 -and $b['trocs'][0]['nb'] -eq '60' -and $b['trocs'][0]['contre'][0] -match '^2 . Sali.re$' -and $b['trocs'][0]['manque'] -match 'niveau 2')
  $c = Get-Calibre $d $C556
  $b = Get-Balle $c $M855
  Write-Resultat 'M855 : prix en dollars avec l''equivalent en roubles' ($c['meilleure'] -eq $M855 -and $b['offres'][0]['monnaie'] -eq 'USD' -and $b['offres'][0]['prixMonnaie'] -eq 1 -and $b['offres'][0]['prix'] -eq 151)
  Write-Resultat 'M855 : troc chez Ref possible, 4 contre 5 pieces GP' ($b['trocs'][0]['ok'] -eq $true -and $b['trocs'][0]['nb'] -eq '4' -and $b['trocs'][0]['contre'][0] -match '^5 . Pi.ce GP$')
  $c = Get-Calibre $d $C12
  $b = Get-Balle $c $Chevrotine
  Write-Resultat 'chevrotine : 8 plombs, classe 0, le marchand ouvert en premier' ($b['nb'] -eq 8 -and $b['classe'] -eq 0 -and $b['type'] -eq 'buckshot' -and $b['offres'][0]['marchand'] -eq 'Prapor' -and $b['offres'][0]['ok'] -eq $true -and $b['offres'][1]['ok'] -eq $false)

  # ---------- 4. Le niveau des marchands et les quetes changent le conseil ----------
  '4. Niveaux des marchands et quetes'
  Write-Resultat 'Prapor niveau 2 : accepte' ((Set-Marchand $Prapor 2) -eq 200)
  $d = Get-Balles; $c = Get-Calibre $d $C762
  Write-Resultat 'Prapor niveau 2 : note comme dit par toi' ((Get-Marchand $d $Prapor)['niveau'] -eq 2 -and (Get-Marchand $d $Prapor)['dit'] -eq $true -and $d['marchandsDits'] -eq $true)
  Write-Resultat 'Prapor niveau 2 : le troc de BP devient possible, l''achat reste T-45M1' ((Get-Balle $c $BP)['etat'] -eq 'troc' -and $c['meilleure'] -eq $T45)
  $null = Set-Marchand $Prapor 3
  $d = Get-Balles; $c = Get-Calibre $d $C762
  Write-Resultat 'Prapor niveau 3, quete pas finie : toujours T-45M1, il ne manque que la quete' ($c['meilleure'] -eq $T45 -and $c['ensuite']['id'] -eq $PS -and $c['ensuite']['comment'] -notmatch 'niveau \d' -and $c['ensuite']['comment'].Contains($NomPS))
  $null = Send-Api 'quete' ('{"id":"' + $QuetePS + '","statut":"finie"}')
  $d = Get-Balles; $c = Get-Calibre $d $C762
  Write-Resultat 'quete finie : la meilleure devient PS' ($c['meilleure'] -eq $PS -and (Get-Balle $c $PS)['etat'] -eq 'achat' -and $c['ensuite']['id'] -eq $PP)
  $null = Set-Marchand $Prapor 4
  $d = Get-Balles; $c = Get-Calibre $d $C762
  Write-Resultat 'Prapor niveau 4 : la meilleure devient PP, plus rien a viser en achat' ($c['meilleure'] -eq $PP -and -not $c.ContainsKey('ensuite'))
  Write-Resultat 'les calibres changent d''ordre : 7,62 x 39 passe devant' ($d['calibres'][0]['id'] -eq $C762)
  Write-Resultat 'Jaeger niveau 1 : accepte' ((Set-Marchand $Jaeger 1) -eq 200)
  $d = Get-Balles; $c = Get-Calibre $d $C762
  Write-Resultat 'Jaeger ouvert : HP s''achete' ((Get-Balle $c $HP)['etat'] -eq 'achat' -and (Get-Marchand $d $Jaeger)['niveau'] -eq 1)
  $b = Get-Balle (Get-Calibre $d $C12) $Chevrotine
  Write-Resultat 'chevrotine : deux marchands ouverts, le moins cher en premier' ($b['offres'][0]['prix'] -eq 50 -and $b['offres'][1]['ok'] -eq $true)
  $null = Set-Marchand $Jaeger 0
  Write-Resultat 'Jaeger referme a la main' ((Get-Marchand (Get-Balles) $Jaeger)['niveau'] -eq 0)

  # ---------- 5. Demandes qui n'ont pas de sens ----------
  '5. Demandes sans queue ni tete'
  Write-Resultat 'marchand inconnu : refuse' ((Set-Marchand 'nimporte' 2) -eq 400)
  Write-Resultat 'niveau absent : refuse' ((Send-Api 'marchand' ('{"id":"' + $Prapor + '"}')) -eq 400)
  $null = Set-Marchand $Prapor 9
  Write-Resultat 'niveau 9 : ramene a 4' ((Get-Marchand (Get-Balles) $Prapor)['niveau'] -eq 4)
  $null = Set-Marchand $Prapor 0
  Write-Resultat 'Prapor niveau 0 : ramene a 1 (lui est toujours ouvert)' ((Get-Marchand (Get-Balles) $Prapor)['niveau'] -eq 1)
  Write-Resultat 'arme inconnue : refusee' ((Send-Api 'mon-arme' '{"id":"nimporte"}') -eq 400)
  $code = Send-Api 'marchand' '{ceci nest pas du json'
  Write-Resultat 'demande mal ecrite : pas de plantage' ($code -ge 200 -and $code -lt 500) "(code $code)"

  # ---------- 6. Mon arme ----------
  '6. Mon arme'
  Write-Resultat 'choisir le SKS : accepte' ((Send-Api 'mon-arme' ('{"id":"' + $SKS + '"}')) -eq 200)
  $d = Get-Balles
  Write-Resultat 'la fenetre retient mon arme et son calibre' ($d['monArme']['id'] -eq $SKS -and $d['monArme']['cal'] -eq $C762 -and $d['monArme']['court'] -eq 'SKS')
  $k = (Get-Etat)['conseil']['balles']
  Write-Resultat 'le conseil des quetes donne la balle pour mon arme' ($k['arme'] -eq 'SKS' -and $k['balle'] -eq 'T-45M1' -and $k['classe'] -eq 3 -and $k['offre']['marchand'] -eq 'Prapor' -and $k['offre']['prix'] -eq 272)
  $cfg = $Js.DeserializeObject([IO.File]::ReadAllText("$Donnees\config.json", [Text.Encoding]::UTF8))
  Write-Resultat 'c''est enregistre dans les reglages' ($cfg['Armes']['Pve'] -eq $SKS -and $cfg['Marchands']['Pve']['prapor'] -eq 1 -and $cfg['Marchands']['Pve']['jaeger'] -eq 0)
  $null = Set-Marchand $Prapor 3

  # ---------- 7. Tout est retrouve apres un redemarrage ----------
  '7. Redemarrage'
  Stop-Essai
  Start-Essai
  $d = Get-Balles
  Write-Resultat 'apres redemarrage : donnees, niveaux et arme retrouves' ($d['pret'] -eq $true -and (Get-Marchand $d $Prapor)['niveau'] -eq 3 -and $d['monArme']['id'] -eq $SKS -and (Get-Calibre $d $C762)['meilleure'] -eq $PS)
  $v = $Js.DeserializeObject((Get-Texte 'api/verification'))
  $ligne = @($v['lignes'] | Where-Object { $_['t'] -like 'Offres des marchands*' })[0]
  Write-Resultat 'le controle "Tout est pret ?" est content des offres' ($ligne['n'] -eq 'ok' -and $ligne['d'] -match '^7 balles')

  # ---------- 8. Nouveau wipe ----------
  '8. Nouveau wipe'
  Write-Resultat 'nouveau wipe : accepte' ((Send-Api 'nouveau-wipe') -eq 200)
  $d = Get-Balles
  Write-Resultat 'les marchands repartent du niveau 1, plus d''arme' ((Get-Marchand $d $Prapor)['niveau'] -eq 1 -and (Get-Marchand $d $Prapor)['dit'] -eq $false -and -not $d.ContainsKey('monArme'))
  Write-Resultat 'la quete finie est oubliee : retour a T-45M1' ((Get-Calibre $d $C762)['meilleure'] -eq $T45)
  Write-Resultat 'le conseil des quetes n''a plus d''arme' (-not (Get-Etat)['conseil']['balles'].ContainsKey('arme'))

  # ---------- 9. Donnees incompletes : rien n'est remplace ----------
  '9. Donnees incompletes'
  $avant = (Get-FileHash $Fichier).Hash
  Write-Brut -Vide
  $r = Send-Maj
  Write-Resultat 'des donnees sans balles sont refusees, avec une explication' ($r['ok'] -eq $false -and $r['erreur'] -match 'incompl')
  Write-Resultat 'le bon fichier n''a pas bouge' ((Get-FileHash $Fichier).Hash -eq $avant)
  Write-Resultat 'le conseil marche toujours' ((Get-Calibre (Get-Balles) $C762)['meilleure'] -eq $T45)
  Remove-Item "$Brut\items.json" -Force
  $r = Send-Maj
  Write-Resultat 'fichier manquant : refuse sans plantage' ($r['ok'] -eq $false -and (Get-FileHash $Fichier).Hash -eq $avant)

  # ---------- 10. Fichier des balles abime ----------
  '10. Fichier abime'
  Stop-Essai
  [IO.File]::WriteAllText($Fichier, '{"date":"2026-12-26T10:00:00","balles":[{"id":"x","cal"', $Enc)
  Start-Essai
  Write-Resultat 'fichier abime : le programme demarre quand meme, sans balles' ((Get-Balles)['pret'] -eq $false -and (Get-Etat)['mode'] -eq 'Pve')
  Write-Resultat 'le journal le dit' ((Get-Journal) -match 'lecture de balles\.json')
  Write-Brut
  $r = Send-Maj
  Write-Resultat 'une mise a jour remet tout en place' ($r['ok'] -eq $true -and (Get-Calibre (Get-Balles) $C762)['meilleure'] -eq $T45)
  Write-Resultat 'aucune erreur imprevue pendant tout l''essai' (-not (Test-Path "$Travail\app\erreur.txt") -and (Get-Journal) -notmatch 'ERREUR IMPR')
}
finally {
  Stop-Essai
  # La copie d'essai est rendue comme avant : sans fichier de balles.
  Remove-Item $Fichier, "$Fichier.bak", "$Fichier.tmp" -Force -ErrorAction SilentlyContinue
}

''
if ($script:Rates.Count -eq 0) { "TOUT EST BON : $($script:Bons) controles." }
else { "RATE : $($script:Rates.Count) sur $($script:Bons + $script:Rates.Count)"; $script:Rates | ForEach-Object { "  - $_" }; exit 1 }
