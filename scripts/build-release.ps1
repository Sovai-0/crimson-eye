param(
    [string] $Output = (Join-Path (Split-Path -Parent $PSScriptRoot) 'artifacts/release')
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$project = Join-Path $root 'src/CrimsonEye/CrimsonEye.csproj'
$Output = [IO.Path]::GetFullPath($Output)
New-Item -ItemType Directory -Path $Output -Force > $null
$publish = Join-Path $Output ('pack-' + [guid]::NewGuid().ToString('N'))
$zip = Join-Path $Output 'CrimsonEye-win-x64.zip'
$stagedZip = "$publish.zip"

Push-Location $root
try {
    dotnet restore $project --runtime win-x64 --locked-mode -p:SelfContained=true
    if ($LASTEXITCODE) { throw 'Could not restore the Windows runtime and app dependencies.' }

    dotnet publish $project -c Release -r win-x64 --self-contained true --no-restore -o $publish
    if ($LASTEXITCODE) { throw 'Publish failed.' }

    $dotnetHome = Split-Path -Parent (Get-Command dotnet).Source
    Copy-Item -LiteralPath (Join-Path $root 'README.md'), (Join-Path $root 'THIRD_PARTY.md') -Destination $publish
    Copy-Item -LiteralPath (Join-Path $root 'licenses') -Destination $publish -Recurse
    Copy-Item -LiteralPath (Join-Path $dotnetHome 'LICENSE.txt') -Destination (Join-Path $publish 'licenses/dotnet-LICENSE.txt')
    Copy-Item -LiteralPath (Join-Path $dotnetHome 'ThirdPartyNotices.txt') -Destination (Join-Path $publish 'licenses/dotnet-ThirdPartyNotices.txt')

    Add-Type -AssemblyName System.IO.Compression.FileSystem
    [IO.Compression.ZipFile]::CreateFromDirectory($publish, $stagedZip, [IO.Compression.CompressionLevel]::Optimal, $false)
    $archive = [IO.Compression.ZipFile]::OpenRead($stagedZip)
    try {
        # Explorer's compressed folders cannot read the archive root if it is stored as "./".
        if (-not $archive.GetEntry('CrimsonEye.exe') -or ($archive.Entries.FullName -match '^[.]/')) {
            throw 'Expected CrimsonEye.exe and canonical entry names at the ZIP root.'
        }
    }
    finally {
        $archive.Dispose()
    }
    Move-Item -LiteralPath $stagedZip -Destination $zip -Force
    Write-Output $zip
    Get-FileHash -Algorithm SHA256 -LiteralPath $zip
}
finally {
    Pop-Location
    if (Test-Path -LiteralPath $stagedZip) {
        Remove-Item -LiteralPath $stagedZip
    }
}
