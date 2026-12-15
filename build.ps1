$ErrorActionPreference='Stop'
Set-Location $PSScriptRoot
New-Item -ItemType Directory -Force bin | Out-Null
& "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /win32manifest:app.manifest /target:winexe /platform:x64 /optimize+ /codepage:65001 /out:bin\MiddleClickMove.exe MiddleClickMove.cs Startup.cs TrayMenu.cs
if($LASTEXITCODE){throw 'Build failed'}
Get-Item bin\MiddleClickMove.exe | Select-Object FullName,Length
