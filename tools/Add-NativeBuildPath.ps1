if (-not (Get-Command vswhere.exe -ErrorAction SilentlyContinue)) {
    $installer = Join-Path ${env:ProgramFiles(x86)} "Microsoft Visual Studio\Installer"
    if (-not (Test-Path -LiteralPath (Join-Path $installer "vswhere.exe") -PathType Leaf)) {
        throw "Native builds need Visual Studio or its Build Tools with the 'Desktop development with C++' workload."
    }
    $env:PATH = "$installer;$env:PATH"
}
