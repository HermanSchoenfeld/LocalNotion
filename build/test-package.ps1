#requires -Version 7.4
<#
.SYNOPSIS
Extracts a release archive, checks its identity, and smoke-tests the packaged executable.
.DESCRIPTION
Default extraction uses a unique ignored publish/.smoke directory and is cleaned afterwards.
-ExtractDirectory requires a new directory and keeps it for external checks such as ARM32 QEMU.
Unless -SkipExecution is given, the executable answers --version and --help and then creates, reads and renders
a new repository under the runner's temporary folder (init, status, render --all), offline and without an API key.
--version and --help alone pass on a build that cannot write its registry, such as a native build that lost its models.
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)]
    [string] $ArchivePath,
    [Parameter(Mandatory)]
    [ValidatePattern('^[0-9]+\.[0-9]+\.[0-9]+(-[0-9A-Za-z.-]+)?$')]
    [string] $Version,
    [Parameter(Mandatory)]
    [ValidateRange(0, 65534)]
    [int] $BuildNumber,
    [Parameter(Mandatory)]
    [ValidatePattern('^[0-9a-fA-F]{7,64}$')]
    [string] $SourceRevisionId,
    [Parameter(Mandatory)]
    [ValidateSet('win-x64', 'win-x86', 'win-arm64', 'linux-x64', 'linux-arm64', 'linux-arm', 'osx-x64', 'osx-arm64')]
    [string] $Runtime,
    [switch] $SkipExecution,
    [string] $ExtractDirectory
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$repoRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$archive = (Resolve-Path -LiteralPath $ArchivePath).ProviderPath
$isWindowsPackage = $Runtime.StartsWith('win-')
$extension = if ($isWindowsPackage) { 'zip' } else { 'tar.gz' }
if ([IO.Path]::GetFileName($archive) -cne "localnotion-$Runtime.$extension") {
    throw "Expected an archive named localnotion-$Runtime.$extension."
}
$keepExtraction = $PSBoundParameters.ContainsKey('ExtractDirectory')
$smokeRoot = [IO.Path]::GetFullPath((Join-Path $repoRoot 'publish/.smoke'))
if ($keepExtraction) {
    if ([string]::IsNullOrWhiteSpace($ExtractDirectory)) { throw 'ExtractDirectory must not be empty.' }
    $extractionDirectory = [IO.Path]::GetFullPath($ExtractDirectory, (Get-Location).ProviderPath)
} else {
    $extractionDirectory = Join-Path $smokeRoot ([guid]::NewGuid().ToString('N'))
}
if (Test-Path -LiteralPath $extractionDirectory) {
    throw "Extraction requires a new isolated directory: $extractionDirectory"
}
$null = New-Item -ItemType Directory -Path $extractionDirectory

function Invoke-SmokeCommand([string] $Executable, [string[]] $Arguments, [string] $WorkingDirectory) {
    $startInfo = [Diagnostics.ProcessStartInfo]::new($Executable)
    foreach ($argument in $Arguments) { $startInfo.ArgumentList.Add($argument) }
    # No smoke command contacts Notion, and none may pick up a key file of the machine it runs on.
    $null = $startInfo.Environment.Remove('NOTION_API_KEY_FILE')
    $startInfo.WorkingDirectory = $WorkingDirectory
    $startInfo.UseShellExecute = $false
    $startInfo.CreateNoWindow = $true
    $startInfo.RedirectStandardOutput = $true
    $startInfo.RedirectStandardError = $true
    $process = [Diagnostics.Process]::new()
    $process.StartInfo = $startInfo
    try {
        if (-not $process.Start()) { throw "Could not start $Executable." }
        $stdout = $process.StandardOutput.ReadToEndAsync()
        $stderr = $process.StandardError.ReadToEndAsync()
        if (-not $process.WaitForExit(60000)) {
            $process.Kill($true)
            $process.WaitForExit()
            throw "Timed out running $($Arguments -join ' ')."
        }
        $output = $stdout.GetAwaiter().GetResult() + $stderr.GetAwaiter().GetResult()
        Write-Host $output.TrimEnd()
        return [pscustomobject] @{ ExitCode = $process.ExitCode; Output = $output }
    } finally { $process.Dispose() }
}

