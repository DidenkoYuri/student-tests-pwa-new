# Ручная публикация на VPS

## Swagger UI

В файле `/opt/student-tests-pwa/.env` на VPS задайте два значения
перед запуском API. Используйте отдельный длинный случайный пароль.
Не добавляйте этот файл в Git.

```dotenv
SWAGGER_USERNAME=swagger
SWAGGER_PASSWORD=ЗАМЕНИТЕ_НА_СЛУЧАЙНЫЙ_ПАРОЛЬ
```

Для генерации пароля на VPS можно выполнить `openssl rand -hex 24`.
После загрузки новой версии образа и compose-файла пересоздайте API
через `docker compose -p student-tests-prod -f compose.production.yml up -d api`.
Браузер запросит логин и пароль при открытии Swagger. Передайте их коллеге
по защищённому каналу. Без настроенных переменных в production документация
отключена. В режиме Development без переменных она доступна локально.

В списке Servers доступны `https://profpractica.ru` и
`http://localhost:5080`. Второй адрес работает на компьютере, где запущен API.
Пароль документации защищает UI и JSON. Для защищённых методов API
по-прежнему требуется авторизация приложения.

После публикации API и веб-сборки интерфейс доступен по адресу
`https://profpractica.ru/swagger/`. Описание OpenAPI находится по адресу
`https://profpractica.ru/api/swagger/v1/swagger.json`. Nginx должен передавать
`/api/` на API, а веб-сборку выдавать из корня сайта. Для локального API
Swagger UI открывается по адресу `http://localhost:5080/api/swagger/`.

## Ссылки на мобильное приложение

Перед сборкой укажите адреса загрузки в локальном `.env.local` в корне проекта.

```text
VITE_ANDROID_DOWNLOAD_URL=https://profpractica.ru/downloads/app.apk
VITE_IOS_DOWNLOAD_URL=
```

Это пример адреса APK. Укажите фактический HTTPS-адрес файла после его размещения. Пустая ссылка отображается как «Скоро». Для iOS укажите ссылку на доступную установку, когда она появится. Затем выполните `npm run build` и опубликуйте `dist` обычным способом. APK нужно разместить по указанному адресу отдельно.

## Android Autofill

Файл `public/.well-known/assetlinks.json` содержит пакет Android и SHA-256 сертификата подписи APK. При смене ключа подписи обновите отпечаток. Для выдачи файла добавьте в HTTPS-блок Nginx точный маршрут.

```nginx
location = /.well-known/assetlinks.json {
    default_type application/json;
    try_files $uri =404;
}
```

После сборки передайте файл на VPS из PowerShell.

```powershell
scp .\dist\.well-known\assetlinks.json root@179.66.185.66:/var/www/student-tests-pwa-new/.well-known/
```

На VPS выполните `nginx -t && systemctl reload nginx`, затем `curl -i https://profpractica.ru/.well-known/assetlinks.json`. Ожидается HTTP 200 и JSON.

## AASA для iOS

Файл `public/.well-known/apple-app-site-association` копируется Vite в `dist/.well-known/`. Пока список `webcredentials.apps` пуст. Для подключения iOS добавьте туда идентификатор приложения в формате `AppIDPrefix.BundleID`, полученный от разработчика iOS. В приложении нужен Associated Domains `webcredentials:profpractica.ru`.

При ручной отправке сборки убедитесь, что скрытая папка `.well-known` тоже передана. Например, из корня проекта в PowerShell:

```powershell
ssh root@179.66.185.66 "mkdir -p /var/www/student-tests-pwa-new/.well-known"
scp .\dist\.well-known\apple-app-site-association root@179.66.185.66:/var/www/student-tests-pwa-new/.well-known/
```

В HTTPS-блок Nginx для `profpractica.ru` добавьте точный location, чтобы общий запрет доступа к скрытым файлам не мешал выдаче AASA.

```nginx
location = /.well-known/apple-app-site-association {
    default_type application/json;
    try_files $uri =404;
}
```

После изменения конфигурации выполните на VPS `nginx -t && systemctl reload nginx`. Проверьте выдачу командой `curl -i https://profpractica.ru/.well-known/apple-app-site-association`. Ожидается HTTP 200 и JSON.

Исходники остаются на компьютере и в GitHub. На VPS передаются только `dist`, Docker-образ API и `compose.production.yml`.

## Домен

Основной адрес приложения: `profpractica.ru`. В панели управления DNS у регистратора направьте корневой домен на VPS записью `A`: имя `@`, значение `179.66.185.66`. Для `www` добавьте `CNAME` на `profpractica.ru` или запись `A` на тот же IP. После распространения DNS на VPS обновите Nginx и выпустите HTTPS-сертификат:

```bash
cp /etc/nginx/sites-enabled/default /etc/nginx/sites-enabled/default.before-profpractica
sed -i -E '/server_name|if \(\$host =/ s/flarista\.ru/profpractica.ru/g' /etc/nginx/sites-enabled/default
nginx -t && systemctl reload nginx
certbot --nginx -d profpractica.ru -d www.profpractica.ru
```

Проверка DNS с компьютера: `Resolve-DnsName profpractica.ru -Type A`. Она должна вернуть IP `179.66.185.66`.

## Локальный вход преподавателя

В PowerShell, где запускается API, перед `dotnet run` задайте преподавателя (при первом старте он создаётся в БД; при повторном запуске пароль синхронизируется с переменной окружения):

