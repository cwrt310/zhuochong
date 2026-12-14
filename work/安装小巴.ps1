$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'Update-XiaobaConfig.ps1')
$package = Join-Path $PSScriptRoot 'xiaoba\native'
$manifestFile = Join-Path $package 'pet.json'
$spriteFile = Join-Path $package 'spritesheet.webp'
if (!(Test-Path -LiteralPath $manifestFile) -or !(Test-Path -LiteralPath $spriteFile)) {
    throw 'Xiaoba package files are missing.'
}
$manifest = Get-Content -Raw -Encoding UTF8 -LiteralPath $manifestFile | ConvertFrom-Json
if ($manifest.id -ne 'xiaoba' -or $manifest.spriteVersionNumber -ne 2 -or $manifest.spritesheetPath -ne 'spritesheet.webp') {
    throw 'Invalid Xiaoba pet manifest.'
}
$spriteHash = '47B71F0720017CD4742D195F864C4499B30665B612A8F085BA97CE8CB45A4244'
function Get-XiaobaChecksum([string]$Path) {
    $sha = [Security.Cryptography.SHA256]::Create()
    try {
        $stream = [IO.File]::OpenRead($Path)
        try { return [BitConverter]::ToString($sha.ComputeHash($stream)).Replace('-', '') }
        finally { $stream.Dispose() }
    } finally { $sha.Dispose() }
}
if ((Get-XiaobaChecksum $spriteFile) -ne $spriteHash) {
    throw 'Unexpected sprite checksum. Download the complete Xiaoba release.'
}
$codexRootInput = if ($env:CODEX_HOME) { $env:CODEX_HOME } else { Join-Path $env:USERPROFILE '.codex' }
$codexRoot = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($codexRootInput)
$petDir = Join-Path $codexRoot 'pets\xiaoba'
$configFile = Join-Path $codexRoot 'config.toml'
$backupFile = Join-Path $codexRoot 'config.before-xiaoba.toml'
$hadConfig = [IO.File]::Exists($configFile)
if ($hadConfig) {
    $originalHash = Get-XiaobaChecksum $configFile
    $config = [System.IO.File]::ReadAllText($configFile, [Text.UTF8Encoding]::new($false, $true))
} else { $config = '' }
$updatedConfig = Update-XiaobaConfig -Text $config
if ((Update-XiaobaConfig -Text $updatedConfig) -cne $updatedConfig) {
    throw 'Unstable TOML update; no files were changed.'
}

# Resolve configuration errors before overwriting an installed pet.
New-Item -ItemType Directory -Path $petDir -Force | Out-Null
$id = [guid]::NewGuid().ToString('N')
$targets = @((Join-Path $petDir 'spritesheet.webp'), (Join-Path $petDir 'pet.json'))
if ($updatedConfig -cne $config) { $targets += $configFile }
$applied = [System.Collections.Generic.Stack[string]]::new()
$done = $false
try {
    [IO.File]::Copy($spriteFile, "$($targets[0]).$id.tmp")
    [IO.File]::Copy($manifestFile, "$($targets[1]).$id.tmp")
    if ((Get-XiaobaChecksum "$($targets[0]).$id.tmp") -ne $spriteHash) { throw 'Staging failed.' }
    if ($targets.Count -eq 3) {
        [IO.File]::WriteAllText("$configFile.$id.tmp", $updatedConfig, [Text.UTF8Encoding]::new($false))
    }
    if ($hadConfig -and ![IO.File]::Exists($backupFile)) {
        [IO.File]::Copy($configFile, $backupFile)
    }
    foreach ($target in $targets) {
        if ($target -eq $configFile -and ($hadConfig -ne [IO.File]::Exists($target) -or
            ($hadConfig -and (Get-XiaobaChecksum $target) -ne $originalHash))) {
            throw 'Config changed during installation. Please retry.'
        }
        if ([IO.File]::Exists($target)) {
            [IO.File]::Replace("$target.$id.tmp", $target, "$target.$id.bak")
        } else {
            [IO.File]::Move("$target.$id.tmp", $target)
        }
        $applied.Push($target)
    }
    $done = $true
} catch {
    while ($applied.Count) {
        $target = $applied.Pop()
        if ([IO.File]::Exists("$target.$id.bak")) {
            [IO.File]::Replace("$target.$id.bak", $target, [NullString]::Value)
        } else { [IO.File]::Delete($target) }
    }
    throw
} finally {
    foreach ($target in $targets) {
        [IO.File]::Delete("$target.$id.tmp")
        if ($done) { [IO.File]::Delete("$target.$id.bak") }
    }
}
Write-Output 'Xiaoba installed; selected-avatar-id=xiaoba; avatar-overlay-pet-visible=true.'
Write-Output 'Refresh Settings > Pets if the app has not reloaded the local collection yet.'
