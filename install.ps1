#requires -version 5.1
[CmdletBinding()]
param(
    [switch]$Uninstall,
    [switch]$NoStart,
    [switch]$Purge
)

$ErrorActionPreference = 'Stop'

$ProgramDir = Join-Path $env:ProgramData 'HuaweiTurbo'
$ExeName = 'HuaweiTurboButton.exe'
$IcoName = 'HuaweiTurbo.ico'
$TaskUi = 'HuaweiTurboButton'
$TaskToggle = 'HuaweiTurboToggle'
$ShortcutName = -join ([char[]](0x9AD8, 0x80FD, 0x6A21, 0x5F0F, 0x5F00, 0x5173)) # 高能模式开关
$LogPath = Join-Path $ProgramDir 'setup.log'

function Test-Administrator {
    $identity = [Security.Principal.WindowsIdentity]::GetCurrent()
    $principal = New-Object Security.Principal.WindowsPrincipal($identity)
    return $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
}

function Write-Log([string]$Message) {
    try {
        New-Item -ItemType Directory -Force -Path $ProgramDir | Out-Null
        Add-Content -LiteralPath $LogPath -Encoding UTF8 -Value (
            (Get-Date -Format 'yyyy-MM-dd HH:mm:ss') + ' ' + $Message
        )
    } catch {
        # Logging must never break installation.
    }
}

function Remove-Shortcut([string]$Path) {
    if (Test-Path -LiteralPath $Path) {
        Remove-Item -LiteralPath $Path -Force
    }
}

