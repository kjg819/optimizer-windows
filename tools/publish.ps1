param(
    [string]$Configuration = "Release",
    [switch]$StopRunningApp
)

# Publish Optimizer as a self-contained single exe (win-x64).
$root = Split-Path -Parent $PSScriptRoot
$project = Join-Path $root "src\Optimizer.App\Optimizer.App.csproj"
$output = Join-Path $root "artifacts\publish"

# Fail fast: overwriting a running exe fails halfway through the bundle step.
$running = Get-Process -Name Optimizer -ErrorAction SilentlyContinue
if ($running) {
    if (-not $StopRunningApp) {
        Write-Host "Optimizer is running (PID: $($running.Id -join ', '))." -ForegroundColor Yellow
        Write-Host "Close the app, or run with -StopRunningApp to terminate it." -ForegroundColor Yellow
        exit 1
    }

    $running | Stop-Process -Force
    Start-Sleep -Milliseconds 800
}

dotnet publish $project `
    -c $Configuration `
    -r win-x64 `
    --self-contained true `
    -p:PublishSingleFile=true `
    -p:IncludeNativeLibrariesForSelfExtract=true `
    -p:EnableCompressionInSingleFile=true `
    -p:DebugType=None `
    -p:DebugSymbols=false `
    -o $output

if ($LASTEXITCODE -ne 0) {
    Write-Error "publish failed"
    exit $LASTEXITCODE
}

$exe = Join-Path $output "Optimizer.exe"
$size = [math]::Round((Get-Item $exe).Length / 1MB, 1)
Write-Host ""
Write-Host "done: $exe ($size MB)"
