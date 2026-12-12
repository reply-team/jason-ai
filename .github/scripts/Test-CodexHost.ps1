<#
.SYNOPSIS
Proves what a role run by the Codex CLI reaches on this system: whether the runtime, and what its sandbox keeps it from.

.DESCRIPTION
Runs on Windows, macOS and Linux, with no person, no sign-in and no model, by one command from the root of the checkout:

    pwsh .github/scripts/Test-CodexHost.ps1

It fetches the one Codex release named below, refuses it unless its SHA-256 is the one written here, builds Jason for
this machine as a release is built (or takes the build -Jason names), and runs CodexHostProofTests: a runtime of that
build starts Codex with what CodexHost composes, and a server on this machine stands where the model is and answers with
the commands the proof is made of. Everything each command said is printed at the end, whatever the tests found.

On Windows the sandbox is Windows's own, Microsoft eXecution Containers, which an update of Windows 11 brings and nobody
sets up. On a Windows without it, which -WithoutSandbox says, the proof is that the runtime refuses the work before Codex
is started. On every Windows the proof puts two files in the folder of the build it is given, one that the profile reads and
one that it denies, and takes them away again.

.PARAMETER Jason
A single-file build of Jason to prove, by its path. With none, this checkout is built.

.PARAMETER Into
The directory Codex and the build are kept in between runs.

.PARAMETER ControlsOnly
Runs only the commands outside the sandbox, which show that each does what it asks; no Codex is fetched or started.

.PARAMETER WithoutSandbox
Says this machine is a Windows with no sandbox for a role: it proves that the work is refused there.

.PARAMETER WindowsPowerShellOnly
Windows only: takes every folder that holds PowerShell 7 off the search path of everything this script starts, so that Windows
PowerShell 5.1, which every Windows has, is the one shell Codex finds. The proof then holds that the commands ran in it.

