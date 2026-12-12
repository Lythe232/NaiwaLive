param(
    [Parameter(Mandatory=$true)][string]$Previous,
    [Parameter(Mandatory=$true)][string]$Current
)
$ErrorActionPreference = 'Stop'
$dir = Join-Path ([IO.Path]::GetTempPath()) ('Naiwa-test-' + [guid]::NewGuid().ToString('N'))
[void][IO.Directory]::CreateDirectory($dir)
Write-Output "Test profile: $dir"
Add-Type -Namespace NaiwaTest -Name Windows -MemberDefinition @'
[System.Runtime.InteropServices.DllImport("user32.dll")] public static extern bool PostMessage(IntPtr w, uint msg, IntPtr x, IntPtr y);
[System.Runtime.InteropServices.DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr w, out int pid);
'@
$started = @{}
function Start-TestPet([string]$binary, [string]$label, [string]$profile=$dir) {
    $report = Join-Path $dir ($label + '.json')
    $p = Start-Process -WindowStyle Hidden -PassThru -FilePath $binary -ArgumentList ('--profile "' + $profile + '" --diagnostics "' + $report + '"')
    $started[$label] = $p
    return $p
}
function Wait-TestPet([string]$label) {
    $p = $started[$label]
    $report = Join-Path $dir ($label + '.json')
    for ($i=0; $i -lt 150 -and !$p.HasExited; $i++) {
        if (Test-Path -LiteralPath $report) {
            try { $state = Get-Content -Raw -LiteralPath $report | ConvertFrom-Json } catch { $state = $null }
            if ($state.pid -eq $p.Id -and $state.visible -and $state.subscribed) { return $state }
        }
        Start-Sleep -Milliseconds 100
    }
    throw "No active window for $label, PID $($p.Id), exit $($p.ExitCode)"
}
function Close-TestPet([string]$label) {
    $p = $started[$label]
    if ($p.HasExited) { return }
    $state = Wait-TestPet $label
    $owner = 0
    [void][NaiwaTest.Windows]::GetWindowThreadProcessId([IntPtr]$state.handle,[ref]$owner)
    if ($owner -ne $p.Id -or ![NaiwaTest.Windows]::PostMessage([IntPtr]$state.handle,16,0,0)) { throw 'Window mismatch' }
}
function Assert-Stopped($p) {
    if (!$p.WaitForExit(8500) -or $p.ExitCode -ne 0) { throw "PID $($p.Id) failed to exit normally, code $($p.ExitCode)" }
}
try {
    $cfg = Join-Path $dir 'settings.ini'
    Set-Content -LiteralPath $cfg -Value @('pin=False','followGaze=False','laughSound=False','appearance=Pink','outfit.Pink.glasses=True')
    $old = Start-TestPet $Previous 'old'
    $first = Wait-TestPet 'old'
    $independent = Start-TestPet $Previous 'other' (Join-Path $dir 'other-profile')
    $null = Wait-TestPet 'other'
    $next = Start-TestPet $Current 'next'
    $after = Wait-TestPet 'next'
    Assert-Stopped $old
    if ($independent.HasExited -or $after.topmost) { throw 'Lost profile isolation or pin state' }
    Write-Output 'Upgrade and independent profiles passed'
    foreach ($binary in @($Current,$Previous)) {
        $duplicate = Start-TestPet $binary ('dup-' + $started.Count)
        Assert-Stopped $duplicate
        if ($next.HasExited) { throw 'Existing window replaced' }
    }
    Write-Output 'Same version and older shortcut passed'
    Close-TestPet 'other'
    Assert-Stopped $independent
    Close-TestPet 'next'
    Assert-Stopped $next
    $settings = Get-Content -LiteralPath $cfg
    foreach ($line in @('pin=False','followGaze=False','laughSound=False','appearance=Pink','outfit.Pink.glasses=True')) {
        if ($line -notin $settings) { throw "Lost setting $line" }
    }
    foreach ($i in 1..3) {
        $label = "repeat-$i"
        $p = Start-TestPet $Current $label
        $null = Wait-TestPet $label
        Close-TestPet $label
        Assert-Stopped $p
    }
    if (Test-Path -LiteralPath (Join-Path $dir 'error.log')) { throw 'Unexpected error log' }
    Write-Output 'Preferences, repeated starts and normal process exits passed'
} finally {
    foreach ($label in @($started.Keys)) {
        if (!$started[$label].HasExited) {
            try { Close-TestPet $label } catch { Write-Warning $_ }
        }
    }
}
