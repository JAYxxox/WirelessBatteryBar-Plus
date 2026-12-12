$ErrorActionPreference = 'Stop'
$sdk = Join-Path $HOME '.dotnet\dotnet.exe'
if (!(Test-Path $sdk)) { $sdk = 'dotnet' }
$dist = Join-Path $PSScriptRoot 'dist'
& $sdk publish "$PSScriptRoot\src\WirelessBatteryBar.App" -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=None -o $dist
if ($LASTEXITCODE) { exit $LASTEXITCODE }
Move-Item -LiteralPath "$dist\WirelessBatteryBar.App.exe" -Destination "$dist\WirelessBatteryBar.exe" -Force

# Validate the bundle. Some Windows environments block the apphost's first
# extraction under TEMP while allowing a local build directory.
$exe = Join-Path $dist 'WirelessBatteryBar.exe'
& $exe --probe-once | Out-Null
if ($LASTEXITCODE -eq -2147450720) {
    $previous = $env:DOTNET_BUNDLE_EXTRACT_BASE_DIR
    $target = if ($previous) { $previous } else { Join-Path $env:TEMP '.net' }
    $stage = Join-Path $PSScriptRoot "artifacts\bundle-$([guid]::NewGuid())"
    try {
        $env:DOTNET_BUNDLE_EXTRACT_BASE_DIR = $stage
        & $exe --probe-once | Out-Null
        if ($LASTEXITCODE) { throw "Bundle extraction failed ($LASTEXITCODE)" }
        $destination = Join-Path $target 'WirelessBatteryBar'
        New-Item -ItemType Directory -Force -Path $destination | Out-Null
        Copy-Item -Path "$stage\WirelessBatteryBar\*" -Destination $destination -Recurse -Force
    } finally {
        $env:DOTNET_BUNDLE_EXTRACT_BASE_DIR = $previous
        if ((Split-Path $stage -Parent) -eq (Join-Path $PSScriptRoot 'artifacts') -and
            (Split-Path $stage -Leaf) -match '^bundle-[a-f0-9-]{36}$' -and (Test-Path -LiteralPath $stage)) {
            Remove-Item -LiteralPath $stage -Recurse -Force
        }
    }
    & $exe --probe-once | Out-Null
}
if ($LASTEXITCODE) { throw "Bundle probe failed ($LASTEXITCODE)" }
Write-Output $exe