```powershell
$env:Teacher__Login = "teacher"
$env:Teacher__Password = "1234"
$env:Teacher__Name = "Преподаватель"
dotnet run --project server/StudentTests.Api
```

Студенты создают аккаунт на странице приложения с логином и паролем. Преподаватель входит через ту же форму с заданными выше логином и паролем.

## Первое развёртывание

На VPS (под root) создайте рабочую папку и секрет для PostgreSQL:

```bash
mkdir -p /opt/student-tests-pwa
cd /opt/student-tests-pwa
openssl rand -hex 32
nano .env
```

В `.env` добавьте строку с созданным значением:

```text
POSTGRES_PASSWORD=ВСТАВЬТЕ_СЮДА_СЛУЧАЙНЫЙ_ПАРОЛЬ
TEACHER_LOGIN=логин_преподавателя
TEACHER_PASSWORD=1234
TEACHER_NAME=Преподаватель
```

Сохраните файл (`Ctrl+O`, Enter, `Ctrl+X`) и ограничьте доступ:

```bash
chmod 600 .env
```

Убедитесь, что в HTTPS server-блоке Nginx есть `location /api/`, проксирующий на `http://127.0.0.1:5080`, затем проверьте и перечитайте конфигурацию:

```bash
nginx -t && systemctl reload nginx
```

На компьютере соберите frontend и API image:

```powershell
cd "D:\Разработка приложения для тестов"
npm run build
docker build -f server/StudentTests.Api/Dockerfile -t student-tests-api:latest server/StudentTests.Api
docker save student-tests-api:latest -o .\api-image.tar
```

Передайте сборку и конфигурацию на VPS (подставьте IP/SSH-имя, если они отличаются):

```powershell
scp -r .\dist\* root@179.66.185.66:/var/www/student-tests-pwa-new/
scp .\api-image.tar .\compose.production.yml root@179.66.185.66:/opt/student-tests-pwa/
```

Затем на VPS загрузите и запустите API и PostgreSQL:

```bash
cd /opt/student-tests-pwa
docker load -i api-image.tar
docker compose -p student-tests-prod -f compose.production.yml up -d
```

Преподаватель задаётся переменными `TEACHER_LOGIN` и `TEACHER_PASSWORD` в `.env`; старое имя `TEACHER_EMAIL` пока тоже поддерживается как логин. При старте API аккаунт создаётся или обновляется. Пароль преподавателя должен содержать минимум 4 символа. Если `.env` уже создан, добавьте `TEACHER_LOGIN` и задайте `TEACHER_PASSWORD=1234` либо оставьте прежний `TEACHER_EMAIL`. Для загрузки ZIP до 100 МБ в HTTPS server-блоке Nginx задайте `client_max_body_size 100M;`, затем выполните `nginx -t && systemctl reload nginx`.

Проверки:

```bash
docker compose -p student-tests-prod -f compose.production.yml ps
curl https://profpractica.ru/api/health
```

## Последующие обновления

Сначала отправьте исходники в GitHub:

```powershell
cd "D:\Разработка приложения для тестов"
git add -A -- . ':(exclude)dist'
git status
git commit -m "Кратко описать обновление"
git push
```

Затем на компьютере повторите сборку и копирование:

```powershell
npm run build
docker build -f server/StudentTests.Api/Dockerfile -t student-tests-api:latest server/StudentTests.Api
docker save student-tests-api:latest -o .\api-image.tar
scp -r .\dist\* root@179.66.185.66:/var/www/student-tests-pwa-new/
scp .\api-image.tar .\compose.production.yml root@179.66.185.66:/opt/student-tests-pwa/
```

На VPS обновите контейнер API:

```bash
cd /opt/student-tests-pwa
docker load -i api-image.tar
docker compose -p student-tests-prod -f compose.production.yml up -d api
```

Не удаляйте volumes `student-tests-prod_student-tests-db` и `student-tests-prod_student-tests-uploads`: там находятся данные PostgreSQL и загруженные изображения. Не публикуйте содержимое `.env`.

## Загрузка содержимого

Войдите как преподаватель и откройте «Загрузить тесты». В режиме «Тест по теме» скачайте Excel-шаблон и заполните лист «Вопросы»: одна строка — один вопрос. Для правильных вариантов указывайте буквы, например `A; C`; допустимые текстовые ответы разделяйте точкой с запятой. Если картинки не используются, можно загрузить `.xlsx` напрямую. Если есть иллюстрации, создайте рядом с книгой папку `images`, укажите имена файлов в Excel и загрузите ZIP с `tests.xlsx` и папкой `images`. Импорт теста не меняет набор памяти.

Набор памяти загружается отдельно: в режиме «Лица и номера» используйте лист «Память» Excel-шаблона. Остальные листы в этом режиме игнорируются. Добавьте минимум 20 строк типа `лицо` с уникальным идентификатором и именем файла и 20 строк типа `номер` с уникальным идентификатором и значением номера. Упакуйте Excel-книгу и папку `images` с фотографиями в ZIP и загрузите его. Новый набор заменит предыдущий, тесты по темам и их вопросы останутся без изменений.

Приложение проверяет книгу и изображения до замены вопросов и показывает ошибку с названием листа и номером строки. Если проверки пройдены, импорт заменяет вопросы указанной темы; история попыток студентов сохраняется. Старый ZIP-формат с `manifest.json` тоже пока принимается.
