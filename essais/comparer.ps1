# Compare deux dossiers de reponses ecrits par scenario.ps1 et montre chaque ligne qui differe.
param([Parameter(Mandatory)][string]$Avant, [Parameter(Mandatory)][string]$Apres, [int]$Max = 12)
$total = 0
$noms = @(Get-ChildItem $Avant -File | ForEach-Object Name) + @(Get-ChildItem $Apres -File | ForEach-Object Name) | Sort-Object -Unique
foreach ($n in $noms) {
  if (-not (Test-Path "$Avant\$n")) { "+ $n : nouveau fichier"; $total++; continue }
  if (-not (Test-Path "$Apres\$n")) { "- $n : fichier disparu"; $total++; continue }
  $a = @(Get-Content "$Avant\$n" -Encoding utf8); $b = @(Get-Content "$Apres\$n" -Encoding utf8)
  # D'abord le texte exact : Compare-Object, lui, ne voit ni un changement d'ordre ni une majuscule changee.
  if (($a -join "`n") -ceq ($b -join "`n")) { continue }
  $d = @(Compare-Object $a $b -CaseSensitive)
  if ($d.Count -eq 0) { $total++; "=== $n : les memes lignes, mais pas dans le meme ordre ==="; continue }
  $total += $d.Count
  "=== $n : $($d.Count) ligne(s) differente(s) ==="
  $d | Select-Object -First $Max | ForEach-Object { $s = [string]$_.InputObject; $(if ($_.SideIndicator -eq '<=') { '  avant : ' } else { '  apres : ' }) + $s.Substring(0, [Math]::Min(230, $s.Length)) }
}
if ($total -eq 0) { "IDENTIQUE : $($noms.Count) fichiers compares, aucune difference" } else { "$total difference(s) en tout" }
