# Builds this source as version 1.0.0, starts it, and expects it to turn itself into the newest release.
function Build-Old($dir) {
  Remove-Item $dir -Recurse -ErrorAction SilentlyContinue; Copy-Item . $dir -Recurse; Push-Location $dir
  (Get-Content src\Program.cs -Raw) -replace 'AssemblyVersion\("[\d.]+"\)', 'AssemblyVersion("1.0.0.0")' | Set-Content src\Program.cs -Encoding utf8
  cmd /c build.bat | Out-Null; Pop-Location
}
# Opening a newer exe while an older one runs must replace it.
$cfg = "$env:APPDATA\ULink\settings.txt"; New-Item (Split-Path $cfg) -ItemType Directory -Force | Out-Null; Set-Content $cfg 'autoupdate=0'
Build-Old "$env:RUNNER_TEMP\older"; $o = Start-Process "$env:RUNNER_TEMP\older\ULink.exe" -PassThru; Start-Sleep 5
if ($o.HasExited) { "FAIL  old version did not start"; exit 1 }
Copy-Item ULink.exe "$env:RUNNER_TEMP\ULink (1).exe"; $n = Start-Process "$env:RUNNER_TEMP\ULink (1).exe" -PassThru; Start-Sleep 6
if ($o.HasExited -and !$n.HasExited) { "ok    update: a newer exe replaces the running older one" } else { "FAIL  the older version kept running"; exit 1 }
$again = Start-Process "$env:RUNNER_TEMP\ULink (1).exe" -PassThru; Start-Sleep 4
if ($again.HasExited -and !$n.HasExited) { "ok    update: a second copy of the same version stays out of the way" } else { "FAIL  two copies"; exit 1 }
Stop-Process $n; Start-Sleep 1

if ((gh api repos/Sabole023/ULink/releases/latest --jq '.assets[].name') -notcontains 'ULink.exe') { "warn  the newest release has no exe yet, update not tested"; exit 0 }
$dir = "$env:RUNNER_TEMP\old"; Remove-Item $dir -Recurse -ErrorAction SilentlyContinue; Copy-Item . $dir -Recurse
Push-Location $dir
(Get-Content src\Program.cs -Raw) -replace 'AssemblyVersion\("[\d.]+"\)', 'AssemblyVersion("1.0.0.0")' | Set-Content src\Program.cs -Encoding utf8
cmd /c build.bat; $exe = "$dir\ULink.exe"
function Ver { (Get-Item $exe -ErrorAction SilentlyContinue).VersionInfo.FileVersion }
if ((Ver) -ne '1.0.0.0') { "FAIL  could not build the old version"; exit 1 }
$cfg = "$env:APPDATA\ULink\settings.txt"; Remove-Item $cfg -ErrorAction SilentlyContinue
$q = Start-Process $exe -PassThru
for ($i = 0; $i -lt 45 -and (Ver) -in '1.0.0.0', $null; $i++) { Start-Sleep 2 }
Start-Sleep 6; $now = Get-Process ULink -ErrorAction SilentlyContinue
$bad = 0; $asked = (Get-Content $cfg) -match '^update\.last='
if (!$asked) { "warn  GitHub did not answer (rate limit?), update not tested" }
else {
  if ((Ver) -ne '1.0.0.0') { "ok    updated itself from 1.0.0.0 to $(Ver)" } else { "FAIL  still 1.0.0.0"; $bad = 1 }
  if ($q.HasExited -and @($now).Count -eq 1 -and $now.Path -eq $exe) { "ok    the new version is running" } else { "FAIL  the new version did not start"; $bad = 1 }
}
$now | Stop-Process
if (Test-Path "$env:APPDATA\ULink\error.log") { Get-Content "$env:APPDATA\ULink\error.log"; $bad = 1 }
Pop-Location; exit $bad
