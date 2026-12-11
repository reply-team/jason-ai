<#
.SYNOPSIS
Proves that a role run by the Codex CLI reaches this machine's runtime, and that the sandbox it runs in holds it to that.

.DESCRIPTION
Runs on Windows, macOS and Linux, with no person, no sign-in and no model, by one command from the root of the checkout:

    pwsh .github/scripts/Test-CodexHost.ps1

It fetches one Codex release of the two named below, refuses it unless its SHA-256 is the one written here, builds Jason for
this machine as a release is built (or takes the build -Jason names), and runs CodexHostProofTests: a runtime of that
build starts Codex with what CodexHost composes, and a server on this machine stands where the model is and answers with
the commands the proof is made of. Everything each command said is printed at the end, whatever the tests found.

On Windows Codex's elevated sandbox sets up two accounts of its own on the machine, as an administrator, and gives them
new passwords, which takes the sandbox of a Codex somebody uses on that machine out of service until it is set up again.
So there it runs only where -SetUpWindowsSandbox says the machine is one to do that on; a CI runner is.

.PARAMETER Jason
A single-file build of Jason to prove, by its path. With none, this checkout is built.

.PARAMETER Codex
Which of the two pinned Codex releases: measured, the one the host is built for, or current, the one a person installs
today.

.PARAMETER Into
The directory Codex and the build are kept in between runs.

.PARAMETER ControlsOnly
Runs only the commands outside the sandbox, which show that each does what it asks; no Codex is fetched or started.

.PARAMETER SetUpWindowsSandbox
On Windows: lets Codex set up its elevated sandbox on this machine.
#>
[CmdletBinding()]
param(
    [string] $Jason = '',
    [ValidateSet('measured', 'current')]
    [string] $Codex = 'measured',
    [string] $Into = (Join-Path $HOME '.cache/jason-codex-proof'),
    [switch] $ControlsOnly,
    [switch] $SetUpWindowsSandbox
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

# The Codex the host is measured with, and the one a person installs today beside it: the one place a version is written,
# each with the SHA-256 of its package for each system, as the release's own codex-package_SHA256SUMS lists them.
$releases = @{
    '0.166.0' = @{
        'osx-arm64' = '55a440cb579f970abe7c79ab181e54b0ea4c419be99f333bbd868eebac9c21f0'
        'osx-x64' = '1cb65690230be5982c654ba2655e3a3b594dce9c55b780e78bfdfeff829d7ad9'
        'linux-arm64' = '7821b77dda2e6283fb1f63f3165177a271da8833e857cf673c6ca1c9db3bfcc6'
        'linux-x64' = '1d44b28bc4ac9937d7d3532264baa68a507ce364956a0d4ebb856f331cdee254'
        'win-arm64' = '9383152a72f97bb5dd148493c8214e4fed38d805aa2c3297cb3739f7f130becf'
        'win-x64' = 'd559bb88e74d471265857b93b7f19bc250dae527673b9191b33534478093f6bc'
    }
    '0.177.1' = @{
        'osx-arm64' = '1a293515c27c7208504829f27ccdbdff2d67061c4d9af88f848455e9d3648d02'
        'osx-x64' = '4a0fde4cb6eba874cf718fccb4900c7648001ad51a618ba9c5e9282ea349591e'
        'linux-arm64' = '0524f51c4a8a70af7d34b233fe637fb766283b6aa9803f73d4d9bbf0d8cde305'
        'linux-x64' = 'adddda54e486a41e38b700771d4bb0da1a1d51cc77a2b57dbd0ebfb08f06abf3'
        'win-arm64' = '3d59828d31262fc7018e126e3a61a9c0c537f18b722df768bfe7e8a5e81613d1'
        'win-x64' = 'ac6037c1ffd4c3e9e6bd5681453db41816f94aabf59ebfe84c65ed1186530c90'
    }
}
$versions = @{ measured = '0.166.0'; current = '0.177.1' }
$targets = @{
    'osx-arm64' = 'aarch64-apple-darwin'
    'osx-x64' = 'x86_64-apple-darwin'
    'linux-arm64' = 'aarch64-unknown-linux-musl'
    'linux-x64' = 'x86_64-unknown-linux-musl'
    'win-arm64' = 'aarch64-pc-windows-msvc'
    'win-x64' = 'x86_64-pc-windows-msvc'
}
$version = $versions[$Codex]

$system = if ($IsWindows) { 'win' } elseif ($IsMacOS) { 'osx' } else { 'linux' }
$rid = "$system-$([Runtime.InteropServices.RuntimeInformation]::OSArchitecture.ToString().ToLowerInvariant())"
if (-not $targets.ContainsKey($rid)) { throw "Codex $version publishes no package for $rid." }
if ($IsWindows -and -not $ControlsOnly -and -not $SetUpWindowsSandbox) {
    throw 'On Windows this sets up Codex''s elevated sandbox, which changes accounts of this machine: say -SetUpWindowsSandbox, or -ControlsOnly.'
}

$root = Split-Path (Split-Path $PSScriptRoot)
$suffix = if ($IsWindows) { '.exe' } else { '' }
New-Item -ItemType Directory -Force $Into | Out-Null
$Into = (Resolve-Path $Into).Path

$program = ''
if (-not $ControlsOnly) {
    $target = $targets[$rid]
    $digest = $releases[$version][$rid]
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
    dotnet test --project dotnet/tests/Jason.App.Tests --configuration Release -- --filter-class Jason.App.Tests.EndToEnd.CodexHostProofTests
    $ended = $LASTEXITCODE
    if (Test-Path $report) { Get-Content $report }
    exit $ended
}
finally {
    Pop-Location
    Remove-Item Env:CODEX_PROOF_PROGRAM, Env:CODEX_PROOF_JASON, Env:CODEX_PROOF_REPORT -ErrorAction Ignore
}
