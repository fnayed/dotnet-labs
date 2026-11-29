# Матриця permissions (технічне завдання для `[RequirePermission]`)

Ролі визначені **централізовано** в Keycloak (realm `DevRealmDrivers`), але
рішення «пропустити чи відхилити» ухвалює **кожен мікросервіс локально** на
рівні конкретного endpoint — читаючи permissions із JWT, без звернення до
Keycloak на кожен запит.

## Scopes на Resource Server

| Resource Server | Scopes |
|---|---|
| `orders-api` | `orders:read`, `orders:create`, `orders:update`, `orders:delete`, `orders:approve` |
| `products-api` | `products:read`, `products:create`, `products:update`, `products:delete`, `products:publish` |
| `payments-api` | `payments:read`, `payments:create`, `payments:refund` |

## Які scopes отримує кожна роль

| Роль | orders-api | products-api | payments-api |
|---|---|---|---|
| **admin** | усі 5 | усі 5 | усі 3 |
| **manager** | `read`, `create`, `update`, `approve` | `read`, `create`, `update`, `publish` | — |
| **user** | `read`, `create` | `read` | — |
| **guest** | — | `read` | — |

`payments-api` свідомо не видає permissions нікому, крім `admin`: платежі —
найчутливіший ресурс системи.

## Orders Service

| Endpoint | Потрібний permission | admin | manager | user | guest |
|---|---|:---:|:---:|:---:|:---:|
| `GET /api/orders` | `orders:read` | ✓ | ✓ | ✓ | ✗ |
| `POST /api/orders` | `orders:create` | ✓ | ✗ | ✓ | ✗ |
| `PUT /api/orders/{id}` | `orders:update` | ✓ | ✓ | ✗ | ✗ |
| `DELETE /api/orders/{id}` | `orders:delete` | ✓ | ✗ | ✗ | ✗ |
| `POST /api/orders/{id}/confirm` | `orders:approve` | ✓ | ✓ | ✗ | ✗ |

## Catalog (Products) Service

| Endpoint | Потрібний permission | admin | manager | user | guest |
|---|---|:---:|:---:|:---:|:---:|
| `GET /api/products` | `products:read` | ✓ | ✓ | ✓ | ✓ |
| `POST /api/products` | `products:create` | ✓ | ✗ | ✗ | ✗ |
| `PUT /api/products/{id}` | `products:update` | ✓ | ✓ | ✗ | ✗ |
| `DELETE /api/products/{id}` | `products:delete` | ✓ | ✗ | ✗ | ✗ |
| `POST /api/products/{id}/stock/add` | `products:publish` | ✓ | ✓ | ✗ | ✗ |

## Payments Service

| Endpoint | Потрібний permission | admin | manager | user | guest |
|---|---|:---:|:---:|:---:|:---:|
| `GET /api/payments` | `payments:read` | ✓ | ✗ | ✗ | ✗ |
| `GET /api/payments/{id}` | `payments:read` | ✓ | ✗ | ✗ | ✗ |
| `POST /api/payments` | `payments:create` | ✓ | ✗ | ✗ | ✗ |

## Приклад

Користувач `john.manager` має роль `manager` → Keycloak видає
`orders:read`, `orders:create`… ні, саме `orders:read`, `orders:update`,
`orders:approve` (без `orders:delete`).

* `PUT /api/orders/123` → endpoint вимагає `orders:update` → **200**
* `DELETE /api/orders/123` → endpoint вимагає `orders:delete`, якого в токені
  немає → **403** (а не 500)
* `GET /api/payments` → у токені немає жодного `payments:*` → **403**

## Таблиця перевірки (заповнюється фактичними кодами відповіді)

| Endpoint | admin | manager | user | guest |
|---|---|---|---|---|
| `GET /api/orders` | | | | |
| `POST /api/orders` | | | | |
| `PUT /api/orders/{id}` | | | | |
| `DELETE /api/orders/{id}` | | | | |
| `POST /api/orders/{id}/confirm` | | | | |
| `GET /api/products` | | | | |
| `POST /api/products` | | | | |
| `PUT /api/products/{id}` | | | | |
| `DELETE /api/products/{id}` | | | | |
| `GET /api/payments` | | | | |
| `POST /api/payments` | | | | |
