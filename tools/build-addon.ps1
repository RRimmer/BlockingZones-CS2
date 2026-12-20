# Compiles the BlockingZones client files (bz.xml, bz.css and AIM arenas) into YOUR existing client addon -
# the one that already carries the MenuManager / PMM panorama. Nothing else in the addon is touched.
#
#   build-addon.cmd                                   (asks for the addon name)
#   powershell -File build-addon.ps1 -Addon myaddon
#   powershell -File build-addon.ps1 -Addon myaddon -Cs2 "D:\SteamLibrary\steamapps\common\Counter-Strike Global Offensive"
#
# Needs the Counter-Strike 2 Workshop Tools (resourcecompiler.exe). Log: build-addon.log
param(
    [string]$Addon = "",
    [string]$Cs2 = ""
)
$ErrorActionPreference = "Stop"
$Root = (Resolve-Path (Join-Path $PSScriptRoot "..\BlockingZones")).Path
Start-Transcript -Path (Join-Path $PSScriptRoot "build-addon.log") -Force | Out-Null
try {
    if (-not $Cs2) {
        $roots = @("C:\Program Files (x86)\Steam")
        $vdf = "C:\Program Files (x86)\Steam\steamapps\libraryfolders.vdf"
        if (Test-Path $vdf) {
            foreach ($line in (Select-String -Path $vdf -Pattern '"path"\s+"(.+?)"' -AllMatches)) {
                foreach ($m in $line.Matches) { $roots += $m.Groups[1].Value.Replace('\\', '\') }
            }
        }
        foreach ($r in $roots) {
            $c = Join-Path $r "steamapps\common\Counter-Strike Global Offensive"
            if (Test-Path $c) { $Cs2 = $c; break }
        }
    }
    if (-not $Cs2 -or -not (Test-Path $Cs2)) { throw "CS2 not found. Pass -Cs2 <path>" }
    $compiler = Join-Path $Cs2 "game\bin\win64\resourcecompiler.exe"
    if (-not (Test-Path $compiler)) { throw "Workshop Tools are not installed (no $compiler)" }

    $addonsDir = Join-Path $Cs2 "content\csgo_addons"
    if (-not $Addon) {
        Write-Host "Addons in $addonsDir :"
        Get-ChildItem $addonsDir -Directory -ErrorAction SilentlyContinue | ForEach-Object { Write-Host "  $($_.Name)" }
        $Addon = Read-Host "Addon name"
    }
    if (-not $Addon) { throw "no addon name" }
    $content = Join-Path $addonsDir $Addon
    if (-not (Test-Path $content)) { throw "no addon folder $content" }
    Write-Host "CS2:   $Cs2"
    Write-Host "Addon: $content"

    $srcPanorama = Join-Path $Root "panorama"
    $dstPanorama = Join-Path $content "panorama"
    $files = Get-ChildItem $srcPanorama -Recurse -File
    foreach ($f in $files) {
        $rel = $f.FullName.Substring($srcPanorama.Length).TrimStart('\')
        $dst = Join-Path $dstPanorama $rel
        New-Item -ItemType Directory -Force -Path (Split-Path $dst -Parent) | Out-Null
        Copy-Item $f.FullName $dst -Force
        (Get-Item $dst).LastWriteTime = Get-Date   # the compiler skips files it thinks are up to date
    }
    Write-Host "copied $($files.Count) file(s)"

    foreach ($rel in @("models\blockingzones\court", "materials\blockingzones\court")) {
        $dest = Join-Path $content $rel
        New-Item -ItemType Directory -Force -Path $dest | Out-Null
        Get-ChildItem -LiteralPath (Join-Path $Root $rel) -File | Copy-Item -Destination $dest -Force
    }

    $models = @(Get-ChildItem -LiteralPath (Join-Path $Root "models\blockingzones\court") -Filter "bz_*.vmdl" -File |
        ForEach-Object { "models\blockingzones\court\$($_.Name)" })
    if (!$models.Count) { throw "No arena sources found" }
    $targets = @("panorama\layout\custom_game\bz.xml", "panorama\styles\custom_game\bz.css") + $models
    foreach ($rel in $targets) {
        & $compiler -i (Join-Path $content $rel) -f -r
        if ($LASTEXITCODE -ne 0) { throw "Compile failed: $rel" }
    }

    $game = Join-Path $Cs2 "game\csgo_addons\$Addon"
    $need = @("panorama\layout\custom_game\bz.vxml_c", "panorama\styles\custom_game\bz.vcss_c",
        "materials\blockingzones\court\bz_court.vmat_c") + @($models | ForEach-Object { "${_}_c" })
    $missing = $need | Where-Object { -not (Test-Path (Join-Path $game $_)) }
    if ($missing) { throw "not compiled: $($missing -join ', ')" }
    if (-not (Get-ChildItem -LiteralPath (Join-Path $game "materials\blockingzones\court") -Filter "palette_*.vtex_c")) {
        throw "Missing court texture in $game"
    }
    Write-Host "OK: layout, stylesheet and $($models.Count) AIM arenas in $game"
    Write-Host "Now publish/update the addon on the Workshop; players rejoin to get it."
}
finally {
    Stop-Transcript | Out-Null
}
