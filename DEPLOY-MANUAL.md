# Ручная публикация на VPS

Исходники остаются на компьютере и в GitHub. На VPS передаются только `dist`, Docker-образ API и `compose.production.yml`.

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

Не удаляйте volume `student-tests-prod_student-tests-db`: в нём находятся данные PostgreSQL. Не публикуйте содержимое `.env`.
