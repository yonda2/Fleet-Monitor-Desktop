Fleet Monitor — обновления из GitHub Releases

Что подготовлено
• В программе появилась кнопка Update application.
• Проверка выполняется по запросу, обычная работа остаётся локальной.
• Новая версия скачивается как готовый установщик. Пересборка на компьютере
  пользователя не нужна. База находится отдельно и сохраняется.
• Перед запуском установщика проверяются размер, SHA-256 из GitHub API,
  название продукта и версия файла. Затем сохраняются черновик и резервная
  копия базы. Программа закрывается, обновляется и запускается автоматически.

Источник текущей сборки: https://github.com/yonda2/Fleet-Monitor-Desktop
В fleet-v1\UpdateSource.json уже записан yonda2/Fleet-Monitor-Desktop.
Новая версия определяется по опубликованному стабильному GitHub Release.
Наличие только исходников / коммита без Release не создаёт обновление.

Подготовленная структура репозитория:
.github\workflows\release.yml
fleet-v1\src\...
fleet-v1\Build.ps1
fleet-v1\UpdateSource.json
installer\...
Set-Version.ps1

Сборка вручную:
1. Проверить UpdateSource.json: {"Repository":"yonda2/Fleet-Monitor-Desktop"}.
2. При новой версии выполнить Set-Version.ps1 -Version 1.3.0.
3. Запустить installer\Build-Setup.ps1.
4. Создать GitHub Release с тегом v1.3.0 и приложить файл
   FleetMonitor-Setup-1.3.0.exe из installer\build.
   GitHub должен вернуть digest sha256 для этого вложения.

Автоматическая сборка на GitHub:
После размещения подготовленных исходников в репозитории отправьте новый
тег вида v1.3.0. Workflow собирает установщик на Windows, запускает проверки
и публикует Release с EXE и контрольной суммой. Адрес источника и номер версии
подставляются автоматически. Должны быть разрешены Actions и публикация Releases
для GITHUB_TOKEN. Токен не добавляется в установленную программу.
Повторно публиковать тот же тег / заменять существующий релиз workflow не будет:
при таком конфликте команда публикации завершится ошибкой. Выберите новую версию.

Канал рассчитан на публичные стабильные Releases. Закрытые репозитории,
GitHub Enterprise, предварительные версии и понижение версии не поддерживаются.
Проверка SHA-256 подтверждает соответствие файлу из указанного репозитория,
а не заменяет цифровую подпись издателя. Доверять нужно владельцу репозитория.

Автоматическая установка доступна для версии, установленной в стандартную
папку текущего пользователя. Переносимая версия может проверить наличие
обновления, но не переносит свою базу в другую папку автоматически.
Первый переход с версии 1.1 на 1.2 выполняется вручную установщиком 1.2:
в версии 1.1 ещё нет кнопки обновлений. Дальше кнопка проверяет новые Releases.

Проверки скачивания и ошибок включают имитацию ответов API и настоящий
собранный EXE. Проверки установки выполняются в отдельных тестовых папках.
Публикация требует GitHub-доступа на запись и разрешения на загрузку workflow.

Документация API:
https://docs.github.com/en/rest/releases/releases#get-the-latest-release
https://docs.github.com/en/rest/releases/assets


## Automatic publication from this chat

The attached main checkout is linked to yonda2/Fleet-Monitor-Desktop. Completed,
checked changes are committed and pushed to main. Every push automatically builds
and tests an installer, chooses the next patch version and publishes a stable
GitHub Release. No manual tag or release creation is required for ordinary changes.
An explicit newer vMAJOR.MINOR.PATCH tag remains available for a major/minor jump.
The workflow avoids publishing obsolete main commits when a newer run is pending.

Users install the current release once. Later, Update application downloads,
verifies and installs a newer release, then restarts. The database stays separate
from application files; any draft and a database backup are saved before updating.
