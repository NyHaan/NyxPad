@echo off
rem Compila DualSense.exe con el compilador que ya trae Windows.
cd /d "%~dp0"
set F=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319
"%F%\csc.exe" /nologo /codepage:65001 /optimize+ /platform:x64 /target:winexe /out:..\DualSense.exe /win32icon:icono.ico /resource:Ventana.xaml,Ventana.xaml /resource:letras.txt,letras.txt /resource:manos.bin,manos.bin /resource:espinas.png,espinas.png /lib:"%F%\WPF" /r:PresentationFramework.dll,PresentationCore.dll,WindowsBase.dll,System.Xaml.dll,System.Management.dll,System.Windows.Forms.dll,System.Drawing.dll Mando.cs Sistema.cs Bateria.cs Micro.cs Nucleo.cs Ornamentos.cs Dibujo.cs Postura.cs App.cs
