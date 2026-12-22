$ErrorActionPreference = "Stop"

$repositoryRoot = [IO.Path]::GetFullPath($PSScriptRoot)
$artifactsRoot = [IO.Path]::GetFullPath([IO.Path]::Combine($repositoryRoot, "artifacts"))
$outputDirectory = [IO.Path]::GetFullPath([IO.Path]::Combine($artifactsRoot, "relay"))
$stagingDirectory = [IO.Path]::GetFullPath([IO.Path]::Combine($artifactsRoot, "relay-publish-$([Guid]::NewGuid().ToString('N'))"))

if ([IO.Path]::GetDirectoryName($outputDirectory) -ne $artifactsRoot) {
    throw "Invalid relay output directory: $outputDirectory"
}

if ([IO.Path]::GetDirectoryName($stagingDirectory) -ne $artifactsRoot) {
    throw "Invalid relay staging directory: $stagingDirectory"
}

. (Join-Path $repositoryRoot "tools\Add-NativeBuildPath.ps1")

Push-Location -LiteralPath $repositoryRoot
try {
    dotnet publish "$repositoryRoot\player-relay\Relay.Avalonia\Relay.Avalonia.csproj" `
        --disable-build-servers `
        -c Release `
        -r win-x64 `
        -p:UseSharedCompilation=false `
        -p:NuGetAudit=false `
        -p:DebugType=None `
        -p:DebugSymbols=false `
        -o $stagingDirectory

    if ($LASTEXITCODE -ne 0) {
        throw "Relay publish failed with exit code $LASTEXITCODE"
    }

    Get-ChildItem -LiteralPath $stagingDirectory -Filter "*.pdb" -File | Remove-Item -Force

    $expectedFiles = @("av_libglesv2.dll", "libHarfBuzzSharp.dll", "libSkiaSharp.dll", "Relay.Avalonia.exe")
    $publishedFiles = @(Get-ChildItem -LiteralPath $stagingDirectory)
    if (Compare-Object $expectedFiles @($publishedFiles.Name)) {
        throw "Expected $($expectedFiles -join ', '), found: $($publishedFiles.Name -join ', ')"
    }

    New-Item -ItemType Directory -Path $outputDirectory -Force | Out-Null
    $publishedFiles | Copy-Item -Destination $outputDirectory -Force

    $otherEntries = @(Get-ChildItem -LiteralPath $outputDirectory | Where-Object Name -notin $expectedFiles | ForEach-Object Name)
    if ($otherEntries.Count -gt 0) {
        Write-Warning "Not part of the relay, remove before packaging this folder: $($otherEntries -join ', ')"
    }

    Write-Output (Join-Path $outputDirectory "Relay.Avalonia.exe")
}
finally {
    Pop-Location
    if (Test-Path -LiteralPath $stagingDirectory) {
        Remove-Item -LiteralPath $stagingDirectory -Recurse -Force
    }
}
