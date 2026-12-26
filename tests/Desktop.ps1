param([Parameter(Mandatory=$true)][string]$Output, [switch]$Visual)
$ErrorActionPreference='Stop'
if (Get-Process OrbitDeck -ErrorAction SilentlyContinue) { throw 'Exit the running OrbitDeck instance before this check.' }
Add-Type -AssemblyName PresentationFramework,System.Windows.Forms,System.Drawing
Add-Type @'
using System;
using System.Runtime.InteropServices;
public static class Probe {
 [StructLayout(LayoutKind.Sequential)] public struct Last {public int size; public uint tick;}
 [DllImport("user32.dll")] static extern bool GetLastInputInfo(ref Last data);
 public static uint Idle() {var d=new Last{size=8};GetLastInputInfo(ref d);return (uint)Environment.TickCount-d.tick;}
 [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr w);
 [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
 [DllImport("user32.dll")] public static extern int GetWindowThreadProcessId(IntPtr w,out int id);
 [DllImport("user32.dll", CharSet=CharSet.Unicode)] public static extern int GetWindowText(IntPtr w,System.Text.StringBuilder s,int n);
 [DllImport("user32.dll",CharSet=CharSet.Unicode)] public static extern IntPtr FindWindow(IntPtr cls, string title);
 [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr hwnd, out System.Drawing.Rectangle rect);
 [DllImport("user32.dll")] public static extern void keybd_event(byte key, byte scan, int flags, int info);
 [DllImport("user32.dll")] public static extern void mouse_event(int flags, int x,int y,int data,int info);
 [DllImport("user32.dll")] public static extern bool SetCursorPos(int x,int y);
 [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
}
'@ -ReferencedAssemblies System.Drawing
[void][Probe]::SetProcessDPIAware()
$exe = (Resolve-Path "$PSScriptRoot/../OrbitDeck.exe").Path
[void][Reflection.Assembly]::LoadFile($exe)
$env:ORBITDECK_TEST_ID=[guid]::NewGuid().ToString()
$deck=Join-Path ([IO.Path]::GetTempPath()) "OrbitDeck-$env:ORBITDECK_TEST_ID/deck.json"
$profile=[OrbitDeck.Profile]::Sample().Clone()
$profile.Items[1].Key=[OrbitDeck.Binding]::new(73,4)
$profile.Items[1].Key.Extra.Add(49)
$profile.Items[2].Children[1].Key=[OrbitDeck.Binding]::new(74)
$profile.Items[2].Children[1].Key.Extra.Add(71)
$profile.Items[2].Children[1].Key.Extra.Add(72)
$profile.Items[4].Background='#E52845'
$profile.Items[4].Tint='#FFFFFF'
$library=[OrbitDeck.DeckLibrary]::new()
$library.Current.Menu=$profile
$library.Save($deck)
$profile=[OrbitDeck.DeckLibrary]::Load($deck).Current.Menu
if ($profile.Items[2].Children[0].Key.ToString() -ne 'Ctrl+G') {throw 'Invalid round trip'}
$broken=[OrbitDeck.DeckLibrary]::Load($deck)
$broken.Current.Menu.Next=$broken.Current.Menu.Open
try { $broken.Save($deck); throw 'Invalid binding accepted' } catch [System.IO.InvalidDataException] {}
Write-Output 'Profile: round trip, conflict rejection passed'
function Pump-Events([int]$ms) {
    $until=[DateTime]::UtcNow.AddMilliseconds($ms)
    do { [System.Windows.Forms.Application]::DoEvents(); Start-Sleep -Milliseconds 8 } while ([DateTime]::UtcNow -lt $until)
}
function Send-TestKey([byte]$vk) {
    [Probe]::keybd_event($vk,0,0,0); Pump-Events 40
    [Probe]::keybd_event($vk,0,2,0); Pump-Events 120
}
function Assert-Focus([IntPtr]$handle) {
    $active=[Probe]::GetForegroundWindow()
    if (!$handle.ToInt64() -or $active -ne $handle) {throw "Wrong foreground window: $active instead of $handle"}
}
function Save-View([string]$name,[int]$left,[int]$top,[int]$width,[int]$height) {
    $bmp=New-Object Drawing.Bitmap $width,$height
    $g=[Drawing.Graphics]::FromImage($bmp)
    $g.CopyFromScreen($left,$top,0,0,$bmp.Size)
    $bmp.Save((Join-Path $Output "$name.png"))
    $g.Dispose()
    $bmp.Dispose()
}
function Click-TestPoint([int]$x,[int]$y) {
    Assert-Focus $editor
    [void][Probe]::SetCursorPos(($rect.X+$x),($rect.Y+$y))
    Pump-Events 70
    [Probe]::mouse_event(2,0,0,0,0)
    Pump-Events 50
    [Probe]::mouse_event(4,0,0,0,0)
    Pump-Events 250
}
function Confirm-Overlay {
    for ($i=0; $i -lt 20; $i++) {
        Pump-Events 100
        $script:overlay=[Probe]::GetForegroundWindow()
        $owner=0
        [void][Probe]::GetWindowThreadProcessId($overlay,[ref]$owner)
        if ($owner -eq $process.Id) {break}
    }
    Pump-Events 220
    $process.Refresh()
    Write-Output "Active=$([Probe]::GetForegroundWindow()) peer=$($peer.Handle) overlay=$overlay keys=$keys exit=$($process.HasExited) owner=$owner deck=$($process.Id)"
    if ($owner -ne $process.Id) {throw 'Overlay did not activate'}
    $title=New-Object Text.StringBuilder 100
    [void][Probe]::GetWindowText($overlay,$title,100)
    Write-Output "Title: $title"
    Assert-Focus $overlay
}
function Start-Deck {
    $script:process=Start-Process -FilePath $exe -PassThru
    Pump-Events 950
    if ($process.HasExited) {throw "Exe exited: $($process.ExitCode)"}
}
function Stop-Deck {
    if ($process -and !$process.HasExited) { $process.Kill(); $process.WaitForExit() }
}
$original=$null
$peer=New-Object System.Windows.Forms.Form
$peer.Text='Shortcut receiver'
$peer.FormBorderStyle='None'
$peer.StartPosition='Manual'
$peer.Bounds=[System.Windows.Forms.Screen]::PrimaryScreen.Bounds
$peer.BackColor=[Drawing.Color]::FromArgb(36,48,69)
$keys=New-Object 'Collections.Generic.List[string]'
$peer.Add_KeyDown({ if ($_.KeyValue -in 77,17,71,119,16,73,49,74,72,18,27) { $keys.Add("+"+$_.KeyValue) } })
$peer.Add_KeyUp({ if ($_.KeyValue -in 77,17,71,16,73,49,74,72,18) { $keys.Add("-"+$_.KeyValue) } })
$peer.Add_MouseDown({ $script:clicks++ })
$peer.Add_MouseMove({ if ($_.X -ne $cx -or $_.Y -ne $cy) { $script:moves++ } })
$cx=[int]($peer.Width/2)
$cy=[int]($peer.Height/2)
try {
    for ($i=0; $i -lt 480 -and [Probe]::Idle() -lt 6000; $i++) { Start-Sleep -Milliseconds 250 }
    if ([Probe]::Idle() -lt 6000) {throw 'Desktop is in use'}
    $original=[System.Windows.Forms.Cursor]::Position
    $peer.Show()
    $peer.TopMost=$true
    $peer.Activate()
    Pump-Events 150
    [void][Probe]::SetCursorPos($cx,$cy)
    Pump-Events 80
    if ([Probe]::GetForegroundWindow() -ne $peer.Handle) {
        [Probe]::mouse_event(6,0,0,0,0)
        Pump-Events 120
    }
    $peer.TopMost=$false
    Assert-Focus $peer.Handle
    if ($Visual) {
        [IO.File]::Delete($deck)
        Start-Deck
        $editor=$process.MainWindowHandle
        [void][Probe]::SetForegroundWindow($editor)
        Pump-Events 300
        Assert-Focus $editor
        $rect=New-Object Drawing.Rectangle
        [void][Probe]::GetWindowRect($editor,[ref]$rect)
        function Save-Editor([string]$name) {Save-View $name $rect.X $rect.Y ($rect.Width-$rect.X) ($rect.Height-$rect.Y)}
        Save-Editor 'editor'
        Write-Output "Settings shown: $rect"
        if (($rect.Width-$rect.X) -ne 1110 -or ($rect.Height-$rect.Y) -ne 790) {throw 'Visual check requires 100% DPI and 1110x790 available.'}
        Click-TestPoint 721 230
        Save-Editor 'command'
        Click-TestPoint 530 66
        Save-Editor 'appearance'
        Click-TestPoint 615 66
        Save-Editor 'controls'
        Click-TestPoint 1027 67
        Confirm-Overlay
        Send-TestKey 39
        Send-TestKey 13
        Assert-Focus $editor
        Save-Editor 'rehearsal'
        Click-TestPoint 1012 741
        if (!(Test-Path $deck)) {throw 'Save did not persist'}
        [OrbitDeck.DeckLibrary]::Load($deck).Validate()
        Write-Output 'Rehearsal and save passed'
        return
    }
    Start-Deck
    $peer.Activate()
    Assert-Focus $peer.Handle
    [void][Probe]::SetCursorPos(($cx-280),($cy+110))
    Pump-Events 90
    Send-TestKey 119
    Confirm-Overlay
    $opened=[System.Windows.Forms.Cursor]::Position
    if ($opened.X -ne $cx -or $opened.Y -ne $cy) {throw 'System cursor was not centered on open'}
    Send-TestKey 27
    Assert-Focus $peer.Handle
    $returned=[System.Windows.Forms.Cursor]::Position
    if ($returned.X -ne ($cx-280) -or $returned.Y -ne ($cy+110)) {throw 'Original pointer position not restored'}
    [void][Probe]::SetCursorPos($cx,$cy)
    Pump-Events 100
    Write-Output 'Off-center opening, centering and cursor restoration passed'
    Send-TestKey 119
    Confirm-Overlay
    Save-View wheel ($cx-360) ($cy-370) 720 740
    $script:clicks=0
    $script:moves=0
    $keys.Clear()
    [Probe]::mouse_event(1,0,-100,0,0)
    Pump-Events 140
    Save-View pointer ($cx-360) ($cy-370) 720 740
    [Probe]::mouse_event(2,0,0,0,0)
    Pump-Events 40
    [Probe]::mouse_event(4,0,0,0,0)
    Pump-Events 500
    Write-Output "Pointer: keys=$keys clicks=$clicks moves=$moves"
    Assert-Focus $peer.Handle
    if ($clicks -ne 0 -or $moves -ne 0 -or "$keys" -ne '+77 -77') {throw 'Pointer selection failed'}
    Send-TestKey 119
    Confirm-Overlay
    $keys.Clear()
    $index=0
    foreach ($code in 39,39,39,13,39,13) {
        Assert-Focus $overlay
        Send-TestKey $code
        $index++
        if ([Probe]::GetForegroundWindow() -eq $overlay) { Save-View "step$index" ($cx-240) ($cy-330) 480 660 }
    }
    Pump-Events 350
    Write-Output "Nested selection: $keys"
    Assert-Focus $peer.Handle
    if ("$keys" -ne '+17 +71 -71 -17') {throw 'Nested selection failed'}
    function Confirm-Chord($label,$steps,$expected) {
        Assert-Focus $peer.Handle
        Send-TestKey 119
        Confirm-Overlay
        $keys.Clear()
        foreach ($code in $steps) { Assert-Focus $overlay; Send-TestKey $code }
        Pump-Events 280
        Assert-Focus $peer.Handle
        Write-Output "$label = $keys"
        if ("$keys" -ne $expected) {throw "Chord mismatch: $label"}
    }
    Confirm-Chord 'Shift+I+1' @(39,39,13) '+16 +73 +49 -49 -73 -16'
    Confirm-Chord 'J+G+H' @(39,39,39,13,39,39,13) '+74 +71 +72 -72 -71 -74'
    Send-TestKey 119
    Confirm-Overlay
    $keys.Clear()
    Send-TestKey 27
    Assert-Focus $peer.Handle
    if ($keys.Count) {throw 'Unexpected key on cancel'}
    Write-Output 'Escape canceled without sending'
    Stop-Deck
    $library.Current.Menu.Open=[OrbitDeck.Binding]::new(4)
    $library.Current.Menu.Execute='Hover'
    $library.Current.Menu.Dwell=250
    $library.Save($deck)
    Start-Deck
    Assert-Focus $peer.Handle
    $script:clicks=0
    [Probe]::mouse_event(32,0,0,0,0)
    Pump-Events 80
    [Probe]::mouse_event(64,0,0,0,0)
    Confirm-Overlay
    $keys.Clear()
    [Probe]::mouse_event(1,0,-120,0,0)
    Pump-Events 850
    Assert-Focus $peer.Handle
    if ($clicks -or "$keys" -ne '+77 -77') {throw 'Middle opener or dwell failed'}
    Write-Output 'Middle opener and dwell passed'
    Stop-Deck
    $library.Current.Menu.Open=[OrbitDeck.Binding]::new(5)
    $library.Current.Menu.Delivery.KeepFocus=$true
    $library.Current.Menu.Delivery.VirtualKeys=$true
    $library.Current.Menu.Items[0].Key=[OrbitDeck.Binding]::new(49,1)
    $library.Current.Menu.Items[0].Dwell=125
    $library.Save($deck)
    Start-Deck
    $keys.Clear()
    foreach ($cancel in $true,$false) {
        Assert-Focus $peer.Handle
        [Probe]::mouse_event(128,0,0,1,0)
        Pump-Events 60
        [Probe]::mouse_event(256,0,0,1,0)
        Pump-Events 360
        Assert-Focus $peer.Handle
        if ([Probe]::FindWindow([IntPtr]::Zero,'OrbitDeck overlay') -eq [IntPtr]::Zero) {throw 'Expected non-activating overlay'}
        if ($cancel) {Send-TestKey 27}
        else { [Probe]::mouse_event(1,0,-160,0,0) }
        Pump-Events 700
        Assert-Focus $peer.Handle
        if ($cancel -and $keys.Count) {throw 'Escape leaked to receiver'}
    }
    Write-Output "Keep focus / Mouse 4 / Alt+1: $keys"
    if ($clicks -or "$keys" -ne '+18 +49 -49 -18') {throw 'Non-activating delivery failed'}
} finally {
    Stop-Deck
    if (Test-Path "$deck.error") {Get-Content "$deck.error"}
    $peer.Dispose()
    if ($original) { [System.Windows.Forms.Cursor]::Position=$original }
    if ([IO.File]::Exists($deck)) { [IO.File]::Delete($deck) }
    if ([IO.File]::Exists("$deck.bak")) { [IO.File]::Delete("$deck.bak") }
    [Environment]::SetEnvironmentVariable('ORBITDECK_TEST_ID',$null,'Process')
}
