$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.IO.Compression.FileSystem

$root = Split-Path -Parent $PSScriptRoot
$raw = Join-Path $root 'data/raw'
$out = Join-Path $root 'src/Shoebox.Core/Places/Resources/places.tsv.gz'
$base = 'https://download.geonames.org/export/dump/'
$inv = [System.Globalization.CultureInfo]::InvariantCulture
$utf8 = New-Object System.Text.UTF8Encoding($false)

New-Item -ItemType Directory -Force -Path $raw | Out-Null
[Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12

foreach ($name in 'cities1000.zip', 'admin1CodesASCII.txt', 'countryInfo.txt') {
    $target = Join-Path $raw $name
    if (-not (Test-Path $target)) {
        Invoke-WebRequest -Uri ($base + $name) -OutFile $target -UseBasicParsing
    }
}

$citiesTxt = Join-Path $raw 'cities1000.txt'
if (-not (Test-Path $citiesTxt)) {
    [System.IO.Compression.ZipFile]::ExtractToDirectory((Join-Path $raw 'cities1000.zip'), $raw)
}

$countries = @{}
foreach ($line in [System.IO.File]::ReadLines((Join-Path $raw 'countryInfo.txt'), $utf8)) {
    if ($line.StartsWith('#') -or [string]::IsNullOrWhiteSpace($line)) { continue }
    $f = $line.Split("`t")
    $countries[$f[0]] = $f[4]
}
$countries['TR'] = ('T' + [char]0x00FC + 'rkiye')
$countries['US'] = 'United States'

$admin1 = @{}
foreach ($line in [System.IO.File]::ReadLines((Join-Path $raw 'admin1CodesASCII.txt'), $utf8)) {
    $f = $line.Split("`t")
    if ($f.Length -ge 2) { $admin1[$f[0]] = $f[1] }
}

$fs = [System.IO.File]::Create($out)
$gz = New-Object System.IO.Compression.GZipStream($fs, [System.IO.Compression.CompressionLevel]::Optimal)
$writer = New-Object System.IO.StreamWriter($gz, $utf8)
$writer.NewLine = "`n"
$rows = 0
try {
    foreach ($line in [System.IO.File]::ReadLines($citiesTxt, $utf8)) {
        $f = $line.Split("`t")
        if ($f.Length -lt 15) { continue }
        if ($f[7] -eq 'PPLX') { continue }
        $country = $countries[$f[8]]
        if (-not $country) { continue }
        $region = $admin1[$f[8] + '.' + $f[10]]
        if (-not $region) { $region = '' }
        $lat = [math]::Round([double]::Parse($f[4], $inv), 4).ToString('0.####', $inv)
        $lon = [math]::Round([double]::Parse($f[5], $inv), 4).ToString('0.####', $inv)
        $population = 0L
        [void][long]::TryParse($f[14], [System.Globalization.NumberStyles]::None, $inv, [ref]$population)
        $writer.WriteLine(($f[1], $region, $country, $lat, $lon, $population.ToString($inv)) -join "`t")
        $rows++
    }
}
finally {
    $writer.Dispose()
}
Write-Host "Wrote $rows rows to $out ($((Get-Item $out).Length) bytes)"
