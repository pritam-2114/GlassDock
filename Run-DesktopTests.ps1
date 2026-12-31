$fw="$env:windir\Microsoft.NET\Framework64\v4.0.30319"
$refLine=(Get-Content build.bat | Where-Object {$_ -like 'set REFS=*'}).Substring(9).Replace('%WPF%',"$fw\WPF").Replace('%FW%',$fw).Replace('%WINDIR%',$env:windir).Replace('"','')
$refs=$refLine.Split(' ')
& "$fw\csc.exe" /nologo /optimize+ /target:exe /platform:anycpu /main:OpenDock.DesktopTests /out:bin\DesktopTests.exe /r:"$fw\WPF\UIAutomationProvider.dll" @refs 'src\*.cs' DesktopTests.cs |Where-Object {$_ -notmatch 'warning CS0618'}
if ($LASTEXITCODE -eq 0){& .\bin\DesktopTests.exe}
