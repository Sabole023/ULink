# Drives the real app in --demo mode with real mouse clicks and checks what it saved.
param([string]$Out = "out", [switch]$Print)
Add-Type -AssemblyName System.Windows.Forms, System.Drawing
Add-Type 'using System;using System.Runtime.InteropServices;using System.Collections.Generic;public class U{
public delegate bool P(IntPtr h,IntPtr l);[DllImport("user32.dll")]static extern bool EnumWindows(P p,IntPtr l);[DllImport("user32.dll")]static extern int GetWindowThreadProcessId(IntPtr h,out int p);
[DllImport("user32.dll")]static extern bool IsWindowVisible(IntPtr h);[DllImport("user32.dll")]static extern bool GetWindowRect(IntPtr h,int[] r);
[DllImport("user32.dll")]public static extern void mouse_event(int f,int x,int y,int d,int e);[DllImport("user32.dll")]public static extern bool SetProcessDPIAware();
public static int[][] Windows(int pid){var l=new List<int[]>();EnumWindows((h,x)=>{int p;GetWindowThreadProcessId(h,out p);if(p==pid&&IsWindowVisible(h)){var r=new int[4];GetWindowRect(h,r);if(r[2]-r[0]>20)l.Add(r);}return true;},IntPtr.Zero);return l.ToArray();}}'
[void][U]::SetProcessDPIAware()
$cfg = "$env:APPDATA\ULink\settings.txt"; Remove-Item $cfg -ErrorAction SilentlyContinue
$p = Start-Process .\ULink.exe -ArgumentList '--demo' -PassThru; Start-Sleep 6
function Panel { foreach ($w in [U]::Windows($p.Id)) { if (($w[3] - $w[1]) -gt 300) { return ,$w } } }
function Bar { foreach ($w in [U]::Windows($p.Id)) { if (($w[3] - $w[1]) -lt 100) { return ,$w } } }
function Click($x, $y) { [System.Windows.Forms.Cursor]::Position = New-Object System.Drawing.Point $x, $y; Start-Sleep -Milliseconds 400; [U]::mouse_event(2,0,0,0,0); [U]::mouse_event(4,0,0,0,0); Start-Sleep -Milliseconds 900 }
function ClickPanel($x, $y) { $w = Panel; if (!$w) { throw "panel is not open" }; Click ($w[0] + 16 + $x) ($w[1] + 16 + $y) }
function Shot($n) {
  $b = [System.Windows.Forms.Screen]::PrimaryScreen.Bounds; $i = New-Object System.Drawing.Bitmap $b.Width, $b.Height
  [System.Drawing.Graphics]::FromImage($i).CopyFromScreen(0, 0, 0, 0, $i.Size); $i.Save("$pwd\$Out\ui-$n.png")
  if ($Print) { $c = $i.Clone((New-Object System.Drawing.Rectangle ($b.Width - 640), 0, 640, $b.Height), $i.PixelFormat); $m = New-Object IO.MemoryStream; $c.Save($m, [System.Drawing.Imaging.ImageFormat]::Jpeg); $s = [Convert]::ToBase64String($m.ToArray()); for ($k = 0; $k -lt $s.Length; $k += 4000) { "@@$n " + $s.Substring($k, [Math]::Min(4000, $s.Length - $k)) } }
}
function Check($ok, $what) { if ($ok) { "ok    $what" } else { "FAIL  $what"; $script:bad = 1 } }
$bad = 0
$w = Bar; Check $w "read-out on the taskbar"; Click (($w[0] + $w[2]) / 2) (($w[1] + $w[3]) / 2)
Check (Panel) "panel opens"; Shot home
ClickPanel 170 600; Check ((Get-Content $cfg) -contains 'group.wireless=1') "group opens"; ClickPanel 170 600; Check ((Get-Content $cfg) -contains 'group.wireless=0') "group closes"
ClickPanel 286 512; Check ((Get-Content $cfg) -contains 'pin=d2') "headset pinned"; Shot pinned
ClickPanel 91 660; ClickPanel 274 90; Check ((Get-Content $cfg) -contains 'lang=vi') "language switched"; Shot settings
$run = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'
function Startup { (Get-ItemProperty $run -ErrorAction SilentlyContinue).ULink }
ClickPanel 290 282; Check (Startup) "startup switch on"
ClickPanel 290 282; Check (!(Startup) -and (Get-Content $cfg) -contains 'autostart=0') "startup switch off"
ClickPanel 290 330; Check ((Get-Content $cfg) -contains 'autoupdate=0') "update switch off"; ClickPanel 290 330
ClickPanel 278 31; Start-Sleep 5; Shot refresh; if ((Get-Content $cfg) -match '^update\.last=') { 'ok    refresh asks GitHub' } else { 'warn  GitHub did not answer the refresh' }
ClickPanel 30 31; ClickPanel 200 380; Shot temperature
ClickPanel 248 342; ClickPanel 170 398; Check (@((Get-Content $cfg) -match '^cal\.t1\.d1=').Count -eq 1) "temperature saved"
ClickPanel 312 31; Check (!(Panel)) "panel closes"

