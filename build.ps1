# Builds the Blood II: The Chosen HD Patch: BLOOD2.EXE (the new launcher) and Blood2HD_Setup.exe
# (C#, .NET Framework 4). Output: out\Blood2HD_Setup.exe (single file, everything embedded) and
# out\release\ (package for upload)
# -Dev: defines DEBUG (test hook BLOOD2HD_UPDATE_URL for the update from the launcher); never for a release
param([switch] $Dev)
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$src = Join-Path $root 'src'
$payload = Join-Path $root 'payload'
$out = Join-Path $root 'out'
$obj = Join-Path $out 'obj'
New-Item -ItemType Directory -Force $obj | Out-Null

# Roslyn csc (C# 7.3) from any Visual Studio / Build Tools installation (2019 or newer)
$csc = 'C:\Program Files (x86)\Microsoft Visual Studio\2022\BuildTools\MSBuild\Current\Bin\Roslyn\csc.exe'
if (-not (Test-Path $csc)) {
    $vswhere = "${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer\vswhere.exe"
    if (Test-Path $vswhere) {
        $vs = & $vswhere -latest -products * -requires Microsoft.Component.MSBuild -property installationPath
        if ($vs) { $csc = Join-Path $vs 'MSBuild\Current\Bin\Roslyn\csc.exe' }
    }
}
$fw = 'C:\Windows\Microsoft.NET\Framework\v4.0.30319'
# without Build Tools: the compiler of the .NET Framework 4 (C# 5) - the code needs nothing newer
$lang = @('/langversion:7.3')
if (-not (Test-Path $csc)) { $csc = "$fw\csc.exe"; $lang = @() }
if (-not (Test-Path $csc)) { throw 'csc.exe not found' }

function Invoke-Checked([string]$what, [scriptblock]$cmd) {
    & $cmd
    if ($LASTEXITCODE -ne 0) { throw "$what failed (exit $LASTEXITCODE)" }
}

# --- third-party binaries: exactly the files of the official releases (payload\checksums.txt) ---
$listed = @{}
foreach ($line in Get-Content "$payload\checksums.txt") {
    if ($line -match '^\s*([0-9a-fA-F]{64})\s+(\S+)\s*$') { $listed[$Matches[2]] = $Matches[1].ToUpper() }
}
foreach ($f in Get-ChildItem "$payload\game" -File -Include *.dll, *.exe -Recurse) {
    if (-not $listed.ContainsKey($f.Name)) { throw "payload\game\$($f.Name) has no entry in payload\checksums.txt" }
    $h = (Get-FileHash $f.FullName -Algorithm SHA256).Hash
    if ($h -ne $listed[$f.Name]) { throw "payload\game\$($f.Name): SHA256 $h does not match payload\checksums.txt" }
}
Write-Host "== third-party binaries verified ($($listed.Count) SHA256)"

# --- icon: drawn in code (ember ring and "HD", no game artwork), see GameArt.DrawnIcon ----------
# The HD icon with Caleb is made by the setup at install time from the player's own 1998 launcher.
$ico = Join-Path $obj 'blood2hd.ico'
$tool = Join-Path $obj 'MakeIcon.exe'
$toolRefs = @('System.dll', 'System.Core.dll', 'System.Drawing.dll', 'System.Windows.Forms.dll', 'Microsoft.CSharp.dll') | ForEach-Object { "/reference:$fw\$_" }
Invoke-Checked 'icon tool' { & $csc /nologo /target:exe /optimize+ /warnaserror+ /codepage:65001 @lang @toolRefs "/out:$tool" (Get-ChildItem "$src\common\*.cs" | ForEach-Object { $_.FullName }) "$root\tools\MakeIcon.cs" }
Invoke-Checked 'icon' { & $tool $ico }

# --- C# ---------------------------------------------------------------------------------------
$refs = @('System.dll', 'System.Core.dll', 'System.Drawing.dll', 'System.Windows.Forms.dll', 'Microsoft.CSharp.dll', 'System.Web.Extensions.dll') |
    ForEach-Object { "/reference:$fw\$_" }
