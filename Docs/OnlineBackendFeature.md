# Онлайн-бэкенд: Nakama по регионам

Сохранение прогресса, лидерборд выживания и промокоды — на self-hosted [Nakama](https://heroiclabs.com/nakama/).
Каждая страна (регион) — отдельный независимый сервер из одного репозитория `crowds-server`. Сборка под
магазин знает адрес своего сервера. Данные игроков не покидают страну, лидерборды у каждого региона свои.
План работ — `Docs/tasks/T-005.md`. Живая версия документа: https://claude.ai/artifact/GzSKhjZW1Xb1iXQCsP3fnW

## Схема

```
 Сборка под магазин                         Репозиторий crowds-server
 (адрес в BackendConfig)                    (один образ Nakama + index.js)
                                                  ┆ тот же образ и модули
 ┌──────────────┐  HTTPS   ┌─ Регион RU — api-ru.<домен> ───────────────┐
 │ RuStore      │ ───────► │  Caddy :443 → Nakama → Postgres            │
 └──────────────┘          │  бэкап pg_dump → S3 в той же стране        │
                           └────────────────────────────────────────────┘
 ┌──────────────┐          ┌─ Регион X — api-x.<домен> ─────────────────┐
 │ AppGallery   │ ───────► │  Caddy :443 → Nakama → Postgres            │
 │ Galaxy Store │ ───────► │  бэкап pg_dump → S3 в той же стране        │
 │ GetApps      │ ───────► │  новая страна = копия блока со своим .env  │
 └──────────────┘          └────────────────────────────────────────────┘
```

Новый регион = новый VPS + свой `.env` + DNS-имя. Код сервера и клиента не меняется.

## Репозиторий сервера и docker-compose

```
crowds-server/
  docker-compose.yml     # nakama + postgres + caddy
  Caddyfile              # TLS и прокси на :7350
  .env.example           # шаблон переменных региона
  modules/               # серверный код на TypeScript
    src/main.ts          # InitModule: лидерборды, RPC
    package.json, tsconfig.json, rollup.config.js
  data/build/index.js    # собранный модуль (в git не кладём)
  ops/backup.sh          # pg_dump + выгрузка в S3
```

```yaml
services:
  postgres:
    image: postgres:16
    restart: unless-stopped
    environment:
      POSTGRES_DB: nakama
      POSTGRES_PASSWORD: ${PG_PASSWORD}
    volumes: [pgdata:/var/lib/postgresql/data]

  nakama:
    image: heroiclabs/nakama:${NAKAMA_VERSION}   # конкретный тег, не latest
    restart: unless-stopped
    depends_on: [postgres]
    entrypoint: ["/bin/sh", "-ecx", "
      /nakama/nakama migrate up --database.address postgres:${PG_PASSWORD}@postgres:5432/nakama &&
      exec /nakama/nakama
        --name crowds-${REGION}
        --database.address postgres:${PG_PASSWORD}@postgres:5432/nakama
        --runtime.js_entrypoint build/index.js
        --socket.server_key ${SERVER_KEY}
        --session.encryption_key ${SESSION_KEY}
        --session.refresh_encryption_key ${REFRESH_KEY}
        --session.token_expiry_sec 86400
        --runtime.http_key ${HTTP_KEY}
        --console.username admin --console.password ${CONSOLE_PASSWORD}
        --console.signing_key ${CONSOLE_KEY}
        --metrics.prometheus_port 9100
        --logger.level INFO"]
    volumes: [./data:/nakama/data]
    ports: ["127.0.0.1:7351:7351"]   # консоль только через SSH-туннель

  caddy:
    image: caddy:2
    restart: unless-stopped
    environment: [API_HOST=${API_HOST}]
    ports: ["80:80", "443:443"]
    volumes: [./Caddyfile:/etc/caddy/Caddyfile, caddydata:/data]

volumes: { pgdata: {}, caddydata: {} }
```

```
# Caddyfile — сертификат Let's Encrypt выпускается сам
{$API_HOST} {
    reverse_proxy nakama:7350
}
```

Наружу открыт только 443: клиент ходит по HTTPS на 7350 через Caddy. Postgres и gRPC (7349) не публикуются.
Настройки передаются флагами командной строки: YAML-конфиг Nakama не подставляет переменные окружения.

## Переменные региона (.env)

На каждый регион — свой `.env` со своими ключами; ключи регионов никогда не совпадают.

```
REGION=ru                      # ru | eu | asia …
API_HOST=api-ru.crowds-game.example
NAKAMA_VERSION=3.x.y           # одинаковый во всех регионах
PG_PASSWORD=<openssl rand -hex 24>
SERVER_KEY=<openssl rand -hex 16>   # зашит в клиент (BackendConfig), не секрет
SESSION_KEY=<openssl rand -hex 32>
REFRESH_KEY=<openssl rand -hex 32>
HTTP_KEY=<openssl rand -hex 32>     # серверные вызовы RPC (админка промокодов)
CONSOLE_PASSWORD=<длинный пароль>
CONSOLE_KEY=<openssl rand -hex 32>
BACKUP_S3_BUCKET=crowds-backup-ru
BACKUP_S3_ENDPOINT=https://storage.yandexcloud.net   # + ключи в ~/.aws/credentials
```

| Порт | Что | Доступ |
| --- | --- | --- |
| 443 | HTTPS API (Caddy → 7350) | открыт всем |
| 80 | выпуск сертификата | открыт всем |
| 7351 | веб-консоль Nakama | только `127.0.0.1`, через `ssh -L` |
| 9100 | метрики Prometheus | только внутренняя сеть |
| 22 | SSH | по ключу, пароли выключены |

`.env` не коммитится. Секреты — в менеджере паролей, по записи на регион.

## Деплой нового региона

Около часа на VPS 2 vCPU / 4 ГБ RAM / 40 ГБ SSD — хватит на тысячи игроков в день.

1. VPS у провайдера в стране, Ubuntu 24.04 LTS (РФ — Yandex Cloud, Selectel; ЕС — Hetzner, OVH).
2. DNS: A-запись `api-<region>.<домен>` → IP сервера.
3. Базовая защита:
   ```bash
   adduser deploy && usermod -aG sudo deploy   # вход по SSH-ключу
   sed -i 's/^#\?PasswordAuthentication.*/PasswordAuthentication no/' /etc/ssh/sshd_config && systemctl restart ssh
   ufw allow 22 && ufw allow 80 && ufw allow 443 && ufw enable
   ```
4. Docker: `curl -fsSL https://get.docker.com | sh`, затем `usermod -aG docker deploy`.
5. Код и секреты:
   ```bash
   git clone <repo> /opt/crowds-server && cd /opt/crowds-server
   cp .env.example .env && nano .env        # REGION, API_HOST, новые ключи
   ```
6. Модули: `cd modules && npm ci && npm run build` → `data/build/index.js` (удобнее в CI, копировать артефакт).
7. `docker compose up -d`, затем `docker compose logs -f nakama` — ждём `Startup done`.
8. `curl https://api-<region>.<домен>/healthcheck` → `{}`.
9. Консоль: `ssh -L 7351:127.0.0.1:7351 deploy@<ip>` → `http://localhost:7351`; проверить, что лидерборды созданы.
10. Бэкап по расписанию (ниже) и первый тестовый restore.
11. Смоук из Unity: профиль региона в `BackendConfig` → **Tools ▸ Crowds ▸ Debug ▸ Online ▸ Test Connection**.

## Бэкапы, обновления, мониторинг

Всё состояние игрока лежит в Postgres — ежедневный `pg_dump` вне сервера обязателен.

```bash
#!/bin/sh
# ops/backup.sh
set -e
cd /opt/crowds-server && . ./.env
f=/tmp/nakama-$REGION-$(date +%F).sql.gz
docker compose exec -T postgres pg_dump -U postgres nakama | gzip > "$f"
aws s3 cp "$f" "s3://$BACKUP_S3_BUCKET/" --endpoint-url "$BACKUP_S3_ENDPOINT"
rm "$f"
```

```
# crontab -e (пользователь deploy)
30 4 * * * /opt/crowds-server/ops/backup.sh >> /var/log/crowds-backup.log 2>&1
```

- Хранилище — S3-совместимое в той же юрисдикции (РФ: Yandex Object Storage; ЕС: Hetzner Object Storage / Backblaze B2 EU).
- Хранить 14 дней (lifecycle на бакете). Раз в месяц — проверка восстановления в отдельный `postgres:16`.
- Обновление Nakama: поменять `NAKAMA_VERSION` → бэкап вручную → `docker compose pull && docker compose up -d`
  (`migrate up` при старте). Регионы — по одному, сначала самый маленький.
- Обновление модулей: новый `index.js` в `data/build/` → `docker compose restart nakama` (простой — секунды).
- Мониторинг: внешний пинг `GET /healthcheck` раз в минуту (UptimeRobot / Uptime Kuma → Telegram); метрики на 9100;
  алерт на диск > 80 %; в `/etc/docker/daemon.json` `log-opts` `max-size: 50m`.

## Серверные модули

Один TypeScript-модуль на все регионы. Рекорды и промокоды — только через RPC с проверками.

| Что | Как хранится | Кто пишет |
| --- | --- | --- |
| Статистика уровней кампании (`LevelStats`) | Storage: коллекция `levels`, ключ = `LevelDefinition.Id`, чтение/запись — владелец | клиент (`NakamaLevelStatsRemote`); конфликт решает `UpdatedAtUtc` |
| Рекорд выживания | Лидерборд `survival_<LevelId>`, authoritative, `score` = время в мс, `subscore` = убийства, оператор `best` | только RPC `submit_survival` |
| Промокоды | Storage системного пользователя: коллекция `promo`, ключ = код | админ-RPC по `http_key` или консоль |
| Полученные подарки | Storage игрока: коллекция `promo_redeemed`, ключ = код | только RPC `redeem_promo` |

`subscore` даёт то же правило, что `LevelProgress.RecordSurvival`: больше время, при равенстве — больше убийств.

```ts
const SYSTEM = '00000000-0000-0000-0000-000000000000';
const LEVELS = ['Night', 'Dinery', 'Level_01'];   // пример: взять LevelDefinition.Id из SurvivalLibrary

function InitModule(ctx: nkruntime.Context, logger: nkruntime.Logger,
                    nk: nkruntime.Nakama, init: nkruntime.Initializer) {
  for (const id of LEVELS)
    nk.leaderboardCreate('survival_' + id, true,
      nkruntime.SortOrder.DESCENDING, nkruntime.Operator.BEST, null, {});
  init.registerRpc('submit_survival', submitSurvival);
  init.registerRpc('redeem_promo', redeemPromo);
}

const submitSurvival: nkruntime.RpcFunction = (ctx, logger, nk, payload) => {
  const { level, timeMs, kills } = JSON.parse(payload);
  if (LEVELS.indexOf(level) < 0) throw Error('bad level');
  // правдоподобие: не больше 3 часов, не больше N убийств в секунду
  if (timeMs <= 0 || timeMs > 3 * 3600e3 || kills < 0 || kills > timeMs / 1000 * 15)
    throw Error('rejected');
  const acc = nk.accountGetId(ctx.userId);
  nk.leaderboardRecordWrite('survival_' + level, ctx.userId,
    acc.user.displayName || acc.user.username, timeMs, kills, {});
  return '{}';
};

const redeemPromo: nkruntime.RpcFunction = (ctx, logger, nk, payload) => {
  const code = String(JSON.parse(payload).code).trim().toUpperCase();
  const [promo] = nk.storageRead([{ collection: 'promo', key: code, userId: SYSTEM }]);
  if (!promo) throw Error('not_found');
  const p = promo.value as { reward: object; until: number; left: number };
  if (Date.now() > p.until || p.left <= 0) throw Error('expired');
  const mine = nk.storageRead([{ collection: 'promo_redeemed', key: code, userId: ctx.userId }]);
  if (mine.length) throw Error('already');
  // version = защита от гонки: два одновременных вызова не спишут один остаток дважды
  nk.storageWrite([
    { collection: 'promo', key: code, userId: SYSTEM, value: { ...p, left: p.left - 1 },
      version: promo.version, permissionRead: 0, permissionWrite: 0 },
    { collection: 'promo_redeemed', key: code, userId: ctx.userId, value: p.reward,
      version: '*', permissionRead: 1, permissionWrite: 0 },
  ]);
  return JSON.stringify(p.reward);   // клиент применяет награду
};
```

Лимиты проверки (3 часа, 15 убийств/с) — заглушки: взять реальные пределы из аналитики `level_end`.
Код — набросок: сверить сигнатуры с версией `nakama-runtime` в `package.json`.

## Клиент Unity

Без Nakama Unity SDK: тонкий клиент к REST API Nakama (`UnityWebRequest` + UniTask + Newtonsoft — всё уже в
проекте). Код — `Assets/_Scripts/Online/`.

- `BackendConfig` (`Assets/Resources/BackendConfig.asset`, создаётся **Tools ▸ Crowds ▸ Debug ▸ Online ▸ Create Backend Config**):
  `Enabled` + список профилей (`Id`, scheme/host/port, `ServerKey`, таймаут) + активный профиль. Профиль выбирает
  сборка под магазин (`AndroidBuild`, шаг T-005); нет ассета или `Enabled = false` → игра офлайн, как раньше.
- `NakamaRestClient` — вход по устройству (`POST /v2/account/authenticate/device`, Basic `ServerKey:`), refresh
  (`/v2/account/session/refresh`), сессия в PlayerPrefs (`online.session.<host>`), повтор запроса после 401;
  storage read/write (`/v2/storage`), RPC (`/v2/rpc/<id>`), чтение лидербордов (`/v2/leaderboard/<id>`,
  `/v2/leaderboard/<id>/owner/<userId>`).
- ID устройства — свой GUID в PlayerPrefs (`online.device_id`), не `SystemInfo.deviceUniqueIdentifier`
  (меняется при сбросе и на части прошивок).
- `NakamaLevelStatsRemote : ILevelStatsRemote` — подключается в `LevelProgress.SetRemote`; меню тянет на открытии
  (`LevelProgress.SyncAsync`), победа пушится.
- `SurvivalLeaderboard : ISurvivalRecordRemote` — `LevelProgress.RecordSurvival` при новом рекорде отправляет его
  RPC `submit_survival`; неотправленные (нет сети) лежат в очереди `online.pending_survival` и уходят при
  следующем `SyncAsync`. Чтение: топ + «моё место ± N».
- `OnlineBackend` — статический фасад, сам загружается до первой сцены (как `Analytics`) и подключает remotes.
  Не ECS-сервис: живёт в меню и между сценами, поэтому не через ecslite-di.
- Офлайн: всё по-прежнему пишется в PlayerPrefs, сервер — синхронизация поверх; ошибка сети не блокирует игру.

Аккаунт = устройство, пока не привязан аккаунт магазина; два устройства — два игрока.

## AppGallery, Galaxy Store, GetApps

На старт во всех трёх хватает входа по устройству. Аккаунт магазина и проверка покупок — с монетизацией или
для переноса прогресса между устройствами.

| Магазин | Вход через аккаунт | Проверка покупок в Nakama | Особенности |
| --- | --- | --- | --- |
| Huawei AppGallery | Huawei ID (HMS Account Kit) → ID-токен (JWT) → custom auth; хук `beforeAuthenticateCustom` проверяет подпись по ключам Huawei | встроена: Huawei purchase validation, на сервере `iap.huawei` (публичный ключ, client id/secret) | на новых Huawei нет сервисов Google — сборка не должна от них зависеть; HMS-плагину нужен `agconnect-services.json` |
| Samsung Galaxy Store | отдельного игрового входа для сторонних игр нет — вход по устройству | своя RPC: Samsung IAP SDK отдаёт `purchaseId` → сервер проверяет через Samsung IAP Server API (`nk.httpRequest`) | на Samsung есть и Google Play: разные сборки — разные серверы, если не совпадает регион |
| Xiaomi GetApps | по устройству; аккаунт Xiaomi — только если магазин потребует, через custom auth | своя RPC к серверному API платежей Xiaomi; требования к оплате для глобальной версии уточнить в консоли | китайский Mi Game Center — отдельная история (лицензии, сервер в Китае), не в этой схеме |

Детали API Samsung и Xiaomi не сверены с документацией — проверить перед подключением покупок. Промокоды-подарки
на бесплатные награды допустимы во всех трёх; продавать коды в обход оплаты через магазин нельзя.

## Чеклист запуска региона

- [ ] VPS и бакет бэкапов в юрисдикции, чей закон о данных действует для игроков этой сборки
- [ ] Новые ключи в `.env`, сохранены в менеджере паролей
- [ ] HTTPS отвечает, `/healthcheck` зелёный, внешний пинг настроен
- [ ] Наружу только 22, 80, 443 (`nmap` снаружи)
- [ ] Бэкап отработал, восстановление проверено
- [ ] Лидерборды созданы, тестовые записи удалены из консоли
- [ ] Сборка магазина смотрит на нужный профиль `BackendConfig`; смоук на телефоне (вход, сохранение, рекорд, промокод)
- [ ] Игра работает в авиарежиме
- [ ] Политика конфиденциальности: какие данные и где хранятся; удаление аккаунта (RPC → `nk.accountDeleteId`) — требование GDPR и части магазинов
