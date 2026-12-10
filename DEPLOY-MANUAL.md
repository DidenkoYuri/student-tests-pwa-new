# Ручная публикация на VPS

Исходники остаются на компьютере и в GitHub. На VPS передаются только `dist`, Docker-образ API и `compose.production.yml`.

## Локальный вход преподавателя

В PowerShell, где запускается API, перед `dotnet run` задайте преподавателя (при первом старте он создаётся в БД; при повторном запуске пароль синхронизируется с переменной окружения):

```powershell
$env:Teacher__Email = "teacher@example.com"
$env:Teacher__Password = "ЗадайтеДлинныйЛокальныйПароль12!"
$env:Teacher__Name = "Преподаватель"
dotnet run --project server/StudentTests.Api
```

Студенты создают аккаунт на странице приложения. Преподаватель входит через ту же форму с заданной почтой и паролем.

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
TEACHER_EMAIL=почта_преподавателя
TEACHER_PASSWORD=СЛУЧАЙНЫЙ_ПАРОЛЬ_НЕ_КОРОЧЕ_12_СИМВОЛОВ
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

Преподаватель задаётся переменными `TEACHER_EMAIL` и `TEACHER_PASSWORD` в `.env`; пароль должен быть не короче 12 символов. При старте API этот аккаунт создаётся или обновляется. Если `.env` уже создан, добавьте туда новые строки. Для загрузки ZIP до 20 МБ в HTTPS server-блоке Nginx задайте `client_max_body_size 25M;`, затем выполните `nginx -t && systemctl reload nginx`.

Проверки:

```bash
docker compose -p student-tests-prod -f compose.production.yml ps
curl https://flarista.ru/api/health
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

Войдите под аккаунтом преподавателя, откройте «Загрузка тестов и материалов» и выберите ZIP. В корне ZIP должен лежать `manifest.json`; изображения положите в папку `images/`. Пример структуры вопросов находится в `import-template/manifest.json`. Индексы правильных вариантов считаются с нуля: `[0]` означает первый ответ, `[0, 2]` — первый и третий.

При необходимости можно добавить в manifest поле `memory`: `faces` — массив объектов `{ "id": "face-01", "image": "images/face-01.jpg" }`, `plates` — массив `{ "id": "plate-01", "value": "А123ВС 77" }`. Нужно не менее 20 лиц и 20 номеров. Такие материалы заменят демонстрационные лица и номера в задании на память. Импорт заменяет вопросы выбранной темы; история попыток студентов сохраняется.
