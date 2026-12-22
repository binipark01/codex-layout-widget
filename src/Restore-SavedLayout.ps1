[CmdletBinding()]
param([switch]$AtLogon,[switch]$Inspect,[switch]$TestWindowCreation,[int]$TargetDesktop=0,[int]$TargetMonitor=0,[int]$TargetSlot=-1)
$ErrorActionPreference = 'Stop'
$base = $PSScriptRoot
$logPath = Join-Path $base 'saved-layout.log'
function Write-LayoutLog([string]$Message) {
    $bytes = [Text.Encoding]::UTF8.GetBytes(('{0:o} {1}' -f (Get-Date),$Message)+[Environment]::NewLine)
    for ($logAttempt=0; $logAttempt -lt 5; $logAttempt++) {
        $stream = $null
        try {
            $stream = [IO.FileStream]::new($logPath,[IO.FileMode]::Append,[IO.FileAccess]::Write,[IO.FileShare]::ReadWrite)
            $stream.Write($bytes,0,$bytes.Length)
            return
        } catch { Start-Sleep -Milliseconds 100 }
        finally { if ($stream) { $stream.Dispose() } }
    }
    # Logging must never abort an otherwise successful window creation.
    Write-Warning "Could not append layout log: $Message"
}
$lock = [System.Threading.Mutex]::new($false,'Local\CodexLayoutWidget-Restore')
$ownsLock = $false
try {
    try { $ownsLock = $lock.WaitOne(15000) } catch [System.Threading.AbandonedMutexException] { $ownsLock = $true }
    if (-not $ownsLock) { Write-LayoutLog 'SKIPPED: another layout restore is running.'; exit 2 }
    if ((Test-Path $logPath) -and (Get-Item $logPath).Length -gt 1MB) { Move-Item -LiteralPath $logPath -Destination ($logPath+'.previous') -Force }
    Write-LayoutLog "Starting AtLogon=$AtLogon Inspect=$Inspect Target=$TargetDesktop/$TargetMonitor/$TargetSlot"
    $clock=[Diagnostics.Stopwatch]::StartNew()
    $dll = Join-Path $base 'VirtualDesktopAccessor.dll'
    if ((Get-FileHash $dll -Algorithm SHA256).Hash -ne '8740C572A1C000E3B87FFEB1E4C397EAE9AF3BD4A2ABDC3BCFFACAB4493F8FF5') { throw 'Desktop library checksum mismatch.' }
    Add-Type -Path (Join-Path $base 'SessionAccess.dll')
    if ([LayoutNative]::LoadLibrary($dll) -eq [IntPtr]::Zero) { throw 'Could not load desktop library.' }
    [void][LayoutNative]::SetThreadDpiAwarenessContext([IntPtr](-4))
    Add-Type -AssemblyName System.Windows.Forms,UIAutomationClient,UIAutomationTypes
    $deadline = (Get-Date).AddSeconds(45)
    do {
        $desktopCount = [LayoutNative]::GetDesktopCount()
        if ($desktopCount -gt 0) { break }
        Start-Sleep -Seconds 1
    } while ((Get-Date) -lt $deadline)
    if ($desktopCount -lt 1) { throw 'Windows virtual desktop API is not ready or is incompatible.' }
    if ($Inspect) {
        [pscustomobject]@{DesktopCount=$desktopCount;CurrentDesktop=([LayoutNative]::GetCurrentDesktopNumber()+1);Windows=[LayoutNative]::Windows()} | ConvertTo-Json -Depth 6
        exit 0
    }
    [pscustomobject]@{StartedAt=(Get-Date).ToString('o');Status='RUNNING';Windows=@()} | ConvertTo-Json | Set-Content (Join-Path $base 'saved-last-result.json') -Encoding UTF8
    $originalDesktop = [LayoutNative]::GetCurrentDesktopNumber()
    $originalForeground = [LayoutNative]::GetForegroundWindow()
    $before = @([LayoutNative]::Windows())
    $before | ConvertTo-Json -Depth 5 | Set-Content (Join-Path $base 'last-before.json') -Encoding UTF8
    function Get-CodexWindows { return @([LayoutNative]::Windows()) }
    function Click-WindowElement([long]$Handle,$Element) {
        $rect=$Element.Current.BoundingRectangle
        if ($rect.IsEmpty -or $rect.Width -lt 1 -or $rect.Height -lt 1) { throw 'The menu item is not visible.' }
        [LayoutNative]::ClickAt($Handle,[int]($rect.Left+$rect.Width/2),[int]($rect.Top+$rect.Height/2))
    }
    function Request-CodexWindow($existing,[switch]$Retry) {
        $condition=[Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::AutomationIdProperty,'application-menu-trigger-file-menu')
        $itemCondition=[Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::ControlTypeProperty,[Windows.Automation.ControlType]::MenuItem)
        $invoked=$false
        $lastFailure='File menu is not ready.'
        $ready=[Diagnostics.Stopwatch]::StartNew()
        $attempt=0
        $activationTried=$false
        do {
            $live=@(Get-CodexWindows)
            $late=@($live | Where-Object { $_.Handle -notin $existing.Handle })
            if ($late.Count) { return $late[0] }
            $foreground=[LayoutNative]::GetForegroundWindow().ToInt64()
            $source=$live | Where-Object {$_.Handle -in $existing.Handle} | Sort-Object @{e={if($_.Handle -eq $script:menuSource){0}elseif($_.Handle -eq $foreground){1}else{2}}},Minimized,Handle | Select-Object -First 1
            if (!$source) {throw 'Source window was closed.'}
            $menu=$null
            $expand=$null
            try {
                [void][LayoutNative]::WarmAccessibility($source.Handle)
                $root=[Windows.Automation.AutomationElement]::FromHandle([IntPtr]$source.Handle)
                $menu=$root.FindFirst([Windows.Automation.TreeScope]::Descendants,$condition)
                if (!$menu -or !$menu.Current.IsEnabled) {
                    if ($ready.ElapsedMilliseconds -gt 2000 -and !$activationTried) {
                        $activationTried=$true
                        try { [LayoutNative]::ActivateForSession($source.Handle) }
                        catch { Write-LayoutLog "Waiting for source menu without activation: $($_.Exception.Message)" }
                    }
                    Start-Sleep -Milliseconds 140; continue
                }
                $attempt++
                if ($Retry -or $attempt -gt 1 -or $script:menuSource -eq $source.Handle) {
                    try { [LayoutNative]::ActivateForSession($source.Handle) }
                    catch { Write-LayoutLog "Using UI Automation without activation: $($_.Exception.Message)" }
                    # Activation may replace Chromium's accessibility provider.
                    $root=[Windows.Automation.AutomationElement]::FromHandle([IntPtr]$source.Handle)
                    $menu=$root.FindFirst([Windows.Automation.TreeScope]::Descendants,$condition)
                    if (!$menu) {throw 'Menu provider was refreshed.'}
                }
                $expand=[Windows.Automation.ExpandCollapsePattern]$menu.GetCurrentPattern([Windows.Automation.ExpandCollapsePattern]::Pattern)
                if ($expand.Current.ExpandCollapseState -ne [Windows.Automation.ExpandCollapseState]::Expanded) {
                    if ($attempt -lt 3 -or [LayoutNative]::GetForegroundWindow().ToInt64() -ne $source.Handle) {$expand.Expand()} else {Click-WindowElement $source.Handle $menu}
                }
                $timer=[Diagnostics.Stopwatch]::StartNew()
                do {
                    $items=$root.FindAll([Windows.Automation.TreeScope]::Descendants,$itemCondition)
                    $choices=@($items | Where-Object {$_.Current.Name -match '^(새 창|New Window)(\s|$)'})
                    if ($choices.Count -eq 1) {break}
                    Start-Sleep -Milliseconds 70
                }while($timer.ElapsedMilliseconds -lt $(if($attempt -eq 1){550}else{1400}))
                if ($choices.Count -ne 1) {throw 'New Window menu unavailable.'}
                if (!$choices[0].Current.IsEnabled) {throw 'New Window menu disabled.'}
                # A previous invocation may have completed while the menu opened.
                $late=@(Get-CodexWindows | Where-Object { $_.Handle -notin $existing.Handle })
                if ($late.Count) {
                    try {$expand.Collapse()} catch {}
                    return $late[0]
                }
                $invoke=$null
                if ((!$Retry -or [LayoutNative]::GetForegroundWindow().ToInt64() -ne $source.Handle) -and $choices[0].TryGetCurrentPattern([Windows.Automation.InvokePattern]::Pattern,[ref]$invoke)) {
                    $invoked=$true
                    $invoke.Invoke()
                } else {
                    Click-WindowElement $source.Handle $choices[0]
                    $invoked=$true
                }
                $script:menuSource=$source.Handle
                Write-LayoutLog "New Window requested retry=$Retry source=$($source.Handle) attempt=$attempt"
            } catch {
                $lastFailure=$_.Exception.Message
                Write-LayoutLog "New Window attempt=$attempt source=$($source.Handle) failed: $lastFailure"
                if (!$invoked) {
                    if ($expand) {try{$expand.Collapse()}catch{}}
                    Start-Sleep -Milliseconds 180
                }
            }
        }while(!$invoked -and $attempt -lt 3 -and $ready.ElapsedMilliseconds -lt 12000)
        if (!$invoked) {throw "Cannot open a new window: $lastFailure"}
    }
    function Wait-CodexWindow($existing,[int]$Milliseconds) {
        $timer=[Diagnostics.Stopwatch]::StartNew()
        do {
            $created=@(Get-CodexWindows | Where-Object {$_.Handle -notin $existing.Handle})
            if ($created.Count) { return $created[0] }
            Start-Sleep -Milliseconds 90
        }while($timer.ElapsedMilliseconds -lt $Milliseconds)
    }
    function New-CodexWindow {
        # The new HWND appears before Electron finishes loading and taking
        # focus. Pace consecutive requests only. Recheck the source menu on
        # each request and let chats initialize in parallel with placement.
        if ($script:lastWindowSeen) {
            $remaining=1000-$script:lastWindowSeen.ElapsedMilliseconds
            if ($remaining -gt 0) { Start-Sleep -Milliseconds $remaining }
        }
        $existing=@(Get-CodexWindows)
        $window=$null
        if ($script:pendingBaseline) {
            $window=$existing | Where-Object {$_.Handle -notin $script:pendingBaseline} | Select-Object -First 1
            if ($window) { Write-LayoutLog "Found late window $($window.Handle)" }
        }
        $cold=(!$existing.Count)
        if ($cold) {
            $package = Get-AppxPackage -Name OpenAI.Codex | Select-Object -First 1
            if (!$package) { throw 'OpenAI.Codex is not installed for this user.' }
            Start-Process -FilePath explorer.exe -ArgumentList ('shell:AppsFolder\'+$package.PackageFamilyName+'!App')
            $window=Wait-CodexWindow $existing 45000
        } elseif (!$window) {
            $script:pendingBaseline=@($existing.Handle)
            $window=Request-CodexWindow $existing
            if (!$window) { $window=Wait-CodexWindow $existing 3000 }
            if (!$window) {
                Write-LayoutLog 'New Window unconfirmed after 3s. Rechecking before retry.'
                $window=Request-CodexWindow $existing -Retry
                if (!$window) { $window=Wait-CodexWindow $existing 9000 }
            }
        }
        if (!$window) {throw 'Timed out waiting for a new Codex window.'}
        $script:pendingBaseline=$null
        Write-LayoutLog "Created window $($window.Handle)"
        $script:lastWindowSeen=[Diagnostics.Stopwatch]::StartNew()
        return $window
    }
    function Test-Position($w,$t) {
        return ($w -and !$w.Minimized -and $w.Desktop -eq $t.Desktop -and
            (($t.Single -and $w.Maximized) -or (!$t.Single -and $w.Snapped)) -and
            [Math]::Abs($w.Frame.Left-$t.Left) -le 16 -and [Math]::Abs($w.Frame.Top-$t.Top) -le 16 -and
            [Math]::Abs(($w.Frame.Right-$w.Frame.Left)-$t.Width) -le 16 -and
            [Math]::Abs(($w.Frame.Bottom-$w.Frame.Top)-$t.Height) -le 16)
    }
    function Get-WindowMode([long]$Handle) {
      try {
        [void][LayoutNative]::WarmAccessibility($Handle)
        $root = [System.Windows.Automation.AutomationElement]::FromHandle([IntPtr]$Handle)
        $buttons = $root.FindAll([System.Windows.Automation.TreeScope]::Descendants,[System.Windows.Automation.PropertyCondition]::new([System.Windows.Automation.AutomationElement]::ControlTypeProperty,[System.Windows.Automation.ControlType]::Button))
        $modeButtons = @($buttons | Where-Object { $_.Current.Name -match '^(모드 전환, 현재 모드:|Switch mode, current mode:)\s*(Codex|ChatGPT)$' })
        if ($modeButtons.Count -ne 1) {
            # At narrow widths ChatGPT hides the sidebar and its mode selector.
            # Its composer is still an independent, observable mode indicator.
            $names=@($buttons | ForEach-Object {$_.Current.Name})
            if ($names -match '^(ChatGPT 모델 선택|Select ChatGPT model|ChatGPT model selector)$') {
                return [pscustomobject]@{Mode='ChatGPT';Button=$null;Root=$root}
            }
            if ($root.Current.Name -in @('Codex','ChatGPT')) {
                $editors=$root.FindAll([System.Windows.Automation.TreeScope]::Descendants,[System.Windows.Automation.PropertyCondition]::new([System.Windows.Automation.AutomationElement]::ControlTypeProperty,[System.Windows.Automation.ControlType]::Edit))
                if (@($editors | Where-Object {$_.Current.Name -match '^(무엇이든 요청하세요|Ask for anything|Codex와 함께 작업하세요|Work with Codex)$'}).Count) {
                    return [pscustomobject]@{Mode='Codex';Button=$null;Root=$root}
                }
            }
            return $null
        }
        $mode = if ($modeButtons[0].Current.Name -match 'Codex$') { 'Codex' } else { 'ChatGPT' }
        return [pscustomobject]@{Mode=$mode;Button=$modeButtons[0];Root=$root}
      } catch { return $null }
    }
    function Set-WindowMode([long]$Handle,[ValidateSet('Codex','ChatGPT')][string]$Mode) {
        $openedSidebar=$false
        try {
        $initialMode = Get-WindowMode $Handle
        if ($initialMode -and $initialMode.Mode -eq $Mode) { return }
        if (-not $initialMode -or $initialMode.Mode -ne $Mode) {
            $targetDesktop = [LayoutNative]::GetWindowDesktopNumber([IntPtr]$Handle)
            if ($targetDesktop -ge 0 -and [LayoutNative]::GetCurrentDesktopNumber() -ne $targetDesktop) { [void][LayoutNative]::GoToDesktopNumber($targetDesktop) }
            [void][LayoutNative]::SetForegroundWindow([IntPtr]$Handle)
            Start-Sleep -Milliseconds 500
        }
        $modeReadyDeadline = (Get-Date).AddSeconds($(if($AtLogon){18}else{10}))
        $refreshAt=(Get-Date).AddSeconds(5)
        do {
            $readyState = Get-WindowMode $Handle
            if ($readyState) { break }
            if((Get-Date) -ge $refreshAt){[LayoutNative]::RefreshAccessibility($Handle);$refreshAt=(Get-Date).AddSeconds(5)}
            Start-Sleep -Milliseconds 500
        } while ((Get-Date) -lt $modeReadyDeadline)
        if (!$readyState) {throw "Window $Handle is not ready for mode selection."}
        if ($readyState.Mode -eq $Mode) {return}
        for ($attempt=1; $attempt -le 3; $attempt++) {
            $state = Get-WindowMode $Handle
            if ($state -and $state.Mode -eq $Mode) { Write-LayoutLog "Mode verified window=$Handle mode=$Mode"; return }
            try {
                if (-not $state) { throw 'Mode selector is not ready.' }
                $desktop = [LayoutNative]::GetWindowDesktopNumber([IntPtr]$Handle)
                if ($desktop -ge 0 -and [LayoutNative]::GetCurrentDesktopNumber() -ne $desktop) { [void][LayoutNative]::GoToDesktopNumber($desktop) }
                [void][LayoutNative]::SetForegroundWindow([IntPtr]$Handle)
                Start-Sleep -Milliseconds 400
                $state = Get-WindowMode $Handle
                if (-not $state.Button) {
                    $sidebar=$state.Root.FindAll([System.Windows.Automation.TreeScope]::Descendants,[System.Windows.Automation.PropertyCondition]::new([System.Windows.Automation.AutomationElement]::ControlTypeProperty,[System.Windows.Automation.ControlType]::Button)) | Where-Object {$_.Current.Name -match '^(사이드바 보기|Show sidebar|Open sidebar)$'} | Select-Object -First 1
                    if (-not $sidebar) { throw 'Mode selector is hidden and the sidebar toggle was not found.' }
                    ([System.Windows.Automation.ExpandCollapsePattern]$sidebar.GetCurrentPattern([System.Windows.Automation.ExpandCollapsePattern]::Pattern)).Expand()
                    $openedSidebar=$true
                    Start-Sleep -Milliseconds 500
                    $state=Get-WindowMode $Handle
                    if (-not $state.Button) { throw 'Mode selector did not appear after opening the sidebar.' }
                }
                $expand = [System.Windows.Automation.ExpandCollapsePattern]$state.Button.GetCurrentPattern([System.Windows.Automation.ExpandCollapsePattern]::Pattern)
                if ($expand.Current.ExpandCollapseState -ne [System.Windows.Automation.ExpandCollapseState]::Expanded) { $expand.Expand() }
                $target = $null
                $deadline = (Get-Date).AddSeconds(6)
                do {
                    $root = [System.Windows.Automation.AutomationElement]::FromHandle([IntPtr]$Handle)
                    $items = $root.FindAll([System.Windows.Automation.TreeScope]::Descendants,[System.Windows.Automation.PropertyCondition]::new([System.Windows.Automation.AutomationElement]::ControlTypeProperty,[System.Windows.Automation.ControlType]::MenuItem))
                    $choices = @($items | Where-Object { $_.Current.Name -match ('^'+[regex]::Escape($Mode)+'(\s|$)') -and $_.Current.AutomationId -eq '' })
                    if ($choices.Count -eq 1) { $target=$choices[0];break }
                    Start-Sleep -Milliseconds 300
                } while ((Get-Date) -lt $deadline)
                if (-not $target) { throw "Mode menu choice $Mode is not ready." }
                Click-WindowElement $Handle $target
                $deadline = (Get-Date).AddSeconds(10)
                do {
                    Start-Sleep -Milliseconds 400
                    $state = Get-WindowMode $Handle
                    if ($state -and $state.Mode -eq $Mode) { Write-LayoutLog "Mode changed window=$Handle mode=$Mode"; return }
                } while ((Get-Date) -lt $deadline)
                throw "Mode did not change to $Mode."
            } catch {
                Write-LayoutLog "Mode attempt=$attempt window=$Handle requested=$Mode failed: $($_.Exception.Message)"
                if ($state -and $state.Button) { try { ([System.Windows.Automation.ExpandCollapsePattern]$state.Button.GetCurrentPattern([System.Windows.Automation.ExpandCollapsePattern]::Pattern)).Collapse() } catch {} }
                Start-Sleep -Seconds 1
            }
        }
        throw "Unable to verify mode $Mode for window $Handle."
        } finally {
            if ($openedSidebar) {
                try {
                    $root=[System.Windows.Automation.AutomationElement]::FromHandle([IntPtr]$Handle)
                    $hide=$root.FindAll([System.Windows.Automation.TreeScope]::Descendants,[System.Windows.Automation.PropertyCondition]::new([System.Windows.Automation.AutomationElement]::ControlTypeProperty,[System.Windows.Automation.ControlType]::Button)) | Where-Object {$_.Current.Name -match '^(사이드바 숨기기|Hide sidebar|Close sidebar)$'} | Select-Object -First 1
                    if ($hide) { ([System.Windows.Automation.ExpandCollapsePattern]$hide.GetCurrentPattern([System.Windows.Automation.ExpandCollapsePattern]::Pattern)).Collapse() }
                } catch { Write-LayoutLog "Could not restore sidebar visibility for window=$Handle" }
            }
        }
    }
    $sessionWarnings = [Collections.Generic.List[string]]::new()
    $sessionResults = [Collections.Generic.List[object]]::new()
    function Restore-WindowSession($Slot) {
        $t=$Slot.Target
        $screen=[Windows.Forms.Screen]::FromPoint([Drawing.Point]::new(($t.Left+20),($t.Top+20)))
        $monitor=if($t.Monitor){$t.Monitor}else{[int]([regex]::Match($screen.DeviceName,'\d+$').Value)}
        $side=if($null -ne $t.Slot){$t.Slot}else{if($t.Left -lt ($screen.Bounds.Left+$screen.Bounds.Width/2)){0}else{1}}
        $key="$($t.Desktop)/$monitor/$side/$($t.Mode)"
        $path=Join-Path $base 'last-sessions.json'
        if(-not (Test-Path $path)){return}
        $record=(Get-Content $path -Raw -Encoding UTF8 | ConvertFrom-Json).PSObject.Properties[$key].Value
        if(-not $record -or -not $record.Title){return}
        $openedSidebar=$false
        try {
            $state=[SessionAccess]::Read($Slot.Handle)
            # An already open chat wins over a possibly older disk snapshot.
            if(-not $Slot.NeedsSession -and $state.Title){return}
            if($state.Title -eq $record.Title -and $state.Project -eq $record.Project){return}
            # Codex Desktop can retain stale owner state when the same local task
            # is opened in multiple windows and later unsubscribed by one of them.
            if($t.Mode -eq 'Codex') {
                foreach($other in [LayoutNative]::Windows()) {
                    if($other.Handle -eq $Slot.Handle){continue}
                    $otherState=[SessionAccess]::Read($other.Handle)
                    if($otherState.Kind -eq 'Chat' -and $otherState.Mode -eq 'Codex' -and $otherState.Title -eq $record.Title -and ($otherState.Project -eq $record.Project -or (!$record.ProjectKnown -and !$record.Project) -or !$otherState.ProjectKnown)) {
                        throw "Duplicate Codex session prevented for $key; already open in window $($other.Handle)."
                    }
                }
            }
            $root=[Windows.Automation.AutomationElement]::FromHandle([IntPtr]$Slot.Handle)
            $show=$root.FindAll([Windows.Automation.TreeScope]::Descendants,[Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::ControlTypeProperty,[Windows.Automation.ControlType]::Button)) | Where-Object {$_.Current.Name -match '^(사이드바 보기|Show sidebar|Open sidebar)$'} | Select-Object -First 1
            if($show){([Windows.Automation.ExpandCollapsePattern]$show.GetCurrentPattern([Windows.Automation.ExpandCollapsePattern]::Pattern)).Expand();$openedSidebar=$true;Start-Sleep -Milliseconds 400}
            # An empty, verified project means projectless. Null on old records
            # means unknown and must not silently choose between duplicate titles.
            $projectSelector=if($record.ProjectKnown -or $record.Project){[string]$record.Project}else{$null}
            # PowerShell converts null to an empty string for a C# string parameter.
            # Keep unknown project and explicitly projectless lookups distinct.
            $result=if($null -eq $projectSelector){[SessionAccess]::Open($Slot.Handle,$record.Title)}else{[SessionAccess]::Open($Slot.Handle,$record.Title,$projectSelector)}
            if($result -notin @('already','opened')){throw "Session $result for $key"}
            # Keep the verified project identity tied to the new HWND even when
            # Open restores the user's collapsed sidebar after verification.
            $sessionFile=Get-Content $path -Raw -Encoding UTF8 | ConvertFrom-Json
            $verifiedSession=[SessionAccess]::Read($Slot.Handle)
            if ($verifiedSession.Title -ceq $record.Title -and $verifiedSession.ProjectKnown) {
                $record | Add-Member -NotePropertyName Project -NotePropertyValue $verifiedSession.Project -Force
                $record | Add-Member -NotePropertyName ProjectKnown -NotePropertyValue $true -Force
            }
            $record.Handle=[long]$Slot.Handle
            $record.CapturedAt=(Get-Date).ToString('o')
            $sessionFile.PSObject.Properties[$key].Value=$record
            $temp=$path+'.restore.tmp'
            [IO.File]::WriteAllText($temp,($sessionFile|ConvertTo-Json -Depth 8 -Compress),[Text.UTF8Encoding]::new($true))
            [IO.File]::Replace($temp,$path,$path+'.previous')
            $sessionResults.Add([pscustomobject]@{Slot=$key;Handle=$Slot.Handle;Title=$record.Title;Project=$projectSelector;Result=$result})
            Write-LayoutLog "Session verified slot=$key window=$($Slot.Handle) result=$result"
        }catch {
            $sessionWarnings.Add($_.Exception.Message)
            Write-LayoutLog "SESSION WARNING: $($_.Exception.Message)"
        }finally {
            if($openedSidebar){try{
                $hide=$root.FindAll([Windows.Automation.TreeScope]::Descendants,[Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::ControlTypeProperty,[Windows.Automation.ControlType]::Button)) | Where-Object {$_.Current.Name -match '^(사이드바 숨기기|Hide sidebar|Close sidebar)$'} | Select-Object -First 1
                if($hide){([Windows.Automation.ExpandCollapsePattern]$hide.GetCurrentPattern([Windows.Automation.ExpandCollapsePattern]::Pattern)).Collapse()}
            }catch{}}
        }
    }
    $profile = Get-Content -LiteralPath (Join-Path $base 'saved-layout.json') -Raw -Encoding UTF8 | ConvertFrom-Json
    $targets = @($profile.Windows | Where-Object { $TargetDesktop -le 0 -or ($_.Desktop -eq $TargetDesktop -and (!$_.Monitor -or $_.Monitor -eq $TargetMonitor)) })
    $readyTargets = [Collections.Generic.List[object]]::new()
    $missing = [Collections.Generic.HashSet[int]]::new()
    $screenDeadline = (Get-Date).AddSeconds($(if ($AtLogon) {30} else {0}))
    foreach($t in $targets){
        $screen=[Windows.Forms.Screen]::FromPoint([Drawing.Point]::new(($t.Left+20),($t.Top+20)))
        $monitor=if($t.Monitor){[int]$t.Monitor}else{[MonitorMap]::NumberOf($screen)}
        $screen=[MonitorMap]::TryForNumber($monitor)
        while (!$screen -and $AtLogon -and (Get-Date) -lt $screenDeadline) {
            Start-Sleep -Milliseconds 750
            $screen=[MonitorMap]::TryForNumber($monitor)
        }
        if (!$screen) {
            if ($TargetDesktop -gt 0) { throw "모니터 $monitor 연결을 확인해 주세요." }
            if ($missing.Add($monitor)) {
                $sessionWarnings.Add("모니터 $monitor 연결을 확인할 수 없어 해당 배치를 유지했습니다.")
                Write-LayoutLog "Monitor $monitor unavailable. Skipped without changing the saved layout."
            }
            continue
        }
        $readyTargets.Add($t)
        $side=if($null -ne $t.Slot){[int]$t.Slot}else{if($t.Left -lt ($screen.Bounds.Left+$screen.Bounds.Width/2)){0}else{1}}
        $layoutKey="$($t.Desktop)/$monitor"
        $layoutValue=if($profile.Layouts){$profile.Layouts.PSObject.Properties[$layoutKey].Value}else{$null}
        $single=if($layoutValue){$layoutValue -eq 'Single'}else{[MonitorMap]::Portrait($screen)}
        $t | Add-Member -NotePropertyName Single -NotePropertyValue $single -Force
        if($single){$side=0}
        $t | Add-Member -NotePropertyName Monitor -NotePropertyValue $monitor -Force
        $t | Add-Member -NotePropertyName Slot -NotePropertyValue $side -Force
        $t | Add-Member -NotePropertyName DeviceName -NotePropertyValue $screen.DeviceName -Force
        $area=$screen.WorkingArea;$half=if($single){$area.Width}else{[int][Math]::Floor($area.Width/2)}
        $t.Left=$area.Left+$side*$half;$t.Top=$area.Top;$t.Width=if($side -eq 0){$half}else{$area.Width-$half};$t.Height=$area.Height
    }
    $targets=@($readyTargets | Group-Object Desktop,Monitor,Slot | ForEach-Object {$_.Group[0]} | Sort-Object Desktop,Monitor,Slot)
    if ($TargetDesktop -gt 0) {
        $targets=@($targets | Where-Object {$_.Desktop -eq $TargetDesktop -and $_.Monitor -eq $TargetMonitor -and ($TargetSlot -lt 0 -or $_.Slot -eq $TargetSlot)})
        if (-not $targets.Count -or ($TargetSlot -ge 0 -and $targets.Count -ne 1)) { throw 'The selected slot was changed or removed before it could be applied.' }
    }
    if (-not $targets.Count -and $missing.Count) {
        [pscustomobject]@{CompletedAt=(Get-Date).ToString('o');Status='PARTIAL';SessionWarnings=@($sessionWarnings);Windows=@()} | ConvertTo-Json -Depth 3 | Set-Content (Join-Path $base 'saved-last-result.json') -Encoding UTF8
        exit 3
    }
    if (-not $targets.Count) {
        [pscustomobject]@{CompletedAt=(Get-Date).ToString('o');Status='SUCCESS';Windows=@()} | ConvertTo-Json -Depth 3 | Set-Content (Join-Path $base 'saved-last-result.json') -Encoding UTF8
        Write-LayoutLog 'SUCCESS: saved layout has no selected windows; nothing to restore.'
        exit 0
    }
    $maxDesktop = ($targets | Measure-Object Desktop -Maximum).Maximum
    while ([LayoutNative]::GetDesktopCount() -lt $maxDesktop) {
        $oldCount=[LayoutNative]::GetDesktopCount()
        if ([LayoutNative]::CreateDesktop() -lt 0 -or [LayoutNative]::GetDesktopCount() -le $oldCount) { throw 'Could not create a required desktop.' }
    }
    $existing = @(Get-CodexWindows)
    $available = @($existing | Where-Object { $_.Desktop -in $targets.Desktop })
    if ($TargetDesktop -gt 0) {
        # A single-slot edit must change the window occupying that slot, never
        # borrow a differently positioned window just because its mode matches.
        $selected=$targets[0]
        $selectedScreen=[Windows.Forms.Screen]::FromPoint([Drawing.Point]::new(($selected.Left+20),($selected.Top+20)))
        $available=@($available | Where-Object {
            $center=[Drawing.Point]::new([int](($_.Frame.Left+$_.Frame.Right)/2),[int](($_.Frame.Top+$_.Frame.Bottom)/2))
            $screen=[Windows.Forms.Screen]::FromPoint($center)
            $side=if($center.X -lt ($screen.Bounds.Left+$screen.Bounds.Width/2)){0}else{1}
            (($selected.Single -or $TargetSlot -lt 0) -and [LayoutNative]::WindowMonitor($_.Handle) -eq $selectedScreen.DeviceName) -or ($_.Snapped -and $screen.DeviceName -eq $selectedScreen.DeviceName -and $side -eq $selected.Slot) -or ([Math]::Abs($_.Frame.Left-$selected.Left) -le 64 -and [Math]::Abs($_.Frame.Top-$selected.Top) -le 64)
        })
    }
    $modeMap = @{}
    foreach ($w in $available) { $s = Get-WindowMode $w.Handle; if ($s) { $modeMap[$w.Handle]=$s.Mode } }
    $bindingPath=Join-Path $base 'split-window-bindings.json'
    $bindings=@{}
    if(Test-Path $bindingPath){try{(Get-Content $bindingPath -Raw -Encoding UTF8 | ConvertFrom-Json).PSObject.Properties | ForEach-Object {$bindings[$_.Name]=[long]$_.Value}}catch{}}
    foreach($t in $targets | Where-Object Single){
        $screen=[Windows.Forms.Screen]::FromPoint([Drawing.Point]::new(($t.Left+20),($t.Top+20)))
        foreach($w in $available | Where-Object {$_.Desktop -eq $t.Desktop -and $_.Snapped -and -not $_.Minimized}){
            if([LayoutNative]::WindowMonitor($w.Handle) -ne $screen.DeviceName){continue}
            $side=if((($w.Frame.Left+$w.Frame.Right)/2) -lt ($screen.Bounds.Left+$screen.Bounds.Width/2)){0}else{1}
            $bindings["$($t.Desktop)/$($t.Monitor)/$side"]=$w.Handle
        }
    }
    $bindings | ConvertTo-Json | Set-Content $bindingPath -Encoding UTF8
    $used = @()
    $assigned = @()
    $layoutErrors = [Collections.Generic.List[string]]::new()
    $script:pendingBaseline=$null
    $script:lastWindowSeen=$null
    foreach ($target in $targets) {
      try {
        $candidate = $available | Where-Object { $_.Handle -notin $used -and $_.Desktop -eq $target.Desktop -and [LayoutNative]::WindowMonitor($_.Handle) -eq $target.DeviceName } | Sort-Object @{e={
            $score=[Math]::Abs($_.Frame.Left-$target.Left)+[Math]::Abs($_.Frame.Top-$target.Top)
            if ($_.Desktop -ne $target.Desktop) { $score+=100000 }
            if ($modeMap[$_.Handle] -ne $target.Mode) { $score+=10000 }
            if(-not $target.Single -and $TargetSlot -lt 0 -and $_.Desktop -eq $target.Desktop -and [LayoutNative]::WindowMonitor($_.Handle) -eq $target.DeviceName -and $bindings["$($target.Desktop)/$($target.Monitor)/$($target.Slot)"] -eq $_.Handle){$score-=1000000}
            $score
        }},Handle | Select-Object -First 1
        $needsSession=(-not $candidate -or $modeMap[$candidate.Handle] -ne $target.Mode)
        if (-not $candidate) {
            $candidate=New-CodexWindow
        }
        $used+=$candidate.Handle
        $slot=[pscustomobject]@{Target=$target;Handle=$candidate.Handle;NeedsSession=$needsSession}
        $assigned+=$slot
      } catch {
        $layoutErrors.Add("Desktop $($target.Desktop) monitor $($target.Monitor) slot $($target.Slot): $($_.Exception.Message)")
        Write-LayoutLog ('SLOT ERROR: '+$layoutErrors[$layoutErrors.Count-1])
      }
    }
    Write-LayoutLog "Handles ready count=$($assigned.Count) elapsedMs=$($clock.ElapsedMilliseconds)"
    $placed=@()
    foreach ($slot in $assigned) {
      $target=$slot.Target
      try {
        $h=[IntPtr]$slot.Handle
        if ([LayoutNative]::IsPinnedWindow($h) -eq 1 -or [LayoutNative]::IsPinnedApp($h) -eq 1) { throw 'A target window is pinned to all desktops.' }
        if ([LayoutNative]::GetWindowDesktopNumber($h) -ne ($target.Desktop-1)) {
            if ([LayoutNative]::MoveWindowToDesktopNumber($h,$target.Desktop-1) -lt 0) { throw 'Desktop move failed.' }
        }
        $current=Get-CodexWindows | Where-Object Handle -eq $slot.Handle | Select-Object -First 1
        if (-not $current) { throw 'A target window was closed during restoration.' }
        if (!(Test-Position $current $target) -and ($current.Minimized -or $current.Frame.Left -ne $target.Left -or $current.Frame.Top -ne $target.Top -or ($current.Frame.Right-$current.Frame.Left) -ne $target.Width -or ($current.Frame.Bottom-$current.Frame.Top) -ne $target.Height)) {
            [void][LayoutNative]::ShowWindow($h,9)
            Start-Sleep -Milliseconds 150
            $current=Get-CodexWindows | Where-Object Handle -eq $slot.Handle | Select-Object -First 1
            $ml=$current.Frame.Left-$current.Bounds.Left
            $mt=$current.Frame.Top-$current.Bounds.Top
            $mr=$current.Bounds.Right-$current.Frame.Right
            $mb=$current.Bounds.Bottom-$current.Frame.Bottom
            if (-not [LayoutNative]::SetWindowPos($h,[IntPtr]::Zero,$target.Left-$ml,$target.Top-$mt,$target.Width+$ml+$mr,$target.Height+$mt+$mb,0x214)) { throw 'Window sizing failed.' }
        }
        $placed+=$slot
      } catch {
        $layoutErrors.Add("Desktop $($target.Desktop) at $($target.Left),$($target.Top): $($_.Exception.Message)")
        Write-LayoutLog ('SLOT ERROR: '+$layoutErrors[$layoutErrors.Count-1])
      }
    }
    $assigned=$placed
    Write-LayoutLog "Initial positions ready count=$($assigned.Count) elapsedMs=$($clock.ElapsedMilliseconds)"
    foreach($slot in $assigned){
        try{
            $t=$slot.Target
            $current=Get-CodexWindows | Where-Object Handle -eq $slot.Handle | Select-Object -First 1
            if($t.Single){
                $monitorName=[LayoutNative]::WindowMonitor($slot.Handle)
                foreach($other in Get-CodexWindows){
                    if($other.Handle -notin $used -and $other.Desktop -eq $t.Desktop -and [LayoutNative]::WindowMonitor($other.Handle) -eq $monitorName -and [LayoutNative]::IsPinnedWindow([IntPtr]$other.Handle) -ne 1 -and [LayoutNative]::IsPinnedApp([IntPtr]$other.Handle) -ne 1){[void][LayoutNative]::ShowWindow([IntPtr]$other.Handle,6)}
                }
            }
            if (Test-Position $current $t) {
                [void][LayoutNative]::RepairCompositionOffset($slot.Handle)
                Write-LayoutLog "Kept existing layout window=$($slot.Handle)"
                continue
            }
            if($t.Single){
                [LayoutNative]::MaximizeOnMonitor($slot.Handle,$t.Left,$t.Top,$t.Width,$t.Height)
            }
            else{
                try { [LayoutNative]::SnapToHalf($slot.Handle,$t.Left,$t.Top,$t.Width,$t.Height,($t.Slot -eq 1)) }
                catch {
                    if ($_.Exception.GetBaseException().Message -notmatch 'foreground|activate the snap target') {throw}
                    Start-Sleep -Milliseconds 250
                    $fresh=Get-CodexWindows | Where-Object Handle -eq $slot.Handle | Select-Object -First 1
                    if (!$fresh -or $fresh.Desktop -ne $t.Desktop) {throw}
                    if (!(Test-Position $fresh $t)) {
                        [LayoutNative]::SnapToHalf($slot.Handle,$t.Left,$t.Top,$t.Width,$t.Height,($t.Slot -eq 1))
                    }
                }
            }
            Write-LayoutLog "Window layout applied window=$($slot.Handle) desktop=$($t.Desktop) monitor=$($t.Monitor) single=$($t.Single) side=$($t.Slot)"
        }catch{$layoutErrors.Add("Snap window $($slot.Handle): $($_.Exception.Message)");Write-LayoutLog $layoutErrors[$layoutErrors.Count-1]}
    }
    Write-LayoutLog "Layout ready count=$($assigned.Count) elapsedMs=$($clock.ElapsedMilliseconds)"
    foreach($slot in $assigned){
        try{
            if($modeMap[$slot.Handle] -ne $slot.Target.Mode){ Set-WindowMode $slot.Handle $slot.Target.Mode }
            Restore-WindowSession $slot
        }catch{
            $layoutErrors.Add("Mode for window $($slot.Handle): $($_.Exception.Message)")
            Write-LayoutLog $layoutErrors[$layoutErrors.Count-1]
        }
    }
    $live=@(Get-CodexWindows)
    $verified=@(foreach ($slot in $assigned) {
        $w=$live | Where-Object Handle -eq $slot.Handle | Select-Object -First 1
        $t=$slot.Target
        $m=Get-WindowMode $slot.Handle
        if (!(Test-Position $w $t) -or !$m -or $m.Mode -ne $t.Mode) { $layoutErrors.Add("Verification failed for desktop $($t.Desktop), window $($slot.Handle).");continue }
        [pscustomobject]@{Handle=$w.Handle;Desktop=$w.Desktop;Mode=$m.Mode;Snapped=$w.Snapped;Maximized=$w.Maximized;Monitor=$t.Monitor;Single=$t.Single;Left=$w.Frame.Left;Top=$w.Frame.Top;Width=($w.Frame.Right-$w.Frame.Left);Height=($w.Frame.Bottom-$w.Frame.Top)}
    })
    $status=if($layoutErrors.Count){'FAILED'}elseif($sessionWarnings.Count){'PARTIAL'}else{'SUCCESS'}
    [pscustomobject]@{CompletedAt=(Get-Date).ToString('o');Status=$status;LayoutErrors=@($layoutErrors);SessionWarnings=@($sessionWarnings);Sessions=@($sessionResults);Windows=$verified} | ConvertTo-Json -Depth 5 | Set-Content (Join-Path $base 'saved-last-result.json') -Encoding UTF8
    Write-LayoutLog "Layout $status verified=$($verified.Count)/$($targets.Count) errors=$($layoutErrors.Count); session warnings=$($sessionWarnings.Count) elapsedMs=$($clock.ElapsedMilliseconds)."
    if($layoutErrors.Count){exit 1}
    if($sessionWarnings.Count){exit 3}
} catch {
    $failureMessage=$_.Exception.Message
    [pscustomobject]@{CompletedAt=(Get-Date).ToString('o');Status='FAILED';Error=$failureMessage;AssignedWindows=@($assigned)} | ConvertTo-Json -Depth 6 | Set-Content (Join-Path $base 'saved-last-result.json') -Encoding UTF8
    Write-LayoutLog ('ERROR: '+$_.Exception.Message)
    Write-Error $failureMessage -ErrorAction Continue
    exit 1
} finally {
    if ($null -ne $originalDesktop -and ('LayoutNative' -as [type])) {
        if ([LayoutNative]::GetCurrentDesktopNumber() -ne $originalDesktop) { [void][LayoutNative]::GoToDesktopNumber($originalDesktop) }
        if ($originalForeground -ne [IntPtr]::Zero) { [void][LayoutNative]::SetForegroundWindow($originalForeground) }
    }
    if ($ownsLock) { $lock.ReleaseMutex() }
    $lock.Dispose()
    if(-not $Inspect -and -not $TestWindowCreation -and $ownsLock -and (Test-Path (Join-Path $base 'SessionTracker.exe'))) {
        Start-Process -FilePath (Join-Path $base 'SessionTracker.exe') -WorkingDirectory $base -WindowStyle Hidden
    }
}
