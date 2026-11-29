# ЛР №09 — Аутентифікація та авторизація в мікросервісній архітектурі

Платформа з [Лаб. 05](../../tree/lab-05)–[08](../../tree/lab-08) захищена
трьома підходами, які утворюють прогресію складності: власний Auth Service на
ASP.NET Identity → Duende IdentityServer (OAuth 2.0) → Keycloak із provisioning
через Pulumi. Точка входу для всіх запитів — API Gateway з Лаб. 05.

## Що додано

| Компонент | Шлях |
|---|---|
| Auth Service (ASP.NET Identity + JWT) | `src/ElectroShop.AuthService/` |
| Duende IdentityServer (OAuth 2.0 / OIDC) | `src/ElectroShop.IdentityServer/` |
| Payments Service (демо найчутливішого ресурсу) | `src/ElectroShop.Payments/` |
| Permission-based авторизація | `src/ElectroShop.ServiceDefaults/Authorization/` |
| Pulumi (IaC для Keycloak) | `infra/pulumi/` |
| Матриця ролей і permissions | [docs/permissions-matrix.md](docs/permissions-matrix.md) |

## Частина 1. ASP.NET Identity + JWT

* `ApplicationUser : IdentityUser`, `ApplicationDbContext : IdentityDbContext`
  на **окремій базі** `IdentityDb`; міграції створюють `AspNetUsers`,
  `AspNetRoles`, `AspNetUserRoles` та власну `RefreshTokens`.
* Вимоги до пароля (8+, цифра, велика літера) і lockout (5 спроб / 15 хв).
* **Access token** — 15 хвилин, claims `userId`, `username`, `roles`.
  **Refresh token** — 7 днів, зберігається в БД із датами створення,
  закінчення й відкликання.
* **Rotation**: при `refresh` старий токен відкликається (`RevokedAt`,
  `ReplacedByToken`), видається новий. Після скидання чи зміни пароля
  відкликаються **всі** токени користувача.
* Access token повертається в тілі відповіді, refresh — у **HttpOnly cookie**
  (`Secure`, `SameSite=Strict`, `Path=/auth`).

| Метод | Endpoint | Доступ |
|---|---|---|
| POST | `/auth/register` | анонімно (роль `User` + лист підтвердження) |
| POST | `/auth/login` | анонімно (непідтверджений email → 401) |
| POST | `/auth/refresh` | cookie |
| POST | `/auth/revoke`, `/auth/logout` | автентифіковані |
| GET | `/auth/confirm-email` | анонімно (одноразовий токен) |
| POST | `/auth/resend-confirmation`, `/auth/forgot-password`, `/auth/reset-password` | анонімно |
| POST | `/auth/change-password` | автентифіковані |
| GET | `/users` | `Admin` |
| GET/PUT | `/users/{id}` | власник або `Admin` |
| DELETE | `/users/{id}` | `Admin` |
| GET | `/users/{id}/tokens` | власник або `Admin` |
| GET/POST/DELETE | `/users/{id}/roles[/{role}]` | `Admin` |

Листи в Development пише `LoggingEmailSender` — токен видно в логах Dashboard.

## Частина 2. Duende IdentityServer

> **Ліцензування:** Duende IdentityServer (на відміну від застарілого
> IdentityServer4) потребує комерційної ліцензії для production з версії 5.
> Для навчання достатньо безкоштовної Community Edition; без ключа сервер
> працює в development-режимі.

Окрема база `IdentityServerDb` (ізоляція безпеки). Конфігурація —
`Config/IdentityServerConfig.cs`:

| Clients | Flow | Особливості |
|---|---|---|
| `aggregator` | Client Credentials | M2M, **без user context** (у токені немає `sub` користувача) |
| `postman` | Authorization Code + PKCE | confidential, `AllowOfflineAccess` (refresh token) |
| `swagger` | Authorization Code + PKCE | **public client**, без секрету — тому PKCE обов'язковий |

`ApiResource` на кожен сервіс (`orders_api`, `products_api`, `payments_api`)
стає audience токена; `ApiScope` дають fine-grained доступ
(`orders.read`, `orders.write`, …).

Мікросервіси перевіряють токени через `Authority` + discovery document
`/.well-known/openid-configuration` — ключі підпису завантажуються автоматично.

## Частина 3. Keycloak + Pulumi

