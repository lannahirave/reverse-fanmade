$ErrorActionPreference = "Stop"

$repositoryRoot = [IO.Path]::GetFullPath($PSScriptRoot)
$outputRoot = [IO.Path]::Combine($repositoryRoot, "artifacts", "native-tests")
$projects = @(
    "provider-tests\Provider.Tests.csproj",
    "signaling-tests\Signaling.Tests.csproj",
    "player-relay\Relay.Tests\Relay.Tests.csproj",
    "player-relay\Relay.Avalonia.Checks\Relay.Avalonia.Checks.csproj"
)

. (Join-Path $repositoryRoot "tools\Add-NativeBuildPath.ps1")

Push-Location -LiteralPath $repositoryRoot
try {
    foreach ($project in $projects) {
        $name = [IO.Path]::GetFileNameWithoutExtension($project)
        $output = [IO.Path]::Combine($outputRoot, $name, "bin", "Release", "native")
        dotnet publish (Join-Path $repositoryRoot $project) --disable-build-servers -c Release -r win-x64 `
            -p:UseSharedCompilation=false -p:NuGetAudit=false -o $output
        if ($LASTEXITCODE -ne 0) {
            throw "$name native build failed with exit code $LASTEXITCODE"
        }

        & (Join-Path $output "$name.exe")
        if ($LASTEXITCODE -ne 0) {
            throw "$name failed as a native program with exit code $LASTEXITCODE"
        }
    }
}
finally {
    Pop-Location
}
