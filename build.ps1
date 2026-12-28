# Builds the distributable: a single self-contained CrashDoctor.exe (no .NET install needed on the user's PC)
# plus the ui\, fixes\ and knowledge\ folders, zipped for Nexus. One zip only: Crash Doctor is not a mod, and a Vortex
# package would deploy it into the game folder and list it as one (dropped 14 Sep at the author's suggestion).
# -Dist builds somewhere other than dist\ (a test build while the app is running from dist\, which this wipes)
param([string]$Version = "0.1.0", [string]$Dist = "dist")
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$env:PATH = "C:\Program Files\dotnet;" + $env:PATH
$dist = Join-Path $root $Dist; if (Test-Path $dist) { Get-ChildItem $dist -Recurse -Force | Remove-Item -Recurse -Force }
New-Item -ItemType Directory -Force $dist | Out-Null
$pub = Join-Path $dist 'publish'
& dotnet publish (Join-Path $root 'src\CrashDoctor.csproj') -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:Version=$Version -o $pub -nologo -v q
if ($LASTEXITCODE -ne 0) { throw "publish failed" }
# manual-install layout
$manual = Join-Path $dist "CrashDoctor-$Version"; New-Item -ItemType Directory -Force $manual | Out-Null
Copy-Item (Join-Path $pub 'CrashDoctor.exe') $manual
Copy-Item (Join-Path $pub 'ui') (Join-Path $manual 'ui') -Recurse
Copy-Item (Join-Path $pub 'fixes') (Join-Path $manual 'fixes') -Recurse
Copy-Item (Join-Path $pub 'knowledge') (Join-Path $manual 'knowledge') -Recurse
Get-ChildItem $pub -Filter '*.dll' | Copy-Item -Destination $manual   # WebView2Loader.dll and friends
Copy-Item (Join-Path $root 'README.md') (Join-Path $manual 'README.md')
Compress-Archive -Path "$manual\*" -DestinationPath (Join-Path $dist "CrashDoctor-$Version-manual.zip") -Force
# no private word (this PC's login name, for one) in anything that ships: see tools\check-names.py. The word list
# is git-ignored, so a build elsewhere has none: GitHub's runners skip the check, any other PC has to make the list.
$words = Join-Path $root 'private-words.txt'
if ((Test-Path $words) -or -not $env:CI) {
  & python (Join-Path $root 'tools\check-names.py') $words $manual (Join-Path $dist "CrashDoctor-$Version-manual.zip")
  if ($LASTEXITCODE -ne 0) { throw "private word check failed: do not ship this build" }
} else { "private word check skipped: no private-words.txt on this runner" }
Get-ChildItem $dist -File | ForEach-Object { "{0,-40} {1,8:N1} MB" -f $_.Name, ($_.Length / 1MB) }
"exe: {0:N1} MB" -f ((Get-Item (Join-Path $manual 'CrashDoctor.exe')).Length / 1MB)
