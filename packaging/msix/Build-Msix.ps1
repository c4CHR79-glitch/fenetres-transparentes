param(
    [Parameter(Mandatory = $true)]
    [ValidatePattern('^[A-Za-z0-9.-]{3,50}$')]
    [string] $IdentityName,

    [Parameter(Mandatory = $true)]
    [ValidatePattern('^CN=.+$')]
    [string] $Publisher,

    [Parameter(Mandatory = $true)]
    [ValidateNotNullOrEmpty()]
    [string] $PublisherDisplayName,

    [Parameter(Mandatory = $true)]
    [ValidatePattern('^\d+\.\d+\.\d+\.\d+$')]
    [string] $Version,

    [Parameter(Mandatory = $true)]
    [ValidateScript({ Test-Path -LiteralPath $_ -PathType Leaf })]
    [string] $ExePath,

    [Parameter(Mandatory = $true)]
    [ValidateScript({ Test-Path -LiteralPath $_ -PathType Leaf })]
    [string] $CertificatePath,

    [Parameter(Mandatory = $true)]
    [ValidateNotNullOrEmpty()]
    [string] $CertificatePassword,

    [string] $OutputPath = (Join-Path $PSScriptRoot '..\..\target\store')
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

foreach ($part in $Version.Split('.')) {
    if ([int]$part -gt 65535) {
        throw "Chaque composant de Version doit être inférieur ou égal à 65535."
    }
}

$makeAppx = Get-ChildItem `
    -Path (Join-Path ${env:ProgramFiles(x86)} 'Windows Kits\10\bin\*\x64\MakeAppx.exe') `
    -ErrorAction SilentlyContinue |
    Sort-Object -Property FullName -Descending |
    Select-Object -First 1
$signTool = Get-ChildItem `
    -Path (Join-Path ${env:ProgramFiles(x86)} 'Windows Kits\10\bin\*\x64\SignTool.exe') `
    -ErrorAction SilentlyContinue |
    Sort-Object -Property FullName -Descending |
    Select-Object -First 1

if (-not $makeAppx -or -not $signTool) {
    throw 'MakeAppx.exe et SignTool.exe sont requis. Installez le Windows SDK.'
}

$stage = Join-Path ([System.IO.Path]::GetTempPath()) ([guid]::NewGuid().ToString('N'))
$assets = Join-Path $PSScriptRoot 'Assets'
$outputDirectory = [System.IO.Path]::GetFullPath($OutputPath)
$packagePath = Join-Path $outputDirectory "NEXUS-$Version-x64.msix"

try {
    New-Item -ItemType Directory -Path (Join-Path $stage 'Assets') -Force | Out-Null
    New-Item -ItemType Directory -Path $outputDirectory -Force | Out-Null
    Copy-Item -LiteralPath $ExePath -Destination (Join-Path $stage 'nexus-window-opacity.exe')
    Copy-Item -Path (Join-Path $assets '*.png') -Destination (Join-Path $stage 'Assets')

    [xml] $manifest = Get-Content -LiteralPath (Join-Path $PSScriptRoot 'AppxManifest.xml') -Raw
    $identity = $manifest.SelectSingleNode("/*[local-name()='Package']/*[local-name()='Identity']")
    $properties = $manifest.SelectSingleNode("/*[local-name()='Package']/*[local-name()='Properties']")
    if (-not $identity -or -not $properties) {
        throw 'Le manifeste MSIX ne contient pas les éléments Identity et Properties attendus.'
    }
    $identity.SetAttribute('Name', $IdentityName)
    $identity.SetAttribute('Publisher', $Publisher)
    $identity.SetAttribute('Version', $Version)
    $properties.SelectSingleNode("*[local-name()='PublisherDisplayName']").InnerText = $PublisherDisplayName
    $manifest.Save((Join-Path $stage 'AppxManifest.xml'))

    & $makeAppx.FullName pack /d $stage /p $packagePath /o
    if ($LASTEXITCODE -ne 0) {
        throw "MakeAppx a échoué avec le code $LASTEXITCODE."
    }

    & $signTool.FullName sign /fd SHA256 /f $CertificatePath /p $CertificatePassword $packagePath
    if ($LASTEXITCODE -ne 0) {
        throw "La signature du package a échoué avec le code $LASTEXITCODE."
    }

    & $signTool.FullName verify /pa $packagePath
    if ($LASTEXITCODE -ne 0) {
        throw "La vérification de la signature a échoué avec le code $LASTEXITCODE."
    }

    Write-Output "Package MSIX créé et signé : $packagePath"
}
finally {
    if (Test-Path -LiteralPath $stage) {
        Remove-Item -LiteralPath $stage -Recurse -Force
    }
}