function Remove-SmokeExtraction([string] $ExtractionDirectory, [string] $SmokeRoot) {
    # Antivirus/indexers can briefly retain the executable after its process exits.
    # Retry only Windows sharing/lock violations, for at most 6.2 seconds in total.
    $retryDelays = @(200, 400, 800, 1600, 3200)
    for ($attempt = 0; ; $attempt++) {
        if (-not (Test-Path -LiteralPath $ExtractionDirectory)) { return }
        $resolvedRoot = (Resolve-Path -LiteralPath $SmokeRoot).ProviderPath.TrimEnd([IO.Path]::DirectorySeparatorChar) + [IO.Path]::DirectorySeparatorChar
        $resolvedTarget = (Resolve-Path -LiteralPath $ExtractionDirectory).ProviderPath
        $comparison = if ($IsWindows) { [StringComparison]::OrdinalIgnoreCase } else { [StringComparison]::Ordinal }
        if (-not $resolvedTarget.StartsWith($resolvedRoot, $comparison) -or
            ((Get-Item -LiteralPath $resolvedTarget).Attributes -band [IO.FileAttributes]::ReparsePoint)) {
            throw "Refusing to clean an extraction path outside '$resolvedRoot': $resolvedTarget"
        }
        try {
            Remove-Item -LiteralPath $resolvedTarget -Recurse -Force -ErrorAction Stop
            return
        } catch {
            $sharingViolation = $false
            for ($exception = $_.Exception; $null -ne $exception; $exception = $exception.InnerException) {
                if ($exception -is [IO.IOException] -and ($exception.HResult -band 0xffff) -in @(32, 33)) {
                    $sharingViolation = $true
                    break
                }
            }
            if (-not $IsWindows -or -not $sharingViolation -or $attempt -ge $retryDelays.Count) { throw }
            Start-Sleep -Milliseconds $retryDelays[$attempt]
        }
    }
}