.PARAMETER Npm
Windows only: Codex is the package npm installs at the version written below, started through its `codex.cmd`, where Codex's own
page says to install it, and not the release's download. Both packages npm fetches are held to the integrity written here.
#>
[CmdletBinding()]
param(
    [string] $Jason = '',
    [string] $Into = (Join-Path $HOME '.cache/jason-codex-proof'),
    [switch] $ControlsOnly,
    [switch] $WithoutSandbox,
    [switch] $WindowsPowerShellOnly,
    [switch] $Npm
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

# The Codex the host is proven with: the one place its version is written, with the SHA-256 of its package for each
# system, as the release's own codex-package_SHA256SUMS lists them.
$version = '0.177.1'
$digests = @{
    'osx-arm64' = '1a293515c27c7208504829f27ccdbdff2d67061c4d9af88f848455e9d3648d02'
    'osx-x64' = '4a0fde4cb6eba874cf718fccb4900c7648001ad51a618ba9c5e9282ea349591e'
    'linux-arm64' = '0524f51c4a8a70af7d34b233fe637fb766283b6aa9803f73d4d9bbf0d8cde305'
    'linux-x64' = 'adddda54e486a41e38b700771d4bb0da1a1d51cc77a2b57dbd0ebfb08f06abf3'
    'win-arm64' = '3d59828d31262fc7018e126e3a61a9c0c537f18b722df768bfe7e8a5e81613d1'
    'win-x64' = 'ac6037c1ffd4c3e9e6bd5681453db41816f94aabf59ebfe84c65ed1186530c90'
}
# The integrity npm's registry gives the package and, of the two Windows packages it points at, each one's own: written here so
# that a package that is not the one this was measured with is refused whatever the registry says.
$npmIntegrity = @{
    'main' = 'sha512-90tr4hE1orjRuEGOpDnnhZgKhD/pLd/bmHXo79ZCu1JwQy1P8r2iyIbC2ReOC/eHphW0s9rvMmtGSHmBCRQVYA=='
    'win32-arm64' = 'sha512-RZx+8fRCLE6Da1bUq4ZjmpuaE2N7s07VE0syr2BlRH5YeGiykDFJ52tTu9Sg8ZVe+dfhX3B2nDUT3v9JLBUj6A=='
    'win32-x64' = 'sha512-o/nWFQg8XjCLOZh+VU4iISUlZcosDO1kxY3e58Jr7ZCzXi5NH8num7XjAUudzPsXtXOPTl1HPmzhmGMU9VrYmg=='
}
$targets = @{
    'osx-arm64' = 'aarch64-apple-darwin'
    'osx-x64' = 'x86_64-apple-darwin'
    'linux-arm64' = 'aarch64-unknown-linux-musl'
    'linux-x64' = 'x86_64-unknown-linux-musl'
    'win-arm64' = 'aarch64-pc-windows-msvc'
    'win-x64' = 'x86_64-pc-windows-msvc'
}

$system = if ($IsWindows) { 'win' } elseif ($IsMacOS) { 'osx' } else { 'linux' }
$rid = "$system-$([Runtime.InteropServices.RuntimeInformation]::OSArchitecture.ToString().ToLowerInvariant())"
if (-not $targets.ContainsKey($rid)) { throw "Codex $version publishes no package for $rid." }
if ($WithoutSandbox -and -not $IsWindows) { throw '-WithoutSandbox says this is a Windows with no sandbox for a role, and this is no Windows.' }
if (($WindowsPowerShellOnly -or $Npm) -and -not $IsWindows) { throw '-WindowsPowerShellOnly and -Npm are for Windows, and this is no Windows.' }
if ($Npm -and $ControlsOnly) { throw '-Npm names the Codex that is started, and -ControlsOnly starts none.' }

$root = Split-Path (Split-Path $PSScriptRoot)
$suffix = if ($IsWindows) { '.exe' } else { '' }
New-Item -ItemType Directory -Force $Into | Out-Null
$Into = (Resolve-Path $Into).Path

$program = ''
if ($Npm) {
    # Codex as its own page installs it: the package npm fetches, with no install script run, started through the `codex.cmd` npm
    # puts beside it, which starts node and Codex's own `codex.js`, which starts the executable of the platform's package.
    $folder = Join-Path $Into "codex-$version-npm"
    if (Test-Path $folder) { Remove-Item -Recurse -Force $folder }
    New-Item -ItemType Directory $folder | Out-Null
    npm install --prefix $folder --ignore-scripts --no-audit --no-fund "@openai/codex@$version"
    if ($LASTEXITCODE -ne 0) { throw 'Codex could not be installed by npm.' }

    $installed = Get-Content -Raw -LiteralPath (Join-Path $folder 'node_modules/.package-lock.json') | ConvertFrom-Json -AsHashtable
    $held = 0
    foreach ($name in @{ 'main' = 'codex'; 'win32-arm64' = 'codex-win32-arm64'; 'win32-x64' = 'codex-win32-x64' }.GetEnumerator()) {
        $package = "node_modules/@openai/$($name.Value)"
        if (-not (Test-Path (Join-Path $folder $package))) { continue }
        $found = $installed.packages[$package].integrity
        if ($found -ne $npmIntegrity[$name.Key]) { throw "npm's package $package has the integrity $found, and $($npmIntegrity[$name.Key]) is the one written here." }
        $held++
    }
    if ($held -lt 2) { throw 'npm installed the package for no platform this script knows.' }
    $program = Join-Path $folder 'node_modules/.bin/codex.cmd'
    & $program --version
    if ($LASTEXITCODE -ne 0) { throw 'Codex could not be started.' }
}
elseif (-not $ControlsOnly) {
    $target = $targets[$rid]
    $digest = $digests[$rid]
    $folder = Join-Path $Into "codex-$version-$target"
    $archive = "$folder.tar.gz"
    if (-not (Test-Path $archive)) {
        Invoke-WebRequest "https://github.com/openai/codex/releases/download/rust-v$version/codex-package-$target.tar.gz" -OutFile "$archive.part" -MaximumRetryCount 4 -RetryIntervalSec 5
        Move-Item "$archive.part" $archive
    }

    # Held on every run, before anything out of the archive is run, and unpacked anew each time.
    $found = (Get-FileHash $archive -Algorithm SHA256).Hash.ToLowerInvariant()
    if ($found -ne $digest) {
        Remove-Item $archive
        throw "Codex's package for $target has the SHA-256 $found, and $digest is the one written here."
    }

    if (Test-Path $folder) { Remove-Item -Recurse -Force $folder }
    New-Item -ItemType Directory $folder | Out-Null
    $tar = if ($IsWindows) { Join-Path $env:SystemRoot 'System32\tar.exe' } else { 'tar' }
    & $tar -xzf $archive -C $folder
    if ($LASTEXITCODE -ne 0) { throw "Codex's package could not be unpacked." }
    $program = Join-Path $folder "bin/codex$suffix"
    & $program --version
    if ($LASTEXITCODE -ne 0) { throw 'Codex could not be started.' }
}

Push-Location $root
try {
    if (-not $Jason) {
        $build = Join-Path $Into 'jason'
        dotnet publish dotnet/src/Jason.App --configuration Release --runtime $rid --self-contained -p:PublishSingleFile=true --output $build
        if ($LASTEXITCODE -ne 0) { throw 'Jason could not be built.' }
        $Jason = Join-Path $build "jason$suffix"
    }

    $report = Join-Path $Into 'report.txt'
    if (Test-Path $report) { Remove-Item $report }
    $env:CODEX_PROOF_PROGRAM = $program
    $env:CODEX_PROOF_JASON = (Resolve-Path $Jason).Path
    $env:CODEX_PROOF_REPORT = $report
    $env:CODEX_PROOF_WITHOUT_SANDBOX = $WithoutSandbox ? 'true' : ''
    $env:CODEX_PROOF_SHELL = $WindowsPowerShellOnly ? 'windows-powershell' : ''
    if ($WindowsPowerShellOnly) {
        # Codex looks for PowerShell 7 along the search path and takes Windows PowerShell where it finds none; nothing this script
        # starts from here on, the proof included, has PowerShell 7 to find.
        $env:PATH = (($env:PATH -split ';') | Where-Object { $_ -and -not (Test-Path -LiteralPath (Join-Path $_ 'pwsh.exe')) }) -join ';'
        if (Get-Command pwsh.exe -ErrorAction Ignore) { throw 'PowerShell 7 is still on the search path.' }
    }
    dotnet test --project dotnet/tests/Jason.App.Tests --configuration Release -- --filter-class Jason.App.Tests.EndToEnd.CodexHostProofTests
    $ended = $LASTEXITCODE
    if (Test-Path $report) { Get-Content $report }
    if ($ended -eq 0 -and -not $ControlsOnly) {
        # What the green means here: the role works, or the runtime refused it as it is to.
        $means = $WithoutSandbox ? 'Refused before Codex is started, as this Windows has no sandbox for it.' : "Works with Codex $version."
        if ($WindowsPowerShellOnly) { $means += ' The commands ran in Windows PowerShell 5.1, with PowerShell 7 off the search path.' }
        if ($Npm) { $means += ' Codex was the package npm installs, started through its codex.cmd.' }
        # A row that was skipped is not a row that held: the summary says so.
        if (Select-String -LiteralPath $report -Pattern 'the two rows about its own address were not run' -Quiet) {
            $means += ' The two rows about this machine''s own network address were not run, since it has none.'
        }
        if (Select-String -LiteralPath $report -Pattern 'so the row beside it was not run' -Quiet) {
            $means += ' A row whose control outside the sandbox did not do what it asks was not run.'
        }
        $line = "A role run by Codex on ${rid}: $means"
        Write-Host $line
        if ($env:GITHUB_STEP_SUMMARY) { Add-Content -LiteralPath $env:GITHUB_STEP_SUMMARY -Value $line }
    }

    exit $ended
}
finally {
    Pop-Location
    Remove-Item Env:CODEX_PROOF_PROGRAM, Env:CODEX_PROOF_JASON, Env:CODEX_PROOF_REPORT, Env:CODEX_PROOF_WITHOUT_SANDBOX, Env:CODEX_PROOF_SHELL -ErrorAction Ignore
}
