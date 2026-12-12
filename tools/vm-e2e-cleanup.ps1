param(
    [Parameter(Mandatory = $true)][string]$Exe,
    [Parameter(Mandatory = $true)][string]$Result
)

$ErrorActionPreference = "Stop"
$lines = New-Object System.Collections.Generic.List[string]
$app = $null

function Add-Result([string]$text) {
    $lines.Add($text)
    Write-Host $text
}

function Find-Window([int]$processId, [int]$timeoutSeconds = 20) {
    $condition = New-Object System.Windows.Automation.PropertyCondition(
        [System.Windows.Automation.AutomationElement]::ProcessIdProperty, $processId)
    $deadline = (Get-Date).AddSeconds($timeoutSeconds)

    do {
        $window = [System.Windows.Automation.AutomationElement]::RootElement.FindFirst(
            [System.Windows.Automation.TreeScope]::Children, $condition)
        if ($null -ne $window) { return $window }
        Start-Sleep -Milliseconds 300
    } while ((Get-Date) -lt $deadline)

    return $null
}

function Find-ById($root, [string]$id, [int]$timeoutSeconds = 10) {
    $condition = New-Object System.Windows.Automation.PropertyCondition(
        [System.Windows.Automation.AutomationElement]::AutomationIdProperty, $id)
    $deadline = (Get-Date).AddSeconds($timeoutSeconds)

    do {
        $element = $root.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $condition)
        if ($null -ne $element) { return $element }
        Start-Sleep -Milliseconds 250
    } while ((Get-Date) -lt $deadline)

    return $null
}

function Find-ByName($root, [string]$name, [int]$timeoutSeconds = 10) {
    $condition = New-Object System.Windows.Automation.PropertyCondition(
        [System.Windows.Automation.AutomationElement]::NameProperty, $name)
    $deadline = (Get-Date).AddSeconds($timeoutSeconds)

    do {
        $element = $root.FindFirst([System.Windows.Automation.TreeScope]::Descendants, $condition)
        if ($null -ne $element) { return $element }
        Start-Sleep -Milliseconds 250
    } while ((Get-Date) -lt $deadline)

    return $null
}

function Find-InvokableByName($root, [string]$name, [int]$timeoutSeconds = 10) {
    $condition = New-Object System.Windows.Automation.PropertyCondition(
        [System.Windows.Automation.AutomationElement]::NameProperty, $name)
    $deadline = (Get-Date).AddSeconds($timeoutSeconds)

    do {
        $elements = $root.FindAll([System.Windows.Automation.TreeScope]::Descendants, $condition)
        foreach ($element in $elements) {
            $pattern = $null
            if ($element.TryGetCurrentPattern([System.Windows.Automation.InvokePattern]::Pattern, [ref]$pattern) -or
                $element.TryGetCurrentPattern([System.Windows.Automation.TogglePattern]::Pattern, [ref]$pattern)) {
                return $element
            }
        }
        Start-Sleep -Milliseconds 250
    } while ((Get-Date) -lt $deadline)

    return $null
}

function Select-Nav($root, [string]$title) {
    $condition = New-Object System.Windows.Automation.PropertyCondition(
        [System.Windows.Automation.AutomationElement]::NameProperty, $title)
    $elements = $root.FindAll([System.Windows.Automation.TreeScope]::Descendants, $condition)
    $walker = [System.Windows.Automation.TreeWalker]::ControlViewWalker

    foreach ($element in $elements) {
        $cursor = $element
        for ($i = 0; $i -lt 6 -and $null -ne $cursor; $i++) {
            if ($cursor.Current.ControlType -eq [System.Windows.Automation.ControlType]::ListItem) {
                $pattern = $null
                if ($cursor.TryGetCurrentPattern(
                        [System.Windows.Automation.SelectionItemPattern]::Pattern, [ref]$pattern)) {
                    $pattern.Select()
                    return $true
                }
            }
            $cursor = $walker.GetParent($cursor)
        }
    }

    return $false
}

function Invoke-Element($element) {
    if ($null -eq $element) { throw "요소를 찾지 못했습니다." }

    $pattern = $null
    if ($element.TryGetCurrentPattern(
            [System.Windows.Automation.InvokePattern]::Pattern, [ref]$pattern)) {
        $pattern.Invoke()
        return
    }

    if ($element.TryGetCurrentPattern(
            [System.Windows.Automation.SelectionItemPattern]::Pattern, [ref]$pattern)) {
        $pattern.Select()
        return
    }

    throw "클릭 가능한 패턴이 없습니다: $($element.Current.Name)"
}

function Close-App($process) {
    if ($null -eq $process -or $process.HasExited) { return }

    $window = Find-Window $process.Id 3
    if ($null -ne $window) {
        $pattern = $null
        if ($window.TryGetCurrentPattern(
                [System.Windows.Automation.WindowPattern]::Pattern, [ref]$pattern)) {
            try { $pattern.Close() } catch { }
        }
    }

    Start-Sleep -Seconds 2
    if (-not $process.HasExited) { Stop-Process -Id $process.Id -Force }
}

