param([Parameter(Mandatory=$true)][string]$Output)
$ErrorActionPreference='Stop'
Add-Type -AssemblyName PresentationFramework,PresentationCore,WindowsBase
$exe=(Resolve-Path "$PSScriptRoot/../OrbitDeck.exe").Path
$hash=(Get-FileHash $exe).Hash
if ($hash -ne (Get-FileHash "$PSScriptRoot/../demo/OrbitDeck.exe").Hash -or
    "$hash  OrbitDeck.exe" -ne (Get-Content "$PSScriptRoot/../demo/SHA256SUMS" -Raw).Trim()) {throw 'Packaged executables or checksum differ'}
$assembly=[Reflection.Assembly]::LoadFrom($exe)
$profile=[OrbitDeck.Profile]::Sample()
$profile.Items[4].Tint='#FFFFFF'
$profile.Items[4].Background='#E52845'
$profile.Items[1].Key=[OrbitDeck.Binding]::new(73,4)
$profile.Items[1].Key.Extra.Add(49)
$profile.Items[3].Key=[OrbitDeck.Binding]::new(74)
$profile.Items[3].Key.Extra.Add(71)
$profile.Items[3].Key.Extra.Add(72)
$profile=$profile.Clone()
$profile.Validate()
if ($profile.Items[1].Caption -ne 'Shift+I+1' -or $profile.Items[3].Caption -ne 'J+G+H') {throw 'Chord serialization'}
$order=$assembly.GetType('OrbitDeck.Native').GetMethod('PressOrder',[Reflection.BindingFlags]'Static,NonPublic')
if (($order.Invoke($null,@($profile.Items[1].Key)) -join ',') -ne '16,73,49') {throw 'Wrong Shift+I+1 order'}
if (($order.Invoke($null,@($profile.Items[3].Key)) -join ',') -ne '74,71,72') {throw 'Wrong J+G+H order'}
Write-Output 'Shift+I+1 and J+G+H round trip and press order passed'

