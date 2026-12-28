param([Parameter(Mandatory)][string]$Version)
$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot
if ($Version -cnotmatch '\A(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)\z') {
    throw 'Expected a numeric major.minor.patch version'
}
$stage = New-Item -ItemType Directory -Path "artifacts/$([guid]::NewGuid())/AutoScreenShot" -Force
dotnet publish AutoScreenShot.csproj -c Release -r win-x64 --self-contained false -p:UseAppHost=true -p:DebugType=None "-p:Version=$Version" -o $stage.FullName
if ($LASTEXITCODE) { throw 'Publish failed' }
foreach ($file in 'AutoScreenShot.exe','AutoScreenShot.dll','AutoScreenShot.runtimeconfig.json','AutoScreenShot.deps.json','MahApps.Metro.dll','ControlzEx.dll','Microsoft.Xaml.Behaviors.dll') {
    if (!(Test-Path "$stage/$file" -PathType Leaf)) { throw "Missing $file" }
}
if ((Get-Item "$stage/AutoScreenShot.dll").VersionInfo.FileVersion -ne "$Version.0") { throw 'Assembly version mismatch' }
Copy-Item README.md,README_EN.md,LICENSE,THIRD-PARTY-NOTICES.txt,docs -Destination $stage.FullName -Recurse
Compress-Archive -Path $stage.FullName -DestinationPath artifacts/AutoScreenShot.zip -Force