# A stand-in for the taskbar Windows puts on a second display.
Add-Type 'using System;using System.Runtime.InteropServices;public class F{
[StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]struct C{public uint s;public IntPtr p;public int a,b;public IntPtr i,ic,cu,br;public string m,n;}
[DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern ushort RegisterClassW(ref C c);[DllImport("kernel32.dll",CharSet=CharSet.Unicode)]static extern IntPtr GetModuleHandleW(string n);[DllImport("kernel32.dll")]static extern IntPtr GetProcAddress(IntPtr h,string n);
[DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern IntPtr CreateWindowExW(int e,string c,string t,uint s,int x,int y,int w,int h,IntPtr p,IntPtr m,IntPtr i,IntPtr l);[DllImport("user32.dll")]public static extern bool DestroyWindow(IntPtr h);
public static IntPtr Make(){var c=new C{p=GetProcAddress(GetModuleHandleW("user32.dll"),"DefWindowProcW"),n="Shell_SecondaryTrayWnd",br=(IntPtr)6};RegisterClassW(ref c);return CreateWindowExW(0x08000088,"Shell_SecondaryTrayWnd","",0x90000000,0,100,600,48,IntPtr.Zero,IntPtr.Zero,IntPtr.Zero,IntPtr.Zero);}}'
function Second { foreach ($w in [U]::Windows($p.Id)) { if (($w[3] - $w[1]) -lt 100 -and $w[1] -eq 100) { return ,$w } } }
$f = [F]::Make(); Start-Sleep 1
$w = Bar; Click (($w[0] + $w[2]) / 2) (($w[1] + $w[3]) / 2); ClickPanel 91 660; ClickPanel 290 186; ClickPanel 290 186
$w = Second; Check $w "read-out on the second taskbar"; Check ((@([U]::Windows($p.Id) | ? { $_[3] - $_[1] -lt 100 })).Count -eq 2) "still on the main taskbar too"
Click (($w[0] + $w[2]) / 2) 124; Check (Panel) "second taskbar opens the panel"; Shot second
ClickPanel 91 660; ClickPanel 290 186; Check (!(Second)) "every-display switch off"; ClickPanel 290 186; Check (Second) "every-display switch on"
[void][F]::DestroyWindow($f); ClickPanel 290 234; ClickPanel 290 234; Check (!(Second)) "goes away with the display"
ClickPanel 312 31
$w = Bar; Click (($w[0] + $w[2]) / 2) (($w[1] + $w[3]) / 2); ClickPanel 253 660; Start-Sleep 2; Check $p.HasExited "exit works"
if (!$p.HasExited) { Stop-Process $p }
function Live { $q = Start-Process .\ULink.exe -PassThru; Start-Sleep 5; Stop-Process $q; Start-Sleep 1 }
Live; Check (!(Startup)) "stays off after a restart"
Remove-Item $cfg; Live; Check ((Startup) -eq "`"$pwd\ULink.exe`"") "on by default for a new user"
if (Test-Path "$env:APPDATA\ULink\error.log") { Get-Content "$env:APPDATA\ULink\error.log"; $bad = 1 }
exit $bad
