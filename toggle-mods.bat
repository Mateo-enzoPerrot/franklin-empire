@echo off
setlocal
rem Active / desactive les mods GTA V (Legacy) en renommant les chargeurs.
rem dinput8.dll           -> charge ScriptHookV et tous les .asi
rem ScriptHookVDotNet.asi -> charge les scripts .NET du dossier scripts\
rem args.txt              -> desactive BattlEye (a remettre pour GTA Online)
rem OpenIV.asi            -> charge le dossier mods\ (OpenIV)
cd /d "%~dp0"

tasklist /fi "imagename eq GTA5.exe" | find /i "GTA5.exe" >nul && (
  echo GTA5.exe tourne encore. Ferme le jeu puis relance ce script.
  pause & exit /b 1
)

if exist "dinput8.dll" (
  ren "dinput8.dll" "dinput8.dll.off" || goto :err
  if exist "ScriptHookVDotNet.asi" ren "ScriptHookVDotNet.asi" "ScriptHookVDotNet.asi.off" || goto :err
  if exist "args.txt" ren "args.txt" "args.txt.off" || goto :err
  if exist "OpenIV.asi" ren "OpenIV.asi" "OpenIV.asi.off" || goto :err
  echo.
  echo   MODS DESACTIVES  -  jeu vanilla, BattlEye reactive.
) else if exist "dinput8.dll.off" (
  ren "dinput8.dll.off" "dinput8.dll" || goto :err
  if exist "ScriptHookVDotNet.asi.off" ren "ScriptHookVDotNet.asi.off" "ScriptHookVDotNet.asi" || goto :err
  if exist "args.txt.off" ren "args.txt.off" "args.txt" || goto :err
  if exist "OpenIV.asi.off" ren "OpenIV.asi.off" "OpenIV.asi" || goto :err
  echo.
  echo   MODS ACTIVES  -  mode histoire uniquement, JAMAIS GTA Online.
) else (
  echo dinput8.dll introuvable : ScriptHookV n'est pas installe ici.
)
echo.
pause
exit /b 0

:err
echo Echec du renommage. Relance ce script en tant qu'administrateur.
pause
exit /b 1
