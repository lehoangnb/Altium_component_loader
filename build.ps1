# Runs the tests, then makes dist\PartLoader (ready to use) and dist\PartLoader-<version>.zip.
$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot
$version = ([xml](Get-Content Directory.Build.props -Raw)).Project.PropertyGroup.Version

dotnet test tests\PartLoader.Tests -c Release -v q -nologo
if ($LASTEXITCODE) { throw 'Tests failed; nothing was packed.' }

$out = 'dist\PartLoader'
if (Test-Path $out) { Remove-Item $out -Recurse -Force }
dotnet build src\PartLoader.App -c Release -v q -nologo -o $out
if ($LASTEXITCODE) { throw 'Build failed.' }
Remove-Item "$out\*.pdb", "$out\Microsoft.Web.WebView2.Wpf.dll"
Remove-Item "$out\runtimes" -Recurse # the same loader is next to the exe

$zip = "dist\PartLoader-$version.zip"
if (Test-Path $zip) { Remove-Item $zip }
Compress-Archive $out $zip
Get-Item $zip | Select-Object FullName, Length
