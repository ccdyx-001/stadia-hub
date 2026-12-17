#requires -Version 7
<#
  Stadia Hub - Stadia Controller build script
  Rebuilds the GLB, studio renders, validation report and contact sheet from
  stadia_controller.sculta using sculta 0.4.7.

  Quick start (from research\3d):
      pwsh -File scripts\build.ps1
  Force the npm/npx route (cross-platform WASM, downloads sculta-3d@0.4.7):
      pwsh -File scripts\build.ps1 -UseNpx
  Also copy the GLB into the web app public models folder:
      pwsh -File scripts\build.ps1 -CopyToApp

  Requirements: Node.js >= 18 (preferred local package in upstream\package or npx),
                Python 3 with Pillow (contact sheet + validation only).
#>
param([switch]$UseNpx, [switch]$CopyToApp)
$ErrorActionPreference = 'Stop'

$root = Split-Path -Parent $PSScriptRoot
if (-not (Test-Path (Join-Path $root 'stadia_controller.sculta'))) {
    $cwd = (Get-Location).Path
    if (Test-Path (Join-Path $cwd 'stadia_controller.sculta')) { $root = $cwd }
    else { throw "Cannot find stadia_controller.sculta. Run this from research\3d or keep scripts\ next to the source." }
}
$src = Join-Path $root 'stadia_controller.sculta'
$out = Join-Path $root 'output'
$renders = Join-Path $out 'renders'
New-Item -ItemType Directory -Force -Path $out, $renders | Out-Null

$localCli = Join-Path $root 'upstream\package\bin\sculta.mjs'
if ($UseNpx -or -not (Test-Path $localCli)) {
    $cmd = 'npx'; $pre = @('-y', 'sculta-3d'); $route = 'npx -y sculta-3d'
} else {
    $cmd = 'node'; $pre = @($localCli); $route = "node $localCli"
}
Write-Host "[build] sculta route: $route"
Write-Host "[build] source: $src"

# ---------- 1. evaluate + export + hero render (strict, full scene) ----------
$glb = Join-Path $out 'stadia-controller.glb'
$hero = Join-Path $renders 'hero_iso.png'
$evalLog = Join-Path $out 'build_eval.txt'
& $cmd @pre eval --strict --critique --scene --out $glb --render $hero --view iso --size 1400 $src *> $evalLog
if ($LASTEXITCODE -ne 0) { Get-Content $evalLog -Tail 25; throw "sculta eval failed with exit code $LASTEXITCODE" }
Get-Content $evalLog -TotalCount 2

# full machine-readable observation (part invariants, bbox, volume ...)
& $cmd @pre eval --strict --scene --json $src 2>$null | Set-Content -LiteralPath (Join-Path $out 'model_observation.json') -Encoding UTF8
if ($LASTEXITCODE -ne 0) { throw "sculta observation JSON failed with exit code $LASTEXITCODE" }

# ---------- 2. other studio views ----------
Copy-Item -LiteralPath $hero -Destination (Join-Path $renders 'iso.png') -Force
foreach ($v in @('top', 'front', 'back', 'right')) {
    & $cmd @pre render --scene --view $v --size 1400 --out (Join-Path $renders "$v.png") $src 2>$null | Out-Null
    if ($LASTEXITCODE -ne 0) { throw "render $v failed with exit code $LASTEXITCODE" }
}
& $cmd @pre render --scene --view quad --size 1600 --out (Join-Path $renders 'quad.png') $src 2>$null | Out-Null
if ($LASTEXITCODE -ne 0) { throw "render quad failed with exit code $LASTEXITCODE" }

# ---------- 3. deterministic lint + native inspect (when available) ----------
& $cmd @pre lint --json --scene $src 2>$null | Set-Content -LiteralPath (Join-Path $out 'lint.json') -Encoding UTF8
$native = Join-Path $root 'upstream\sculta-native\sculta.exe'
if (Test-Path $native) {
    & $native inspect --unit mm $glb > (Join-Path $out 'inspect_native.txt') 2>&1
    if ($LASTEXITCODE -ne 0) { Write-Warning 'native sculta inspect failed (non-fatal)' }
}

# ---------- 4. GLB structure validation + contact sheet ----------
$sdir = $PSScriptRoot
if (-not (Test-Path (Join-Path $sdir 'validate_glb.py'))) { $sdir = Join-Path $root 'scripts' }
python (Join-Path $sdir 'validate_glb.py') $glb (Join-Path $out 'glb_validation.json') *> (Join-Path $out 'glb_validation.txt')
if ($LASTEXITCODE -ne 0) { Get-Content (Join-Path $out 'glb_validation.txt') -Tail 20; throw "validate_glb.py failed with exit code $LASTEXITCODE" }
Get-Content (Join-Path $out 'glb_validation.txt') -TotalCount 6
python (Join-Path $sdir 'make_contact_sheet.py') $renders (Join-Path $renders 'hero_sheet.png')
if ($LASTEXITCODE -ne 0) { Write-Warning 'contact sheet skipped (Python Pillow required)' }

# ---------- 5. keep source/docs beside the build ----------
foreach ($f in @('stadia_controller.sculta', 'README.md', 'REPORT.md', 'SOURCES.md')) {
    $p = Join-Path $root $f
    if (Test-Path $p) { Copy-Item -LiteralPath $p -Destination (Join-Path $out $f) -Force }
}
$outScripts = Join-Path $out 'scripts'
New-Item -ItemType Directory -Force -Path $outScripts | Out-Null
foreach ($f in @('build.ps1', 'validate_glb.py', 'make_contact_sheet.py', 'gen_assets.py', 'gen_outline.py', 'gen_slices.py', 'extract_icons.py', 'make_sculta.py')) {
    $p = Join-Path $root (Join-Path 'scripts' $f)
    if (Test-Path $p) { Copy-Item -LiteralPath $p -Destination (Join-Path $outScripts $f) -Force }
}
if ($CopyToApp) {
    $appDir = Join-Path (Split-Path (Split-Path $root -Parent) -Parent) 'src\StadiaHub.Web\public\models'
    if (Test-Path (Split-Path $appDir -Parent)) {
        New-Item -ItemType Directory -Force -Path $appDir | Out-Null
        Copy-Item -LiteralPath $glb -Destination (Join-Path $appDir 'stadia-controller.glb') -Force
        Write-Host "[build] copied GLB -> $appDir\stadia-controller.glb"
    } else { Write-Warning "App public folder not found at $appDir" }
}

$size = (Get-Item $glb).Length
Write-Host "[build] DONE  $glb  ($size bytes)"
Write-Host "[build] renders: $renders"
