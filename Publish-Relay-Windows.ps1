$ErrorActionPreference = "Stop"

$repositoryRoot = [IO.Path]::GetFullPath($PSScriptRoot)
$artifactsRoot = [IO.Path]::GetFullPath([IO.Path]::Combine($repositoryRoot, "artifacts"))
$outputDirectory = [IO.Path]::GetFullPath([IO.Path]::Combine($artifactsRoot, "relay"))

if ([IO.Path]::GetDirectoryName($outputDirectory) -ne $artifactsRoot) {
    throw "Invalid relay output directory: $outputDirectory"
}

$existingFiles = @()
if (Test-Path -LiteralPath $outputDirectory) {
    Get-ChildItem -LiteralPath $outputDirectory -File | Where-Object Name -like "Relay.Avalonia.*" | Remove-Item -Force
    $existingFiles = @(Get-ChildItem -LiteralPath $outputDirectory -File | ForEach-Object Name)
}

Push-Location -LiteralPath $repositoryRoot
try {
    dotnet publish "$repositoryRoot\player-relay\Relay.Avalonia\Relay.Avalonia.csproj" `
        --disable-build-servers `
        -c Release `
        -r win-x64 `
        --self-contained true `
        -p:UseSharedCompilation=false `
        -p:NuGetAudit=false `
        -p:PublishSingleFile=true `
        -p:IncludeNativeLibrariesForSelfExtract=true `
        -p:DebugType=None `
        -p:DebugSymbols=false `
        -o $outputDirectory

    if ($LASTEXITCODE -ne 0) {
        throw "Relay publish failed with exit code $LASTEXITCODE"
    }

    Get-ChildItem -LiteralPath $outputDirectory -Filter "*.pdb" -File | Where-Object Name -notin $existingFiles | Remove-Item -Force

    $publishedFiles = @(Get-ChildItem -LiteralPath $outputDirectory -File | Where-Object Name -notin $existingFiles)
    if ($publishedFiles.Count -ne 1 -or $publishedFiles[0].Name -ne "Relay.Avalonia.exe") {
        throw "Expected one published file named Relay.Avalonia.exe, found: $($publishedFiles.Name -join ', ')"
    }

    $otherEntries = @(Get-ChildItem -LiteralPath $outputDirectory | Where-Object Name -ne "Relay.Avalonia.exe" | ForEach-Object Name)
    if ($otherEntries.Count -gt 0) {
        Write-Warning "Not part of the relay, remove before packaging this folder: $($otherEntries -join ', ')"
    }

    Write-Output $publishedFiles[0].FullName
}
finally {
    Pop-Location
}
