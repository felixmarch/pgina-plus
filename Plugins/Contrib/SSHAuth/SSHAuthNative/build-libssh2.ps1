<#
.SYNOPSIS
  Builds the static libssh2 libraries (32 and 64 bit) used by SSHAuthNative.

.DESCRIPTION
  libssh2 is built with the WinCNG crypto backend, i.e. with the cryptography of
  Windows (bcrypt.dll / crypt32.dll). No OpenSSL and no zlib are needed, and the
  cryptography is kept up to date by Windows Update.

  The source zip is downloaded from the libssh2 GitHub releases (or taken from
  -Zip) and checked against the pinned SHA-256 below before it is used.
  Output (not committed, see .gitignore):

    deps\x86\include\libssh2.h, deps\x86\lib\libssh2.lib
    deps\x64\include\libssh2.h, deps\x64\lib\libssh2.lib

  Called by "msbuild pGinaBuild.msbuild.xml /t:BuildSSHAuthNative" (part of the
  default build). Does nothing if the libraries of this version already exist.

.PARAMETER Zip
  Use this libssh2-<version>.zip instead of downloading it (offline builds).

.PARAMETER CMake
  Path of cmake.exe. Default: the CMake of Visual Studio, else cmake on the PATH.
#>
param(
    [string]$Zip,
    [string]$CMake,
    [switch]$Force
)

$ErrorActionPreference = 'Stop'

# To update libssh2: change both values. Verify the new zip first (it is signed
# by Daniel Stenberg: https://libssh2.org/ links the .asc signature).
$Version = '1.11.1'
$Sha256 = '1452bed856eb7f82d6e18db481f34dc18c435dd77d56f884725f72fc3757f30a'
$Url = "https://github.com/libssh2/libssh2/releases/download/libssh2-$Version/libssh2-$Version.zip"

$Here = $PSScriptRoot
$Deps = Join-Path $Here 'deps'
$Stamp = Join-Path $Deps "libssh2-$Version-wincng.done"

if ((Test-Path $Stamp) -and -not $Force -and
    (Test-Path (Join-Path $Deps 'x86\lib\libssh2.lib')) -and (Test-Path (Join-Path $Deps 'x64\lib\libssh2.lib'))) {
    Write-Host "libssh2 $Version is already built in $Deps"
    exit 0
}

New-Item -ItemType Directory -Force -Path $Deps | Out-Null

# --- source
if (-not $Zip) {
    $Zip = Join-Path $Deps "libssh2-$Version.zip"
    if (-not (Test-Path $Zip)) {
        Write-Host "Downloading $Url"
        [Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
        (New-Object Net.WebClient).DownloadFile($Url, $Zip)
    }
}
# .NET instead of Get-FileHash: when started from PowerShell 7, Windows PowerShell
# may not load its Microsoft.PowerShell.Utility module
$sha = [Security.Cryptography.SHA256]::Create()
$stream = [IO.File]::OpenRead((Resolve-Path $Zip).Path)
try { $hash = -join ($sha.ComputeHash($stream) | ForEach-Object { $_.ToString('x2') }) }
finally { $stream.Dispose(); $sha.Dispose() }
if ($hash -ne $Sha256) {
    throw "$Zip has SHA-256 $hash, expected $Sha256 (libssh2 $Version). Delete it and try again."
}
Write-Host "libssh2 $Version source verified (SHA-256 $hash)"

$Src = Join-Path $Deps "libssh2-$Version"
if (Test-Path $Src) { Remove-Item $Src -Recurse -Force }
Add-Type -AssemblyName System.IO.Compression.FileSystem
[IO.Compression.ZipFile]::ExtractToDirectory($Zip, $Deps)
if (-not (Test-Path (Join-Path $Src 'CMakeLists.txt'))) { throw "Unexpected zip layout: $Src\CMakeLists.txt not found" }

# --- CMake and Visual Studio
$vswhere = Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio\Installer\vswhere.exe'
$vsPath = & $vswhere -latest -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath
$vsMajor = [int]((& $vswhere -latest -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationVersion) -split '\.')[0]
$generator = @{ 17 = 'Visual Studio 17 2022'; 18 = 'Visual Studio 18 2026' }[$vsMajor]
if (-not $generator) { throw "Unsupported Visual Studio version $vsMajor (expected 17 or 18)" }

if (-not $CMake) {
    $vsCMake = Join-Path $vsPath 'Common7\IDE\CommonExtensions\Microsoft\CMake\CMake\bin\cmake.exe'
    if (Test-Path $vsCMake) { $CMake = $vsCMake }
    else { $CMake = (Get-Command cmake.exe -ErrorAction Stop).Source }
}
Write-Host "CMake: $CMake ($generator)"

foreach ($arch in @(@{ Name = 'x86'; Platform = 'Win32' }, @{ Name = 'x64'; Platform = 'x64' })) {
    $build = Join-Path $Deps "build-$($arch.Name)"
    $prefix = Join-Path $Deps $arch.Name
    foreach ($dir in @($build, $prefix)) { if (Test-Path $dir) { Remove-Item $dir -Recurse -Force } }

    & $CMake -S $Src -B $build -G $generator -A $arch.Platform `
        "-DCMAKE_INSTALL_PREFIX=$prefix" `
        -DCRYPTO_BACKEND=WinCNG `
        -DBUILD_SHARED_LIBS=OFF -DBUILD_STATIC_LIBS=ON `
        -DBUILD_EXAMPLES=OFF -DBUILD_TESTING=OFF -DLIBSSH2_BUILD_DOCS=OFF `
        -DENABLE_ZLIB_COMPRESSION=OFF
    if ($LASTEXITCODE -ne 0) { throw "CMake configure failed for $($arch.Name)" }

    & $CMake --build $build --config Release --target install
    if ($LASTEXITCODE -ne 0) { throw "CMake build failed for $($arch.Name)" }

    $lib = Join-Path $prefix 'lib\libssh2.lib'
    if (-not (Test-Path $lib)) {
        # some libssh2 versions call the static library libssh2_static.lib
        $static = Join-Path $prefix 'lib\libssh2_static.lib'
        if (Test-Path $static) { Copy-Item $static $lib } else { throw "$lib was not built" }
    }
}

Set-Content -Path $Stamp -Value "libssh2 $Version, WinCNG, $(Get-Date -Format s)"
Write-Host "libssh2 $Version built: $Deps\x86 and $Deps\x64"