Траєкторія **Б** (рекомендована): `builder.AddKeycloak("keycloak")` у AppHost
із `WithDataVolume` (realm і користувачі переживають перезапуск), а в
мікросервісах — `AddKeycloakJwtBearer(serviceName: "keycloak", realm: …)`,
який знаходить Keycloak через service discovery.

Інфраструктура описана кодом (`infra/pulumi/KeycloakStack.cs`) і створюється
однією командою:

```bash
cd infra/pulumi
pulumi config set keycloak:url http://localhost:8080
pulumi config set keycloak:username admin
pulumi config set --secret keycloak:password admin123

pulumi preview    # перелік ресурсів
pulumi up         # realm, resource servers, ролі, clients, користувачі
pulumi stack output
pulumi destroy    # прибрати після демонстрації
```

Створюється realm `DevRealmDrivers`, три Resource Servers зі scopes, ролі
`admin` / `manager` / `user` / `guest`, clients (`orders.postman`,
`orders.swagger`, `orders.bff`) і тестові користувачі `alice`, `john.manager`,
`bob`, `guest.user` із тимчасовими паролями.

### Розподілена авторизація

Ролі визначені **централізовано** в Keycloak, але рішення «пропустити чи
відхилити» ухвалює **кожен мікросервіс локально** на рівні endpoint:

```csharp
[HttpDelete("{id:long}")]
[RequirePermission("orders:delete")]     // політика створюється «на льоту»
public async Task<IActionResult> Delete(long id, CancellationToken ct) { … }
```

`PermissionAuthorizationHandler` читає claim `authorization.permissions`
(Keycloak UMA), а також простий `permissions` і OAuth `scope` — тож той самий
код працює з усіма трьома Identity Provider'ами.

Повна матриця — [docs/permissions-matrix.md](docs/permissions-matrix.md).
Коротко: `payments-api` **не видає permissions нікому, крім admin** — платежі
найчутливіший ресурс.

## Запуск

```bash
dotnet user-secrets --project src/ElectroShop.AppHost set "Parameters:sql-password" "Str0ng!Passw0rd"
dotnet run --project src/ElectroShop.AppHost
# Keycloak Admin Console: http://localhost:8080 (admin / admin)
```

```bash
# 1) власний Auth Service
curl -i -X POST http://localhost:5000/auth/register \
  -H "Content-Type: application/json" \
  -d '{"username":"demo","email":"demo@example.com","password":"Demo123!","fullName":"Демо"}'

# токен підтвердження — у логах auth-service (Dashboard → Structured logs)
curl -i "http://localhost:5000/auth/confirm-email?userId=<id>&token=<token>"

curl -i -X POST http://localhost:5000/auth/login -c cookies.txt \
  -H "Content-Type: application/json" -d '{"username":"demo","password":"Demo123!"}'

curl -i -X POST http://localhost:5000/auth/refresh -b cookies.txt   # rotation

# 2) доступ без токена
curl -i http://localhost:5000/api/orders        # 401

# 3) Keycloak: токен ролі manager
curl -s -X POST "http://localhost:8080/realms/DevRealmDrivers/protocol/openid-connect/token" \
  -d "grant_type=password&client_id=orders.postman&username=john.manager&password=Temp123!" | jq -r .access_token
```

| Перевірка | Очікувано |
|---|---|
| декодований JWT (jwt.io) | `userId`, `username`, `roles` присутні |
| запит без токена через Gateway | 401 |
| `User` до `/users` (admin-endpoint) | 403 |
| `manager` → `PUT /api/orders/{id}` | 200 |
| `manager` → `DELETE /api/orders/{id}` | **403**, не 500 |
| будь-хто крім `admin` → `/api/payments` | 403 |
| Client Credentials токен | немає `sub` з ідентифікатором користувача |
| public client без PKCE | запит відхилено |

## Контрольні питання

**1. Access token проти refresh token; чому access короткий?**
Access токен пред'являється кожному сервісу й ніде не перевіряється за базою —
відкликати його неможливо, тому його життя обмежують 15 хвилинами: стільки
триває вікно зловживання при викраденні. Refresh token живе довго, але
зберігається в БД, тож його можна відкликати будь-коли.

