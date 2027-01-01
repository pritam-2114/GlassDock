$fw="$env:windir\Microsoft.NET\Framework64\v4.0.30319"
$refLine=(Get-Content build.bat | Where-Object {$_ -like 'set REFS=*'}).Substring(9).Replace('%WPF%',"$fw\WPF").Replace('%FW%',$fw).Replace('%WINDIR%',$env:windir).Replace('"','')
$refs=$refLine.Split(' ')
& "$fw\csc.exe" /nologo /optimize+ /target:exe /platform:anycpu /main:OpenDock.Probe /out:bin\CheckToggle.exe /r:System.Windows.Forms.dll /r:"$fw\WPF\UIAutomationProvider.dll" @refs 'src\*.cs' CheckToggle.cs |Where-Object {$_ -notmatch 'warning CS0618'}
