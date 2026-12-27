param(
    [ValidateSet('Debug', 'Release')]
    [string]$Configuration = 'Release'
)

$ErrorActionPreference = 'Stop'
$repository = Split-Path -Parent $PSScriptRoot

function Assert-Package([bool]$Condition, [string]$Description)
{
    if (-not $Condition)
    {
        throw "[ASSERT] ${Description}: FAIL"
    }

    Write-Host "[ASSERT] ${Description}: PASS"
}

function Read-PackageEntry($Archive, [string]$Name)
{
    $entry = $Archive.GetEntry($Name)
    if ($null -eq $entry)
    {
        throw "Missing VSIX entry: $Name"
    }

    $reader = [System.IO.StreamReader]::new($entry.Open())
    try
    {
        return $reader.ReadToEnd()
    }
    finally
    {
        $reader.Dispose()
    }
}

Push-Location $repository
try
{
    Write-Host '[STEP 1/3] Building the out-of-process VSIX'
    dotnet build SequelNet.SchemaGenerator.VSIX.17/SequelNet.SchemaGenerator.VSIX.17.csproj `
        --configuration $Configuration --verbosity quiet `
        -p:SignAssembly=false -p:BuildVSCodeExtension=false
    if ($LASTEXITCODE -ne 0)
    {
        throw 'VSIX build failed.'
    }

    Write-Host '[STEP 2/3] Running generator and editor regression tests'
    dotnet test SequelNet.SchemaGenerator.Shared.Tests/SequelNet.SchemaGenerator.Shared.Tests.csproj `
        --configuration $Configuration --verbosity quiet `
        -p:SignAssembly=false -p:GeneratePackageOnBuild=false
    if ($LASTEXITCODE -ne 0)
    {
        throw 'Generator regression tests failed.'
    }

    Write-Host '[STEP 3/3] Checking the packaged registration and dependencies'
    $package = Join-Path $repository "_$Configuration/VSIX.17/net10.0-windows8.0/SequelNet.SchemaGenerator.VSIX.vsix"
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $archive = [System.IO.Compression.ZipFile]::OpenRead($package)
    try
    {
        $metadata = Read-PackageEntry $archive '.vsextension/extension.json' | ConvertFrom-Json
        $manifest = [xml](Read-PackageEntry $archive 'extension.vsixmanifest')
        $identity = $manifest.SelectSingleNode('//*[local-name()="Identity"]')
        $installation = $manifest.SelectSingleNode('//*[local-name()="Installation"]')
        $runtime = $manifest.SelectSingleNode('//*[local-name()="DotnetTargetVersions"]')

        Assert-Package ($identity.Id -eq 'SequelNet.SchemaGenerator.VSIX.176ea402-5f99-4669-b815-0121310c482e') 'Existing extension identity retained'
        Assert-Package ($installation.ExtensionType -eq 'VisualStudio.Extensibility') 'Modern extension registration'
        Assert-Package ($runtime.InnerText -eq 'net10.0') '.NET 10 host declared'
        Assert-Package (@($metadata.services).Count -gt 0) 'Extension services registered'
        foreach ($service in $metadata.services)
        {
            Assert-Package ($service.host -eq 'dotnetExtensibility' -and $service.allowHostingInProcess -eq $false) 'Out-of-process service hosting'
        }

        $toolbarPlacements = @($metadata.controlPlacements | Where-Object {
            $_.parent.legacyParentId.guid -eq '9adf33d0-8aad-11d0-b606-00a0c922e851' -and
            $_.parent.legacyParentId.id -eq 14
        })
        $menuPlacements = @($metadata.controlPlacements | Where-Object {
            $_.parent.legacyParentId.guid -eq 'd309f791-903f-11d0-9efc-00a0c911004f' -and
            $_.parent.legacyParentId.id -eq 129
        })
        Assert-Package ($toolbarPlacements.Count -eq 1) 'Text Editor toolbar GUID and ID'
        Assert-Package ($menuPlacements.Count -eq 1) 'Edit menu GUID and ID'
        Assert-Package (@($metadata.commandSets.commands | Where-Object {
            $_.name -eq 'SequelNet.SchemaGenerator.VSIX.GenerateCommand'
        }).Count -eq 1) 'Single generation command'

        foreach ($file in @(
            '.vsextension/string-resources.json',
            'SequelNet.SchemaGenerator.VSIX.dll',
            'SequelNet.SchemaGenerator.Shared.dll',
            'Microsoft.CodeAnalysis.dll',
            'Microsoft.CodeAnalysis.CSharp.dll',
            'Microsoft.CodeAnalysis.CSharp.Workspaces.dll',
            'Microsoft.CodeAnalysis.Workspaces.dll',
            'LICENSE',
            'Resources/Package.ico'))
        {
            Assert-Package ($null -ne $archive.GetEntry($file)) "Packaged $file"
        }

        $nonEnglishResources = @($archive.Entries | Where-Object {
            $_.Name -like '*.resources.dll' -and $_.FullName -notlike 'en-US/*'
        })
        Assert-Package ($nonEnglishResources.Count -eq 0) 'Only English dependency satellite resources packaged'
    }
    finally
    {
        $archive.Dispose()
    }

    Write-Host "[OK] Validated $package"
}
finally
{
    Pop-Location
}
