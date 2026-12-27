# Builds the Microsoft Store package. Run it on Windows:
#
#   store\build.ps1 -Name ... -Publisher "CN=..." -PublisherName ... -Version 1.0.0.0 -Sdk FOLDER -Out Vinylight.msix
#
# The first three come from Partner Center, under Product identity. -Sdk is the folder with makeappx.exe and makepri.exe
# (NuGet: Microsoft.Windows.SDK.BuildTools). The Store signs the package. Its version can't start with 0 and has to end
# in .0, so it differs from the app's own version.
param(
    [Parameter(Mandatory)] [string] $Name,
    [Parameter(Mandatory)] [string] $Publisher,
    [Parameter(Mandatory)] [string] $PublisherName,
    [Parameter(Mandatory)] [ValidatePattern('^[1-9]\d*\.\d+\.\d+\.0$')] [string] $Version,
    [Parameter(Mandatory)] [string] $Sdk,
    [Parameter(Mandatory)] [string] $Out,
    [string] $Dotnet = 'dotnet'
)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$work = Join-Path $root 'store-build'
$app = Join-Path $work 'app'
if (Test-Path $work) { Remove-Item $work -Recurse -Force }

function Check($what) { if ($LASTEXITCODE -ne 0) { throw "$what failed ($LASTEXITCODE)" } }

& $Dotnet publish (Join-Path $root 'src/Vinylight') -c Release -p:PublishSingleFile=false -o $app
Check 'dotnet publish'
Copy-Item (Join-Path $root 'LICENSE'), (Join-Path $root 'THIRD-PARTY-NOTICES.txt') $app
Copy-Item (Join-Path $root 'src/Vinylight/Fonts/LICENSES.txt') (Join-Path $app 'FONT-LICENSES.txt')
Copy-Item (Join-Path $PSScriptRoot 'Assets') $app -Recurse

$xml = [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'AppxManifest.xml'))
$values = @{ NAME = $Name; PUBLISHER = $Publisher; PUBLISHER_NAME = $PublisherName; VERSION = $Version }
foreach ($key in $values.Keys) { $xml = $xml.Replace("@$key@", [Security.SecurityElement]::Escape($values[$key])) }
$manifest = Join-Path $app 'AppxManifest.xml'
[IO.File]::WriteAllText($manifest, $xml)

& (Join-Path $Sdk 'makepri.exe') new /pr $app /cf (Join-Path $PSScriptRoot 'priconfig.xml') /mn $manifest /of (Join-Path $app 'resources.pri') /o
Check 'makepri'
& (Join-Path $Sdk 'makeappx.exe') pack /d $app /p $Out /o
Check 'makeappx'
Remove-Item $work -Recurse -Force
"Made $Out"
