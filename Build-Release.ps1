[CmdletBinding()]
param([string]$Output = 'release/packages')

$ErrorActionPreference = 'Stop'
$project = Join-Path $PSScriptRoot 'App/DangUy.csproj'
$version = ([xml](Get-Content -LiteralPath $project -Raw)).Project.PropertyGroup.Version
if ($version -notmatch '^\d+\.\d+\.\d+$') { throw 'Version must have three numeric components.' }
$folder = Join-Path (Join-Path $PSScriptRoot $Output) $version
$executable = Join-Path $folder 'TheoDoiCongViec.exe'
dotnet publish $project -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -p:DebugType=None -p:DebugSymbols=false -o $folder
if ($LASTEXITCODE -ne 0) { throw 'Publishing the application failed.' }

$file = Get-Item -LiteralPath $executable
if ($file.VersionInfo.ProductName -ne 'TheoDoiCongViec' -or $file.VersionInfo.FileVersion -ne "$version.0") {
    throw 'Executable identity does not match the project.'
}
[ordered]@{
    Version = $version
    Size = $file.Length
    Sha256 = (Get-FileHash -LiteralPath $executable -Algorithm SHA256).Hash
} | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $folder 'update.json') -Encoding utf8NoBOM
Write-Output "Prepared v$version in $folder"