**2. Чому refresh token у HttpOnly cookie, а не в localStorage?**
`localStorage` доступний будь-якому JavaScript на сторінці — одна XSS-вразливість
віддає зловмиснику довгоживучий токен. HttpOnly cookie браузер не показує
скриптам, а `SameSite=Strict` додатково захищає від CSRF.

**3. Що таке token rotation і навіщо відкликати старий refresh?**
При кожному оновленні видається новий refresh token, а попередній позначається
відкликаним. Якщо вкрадений токен спробують використати після легітимного
оновлення, спроба провалиться — і це сигнал про компрометацію.

**4. Authentication проти Authorization.**
Автентифікація відповідає «хто ти» (перевірка облікових даних, видача токена),
авторизація — «що тобі можна» (перевірка ролей і permissions на конкретну дію).
Перше дає ідентичність, друге — рішення про доступ.

**5. Authorization Code Flow — що це і коли?**
Користувач редіректиться в браузері на Identity Provider, вводить пароль там
(застосунок його не бачить), отримує одноразовий code, який клієнт обмінює на
токен. Використовується, коли за клієнтом стоїть людина: веб, мобільні,
Postman, Swagger.

**6. Client Credentials Flow — навіщо?**
Для сервіс-до-сервісу: клієнт пред'являє `client_id` + `client_secret` і
отримує токен із власною ідентичністю. User context у такому токені відсутній
(немає `sub` користувача) — це саме ідентичність сервісу, як у Aggregator.

**7. Що таке PKCE і чому обов'язковий для public clients?**
Public client (SPA, мобільний) не може зберегти секрет, тому перехоплений
authorization code міг би обміняти хтось інший. PKCE додає `code_verifier`:
клієнт надсилає його хеш при авторизації й сам verifier при обміні — без
нього код марний.

**8. Roles проти permissions — коли що?**
Роль — груба категорія («менеджер»), permission — конкретна дія
(`orders:delete`). Ролі зручні для призначення людям, permissions — для
перевірок у коді. Ми призначаємо користувачам ролі, а ролям — набори
permissions; endpoint перевіряє саме permission, тому зміна політики не
потребує правок коду.

**9. Як працює розподілена авторизація?**
Keycloak один раз визначає, які scopes отримує кожна роль на кожному Resource
Server, і кладе їх у токен. Кожен мікросервіс перевіряє потрібний permission
локально, читаючи claim токена, — без мережевого виклику до Keycloak.

**10. Чому JWT містить усі permissions?**
Щоб валідація була офлайн: сервіс перевіряє підпис відомим публічним ключем і
читає claims. Інакше кожен запит тягнув би звернення до Identity Provider —
додаткова затримка й єдина точка відмови для всієї системи.

**11. Що таке OpenID Connect і як він розширює OAuth 2.0?**
OAuth 2.0 — протокол делегування доступу (видає access token «що можна»).
OIDC додає поверх нього шар ідентичності: `id_token` з інформацією про
користувача, стандартні scopes (`openid`, `profile`, `email`) і endpoint
`/userinfo`. Коротко: OAuth про авторизацію, OIDC — про автентифікацію.

**12. Навіщо Infrastructure as Code для Keycloak?**
Кліки в Admin Console неможливо рев'юнути, відтворити на іншому середовищі чи
відкотити. Pulumi-код лежить у git, проходить code review, застосовується
однаково на dev/stage/prod і повністю прибирається `pulumi destroy`.

**13. Як Gateway взаємодіє з Identity Provider?**
Можливі два варіанти: Gateway валідує токен сам і додає службові заголовки
(напр. `X-User-Id`) через YARP transforms, або просто форвардить `Authorization`,
а сервіси валідують незалежно. Ми використовуємо другий — сервіс лишається
захищеним, навіть якщо до нього звернуться повз Gateway.

**14. Чому один endpoint дозволяє manager, а інший — ні?**
Бо дозвіл прив'язаний до дії, а не до ролі цілком: `manager` має
`orders:update`, тож `PUT` проходить, але `orders:delete` йому не видано —
видалення лишається за `admin`. Це і є сенс гранульованих permissions.

**15. Resource Server проти Client у Keycloak?**
Client — застосунок, що **отримує** токени (Postman, Swagger, Aggregator).
Resource Server — client із увімкненою Authorization, який **захищає** ресурс:
на ньому визначені scopes і політики, що описують, кому які дії дозволені.
