#Requires -Version 5.1
$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'
$package = 'Dell_EMC_Fans_Controller_1.0.2'
$url = "https://github.com/zzccchen/DellEmcFansController/releases/download/v1.0.2/$package.zip"
$sha256 = 'C824A6FEDEBB39434D6BC31EE4D2FF42A1B62B806574D6F403187ACC549BE9E1'
$cache = Join-Path $PSScriptRoot '.local'
$zip = Join-Path $cache "$package.zip"
$resources = Join-Path $PSScriptRoot 'src/DellFanControl/resources'
New-Item -ItemType Directory -Force -Path $cache, $resources | Out-Null

if (!(Test-Path -LiteralPath $zip) -or (Get-FileHash -LiteralPath $zip).Hash -ne $sha256) {
    Invoke-WebRequest -Uri $url -UseBasicParsing -OutFile $zip
}
if ((Get-FileHash -LiteralPath $zip).Hash -ne $sha256) {
    throw 'Upstream archive checksum mismatch. Build stopped.'
}

# Extract only the IPMI tools. The old app and its configuration are not used.
Add-Type -AssemblyName System.IO.Compression.FileSystem
$archive = [IO.Compression.ZipFile]::OpenRead($zip)
try {
    foreach ($name in 'ipmitool.exe','cygcrypto-0.9.8.dll','cyggcc_s-1.dll','cygwin1.dll','cygz.dll') {
        $entry = $archive.GetEntry("$package/$name")
        if (!$entry) { throw "Missing dependency: $name" }
        [IO.Compression.ZipFileExtensions]::ExtractToFile($entry, (Join-Path $resources $name), $true)
    }
} finally {
    $archive.Dispose()
}

dotnet publish "$PSScriptRoot/src/DellFanControl" -c Release -r win-x64 -o "$PSScriptRoot/dist"
if ($LASTEXITCODE -ne 0) { throw 'dotnet publish failed' }
