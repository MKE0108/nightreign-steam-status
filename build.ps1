param(
    [string] $WindowsMetadata,
    [string] $ShortcutFixture,
    [string] $BannerFixtures
)
$ErrorActionPreference = 'Stop'
$framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$compiler = Join-Path $framework 'csc.exe'
if (-not (Test-Path -LiteralPath $compiler)) { throw 'The .NET Framework 4.x compiler was not found.' }
if (-not $WindowsMetadata) {
    $sdk = Join-Path ([Environment]::GetEnvironmentVariable('ProgramFiles(x86)')) 'Windows Kits\10\UnionMetadata'
    $WindowsMetadata = Get-ChildItem -LiteralPath $sdk -Directory |
        Where-Object Name -Match '^\d+\.\d+\.\d+\.\d+$' |
        Sort-Object { [version]$_.Name } -Descending |
        ForEach-Object { Join-Path $_.FullName 'Windows.winmd' } |
        Where-Object { Test-Path -LiteralPath $_ } |
        Select-Object -First 1
}
if (-not $WindowsMetadata -or -not (Test-Path -LiteralPath $WindowsMetadata)) {
    throw 'Install the Windows SDK or pass -WindowsMetadata with the path to Windows.winmd.'
}
$source = Join-Path $PSScriptRoot 'src'
$output = Join-Path $PSScriptRoot 'build'
New-Item -ItemType Directory -Path $output -Force | Out-Null
$phase = Join-Path $output 'PhaseShortcut.exe'
$release = Join-Path $output 'NightreignSteamStatus.exe'
$checks = Join-Path $output 'ReleaseChecks.exe'
$common = @(
    '/nologo', '/optimize+', '/platform:anycpu',
    '/reference:System.Windows.Forms.dll',
    '/reference:System.Drawing.dll',
    '/reference:System.Web.Extensions.dll',
    "/reference:$framework\System.Runtime.dll",
    "/reference:$framework\System.Runtime.WindowsRuntime.dll",
    "/reference:$WindowsMetadata"
)
$files = @('Program.cs', 'Platform.cs', 'UiLanguage.cs', 'ShortcutStore.cs', 'LibraryVisibility.cs', 'ExpeditionClock.cs', 'Tracker.cs', 'NightreignScreen.cs', 'LobbyHud.cs') |
    ForEach-Object { Join-Path $source $_ }
& $compiler /nologo /target:winexe /optimize+ "/out:$phase" (Join-Path $source 'PhaseShortcut.cs')
if ($LASTEXITCODE -ne 0) { throw 'Phase shortcut compilation failed.' }
& $compiler @common /target:winexe "/out:$release" "/resource:$phase,PhaseShortcut.exe" @files
if ($LASTEXITCODE -ne 0) { throw 'Windows app compilation failed.' }
& $compiler @common /target:exe /main:ReleaseChecks "/out:$checks" "/resource:$phase,PhaseShortcut.exe" @files (Join-Path $source 'PhaseShortcut.cs') (Join-Path $PSScriptRoot 'tests\ReleaseChecks.cs')
if ($LASTEXITCODE -ne 0) { throw 'Release check compilation failed.' }
& $checks "$ShortcutFixture" "$BannerFixtures"
if ($LASTEXITCODE -ne 0) { throw 'Release check failed.' }
$hash = (Get-FileHash -Algorithm SHA256 -LiteralPath $release).Hash.ToLowerInvariant()
Set-Content -LiteralPath (Join-Path $output 'SHA256SUMS.txt') ("{0}  NightreignSteamStatus.exe" -f $hash) -Encoding Ascii
Write-Output $release
