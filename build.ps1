[CmdletBinding()]
param(
    [switch]$Test,
    [switch]$DesktopTest,
    [switch]$Pack
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
Set-Location -LiteralPath $PSScriptRoot
$version = ([xml](Get-Content -Raw -Encoding UTF8 Directory.Build.props)).Project.PropertyGroup.Version
$name = "Shike-$version-win-x64"

dotnet build Shike.sln --configuration Release --nologo
if ($LASTEXITCODE -ne 0) { throw 'Build failed.' }

if ($Test -or $DesktopTest -or $Pack) {
    $arguments = @()
    if ($DesktopTest) { $arguments += '--desktop' }
    & '.\tests\bin\Release\net48\Shike.Tests.exe' @arguments
    if ($LASTEXITCODE -ne 0) { throw 'Tests failed.' }
    & '.\src\Cli\bin\Release\net48\shike-plan.exe' check '.\examples\week.md'
    if ($LASTEXITCODE -ne 0) { throw 'Example validation failed.' }
}
if (-not $Pack) { return }

# Package by allowlist. The local database, private plans and runtime cache are never inputs.
Add-Type -AssemblyName System.IO.Compression.FileSystem
New-Item -ItemType Directory -Path 'dist' -Force | Out-Null
$destination = Join-Path $PSScriptRoot "dist\$name.zip"
$temp = Join-Path $PSScriptRoot ("artifacts\pack-" + [Guid]::NewGuid().ToString('N') + '.zip')
New-Item -ItemType Directory -Path 'artifacts' -Force | Out-Null
$files = [ordered]@{
    'src/Desktop/bin/Release/net48/Shike.exe' = 'Shike.exe'
    'src/Desktop/bin/Release/net48/Shike.exe.config' = 'Shike.exe.config'
    'src/Desktop/bin/Release/net48/Shike.Core.dll' = 'Shike.Core.dll'
    'src/Cli/bin/Release/net48/shike-plan.exe' = 'shike-plan.exe'
    'src/Cli/bin/Release/net48/shike-plan.exe.config' = 'shike-plan.exe.config'
    'LICENSE' = 'LICENSE'
    'examples/week.md' = 'examples/week.md'
    'skills/shike-planner/SKILL.md' = 'skills/shike-planner/SKILL.md'
    'skills/shike-planner/agents/openai.yaml' = 'skills/shike-planner/agents/openai.yaml'
}
$guide = (Get-ChildItem -LiteralPath . -File -Filter '*.txt' | Where-Object { $_.Name -eq '使用说明.txt' }).Name
$files[$guide] = $guide
$archive = [IO.Compression.ZipFile]::Open($temp, [IO.Compression.ZipArchiveMode]::Create)
try {
    foreach ($path in $files.Keys) {
        [IO.Compression.ZipFileExtensions]::CreateEntryFromFile(
            $archive, (Join-Path $PSScriptRoot $path), "$name/$($files[$path])") | Out-Null
    }
} finally { $archive.Dispose() }
Move-Item -LiteralPath $temp -Destination $destination -Force
(Get-FileHash -LiteralPath $destination -Algorithm SHA256).Hash + "  $name.zip" |
    Set-Content -LiteralPath "$destination.sha256" -Encoding ascii
Write-Output "Created $destination"
