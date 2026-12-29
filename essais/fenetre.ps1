# Essai de la touche "carte devant le jeu", sur une copie du programme et sur une petite fenetre a part.
# (Fichier sans accents expres : Windows PowerShell 5.1 lit mal les accents d'un .ps1 sans marque d'encodage.)
#
#   essais\fenetre.ps1 -Travail <dossier avec app\ et donnees\> [-Port 7431]
#
# Rien n'est envoye au jeu, aucune touche n'est pressee et la vraie carte n'est pas deplacee :
#   - la fenetre deplacee est une petite fenetre d'essai, creee ici, qui ne prend jamais la main ;
#   - elle est montree "devant" sur l'ecran le plus a gauche (--ecran 0), pas sur celui que tu regardes ;
#   - l'appui sur la touche est imite par un message envoye au programme d'essai, pas par le clavier.
param(
  [Parameter(Mandatory)][string]$Travail,
  [int]$Port = 7431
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
$Titre = 'Essai BT fenetre'
$script:Rate = 0

Add-Type -AssemblyName System.Windows.Forms, System.Drawing
Add-Type -ReferencedAssemblies System.Windows.Forms, System.Drawing -TypeDefinition @'
using System;
using System.Runtime.InteropServices;
using System.Windows.Forms;
// Une fenetre qui ne prend jamais la main (WS_EX_NOACTIVATE) : l'essai ne derange pas ce que tu fais.
public class FenetreEssai : Form {
  protected override bool ShowWithoutActivation { get { return true; } }
  protected override CreateParams CreateParams { get { CreateParams p = base.CreateParams; p.ExStyle |= 0x08000000; return p; } }
}
public static class W {
  [StructLayout(LayoutKind.Sequential)] public struct RECT { public int L, T, R, B; }
  [StructLayout(LayoutKind.Sequential)] public struct PLACE { public int length, flags, showCmd, minX, minY, maxX, maxY; public RECT normal; }
  [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
  [DllImport("user32.dll")] public static extern bool GetWindowPlacement(IntPtr h, ref PLACE p);
  [DllImport("user32.dll", EntryPoint = "GetWindowLongW")] public static extern int GetWindowLong(IntPtr h, int i);
  [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
[DllImport("user32.dll")] public static extern int GetWindowThreadProcessId(IntPtr h, out int pid);
  [DllImport("user32.dll")] public static extern bool IsIconic(IntPtr h);
  [DllImport("user32.dll")] public static extern bool IsZoomed(IntPtr h);
  [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr h, int c);
  [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr FindWindowEx(IntPtr parent, IntPtr apres, string classe, string titre);
  [DllImport("user32.dll")] public static extern bool PostMessage(IntPtr h, int m, IntPtr w, IntPtr l);
  [DllImport("user32.dll")] public static extern bool RegisterHotKey(IntPtr h, int id, uint mod, uint vk);
  [DllImport("user32.dll")] public static extern bool UnregisterHotKey(IntPtr h, int id);
}
'@

function Wait-Pompe([int]$ms) {   # laisse la fenetre d'essai repondre a Windows pendant qu'on attend
  $fin = (Get-Date).AddMilliseconds($ms)
  while ((Get-Date) -lt $fin) { [System.Windows.Forms.Application]::DoEvents(); Start-Sleep -Milliseconds 15 }
}
function Get-Etat { (Invoke-WebRequest "$Url/api/etat" -UseBasicParsing -TimeoutSec 10).Content | ConvertFrom-Json }
function Send-Api($chemin, $corps) {
  try { $c = (Invoke-WebRequest "$Url/api/$chemin" -Method Post -ContentType 'application/json' -Body ($corps | ConvertTo-Json -Compress) -UseBasicParsing -TimeoutSec 10).StatusCode }
  catch { if ($_.Exception.Response) { $c = [int]$_.Exception.Response.StatusCode } else { throw } }
  Wait-Pompe 700
  $c
}
function Get-Fenetre {
  $r = New-Object W+RECT; $null = [W]::GetWindowRect($script:H, [ref]$r)
  [pscustomobject]@{
    Zone = "$($r.L),$($r.T) $($r.R - $r.L)x$($r.B - $r.T)"
    Devant = ([W]::GetWindowLong($script:H, -20) -band 8) -ne 0
    Reduite = [W]::IsIconic($script:H); Agrandie = [W]::IsZoomed($script:H)
  }
}
function Get-Zone($e, $l, $h, $x, $y) {   # le meme calcul que Devant.Zone dans le programme
  "$($e.X + [int][Math]::Truncate($e.Width * $x)),$($e.Y + [int][Math]::Truncate($e.Height * $y)) $([int][Math]::Truncate($e.Width * $l))x$([int][Math]::Truncate($e.Height * $h))"
}
function Test-Vrai($quoi, [bool]$ok, $detail = '') {
  if ($ok) { "  ok    $quoi" } else { $script:Rate++; "  RATE  $quoi  $detail" }
}
function Stop-Essai {
  if (Test-Path "$Travail\pid.txt") {
    $id = [int](Get-Content "$Travail\pid.txt"); $p = Get-Process -Id $id -ErrorAction SilentlyContinue
    if ($p -and $p.Path -eq "$Travail\app\TarkovSentinel.exe") { Stop-Process -Id $id -Force; $null = $p.WaitForExit(5000) }
    Remove-Item "$Travail\pid.txt" -Force
  }
}

# ---------- Depart propre ----------
# Rien n'est efface avant d'etre sur que -Travail est bien une copie d'essai (elle a le programme).
if (-not (Test-Path -LiteralPath "$Travail\app\TarkovSentinel.exe")) { throw "pas de programme dans $Travail\app" }
Stop-Essai
New-Item -ItemType Directory -Force "$Travail\captures", "$Travail\logs" | Out-Null
Remove-Item "$Travail\logs\*" -Recurse -Force -ErrorAction SilentlyContinue
Get-ChildItem "$Travail\captures" -File | Remove-Item -Force -Confirm:$false
Remove-Item "$Travail\donnees\journal.txt", "$Travail\app\erreur.txt" -Force -ErrorAction SilentlyContinue
Copy-Item "$Ici\fixtures\etat.json", "$Ici\fixtures\config.json" "$Travail\donnees\" -Force

$ecrans = [System.Windows.Forms.Screen]::AllScreens | Sort-Object { $_.Bounds.X }, { $_.Bounds.Y }
$ecran = $ecrans[0].Bounds; $libre = $ecrans[0].WorkingArea
$depart = New-Object System.Drawing.Rectangle ($libre.X + 120), ($libre.Y + 120), 640, 400
$f = New-Object FenetreEssai
$f.Text = $Titre; $f.ShowInTaskbar = $false; $f.StartPosition = 'Manual'; $f.Bounds = $depart
$f.Show(); $script:H = $f.Handle
Wait-Pompe 300
$avantPlan = [W]::GetForegroundWindow()
$zoneDepart = (Get-Fenetre).Zone

$p = Start-Process "$Travail\app\TarkovSentinel.exe" -ArgumentList '--sans-navigateur', '--muet', '--port', $Port, '--captures', "`"$Travail\captures`"", '--journaux', "`"$Travail\logs`"", '--fenetre', "`"$Titre`"", '--ecran', '0' -WorkingDirectory "$Travail\app" -PassThru
$p.Id | Set-Content "$Travail\pid.txt"
try {
  foreach ($i in 1..60) { try { $e = Get-Etat; if ($e.reglages) { break } } catch { }; Wait-Pompe 500 }
  "ecran d'essai : $($ecran.Width)x$($ecran.Height) a ($($ecran.X),$($ecran.Y)) ; fenetre d'essai : $zoneDepart"

  '--- reglages ---'
  $e = Get-Etat
  Test-Vrai 'touche par defaut : F9' ($e.reglages.toucheDevant -eq 'F9') $e.reglages.toucheDevant
  Test-Vrai 'taille par defaut : grand' ($e.reglages.devantTaille -eq 'grand') $e.reglages.devantTaille
  $null = Send-Api 'reglages' @{ toucheDevant = 'ScrollLock' }; $e = Get-Etat
  Test-Vrai 'touche changee et reservee aupres de Windows' ($e.reglages.toucheDevant -eq 'ScrollLock' -and $e.reglages.toucheDevantPrise) "$($e.reglages.toucheDevant) / $($e.reglages.toucheDevantPrise)"
  $null = Send-Api 'reglages' @{ toucheDevant = 'F10' }; $e = Get-Etat
  Test-Vrai 'touche refusee (F10 = la capture) : rien ne change' ($e.reglages.toucheDevant -eq 'ScrollLock' -and $e.reglages.toucheDevantPrise) $e.reglages.toucheDevant

  '--- fenetre normale, taille grande ---'
  $c = Send-Api 'devant' @{}; $x = Get-Fenetre; $attendu = Get-Zone $ecran 0.70 0.82 0.15 0.09
  Test-Vrai 'bouton Essayer accepte' ($c -eq 200) $c
  Test-Vrai 'passee devant, a la bonne place' ($x.Devant -and $x.Zone -eq $attendu) "$($x.Zone) (attendu $attendu), devant=$($x.Devant)"
  $null = Send-Api 'devant' @{}; $x = Get-Fenetre
  Test-Vrai 'remise a sa place, plus devant' (-not $x.Devant -and $x.Zone -eq $zoneDepart) "$($x.Zone) (attendu $zoneDepart), devant=$($x.Devant)"

  '--- appui sur la touche (message de Windows imite, pas le clavier) ---'
  # [NullString]::Value : sans cela PowerShell envoie un texte vide au lieu de "n'importe quelle classe".
  $r = [W]::FindWindowEx([IntPtr](-3), [IntPtr]::Zero, [NullString]::Value, "TarkovSentinel touches $Port")
  Test-Vrai 'recepteur de la touche trouve' ($r -ne [IntPtr]::Zero)
  $null = [W]::PostMessage($r, 0x0312, [IntPtr]0x4254, [IntPtr]::Zero); Wait-Pompe 700; $x = Get-Fenetre
  Test-Vrai 'un appui : devant' ($x.Devant -and $x.Zone -eq $attendu) $x.Zone
  $null = [W]::PostMessage($r, 0x0312, [IntPtr]0x4254, [IntPtr]::Zero); Wait-Pompe 700; $x = Get-Fenetre
  Test-Vrai 'un autre appui : a sa place' (-not $x.Devant -and $x.Zone -eq $zoneDepart) $x.Zone
  $null = [W]::PostMessage($r, 0x0312, [IntPtr]0x1111, [IntPtr]::Zero); Wait-Pompe 500; $x = Get-Fenetre
  Test-Vrai 'une autre touche que la notre : rien ne bouge' (-not $x.Devant -and $x.Zone -eq $zoneDepart) $x.Zone

  '--- tailles moyenne et petite ---'
  $null = Send-Api 'reglages' @{ devantTaille = 'moyen' }; $null = Send-Api 'devant' @{}; $x = Get-Fenetre; $a = Get-Zone $ecran 0.45 0.72 0.54 0.14
  Test-Vrai 'moyenne, a droite' ($x.Devant -and $x.Zone -eq $a) "$($x.Zone) (attendu $a)"
  $null = Send-Api 'devant' @{}
  $null = Send-Api 'reglages' @{ devantTaille = 'petit' }; $null = Send-Api 'devant' @{}; $x = Get-Fenetre; $a = Get-Zone $ecran 0.30 0.45 0.69 0.02
  Test-Vrai 'petite, en haut a droite' ($x.Devant -and $x.Zone -eq $a) "$($x.Zone) (attendu $a)"
  $null = Send-Api 'devant' @{}; $x = Get-Fenetre
  Test-Vrai 'remise a sa place' (-not $x.Devant -and $x.Zone -eq $zoneDepart) $x.Zone
  $null = Send-Api 'reglages' @{ devantTaille = 'enorme' }; $e = Get-Etat
  Test-Vrai 'taille inconnue refusee' ($e.reglages.devantTaille -eq 'petit') $e.reglages.devantTaille
  $null = Send-Api 'reglages' @{ devantTaille = 'grand' }

  '--- fenetre reduite dans la barre des taches ---'
  $null = [W]::ShowWindow($script:H, 7); Wait-Pompe 400
  $pl = New-Object W+PLACE; $pl.length = 44; $null = [W]::GetWindowPlacement($script:H, [ref]$pl); $normalAvant = "$($pl.normal.L),$($pl.normal.T),$($pl.normal.R),$($pl.normal.B)"
  $null = Send-Api 'devant' @{}; $x = Get-Fenetre
  Test-Vrai 'sortie de la barre des taches et devant' ($x.Devant -and -not $x.Reduite -and $x.Zone -eq $attendu) "$($x.Zone), reduite=$($x.Reduite)"
  $null = Send-Api 'devant' @{}; $x = Get-Fenetre
  $pl = New-Object W+PLACE; $pl.length = 44; $null = [W]::GetWindowPlacement($script:H, [ref]$pl); $normalApres = "$($pl.normal.L),$($pl.normal.T),$($pl.normal.R),$($pl.normal.B)"
  Test-Vrai 'de nouveau reduite, et sa place normale est gardee' (-not $x.Devant -and $x.Reduite -and $normalApres -eq $normalAvant) "reduite=$($x.Reduite), $normalApres (attendu $normalAvant)"
  $null = [W]::ShowWindow($script:H, 4); Wait-Pompe 400

  '--- fenetre agrandie (plein ecran de Windows) ---'
  $null = [W]::ShowWindow($script:H, 3); Wait-Pompe 400; $x = Get-Fenetre
  Test-Vrai "(preparation : la fenetre d'essai est agrandie)" $x.Agrandie
  $null = Send-Api 'devant' @{}; $x = Get-Fenetre
  Test-Vrai "devant, a la bonne place, plus agrandie" ($x.Devant -and -not $x.Agrandie -and $x.Zone -eq $attendu) "$($x.Zone), agrandie=$($x.Agrandie)"
  $null = Send-Api 'devant' @{}; $x = Get-Fenetre; $a = "$($libre.X),$($libre.Y) $($libre.Width)x$($libre.Height)"
  Test-Vrai "remise sur tout son ecran" (-not $x.Devant -and $x.Zone -eq $a) "$($x.Zone) (attendu $a)"

  '--- touche deja prise par un autre programme ---'
  $pris = [W]::RegisterHotKey([IntPtr]::Zero, 1, 0, 0x13)   # cet essai prend lui-meme la touche Pause
  $null = Send-Api 'reglages' @{ toucheDevant = 'Pause' }; $e = Get-Etat
  Test-Vrai 'Pause choisie mais pas reservee : la page le dira' ($pris -and $e.reglages.toucheDevant -eq 'Pause' -and -not $e.reglages.toucheDevantPrise) "pris=$pris, $($e.reglages.toucheDevant) / $($e.reglages.toucheDevantPrise)"
  $null = [W]::UnregisterHotKey([IntPtr]::Zero, 1)
  $null = Send-Api 'reglages' @{ toucheDevant = 'Pause' }; $e = Get-Etat
  Test-Vrai 'une fois liberee, elle est reservee' ($e.reglages.toucheDevantPrise) $e.reglages.toucheDevantPrise
  $null = Send-Api 'reglages' @{ toucheDevant = '' }; $e = Get-Etat
  Test-Vrai 'aucune touche : plus rien de reserve' ($e.reglages.toucheDevant -eq '' -and -not $e.reglages.toucheDevantPrise) "$($e.reglages.toucheDevant) / $($e.reglages.toucheDevantPrise)"

  '--- la main ---'
  # Ce qui compte : le programme d'essai (ou sa fenetre) n'a pas pris la main. Si une AUTRE fenetre est passee devant
  # pendant l'essai (toi, ou Windows), ce n'est pas le programme : on le note sans compter un rate.
  $devantFin = [W]::GetForegroundWindow(); $pidDevant = 0; $null = [W]::GetWindowThreadProcessId($devantFin, [ref]$pidDevant)
  $nomDevant = try { (Get-Process -Id $pidDevant -ErrorAction Stop).ProcessName } catch { '?' }
  Test-Vrai "le programme n'a pas pris la main" ($devantFin -eq $avantPlan -or ($pidDevant -ne $p.Id -and $pidDevant -ne $PID -and $devantFin -ne $script:H)) "($nomDevant est devant)"
  if ($devantFin -ne $avantPlan -and $pidDevant -ne $p.Id -and $pidDevant -ne $PID) { "  note  une autre fenetre est passee devant pendant l'essai ($nomDevant) : ce n'est pas le programme" }
  Test-Vrai "pas d'erreur du programme" (-not (Test-Path "$Travail\app\erreur.txt"))
  '--- journal ---'
  Get-Content "$Travail\donnees\journal.txt" -Encoding UTF8 | Where-Object { $_ -match 'touche|devant|ERREUR' }
}
finally {
  Stop-Essai
  $f.Close(); $f.Dispose()
}
if ($script:Rate) { "RESULTAT : $($script:Rate) essai(s) rate(s)"; exit 1 } else { 'RESULTAT : tout est bon' }
