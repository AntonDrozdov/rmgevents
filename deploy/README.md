# Сборка и развёртывание

Backend и frontend используют один SemVer-тег из `deploy/.env`:

```text
APP_VERSION=1.5.0
```

Compose запускается с явным `--env-file deploy/.env`. Для `env_file.path` требуется Docker Compose 2.24 или новее. PostgreSQL и внешняя сеть `danetwork` должны существовать до запуска приложения.

## Настройка писем и регистрации гостей

Скопируйте `deploy/.env.smtp.example` в `env/.env.smtp`, заполните SMTP-сервер, порт, режим TLS, логин, пароль, отправителя и `Smtp__PublicBaseUrl` — существующий публичный адрес приложения без `/approve`. Персональные страницы открываются по `/approve/<personalcode>`.

Файл `.env.smtp` исключён из Git. Оба Compose-файла подключают его как необязательный `env_file`; после изменения пересоздайте backend. `transfer-images.cmd` передаёт файл вместе с конфигурацией за тот же SSH-сеанс и устанавливает права `600`. При отсутствии локального файла существующий серверный SMTP-файл сохраняется.

В интерфейсе создайте три шаблона по умолчанию и загрузите общий PDF-документ согласия на дашборде через «Общие настройки». До выполнения этих условий первоначальная отправка приглашений завершится понятной ошибкой. Успех SMTP означает принятие письма сервером, а не подтверждение доставки во входящие.

Подробнее — [сценарий приглашений](../docs/invitations.md). AIMode читает эту же полную инструкцию отдельным инструментом.

Проверки интерфейса выполняются из `frontend` командой `npm run test:ui` в установленном Chrome/Chromium. При нестандартном расположении задайте `CHROME_PATH`. Проверки используют подменённый API и не отправляют реальные письма. Backend-проверки используют отдельную временную БД и локальный тестовый SMTP.

## Настройка AIMode

Секреты Yandex AI Studio хранятся только в `env/.env.ai`, который исключён из Git и Docker-образов:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\deploy\setup-ai.ps1
```

Скрипт запрашивает ID каталога и API-ключ со скрытым вводом. Требуются области ключа `yc.ai.foundationModels.execute` и `yc.ai.models.viewer`. Модель в env не задаётся: пользователь выбирает её в AIMode из актуального Models API.

При переносе на сервер `transfer-images.cmd` передаёт локальный `env/.env.ai` по SSH в `/opt/rmgevents/env/.env.ai` и устанавливает права `600`. Файл передаётся отдельно от Docker-образов. Если локального файла нет, скрипт пропускает этот шаг. После обновления ключа пересоздайте контейнер backend, чтобы применить настройки.

## Полная локальная пересборка

Запускайте из корня репозитория:

```powershell
.\deploy\rebuild.ps1
.\deploy\rebuild.ps1 -Bump minor
.\deploy\rebuild.ps1 -Bump major
.\deploy\rebuild.ps1 -Bump none
```

Скрипт собирает и пересоздаёт оба контейнера, а затем сохраняет новую версию в `.env`. Предыдущие теги образов остаются доступными для отката.

## Только backend, frontend из консоли

Чтобы не запускать контейнер frontend:

```powershell
docker compose --env-file deploy/.env -f deploy/docker-compose.local.yml stop frontend
docker compose --env-file deploy/.env -f deploy/docker-compose.local.yml build corebackend
docker compose --env-file deploy/.env -f deploy/docker-compose.local.yml up -d --no-deps --force-recreate corebackend
```

Frontend запускается отдельно:

```powershell
cd frontend
npm.cmd install
npm.cmd run dev
```

Backend доступен на `http://localhost:5000`. Порт dev-сервера frontend выводит Vite; `/api` проксируется на локальный backend.

## Перенос образов на сервер

`transfer-images.cmd` получает список образов через `docker compose config --images` и выполняет перенос и проверки за один SSH-сеанс. При парольной авторизации пароль вводится один раз. Сначала передаётся небольшой архив с `docker-compose.yml`, `.env` и имеющимися файлами `.env.ai` и `.env.smtp`, затем поток образов поступает непосредственно в серверный `docker load`. Compose и `.env` устанавливаются в `/opt/rmgevents/deploy`, а файлы приложения `.env.ai` и `.env.smtp` — в `/opt/rmgevents/env` после загрузки и проверки образов. Для `.env.ai` задаются права `600`. Временные файлы конфигурации удаляются после завершения. После завершения скрипта контейнеры запускаются отдельной командой.

После проверки загруженных образов и установленного Compose скрипт очищает /opt/rmgevents. В deploy остаются только docker-compose.yml и .env, в env — только .env.ai и .env.smtp. Остальные файлы и вложенные каталоги удаляются. Существующие серверные env-файлы сохраняются, если соответствующих локальных файлов нет. При ошибке загрузки или проверки очистка не выполняется.

После загрузки образов на сервере:

```sh
cd /opt/rmgevents/deploy
docker compose --env-file .env -f docker-compose.yml up -d --no-build --pull never
```

Команда завершится ошибкой, если образ нужной версии не загружен. Переменная окружения `APP_VERSION` имеет приоритет над `.env`, поэтому перед запуском убедитесь, что в shell не осталось другого значения.

## Секреты production

Значения подключения к PostgreSQL, `Jwt__Key` и `Jwt__SidKey` в compose-файле должны быть заменены production-секретами средствами среды развёртывания. Не используйте локальные значения в публичном окружении и не фиксируйте реальные секреты в Git.

## Проверка

```powershell
docker compose --env-file deploy/.env -f deploy/docker-compose.local.yml ps -a
docker logs --tail 100 rmgevents-corebackend
```

Проверьте вход, список мероприятий, миграции backend и AIMode. Если frontend работает из консоли, контейнер `rmgevents-frontend` должен оставаться в состоянии `Exited`.

Архитектура хранения разделена на guests и event_guests. Перед обновлением production сделайте резервную копию PostgreSQL; подробности переноса и ограничения отката — в docs/guest-storage.md. Миграция автоматически не объединяет людей по контактам.