$common = Get-ChildItem "$src\common\*.cs", "$src\ui\*.cs" | ForEach-Object { $_.FullName }
$cscBase = @('/nologo', '/target:winexe', '/optimize+', '/warnaserror+', '/platform:anycpu', '/codepage:65001') + $lang + @(
             "/win32manifest:$src\app.manifest", "/win32icon:$ico", '/utf8output') + $refs + $(if ($Dev) { @('/define:DEBUG') } else { @() }) +
           # the patch's own pictures (the BockwurstWilly Labs logo) as res/<name>
           (Get-ChildItem "$src\res\*.png" | ForEach-Object { "/resource:$($_.FullName),res/$($_.Name)" })

Write-Host '== BLOOD2.EXE (launcher)'
$launcher = Join-Path $obj 'BLOOD2.EXE'
Invoke-Checked 'launcher' { & $csc @cscBase "/out:$launcher" @common (Get-ChildItem "$src\launcher\*.cs" | ForEach-Object { $_.FullName }) }

Write-Host '== Blood2HD_Setup.exe'
# payload\game\... is installed into the game folder as is; the launcher comes from the build
$resources = @()
foreach ($f in Get-ChildItem "$payload\game" -File -Recurse) {
    $rel = $f.FullName.Substring($payload.Length + 1).Replace('\', '/')
    $resources += "/resource:$($f.FullName),payload/$rel"
}
$resources += "/resource:$launcher,payload/game/BLOOD2.EXE"
$resources += "/resource:$root\README.txt,payload/doc/README.txt"
$resources += "/resource:$root\THIRD-PARTY.txt,payload/doc/THIRD-PARTY.txt"
foreach ($f in Get-ChildItem "$payload\licenses" -File) { $resources += "/resource:$($f.FullName),payload/doc/licenses/$($f.Name)" }
$setup = Join-Path $out 'Blood2HD_Setup.exe'
Invoke-Checked 'setup' { & $csc @cscBase "/out:$setup" @common (Get-ChildItem "$src\setup\*.cs" | ForEach-Object { $_.FullName }) @resources }

$hash = (Get-FileHash $setup -Algorithm SHA256).Hash
Write-Host ("== done: {0} ({1:N1} MB) SHA256 {2}" -f $setup, ((Get-Item $setup).Length / 1MB), $hash)

# --- release package ----------------------------------------------------------------------------
$version = ([regex]::Match((Get-Content "$src\common\Text.cs" -Raw), 'Text = "([^"]+)"')).Groups[1].Value
$name = "Blood2HD_Patch_$version"
$rel = Join-Path $out "release\$name"
if (Test-Path $rel) { Remove-Item $rel -Recurse -Force }
New-Item -ItemType Directory -Force "$rel\Lizenzen - Licenses" | Out-Null
Copy-Item $setup "$rel\Blood2HD_Setup.exe"
Copy-Item "$root\README.txt" "$rel\Liesmich - Readme.txt"
Copy-Item "$root\THIRD-PARTY.txt" "$rel\Lizenzen - Licenses\THIRD-PARTY.txt"
Copy-Item "$payload\licenses\*" "$rel\Lizenzen - Licenses\"
Copy-Item "$root\LICENSE" "$rel\Lizenzen - Licenses\HD-Patch-License.txt"
"$hash *Blood2HD_Setup.exe" | Set-Content "$rel\Blood2HD_Setup.exe.sha256" -Encoding ASCII
$zip = Join-Path $out "release\$name.zip"
if (Test-Path $zip) { Remove-Item $zip }
# entries with forward slashes (Compress-Archive in PowerShell 5.1 writes backslashes, which other tools reject)
Add-Type -AssemblyName System.IO.Compression, System.IO.Compression.FileSystem
$za = [IO.Compression.ZipFile]::Open($zip, 'Create')
try {
    foreach ($f in Get-ChildItem $rel -Recurse -File) {
        $entry = $name + '/' + $f.FullName.Substring($rel.Length + 1).Replace([char]92, [char]47)
        [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile($za, $f.FullName, $entry, 'Optimal')
    }
}
finally { $za.Dispose() }
Write-Host ("== release: {0} ({1:N1} MB)" -f $zip, ((Get-Item $zip).Length / 1MB))
