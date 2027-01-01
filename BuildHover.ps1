$dir="bin\HoverTestSettings";New-Item $dir -ItemType Directory -Force|Out-Null
$code=Get-Content src\Dock.cs -Raw
$from=$code.IndexOf("        Point CursorPos()")
$to=$code.IndexOf("        void Frame(object sender",$from)
$code=$code.Substring(0,$from)+"        internal Point ProbePoint; Point CursorPos(){return ProbePoint;}"+$code.Substring($to)
$code.Replace("            Bar.Remove();","            if(Bar!=null) Bar.Remove();") |Set-Content bin\HoverDock.cs
$files=(Get-ChildItem src\*.cs|Where-Object Name -ne "Dock.cs").FullName
$fw="$env:windir\Microsoft.NET\Framework64\v4.0.30319"
$refLine=(Get-Content build.bat | Where-Object {$_ -like 'set REFS=*'}).Substring(9).Replace('%WPF%',"$fw\WPF").Replace('%FW%',$fw).Replace('%WINDIR%',$env:windir).Replace('"','')
$refs=$refLine.Split(' ')
& "$fw\csc.exe" /nologo /optimize+ /target:exe /platform:anycpu /main:OpenDock.Probe /out:bin\CheckHover.exe /r:System.Windows.Forms.dll /r:"$fw\WPF\UIAutomationProvider.dll" @refs @files bin\HoverDock.cs CheckHover.cs |Where-Object {$_ -notmatch 'warning CS0618'}
