param(
    [string]$Configuration = "Release",
    [string]$Version = "1.8.0"
)

# 런타임이 설치된 PC용 경량 배포본(.NET 8 Desktop Runtime 필요).
# 단일 exe지만 자체 포함이 아니므로 3~5MB 수준이다.
$root = Split-Path -Parent $PSScriptRoot
$project = Join-Path $root "src\Optimizer.App\Optimizer.App.csproj"
$output = Join-Path $root "artifacts\publish-lite"

$running = Get-Process -Name Optimizer -ErrorAction SilentlyContinue
if ($running) {
    Write-Host "Optimizer is running (PID: $($running.Id -join ', '))." -ForegroundColor Yellow
    Write-Host "Close the app first, or run with -StopRunningApp." -ForegroundColor Yellow
    exit 1
}

if (Test-Path $output) {
    Remove-Item $output -Recurse -Force
}

dotnet publish $project `
    -c $Configuration `
    -r win-x64 `
    --self-contained false `
    -p:PublishSingleFile=true `
    -p:DebugType=None `
    -p:DebugSymbols=false `
    -o $output

if ($LASTEXITCODE -ne 0) {
    Write-Error "publish (lite) failed"
    exit $LASTEXITCODE
}

$exe = Join-Path $output "Optimizer.exe"
$size = [math]::Round((Get-Item $exe).Length / 1MB, 2)

$zip = Join-Path $root "artifacts\Optimizer-v$Version-lite.zip"
if (Test-Path $zip) {
    Remove-Item $zip -Force
}

Compress-Archive -Path $exe -DestinationPath $zip -CompressionLevel Optimal

Write-Host ""
Write-Host "done: $exe ($size MB)"
Write-Host "zip : $zip ($([math]::Round((Get-Item $zip).Length / 1MB, 2)) MB)"
