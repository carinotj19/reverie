# Build and verify a new, self-contained preview in an unused directory.
param([string]$Output = (Join-Path $PSScriptRoot 'bin\preview'))
$ErrorActionPreference = 'Stop'
$root = (New-Item -ItemType Directory -Path $Output).FullName
$app = Join-Path $root 'app'
Push-Location -LiteralPath $PSScriptRoot
try {
    $version = ([xml](Get-Content -Raw Reverie.csproj)).Project.PropertyGroup.Version
    $name = "Reverie-v$version-win-x64.zip"
    if ($env:GITHUB_REF_TYPE -eq 'tag' -and $env:GITHUB_REF_NAME -ne "v$version") { throw 'Tag and version differ' }

    dotnet restore Reverie.csproj --locked-mode -p:NuGetAuditMode=all -warnaserror
    if ($LASTEXITCODE) { throw 'Dependency check failed' }
    dotnet publish Reverie.csproj -c Release -r win-x64 --self-contained true --no-restore -o $app -p:ReveriePreview=true -p:DebugType=None -p:EnableSourceControlManagerQueries=false -warnaserror
    if ($LASTEXITCODE) { throw 'Publish failed' }

    Copy-Item -LiteralPath LICENSE,NOTICES.md,RELEASE-NOTES.md,notices -Destination $app -Recurse
    $assets = Get-Content obj\project.assets.json -Raw | ConvertFrom-Json
    $packages = $assets.project.restore.packagesPath
    $cswinrt = $assets.libraries.PSObject.Properties.Value.path | Where-Object { $_ -like 'microsoft.windows.cswinrt/*' }
    Copy-Item -LiteralPath (Join-Path $packages "$cswinrt/NOTICE.txt") -Destination "$app/notices/CsWinRT-NOTICE.txt"
    if (Get-ChildItem -LiteralPath $app -Recurse -File | Where-Object { $_.Name -in 'Microsoft.Windows.SDK.NET.dll','WinRT.Runtime.dll','cswinrt.exe' -or $_.Extension -eq '.winmd' }) {
        throw 'Unexpected SDK binary in preview'
    }
    $packs = $assets.project.frameworks.PSObject.Properties.Value.downloadDependencies
    foreach ($pack in $packs | Where-Object name -Match '^Microsoft\.(NETCore|WindowsDesktop)\.App\.Runtime\.win-x64$') {
        $ver = $pack.version.TrimStart('[').Split(',')[0]
        $dir = Join-Path $packages "$($pack.name)\$ver"
        if ($pack.name -like 'Microsoft.NETCore.*') {
            Copy-Item -LiteralPath "$dir\LICENSE.TXT" -Destination "$app\notices\dotnet.txt"
            Copy-Item -LiteralPath "$dir\THIRD-PARTY-NOTICES.TXT" -Destination "$app\notices"
        } else {
            Copy-Item -LiteralPath "$dir\LICENSE" -Destination "$app\notices\desktop.txt"
        }
    }
    foreach ($file in 'notices\dotnet.txt','notices\desktop.txt','notices\THIRD-PARTY-NOTICES.TXT','coreclr.dll','PresentationFramework.dll','Reverie.exe') {
        if (!(Test-Path -LiteralPath "$app\$file" -PathType Leaf)) { throw "Missing $file" }
    }
    if (Get-ChildItem -LiteralPath $app -Recurse -File | Where-Object Extension -In '.pdb','.cs','.jpeg','.png','.bmp','.jpg') { throw 'Unexpected file in package' }
    if (@(Get-ChildItem "$app\Presets" -File).Count -ne 7) { throw 'Check the bundled presets' }
    foreach ($file in Get-ChildItem "$app\Presets\*.json") {
        $preset = Get-Content -LiteralPath $file.FullName -Raw -Encoding UTF8 | ConvertFrom-Json
        if ($preset.Items | Where-Object Source) { throw "Preset references artwork in $file" }
    }

    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $zip = Join-Path $root $name
    [IO.Compression.ZipFile]::CreateFromDirectory($app,$zip)
    [IO.Compression.ZipFile]::ExtractToDirectory($zip,"$root\extracted")
    $check = Start-Process -FilePath "$root\extracted\Reverie.exe" -WorkingDirectory "$root\extracted" -ArgumentList '--check-core',('"' + $root + '\checks"') -WindowStyle Hidden -Wait -PassThru
    if ($check.ExitCode -ne 0 -or !(Test-Path "$root\checks\passed.txt")) { throw 'Extracted preview checks failed' }
    $hash = (Get-FileHash -Algorithm SHA256 -LiteralPath $zip).Hash.ToLowerInvariant()
    "$hash  $name" | Set-Content -Encoding ascii -LiteralPath "$zip.sha256"
    Write-Output "Verified $zip"
} finally { Pop-Location }