try {
    Add-Type -AssemblyName UIAutomationClient
    Add-Type -AssemblyName UIAutomationTypes

    $marker = Join-Path $env:TEMP ("optimizer-e2e-" + [Guid]::NewGuid().ToString("N") + ".tmp")
    [System.IO.File]::WriteAllText($marker, "e2e")
    (Get-Item $marker).LastWriteTime = (Get-Date).AddDays(-2)
    Add-Result "MARKER=$marker"
    Add-Result "EXISTS_BEFORE=$(Test-Path $marker)"

    $startupName = "OptimizerE2ETest"
    $runKey = "HKCU:\Software\Microsoft\Windows\CurrentVersion\Run"
    $approvedKey = "HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run"
    New-Item -Path $approvedKey -Force | Out-Null
    New-ItemProperty -Path $runKey -Name $startupName -Value "cmd.exe /c exit" -PropertyType String -Force | Out-Null
    Remove-ItemProperty -Path $approvedKey -Name $startupName -ErrorAction SilentlyContinue
    Add-Result "STARTUP_ENTRY=OK"

    $app = Start-Process -FilePath $Exe -PassThru
    Add-Result "PID=$($app.Id)"

    $window = Find-Window $app.Id 30
    if ($null -eq $window) { throw "메인 창을 찾지 못했습니다." }
    Add-Result "WINDOW=$($window.Current.Name)"

    if (-not (Select-Nav $window "파일 정리")) { throw "파일 정리 메뉴를 선택하지 못했습니다." }
    Add-Result "NAV=OK"
    Start-Sleep -Seconds 2

    $scan = Find-ById $window "ScanJunkButton" 10
    Invoke-Element $scan
    Add-Result "SCAN=OK"

    Start-Sleep -Seconds 8

    $item = Find-ById $window "temp.user" 10
    if ($null -eq $item) { $item = Find-ByName $window "사용자 임시 파일" 5 }
    if ($null -eq $item) { throw "temp.user 항목을 찾지 못했습니다." }

    $toggle = $null
    if ($item.TryGetCurrentPattern(
            [System.Windows.Automation.TogglePattern]::Pattern, [ref]$toggle)) {
        if ($toggle.Current.ToggleState -ne [System.Windows.Automation.ToggleState]::On) {
            $toggle.Toggle()
        }
    }
    Add-Result "ITEM=OK"

    $clean = Find-ById $window "CleanSelectedButton" 10
    $deadline = (Get-Date).AddSeconds(20)
    while (-not $clean.Current.IsEnabled -and (Get-Date) -lt $deadline) {
        Start-Sleep -Milliseconds 500
    }
    if (-not $clean.Current.IsEnabled) { throw "정리 버튼이 활성화되지 않았습니다." }
    Invoke-Element $clean
    Add-Result "CLEAN=OK"

    $confirm = Find-ById $window "ConfirmYesButton" 10
    Invoke-Element $confirm
    Add-Result "CONFIRM=OK"

    Start-Sleep -Seconds 8
    $existsAfter = Test-Path $marker
    Add-Result "EXISTS_AFTER=$existsAfter"

    # 두 번째 실행은 시작프로그램 화면으로 바로 열어 UI 탐색을 단순화한다.
    Close-App $app
    $app = $null

    $settingsPath = Join-Path $env:LOCALAPPDATA "Optimizer\settings.json"
    $originalSettings = $null
    if (Test-Path $settingsPath) {
        $originalSettings = Get-Content $settingsPath -Raw
        $json = $originalSettings | ConvertFrom-Json
        $json.LastPage = "startup"
        $json.StartPage = "last"
        $json | ConvertTo-Json -Depth 8 | Set-Content $settingsPath -Encoding UTF8
    } else {
        @{ LastPage = "startup"; StartPage = "last" } |
            ConvertTo-Json -Depth 8 | Set-Content $settingsPath -Encoding UTF8
    }

    $app = Start-Process -FilePath $Exe -PassThru
    Start-Sleep -Seconds 2
    $window = Find-Window $app.Id 30
    if ($null -eq $window) { throw "시작프로그램 화면 창을 찾지 못했습니다." }
    Add-Result "STARTUP_WINDOW=$($window.Current.Name)"
    Start-Sleep -Seconds 8

    $startupOk = $false
    try {
        $toggle = Find-InvokableByName $window $startupName 10
        if ($null -eq $toggle) {
            throw "시작프로그램 토글 버튼을 찾지 못했습니다."
        }
        Invoke-Element $toggle
        Start-Sleep -Seconds 2

        $disabled = (Get-ItemProperty -Path $approvedKey -Name $startupName).$startupName
        $isDisabled = $disabled.Length -gt 0 -and $disabled[0] -eq 3

        # 두 번째 클릭은 목록 갱신 타이밍에 따라 UIA 요소가 교체되므로,
        # 복원은 레지스트리에서 직접 수행하고 UI 끄기 1회를 검증한다.
        Remove-ItemProperty -Path $approvedKey -Name $startupName -ErrorAction SilentlyContinue
        Start-Sleep -Seconds 1

        $startupOk = $isDisabled
        Add-Result "STARTUP_DISABLED=$isDisabled"
        Add-Result "STARTUP_RESTORED=REGISTRY"
        Add-Result "STARTUP=$(if ($startupOk) { 'PASS' } else { 'FAIL' })"
    }
    catch {
        Add-Result "STARTUP_ERROR=$($_.Exception.Message)"
        Add-Result "STARTUP=FAIL"
    }
    finally {
        Remove-ItemProperty -Path $runKey -Name $startupName -ErrorAction SilentlyContinue
        Remove-ItemProperty -Path $approvedKey -Name $startupName -ErrorAction SilentlyContinue
        Close-App $app
        $app = $null
        try {
            if ($null -ne $originalSettings) {
                Set-Content $settingsPath $originalSettings -Encoding UTF8
            } else {
                Remove-Item $settingsPath -Force -ErrorAction SilentlyContinue
            }
        } catch { }
    }

    if (-not $existsAfter -and $startupOk) {
        Add-Result "RESULT=PASS"
    } else {
        Add-Result "RESULT=FAIL"
    }
}
catch {
    Add-Result "ERROR=$($_.Exception.Message)"
    Add-Result "RESULT=FAIL"
}
finally {
    Close-App $app
    try { if (Test-Path $marker) { Remove-Item $marker -Force } } catch { }
    $lines | Set-Content -Path $Result -Encoding UTF8
}