if (-not (Test-Administrator)) {
    Write-Host 'Requesting administrator privileges...' -ForegroundColor Yellow
    $arguments = "-NoProfile -ExecutionPolicy Bypass -File `"$PSCommandPath`""
    if ($Uninstall) { $arguments += ' -Uninstall' }
    if ($NoStart) { $arguments += ' -NoStart' }
    if ($Purge) { $arguments += ' -Purge' }
    Start-Process -FilePath 'powershell.exe' -Verb RunAs -ArgumentList $arguments
    exit 0
}

if ($Uninstall) {
    Write-Host 'Uninstalling Huawei Turbo Button...'
    & taskkill.exe /IM $ExeName /F 2>$null | Out-Null
    Start-Sleep -Milliseconds 500

    foreach ($taskName in @($TaskUi, $TaskToggle)) {
        $task = Get-ScheduledTask -TaskName $taskName -ErrorAction SilentlyContinue
        if ($task) {
            Unregister-ScheduledTask -TaskName $taskName -Confirm:$false
            Write-Log "Unregistered $taskName"
        }
    }

    $desktop = [Environment]::GetFolderPath('Desktop')
    $programs = [Environment]::GetFolderPath('Programs')
    Remove-Shortcut (Join-Path $desktop ($ShortcutName + '.lnk'))
    Remove-Shortcut (Join-Path $programs ($ShortcutName + '.lnk'))

    if (Test-Path -LiteralPath $ProgramDir) {
        Remove-Item -LiteralPath $ProgramDir -Recurse -Force
    }
    if ($Purge) {
        $userDir = Join-Path $env:LOCALAPPDATA 'HuaweiTurbo'
        if (Test-Path -LiteralPath $userDir) {
            Remove-Item -LiteralPath $userDir -Recurse -Force
        }
    }

    Write-Host 'Uninstall complete.' -ForegroundColor Green
    if (-not $Purge) {
        Write-Host "User settings and logs remain in: $env:LOCALAPPDATA\HuaweiTurbo"
        Write-Host 'Run with -Purge to remove them as well.'
    }
    exit 0
}

# --- locate or build the executable ---
$sourceExe = Join-Path $PSScriptRoot "dist\$ExeName"
if (-not (Test-Path -LiteralPath $sourceExe)) {
    $sourceExe = Join-Path $PSScriptRoot $ExeName
}
if (-not (Test-Path -LiteralPath $sourceExe)) {
    $buildScript = Join-Path $PSScriptRoot 'build.ps1'
    if (Test-Path -LiteralPath $buildScript) {
        Write-Host 'No prebuilt executable found, building from source...'
        & $buildScript
        $sourceExe = Join-Path $PSScriptRoot "dist\$ExeName"
    }
}
if (-not (Test-Path -LiteralPath $sourceExe)) {
    throw "Cannot find $ExeName. Download a release package or run build.ps1 first."
}

$sourceIco = Join-Path $PSScriptRoot "assets\$IcoName"
if (-not (Test-Path -LiteralPath $sourceIco)) {
    $sourceIco = Join-Path $PSScriptRoot $IcoName
}
if (-not (Test-Path -LiteralPath $sourceIco)) {
    throw "Cannot find $IcoName. The release package or assets folder is incomplete."
}

# --- install files ---
Write-Host "Installing to $ProgramDir..."
New-Item -ItemType Directory -Force -Path $ProgramDir | Out-Null
& taskkill.exe /IM $ExeName /F 2>$null | Out-Null
Start-Sleep -Milliseconds 500
Copy-Item -LiteralPath $sourceExe -Destination (Join-Path $ProgramDir $ExeName) -Force
Copy-Item -LiteralPath $sourceIco -Destination (Join-Path $ProgramDir $IcoName) -Force

$exePath = Join-Path $ProgramDir $ExeName
$icoPath = Join-Path $ProgramDir $IcoName

# --- scheduled tasks ---
Import-Module ScheduledTasks -ErrorAction Stop

$currentUser = [Security.Principal.WindowsIdentity]::GetCurrent().Name
$currentSid = [Security.Principal.WindowsIdentity]::GetCurrent().User.Value
$principal = New-ScheduledTaskPrincipal -UserId $currentUser -LogonType Interactive -RunLevel Highest
$settings = New-ScheduledTaskSettingsSet `
    -AllowStartIfOnBatteries `
    -DontStopIfGoingOnBatteries `
    -MultipleInstances IgnoreNew `
    -ExecutionTimeLimit ([TimeSpan]::Zero)

$trigger = New-ScheduledTaskTrigger -AtLogOn -User $currentUser
$trigger.Delay = 'PT8S'

$actionUi = New-ScheduledTaskAction -Execute $exePath
$actionToggle = New-ScheduledTaskAction -Execute $exePath -Argument '--toggle'

Register-ScheduledTask -TaskName $TaskUi -Action $actionUi -Trigger $trigger `
    -Principal $principal -Settings $settings -Force | Out-Null
Write-Log "Registered $TaskUi for $currentUser"

Register-ScheduledTask -TaskName $TaskToggle -Action $actionToggle `
    -Principal $principal -Settings $settings -Force | Out-Null
Write-Log "Registered $TaskToggle for $currentUser"

# The toggle task runs elevated. Let this user start it from a normal shortcut,
# but do not grant that right to every authenticated user.
try {
    $service = New-Object -ComObject Schedule.Service
    $service.Connect()
    $task = $service.GetFolder('\').GetTask($TaskToggle)
    $descriptor = $task.GetSecurityDescriptor(7)
    $ace = "(A;;GRGX;;;$currentSid)"
    if ($descriptor -notmatch [regex]::Escape($ace)) {
        if ($descriptor -match 'S:') {
            $index = $descriptor.IndexOf('S:')
            $descriptor = $descriptor.Substring(0, $index) + $ace + $descriptor.Substring($index)
        } else {
            $descriptor += $ace
        }
        $task.SetSecurityDescriptor($descriptor, 0)
    }
    Write-Log "Granted read/execute on $TaskToggle to $currentSid"
} catch {
    Write-Warning "Could not adjust $TaskToggle permissions: $($_.Exception.Message)"
    Write-Log "Permission adjustment failed: $($_.Exception.Message)"
}

# --- shortcuts ---
$shell = New-Object -ComObject WScript.Shell
$shortcutTargets = @(
    [Environment]::GetFolderPath('Desktop'),
    [Environment]::GetFolderPath('Programs')
)
foreach ($folder in $shortcutTargets) {
    $path = Join-Path $folder ($ShortcutName + '.lnk')
    $shortcut = $shell.CreateShortcut($path)
    $shortcut.TargetPath = Join-Path $env:WINDIR 'System32\schtasks.exe'
    $shortcut.Arguments = '/run /tn "' + $TaskToggle + '"'
    $shortcut.WorkingDirectory = Join-Path $env:WINDIR 'System32'
    $shortcut.WindowStyle = 7
    $shortcut.IconLocation = $icoPath
    $shortcut.Description = 'Huawei high performance mode ON/OFF'
    $shortcut.Save()
    Write-Log "Created shortcut: $path"
}

if (-not $NoStart) {
    Start-Process -FilePath $exePath
    Write-Log 'Started UI'
}

Write-Host ''
Write-Host 'Install complete.' -ForegroundColor Green
Write-Host "Program:  $exePath"
Write-Host 'Tasks:    HuaweiTurboButton, HuaweiTurboToggle'
Write-Host "Log:      $LogPath"
if ($NoStart) {
    Write-Host 'UI was not started (-NoStart). It will start at next sign-in.'
} else {
    Write-Host 'The taskbar button should appear within a few seconds.'
}
Write-Host ''
Write-Host 'Note: Huawei firmware only allows high performance mode on AC power'
Write-Host 'with battery level at or above 21%.'