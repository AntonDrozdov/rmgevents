@echo off
setlocal EnableExtensions EnableDelayedExpansion

set "REMOTE_HOST=root@45.12.237.102"
set "REMOTE_DIR=/opt/rmgevents"
set "APP_VERSION="
for /f "usebackq tokens=1,2 delims==" %%A in ("%~dp0.env") do if "%%A"=="APP_VERSION" set "APP_VERSION=%%B"
if not defined APP_VERSION goto :error

set "COMPOSE_FILE=%~dp0docker-compose.yml"
set "ENV_FILE=%~dp0.env"
set "AI_ENV_FILE=%~dp0..\env\.env.ai"
set "SMTP_ENV_FILE=%~dp0..\env\.env.smtp"
if not exist "%COMPOSE_FILE%" goto :error
set "CONFIG_ARCHIVE=%TEMP%\rmgevents-config-%RANDOM%-%RANDOM%.tar"
set "CONFIG_FILES=deploy/docker-compose.yml deploy/.env"
if exist "%AI_ENV_FILE%" set "CONFIG_FILES=%CONFIG_FILES% env/.env.ai"
if exist "%SMTP_ENV_FILE%" set "CONFIG_FILES=%CONFIG_FILES% env/.env.smtp"

echo Reading image versions from Compose for %APP_VERSION%...
set "IMAGES="
for /f "usebackq delims=" %%I in (`docker compose --env-file "%ENV_FILE%" -f "%COMPOSE_FILE%" config --images`) do set "IMAGES=!IMAGES! %%I"
if not defined IMAGES goto :error

echo Checking images:!IMAGES!
docker image inspect !IMAGES! >nul
if errorlevel 1 goto :error

echo Preparing server configuration...
tar -cf "%CONFIG_ARCHIVE%" -C "%~dp0.." %CONFIG_FILES%
if errorlevel 1 goto :error
for %%F in ("%CONFIG_ARCHIVE%") do set "CONFIG_SIZE=%%~zF"

rem Read exactly the configuration archive bytes before Docker consumes the image stream.
rem The temporary server directory protects secrets until their final permissions are set.
set "REMOTE_COMMAND=set -e; umask 077; mkdir -p %REMOTE_DIR%; test $(readlink -f %REMOTE_DIR%) = /opt/rmgevents; if test -L %REMOTE_DIR%/env; then exit 1; fi; if test -L %REMOTE_DIR%/deploy; then exit 1; fi; work=$(mktemp -d %REMOTE_DIR%/.transfer.XXXXXX);"
set "REMOTE_COMMAND=%REMOTE_COMMAND% trap 'rm -f $work/config.tar $work/deploy/docker-compose.yml $work/deploy/.env $work/env/.env.ai $work/env/.env.smtp; if [ -d $work/env ]; then rmdir $work/env; fi; if [ -d $work/deploy ]; then rmdir $work/deploy; fi; rmdir $work' EXIT;"
set "REMOTE_COMMAND=%REMOTE_COMMAND% dd bs=1 count=%CONFIG_SIZE% of=$work/config.tar 2>/dev/null; tar -xf $work/config.tar -C $work;"
set "REMOTE_COMMAND=%REMOTE_COMMAND% docker load; docker image inspect !IMAGES! > /dev/null;"
set "REMOTE_COMMAND=%REMOTE_COMMAND% mkdir -p %REMOTE_DIR%/deploy %REMOTE_DIR%/env; mv -f $work/deploy/docker-compose.yml %REMOTE_DIR%/deploy/docker-compose.yml; mv -f $work/deploy/.env %REMOTE_DIR%/deploy/.env;"
set "REMOTE_COMMAND=%REMOTE_COMMAND% if [ -f $work/env/.env.ai ]; then chmod 600 $work/env/.env.ai; mv -f $work/env/.env.ai %REMOTE_DIR%/env/.env.ai; elif [ -f %REMOTE_DIR%/.env.ai ]; then if [ -e %REMOTE_DIR%/env/.env.ai ]; then :; else install -m 600 %REMOTE_DIR%/.env.ai %REMOTE_DIR%/env/.env.ai; fi; fi;"
set "REMOTE_COMMAND=%REMOTE_COMMAND% if [ -f $work/env/.env.smtp ]; then chmod 600 $work/env/.env.smtp; mv -f $work/env/.env.smtp %REMOTE_DIR%/env/.env.smtp; elif [ -f %REMOTE_DIR%/.env.smtp ]; then if [ -e %REMOTE_DIR%/env/.env.smtp ]; then :; else install -m 600 %REMOTE_DIR%/.env.smtp %REMOTE_DIR%/env/.env.smtp; fi; fi;"
set "REMOTE_COMMAND=%REMOTE_COMMAND% cd %REMOTE_DIR%/deploy; env -u APP_VERSION docker compose --env-file .env -f docker-compose.yml config --images;"
rem Remove obsolete deployment files only after images and installed configuration pass validation.
set "REMOTE_COMMAND=%REMOTE_COMMAND% find %REMOTE_DIR%/deploy -mindepth 1 -maxdepth 1 -not -name docker-compose.yml -not -name .env -exec rm -rf -- {} +;"
set "REMOTE_COMMAND=%REMOTE_COMMAND% find %REMOTE_DIR%/env -mindepth 1 -maxdepth 1 -not -name .env.ai -not -name .env.smtp -exec rm -rf -- {} +;"
set "REMOTE_COMMAND=%REMOTE_COMMAND% find %REMOTE_DIR% -mindepth 1 -maxdepth 1 -not -name deploy -not -name env -not -path $work -exec rm -rf -- {} +"

echo Transferring configuration and images over one SSH connection...
rem CMD reparses pipeline blocks in a child shell with delayed expansion disabled.
rem Expand the image list before that child shell is started.
(type "%CONFIG_ARCHIVE%" & docker save %IMAGES%) | ssh %REMOTE_HOST% "%REMOTE_COMMAND%"
if errorlevel 1 goto :error
del /q "%CONFIG_ARCHIVE%"

echo.
echo ========================================
echo Images and server configuration for %APP_VERSION% transferred successfully.
echo Remote directory: %REMOTE_DIR%
echo Containers were not restarted.
echo Start with: cd %REMOTE_DIR%/deploy ^&^& docker compose --env-file .env up -d --no-build --pull never
echo ========================================
echo.
pause
exit /b 0

:error
if defined CONFIG_ARCHIVE if exist "%CONFIG_ARCHIVE%" del /q "%CONFIG_ARCHIVE%"
echo.
echo ========================================
echo Transfer failed. Check the output above.
echo ========================================
echo.
pause
exit /b 1
