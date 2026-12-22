[CmdletBinding()]
param(
    [ValidatePattern('^backend(?:-[A-Za-z0-9-]+)?$')][string]$OutputName = 'backend'
)

$ErrorActionPreference = "Stop"

$repositoryRoot = [IO.Path]::GetFullPath($PSScriptRoot)
$artifactsRoot = [IO.Path]::GetFullPath([IO.Path]::Combine($repositoryRoot, "artifacts"))
$outputDirectory = [IO.Path]::GetFullPath([IO.Path]::Combine($artifactsRoot, $OutputName))
$stagingDirectory = [IO.Path]::GetFullPath([IO.Path]::Combine($artifactsRoot, "backend-publish-$([Guid]::NewGuid().ToString('N'))"))

if ([IO.Path]::GetDirectoryName($outputDirectory) -ne $artifactsRoot) {
    throw "Invalid backend output directory: $outputDirectory"
}

if ([IO.Path]::GetDirectoryName($stagingDirectory) -ne $artifactsRoot) {
    throw "Invalid backend staging directory: $stagingDirectory"
}

. (Join-Path $repositoryRoot "tools\Add-NativeBuildPath.ps1")

Push-Location -LiteralPath $repositoryRoot
try {
    dotnet publish "$repositoryRoot\backend\ReVerse.Capture.csproj" `
        --disable-build-servers `
        -c Release `
        -r win-x64 `
        -p:UseSharedCompilation=false `
        -p:NuGetAudit=false `
        -p:DebugType=None `
        -p:DebugSymbols=false `
        -o $stagingDirectory

    if ($LASTEXITCODE -ne 0) {
        throw "Backend publish failed with exit code $LASTEXITCODE"
    }

    Get-ChildItem -LiteralPath $stagingDirectory -Filter "*.pdb" -File | Remove-Item -Force

    $expectedFiles = @("e_sqlite3.dll", "ReVerse.Capture.exe")
    $publishedFiles = @(Get-ChildItem -LiteralPath $stagingDirectory)
    if (Compare-Object $expectedFiles @($publishedFiles.Name)) {
        throw "Expected $($expectedFiles -join ', '), found: $($publishedFiles.Name -join ', ')"
    }

    New-Item -ItemType Directory -Path $outputDirectory -Force | Out-Null
    $publishedFiles | Copy-Item -Destination $outputDirectory -Force
    Write-Output (Join-Path $outputDirectory "ReVerse.Capture.exe")
}
finally {
    Pop-Location
    if (Test-Path -LiteralPath $stagingDirectory) {
        Remove-Item -LiteralPath $stagingDirectory -Recurse -Force
    }
}
