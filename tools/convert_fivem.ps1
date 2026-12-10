param([string]$Source, [string]$Name, [string]$OutRpf, [string]$Template)
# Converts a FiveM MLO resource (stream files) into a single-player dlc.rpf, using the layout of a working converted pack.
# Base-map collisions the MLO edits (e.g. sc1_10_3.ybn) are also copied under the DLC names the game may load instead
# (lr_ = Lowriders, hei_ = Heists, also their hi@ forms): if the game has no such file the copy is a harmless duplicate.
$ErrorActionPreference = 'Stop'
$dn = "$env:LOCALAPPDATA\FranklinEmpireTools\dotnet\dotnet.exe"
$tool = 'C:\Users\mateo\Documents\FranklinEmpire_release\rpfpack\RpfPack.dll'
$work = Join-Path ([IO.Path]::GetDirectoryName($OutRpf)) ($Name + '_build')
if (Test-Path $work) { Remove-Item $work -Recurse -Force }
$main = Join-Path $work "x64\levels\gta5\$Name.rpf"
$meta = Join-Path $work "x64\levels\gta5\${Name}_metadata.rpf"
New-Item -ItemType Directory -Force $main, $meta | Out-Null

$game = '.ydr', '.ybn', '.ytd', '.yft', '.ydd', '.ycd', '.ymap', '.ytyp', '.ymf', '.ybd'
foreach ($f in Get-ChildItem -LiteralPath $Source -Recurse -File | Where-Object { $game -contains $_.Extension }) {
    $dest = if ($f.Extension -in '.ymap', '.ytyp', '.ymf') { $meta } else { $main }
    $target = Join-Path $dest $f.Name
    if (-not (Test-Path -LiteralPath $target)) { Copy-Item -LiteralPath $f.FullName $target }
}

# base-map collision blocks (area code + numbers), not the MLO's own *_col files
foreach ($y in Get-ChildItem -LiteralPath $main -Filter *.ybn) {
    $n = $y.Name
    $hi = $n.StartsWith('hi@'); $core = if ($hi) { $n.Substring(3) } else { $n }
    if ($core -notmatch '^[a-z]{1,3}\d?_[a-z0-9_]+_\d+\.ybn$' -or $core -match '^(lr|hei)_') { continue }
    foreach ($pre in 'lr_', 'hei_') {
        $copy = if ($hi) { 'hi@' + $pre + $core } else { $pre + $core }
        $t = Join-Path $main $copy
        if (-not (Test-Path -LiteralPath $t)) { Copy-Item -LiteralPath $y.FullName $t; "  + $copy" }
    }
}

$c = (Get-Content -LiteralPath (Join-Path $Template 'content.xml') -Raw).Replace('western_family', $Name)
$s = (Get-Content -LiteralPath (Join-Path $Template 'setup2.xml') -Raw).Replace('western_family', $Name)
[IO.File]::WriteAllText((Join-Path $work 'content.xml'), $c, (New-Object Text.UTF8Encoding($false)))
[IO.File]::WriteAllText((Join-Path $work 'setup2.xml'), $s, (New-Object Text.UTF8Encoding($false)))
& $dn $tool build $work $OutRpf | Select-Object -Last 1