# Run the same press / hold / release logic with a local sink instead of the user's desktop.
Add-Type @'
using System;
using System.Collections.Generic;
using System.Reflection;
using System.Threading.Tasks;
public static class ChordProbe {
    public static string Play(Assembly app, object chord, int accepted) {
        var events = new List<int>();
        Func<int[],bool,int> sink = (keys,up) => {
            int count = up ? keys.Length : Math.Min(keys.Length,accepted);
            for (int i=0;i<count;i++) events.Add(up ? -keys[i] : keys[i]);
            return count;
        };
        var method = app.GetType("OrbitDeck.Native").GetMethod("Play",BindingFlags.Static|BindingFlags.NonPublic);
        var ok = ((Task<bool>)method.Invoke(null,new object[]{chord,sink})).GetAwaiter().GetResult();
        return ok + ":" + string.Join(",",events);
    }
}
'@
if ([ChordProbe]::Play($assembly,$profile.Items[1].Key,3) -ne 'True:16,73,49,-49,-73,-16') {throw 'Shift+I+1 release'}
if ([ChordProbe]::Play($assembly,$profile.Items[3].Key,3) -ne 'True:74,71,72,-72,-71,-74') {throw 'J+G+H release'}
if ([ChordProbe]::Play($assembly,$profile.Items[3].Key,2) -ne 'False:74,71,-71,-74') {throw 'Partial release'}
Write-Output 'Both chords held and released in reverse order; partial-send cleanup passed (local sink)'
function Save-Layout($element,$width,$height,$name) {
    $element.Measure([Windows.Size]::new($width,$height))
    $element.Arrange([Windows.Rect]::new(0,0,$width,$height))
    $element.UpdateLayout()
    $bmp=[Windows.Media.Imaging.RenderTargetBitmap]::new($width,$height,96,96,[Windows.Media.PixelFormats]::Pbgra32)
    $bmp.Render($element)
    $png=[Windows.Media.Imaging.PngBitmapEncoder]::new()
    $png.Frames.Add([Windows.Media.Imaging.BitmapFrame]::Create($bmp))
    $stream=[IO.File]::Create((Join-Path $Output "$name.png"))
    try { $png.Save($stream) } finally { $stream.Dispose() }
}
$face=[Activator]::CreateInstance($assembly.GetType('OrbitDeck.DeckFace'))
$face.StyleSet=$profile
$face.Items=$profile.Items
foreach ($shape in 'Wheel','Grid','Stack') {
    $profile.Shape=$shape
    $face.Selected=1
    $face.InvalidateVisual()
    Save-Layout $face 500 500 "layout-$shape"
    $hits=@{}
    for ($x=0;$x -lt 500;$x+=12) {
        for ($y=0;$y -lt 500;$y+=12) {
            $i=$face.Hit([Windows.Point]::new($x,$y))
            if ($i -ge 0) { $hits[$i]=1 }
        }
    }
    if ($hits.Count -ne $profile.Items.Count) {throw "Unreachable item on $shape"}
    Write-Output "$shape all $($hits.Count) reachable"
}
$profile.Shape='Wheel'
$library=[OrbitDeck.DeckLibrary]::new()
$library.Current.Menu=$profile
$editor=[Activator]::CreateInstance($assembly.GetType('OrbitDeck.Editor'),@($library,$null,$null))
$flags=[Reflection.BindingFlags]'Instance,NonPublic'
function Show-Page($name) {
    Save-Layout $editor.Content 1088 750 "layout-$name"
}
Show-Page 'menu'
$editor.GetType().GetMethod('Edit',$flags).Invoke($editor,@($profile.Items[4]))
Show-Page 'entry'
$editor.GetType().GetField('recorder',$flags).SetValue($editor,[Windows.Controls.Button]::new())
$extend=$editor.GetType().GetMethod('ExtendChord',$flags)
foreach ($vk in 74,71,71,72) { [void]$extend.Invoke($editor,@($vk,0)) }
if ($editor.GetType().GetField('chord',$flags).GetValue($editor).ToString() -ne 'J+G+H') {throw 'Recording failed'}
$editor.GetType().GetField('chord',$flags).SetValue($editor,$null)
foreach ($vk in 73,49) { [void]$extend.Invoke($editor,@($vk,4)) }
if ($editor.GetType().GetField('chord',$flags).GetValue($editor).ToString() -ne 'Shift+I+1') {throw 'Modifier recording failed'}
Write-Output 'Editor chord assembly and repeated-key filtering passed'
foreach ($tab in 1,2,3) {
    $editor.GetType().GetField('tab',$flags).SetValue($editor,$tab)
    $editor.GetType().GetMethod('Refresh',$flags).Invoke($editor,$null)
    Show-Page "tab$tab"
}
Write-Output 'Settings views rendered'
$editor.GetType().GetMethod('AddMenu',$flags).Invoke($editor,@($true))
$library.Current.Name='Work'
$library.Current.Menu.Items[0].Name='Search'
$library.Current.Menu.Shape='Grid'
$library.Current.Menu.Open.Code=120
$savePath=Join-Path $Output ("menus-"+[guid]::NewGuid()+".json")
try {
    $library.Save($savePath)
    $loaded=[OrbitDeck.DeckLibrary]::Load($savePath)
    if ($loaded.Current.Name -ne 'Work' -or $loaded.Current.Menu.Open.Code -ne 120 -or
        $loaded.Decks[0].Menu.Items[0].Name -ne 'Map' -or $loaded.Decks[0].Menu.Shape -ne 'Wheel') {throw 'Menu data leaked'}
    $editor.GetType().GetMethod('SelectMenu',$flags).Invoke($editor,@(0))
    Show-Page 'menus'
    if ($editor.DeckName -ne 'Default') {throw 'Switch failed'}
    Write-Output 'Duplicate, edit, switch, save, reload and menu independence passed'
} finally {
    if (Test-Path $savePath) {[IO.File]::Delete($savePath)}
}

