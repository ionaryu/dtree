[CmdletBinding()]
param(
    [string]$Configuration = 'Release',
    [switch]$SkipTests
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$root = Split-Path -Parent $PSScriptRoot
$project = Join-Path $root 'src\DriveTree\DriveTree.csproj'
$testProject = Join-Path $root 'tests\DriveTree.Tests\DriveTree.Tests.csproj'
$frameworkDir = Join-Path $root 'artifacts\publish\framework-dependent'
$selfContainedDir = Join-Path $root 'artifacts\publish\self-contained'
$distDir = Join-Path $root 'dist'
$exeName = 'DriveTree.exe'

[xml]$projectXml = Get-Content -LiteralPath $project -Raw -Encoding UTF8
$version = [string]$projectXml.Project.PropertyGroup.Version
if ([string]::IsNullOrWhiteSpace($version)) {
    throw 'DriveTree.csproj에 Version 값이 없습니다.'
}

$resolvedRoot = (Resolve-Path -LiteralPath $root).Path.TrimEnd('\')
foreach ($generated in @($frameworkDir, $selfContainedDir, $distDir)) {
    $expected = Join-Path $resolvedRoot ($generated.Substring($resolvedRoot.Length).TrimStart('\'))
    if (-not [string]::Equals($expected, $generated, [System.StringComparison]::OrdinalIgnoreCase)) {
        throw "Unexpected generated output path: $generated"
    }
    if (Test-Path -LiteralPath $generated) {
        $resolved = (Resolve-Path -LiteralPath $generated).Path.TrimEnd('\')
        if (-not [string]::Equals($resolved, $expected, [System.StringComparison]::OrdinalIgnoreCase)) {
            throw "Refusing to clean unexpected path: $resolved"
        }
        Remove-Item -LiteralPath $resolved -Recurse -Force
    }
    New-Item -ItemType Directory -Path $generated -Force | Out-Null
}

if (-not $SkipTests) {
    Write-Host '[1/4] 자동 테스트 실행...'
    & dotnet run --project $testProject --configuration $Configuration --nologo
    if ($LASTEXITCODE -ne 0) {
        throw "자동 테스트가 실패했습니다. 종료 코드: $LASTEXITCODE"
    }
}

Write-Host '[2/4] 프레임워크 종속 배포본 게시...'
& dotnet publish $project `
    --configuration $Configuration `
    --runtime win-x64 `
    --self-contained false `
    -p:PublishReadyToRun=false `
    -p:DebugType=None `
    -p:DebugSymbols=false `
    --nologo `
    --output $frameworkDir
if ($LASTEXITCODE -ne 0) {
    throw "프레임워크 종속 게시가 실패했습니다. 종료 코드: $LASTEXITCODE"
}

Write-Host '[3/4] 자체 포함 단일 실행 파일 게시...'
& dotnet publish $project `
    --configuration $Configuration `
    --runtime win-x64 `
    --self-contained true `
    -p:PublishSingleFile=true `
    -p:IncludeNativeLibrariesForSelfExtract=true `
    -p:EnableCompressionInSingleFile=true `
    -p:PublishReadyToRun=false `
    -p:DebugType=None `
    -p:DebugSymbols=false `
    --nologo `
    --output $selfContainedDir
if ($LASTEXITCODE -ne 0) {
    throw "자체 포함 게시가 실패했습니다. 종료 코드: $LASTEXITCODE"
}

$builtExe = Join-Path $selfContainedDir $exeName
if (-not (Test-Path -LiteralPath $builtExe)) {
    throw "게시 결과에 $exeName 이(가) 없습니다."
}

$portableName = "DriveTree-$version-win-x64-portable.exe"
$portablePath = Join-Path $distDir $portableName
Copy-Item -LiteralPath $builtExe -Destination $portablePath -Force
$hash = (Get-FileHash -LiteralPath $portablePath -Algorithm SHA256).Hash.ToLowerInvariant()
Set-Content -LiteralPath ($portablePath + '.sha256') -Value ($hash + '  ' + $portableName) -Encoding ASCII

$bytes = (Get-Item -LiteralPath $portablePath).Length
Write-Host ('[4/4] 완료: ' + $portablePath)
Write-Host ('      크기: {0:N1} MB' -f ($bytes / 1MB))
Write-Host ('      SHA-256: ' + $hash)
Write-Host ('      프레임워크 종속 실행 파일: ' + (Join-Path $frameworkDir $exeName))
