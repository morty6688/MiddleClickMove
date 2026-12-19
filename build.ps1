$ErrorActionPreference='Stop'
Set-Location $PSScriptRoot
New-Item -ItemType Directory -Force bin | Out-Null
$version = [version]([xml](Get-Content app.manifest -Raw)).assembly.assemblyIdentity.version
'[assembly: System.Reflection.AssemblyVersion("{0}")]' -f $version | Set-Content bin\Version.cs -Encoding ascii
& "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /win32manifest:app.manifest /target:winexe /platform:x64 /optimize+ /codepage:65001 /out:bin\MiddleClickMove.exe MiddleClickMove.cs HookMonitor.cs Startup.cs TrayMenu.cs bin\Version.cs
if($LASTEXITCODE){throw 'Build failed'}
Get-Item bin\MiddleClickMove.exe | Select-Object FullName,Length
