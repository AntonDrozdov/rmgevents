@echo off
setlocal EnableExtensions EnableDelayedExpansion

set "REMOTE_HOST=root@45.12.237.102"
set "REMOTE_DIR=/opt/rmgevents"
set "APP_VERSION="
for /f "usebackq tokens=1,2 delims==" %%A in ("%~dp0.env") do if "%%A"=="APP_VERSION" set "APP_VERSION=%%B"
if not defined APP_VERSION goto :error

set "COMPOSE_FILE=%~dp0docker-compose.yml"
set "ENV_FILE=%~dp0.env"
set "AI_ENV_FILE=%~dp0.env.ai"
set "SMTP_ENV_FILE=%~dp0.env.smtp"
if not exist "%COMPOSE_FILE%" goto :error
set "CONFIG_ARCHIVE=%TEMP%\rmgevents-config-%RANDOM%-%RANDOM%.tar"
set "CONFIG_FILES=docker-compose.yml .env"
if exist "%AI_ENV_FILE%" set "CONFIG_FILES=%CONFIG_FILES% .env.ai"
if exist "%SMTP_ENV_FILE%" set "CONFIG_FILES=%CONFIG_FILES% .env.smtp"

echo Reading image versions from Compose for %APP_VERSION%...
set "IMAGES="
for /f "usebackq delims=" %%I in (`docker compose --env-file "%ENV_FILE%" -f "%COMPOSE_FILE%" config --images`) do set "IMAGES=!IMAGES! %%I"
if not defined IMAGES goto :error

echo Checking images:!IMAGES!
docker image inspect !IMAGES! >nul
if errorlevel 1 goto :error

echo Preparing server configuration...
tar -cf "%CONFIG_ARCHIVE%" -C "%~dp0." %CONFIG_FILES%
if errorlevel 1 goto :error
for %%F in ("%CONFIG_ARCHIVE%") do set "CONFIG_SIZE=%%~zF"

rem Read exactly the configuration archive bytes before Docker consumes the image stream.
rem The temporary server directory protects secrets until their final permissions are set.
set "REMOTE_COMMAND=set -e; umask 077; mkdir -p %REMOTE_DIR%; work=$(mktemp -d %REMOTE_DIR%/.transfer.XXXXXX);"
set "REMOTE_COMMAND=%REMOTE_COMMAND% trap 'rm -f $work/config.tar $work/docker-compose.yml $work/.env $work/.env.ai $work/.env.smtp; rmdir $work' EXIT;"
set "REMOTE_COMMAND=%REMOTE_COMMAND% dd bs=1 count=%CONFIG_SIZE% of=$work/config.tar 2>/dev/null; tar -xf $work/config.tar -C $work;"
set "REMOTE_COMMAND=%REMOTE_COMMAND% docker load; docker image inspect !IMAGES! > /dev/null;"
set "REMOTE_COMMAND=%REMOTE_COMMAND% mv -f $work/docker-compose.yml %REMOTE_DIR%/docker-compose.yml; mv -f $work/.env %REMOTE_DIR%/.env;"
set "REMOTE_COMMAND=%REMOTE_COMMAND% if [ -f $work/.env.ai ]; then chmod 600 $work/.env.ai; mv -f $work/.env.ai %REMOTE_DIR%/.env.ai; fi;"
set "REMOTE_COMMAND=%REMOTE_COMMAND% if [ -f $work/.env.smtp ]; then chmod 600 $work/.env.smtp; mv -f $work/.env.smtp %REMOTE_DIR%/.env.smtp; fi;"
set "REMOTE_COMMAND=%REMOTE_COMMAND% cd %REMOTE_DIR%; env -u APP_VERSION docker compose --env-file .env -f docker-compose.yml config --images"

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
echo Start with: cd %REMOTE_DIR% ^&^& docker compose --env-file .env up -d --no-build --pull never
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