$smokeFailure = $null
try {
    $executableName = if ($isWindowsPackage) { 'localnotion.exe' } else { 'localnotion' }
    if ($isWindowsPackage) {
        [IO.Compression.ZipFile]::ExtractToDirectory($archive, $extractionDirectory)
    } else {
        $fileStream = [IO.File]::OpenRead($archive)
        try {
            $gzip = [IO.Compression.GZipStream]::new($fileStream, [IO.Compression.CompressionMode]::Decompress, $true)
            try {
                $reader = [System.Formats.Tar.TarReader]::new($gzip, $true)
                $foundExecutable = $false
                try {
                    while ($null -ne ($entry = $reader.GetNextEntry())) {
                        if ($entry.Name.TrimStart('.', '/') -ceq 'localnotion') {
                            if (($entry.Mode -band [IO.UnixFileMode]::UserExecute) -eq 0) {
                                throw 'The tar archive does not preserve the localnotion executable bit.'
                            }
                            $foundExecutable = $true
                        }
                    }
                } finally { $reader.Dispose() }
                if (-not $foundExecutable) { throw 'The tar archive does not contain localnotion.' }
            } finally { $gzip.Dispose() }
            $fileStream.Position = 0
            $gzip = [IO.Compression.GZipStream]::new($fileStream, [IO.Compression.CompressionMode]::Decompress, $true)
            try {
                [System.Formats.Tar.TarFile]::ExtractToDirectory($gzip, $extractionDirectory, $false)
            } finally { $gzip.Dispose() }
        } finally { $fileStream.Dispose() }
    }
    foreach ($requiredFile in @($executableName, 'LICENSE', 'COPYRIGHT', 'localnotion-release.json', 'VERSION.txt')) {
        if (-not (Test-Path -LiteralPath (Join-Path $extractionDirectory $requiredFile) -PathType Leaf)) {
            throw "The archive is missing $requiredFile."
        }
    }
    $expectedInformationalVersion = "$($Version.Split('-')[0]).$BuildNumber"
    $metadata = Get-Content -LiteralPath (Join-Path $extractionDirectory 'localnotion-release.json') -Raw | ConvertFrom-Json
    if ($metadata.version -cne $Version -or $metadata.buildNumber -ne $BuildNumber -or
        $metadata.commit -cne $SourceRevisionId.ToLowerInvariant() -or $metadata.runtime -cne $Runtime -or
        $metadata.informationalVersion -cne $expectedInformationalVersion) {
        throw 'The packaged release metadata does not match the requested version, build, commit, and runtime.'
    }
    $installationVersion = (Get-Content -LiteralPath (Join-Path $extractionDirectory 'VERSION.txt') -Raw).Trim()
    if ($installationVersion -cne "$Version-build.$BuildNumber") { throw 'VERSION.txt does not match the requested release.' }

    if (-not $SkipExecution) {
        $executable = Join-Path $extractionDirectory $executableName
        $workingDirectory = Join-Path $extractionDirectory '.smoke-work'
        $null = New-Item -ItemType Directory -Path $workingDirectory
        $versionResult = Invoke-SmokeCommand -Executable $executable -Arguments '--version' -WorkingDirectory $workingDirectory
        if ($versionResult.ExitCode -ne 0 -or -not $versionResult.Output.Contains($expectedInformationalVersion)) {
            throw "The packaged --version failed or did not report $expectedInformationalVersion (exit $($versionResult.ExitCode))."
        }
        $helpResult = Invoke-SmokeCommand -Executable $executable -Arguments '--help' -WorkingDirectory $workingDirectory
        # CommandLineParser reports help using the existing -2 application code (254 on Unix).
        if ($helpResult.ExitCode -notin @(0, -2, 254) -or $helpResult.Output -notmatch '\b(init|pull|status)\b') {
            throw "The packaged --help failed or did not contain CLI commands (exit $($helpResult.ExitCode))."
        }

        # Neither answer above touches a repository. Create one in the runner's temporary folder, read it back and render it,
        # so that an executable which cannot write or read its registry fails here. Nothing contacts Notion and no API key is used.
        $temporaryRoot = if ($env:RUNNER_TEMP) { $env:RUNNER_TEMP } else { [IO.Path]::GetTempPath() }
        $repositoryDirectory = Join-Path $temporaryRoot ('localnotion-smoke-' + [guid]::NewGuid().ToString('N'))
        $null = New-Item -ItemType Directory -Path $repositoryDirectory
        try {
            $repositoryCommands = @(
                @('init', '--path', $repositoryDirectory),
                @('status', '--path', $repositoryDirectory),
                @('render', '--all', '--path', $repositoryDirectory)
            )
            foreach ($repositoryCommand in $repositoryCommands) {
                $commandResult = Invoke-SmokeCommand -Executable $executable -Arguments $repositoryCommand -WorkingDirectory $repositoryDirectory
                if ($commandResult.ExitCode -ne 0) {
                    throw "The packaged '$($repositoryCommand[0])' failed on a new repository (exit $($commandResult.ExitCode))."
                }
                if ($repositoryCommand[0] -cne 'init') { continue }
                # A registry without its properties is a few bytes long ("{}"). A complete one is close to a thousand bytes.
                $registryPath = Join-Path $repositoryDirectory '.localnotion/registry.json'
                if (-not (Test-Path -LiteralPath $registryPath -PathType Leaf) -or (Get-Item -LiteralPath $registryPath).Length -lt 100) {
                    throw 'The packaged init did not write a complete registry (.localnotion/registry.json is missing or smaller than 100 bytes).'
                }
            }
        } finally {
            # A leftover folder in the temporary directory must not fail or mask the result of the smoke test.
            try {
                Remove-SmokeExtraction -ExtractionDirectory $repositoryDirectory -SmokeRoot $temporaryRoot
            } catch {
                Write-Warning "Could not remove the smoke repository ${repositoryDirectory}: $($_.Exception.Message)"
            }
        }
    }
    Write-Host "Validated $Runtime $Version build $BuildNumber from $archive"
    if ($keepExtraction) { Write-Host "Extracted to $extractionDirectory" }
} catch {
    $smokeFailure = $_
    throw
} finally {
    if (-not $keepExtraction) {
        try {
            Remove-SmokeExtraction -ExtractionDirectory $extractionDirectory -SmokeRoot $smokeRoot
        } catch {
            if ($null -ne $smokeFailure) {
                throw [AggregateException]::new(
                    'The smoke test and extraction cleanup both failed.',
                    [Exception[]] @($smokeFailure.Exception, $_.Exception))
            }
            throw
        }
    }
}