$overlayType=$assembly.GetType('OrbitDeck.Overlay')
$result=[Action[OrbitDeck.Entry,bool]]{param($item,$restore) $script:selected=$item}
function New-Overlay {
    $window=[Activator]::CreateInstance($overlayType,@($profile,$true,$result))
    $window.Width=900
    $window.Height=800
    $box=$window.FindName('Box')
    $box.Height=660
    $box.Width=560
    $window.Measure([Windows.Size]::new(900,800))
    $window.Arrange([Windows.Rect]::new(0,0,900,800))
    $overlayType.GetField('ready',$flags).SetValue($window,$true)
    [void]$overlayType.GetMethod('Level',$flags).Invoke($window,$null)
    return $window
}
$overlay=New-Overlay
1..3 | ForEach-Object { $overlay.Step(1) }
$overlay.MouseReleased(1,0)
if ($overlay.FindName('Face').Level -ne 'Squad') {throw 'Expected Squad'}
$overlay.MouseReleased(2,0)
if ($overlay.FindName('Face').Level -ne 'Main menu') {throw 'Expected parent'}
$overlay.Step(1)
$overlay.Step(1)
$overlay.MouseReleased(1,0)
if ($script:selected.Caption -ne 'Shift+I+1') {throw 'Wrong selection'}
$profile.OpenFolder='Hover'
$overlay=New-Overlay
$overlay.Motion(160,0)
$overlayType.GetMethod('ProcessMotion',$flags).Invoke($overlay,$null)
if (!$overlayType.GetField('hover',$flags).GetValue($overlay).IsRunning) {throw 'Expected hover timer'}
$overlay.Step(1)
if ($overlayType.GetField('hover',$flags).GetValue($overlay).IsRunning) {throw 'Stale hover timer'}
$overlay.Finish($null,$false)
if ($script:selected) {throw 'Expected no command'}
Write-Output 'Nested navigation, back, selection, hover arming and cancellation passed'

# Exercise the actual tray item callbacks without displaying a window or sending input.
$env:ORBITDECK_TEST_ID=[guid]::NewGuid().ToString()
$tempFile=Join-Path ([IO.Path]::GetTempPath()) "OrbitDeck-$env:ORBITDECK_TEST_ID/deck.json"
$appType=$assembly.GetType('OrbitDeck.App')
$app=[Activator]::CreateInstance($appType,$true)
try {
    $library.Decks[0].Menu.Open=[OrbitDeck.Binding]::new(134,6)
    $library.Decks[1].Menu.Open=[OrbitDeck.Binding]::new(135,6)
    $appType.GetField('library',$flags).SetValue($app,$library)
    $appType.GetMethod('TrayText',$flags).Invoke($app,$null)
    $switcher=$appType.GetField('switcher',$flags).GetValue($app)
    foreach ($index in 1,0) {
        $switcher.DropDownItems[$index].PerformClick()
        $read=[OrbitDeck.DeckLibrary]::Load($tempFile)
        if ($read.Active -ne $index -or !$switcher.DropDownItems[$index].Checked) {throw 'Tray selection failed'}
        if (!$appType.GetField('registered',$flags).GetValue($app)) {throw 'Hotkey not active after switch'}
    }
    Write-Output 'Tray selection, shortcut registration and persistence passed'
} finally {
    $appType.GetMethod('Disarm',$flags).Invoke($app,$null)
    $appType.GetField('tray',$flags).GetValue($app).Dispose()
    $appType.GetField('sink',$flags).GetValue($app).Dispose()
    foreach ($file in $tempFile,"$tempFile.bak") { if (Test-Path $file) {[IO.File]::Delete($file)} }
    [Environment]::SetEnvironmentVariable('ORBITDECK_TEST_ID',$null,'Process')
}
